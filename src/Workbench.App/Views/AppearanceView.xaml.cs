using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Workbench.App.Dialogs;
using Workbench.App.Services;
using Workbench.App.ViewModels;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Views;

public partial class AppearanceView : UserControl, IWorkbenchView
{
    private readonly DataStore _store;
    private readonly WorkbenchData _data;
    private readonly AppUpdateService _updateService;
    private readonly Action _requestSave;
    private readonly Action<string, bool> _toast;
    private readonly ToggleButton[] _presetTiles;
    private readonly ToggleButton[] _cardSizePresets;
    private bool _initializing = true;
    private bool _checkingUpdate;
    private CancellationTokenSource? _downloadCts;
    private AppReleaseInfo? _availableRelease;
    private bool _recordingHotkey;
    private string _hotkeyStatus = string.Empty;
    private bool _hotkeyStatusError;

    public AppearanceView(DataStore store, WorkbenchData data, Action requestSave, Action<string, bool> toast)
    {
        InitializeComponent();
        _store = store;
        _data = data;
        _updateService = new AppUpdateService(_store.DataDirectory);
        _requestSave = requestSave;
        _toast = toast;
        _presetTiles = PresetPanel.Children.OfType<ToggleButton>().OrderBy(b => int.Parse(b.Tag?.ToString() ?? "0")).ToArray();
        _cardSizePresets = CardSizePresetPanel.Children.OfType<ToggleButton>().ToArray();
        DataPathText.Text = _store.DataDirectory;
        CurrentVersionBadge.Text = _updateService.CurrentVersionText;
        RefreshFromSettings();
    }

    public event Action? BackgroundChanged;
    public event Action? CardScaleChanged;
    public event Action? TraySettingChanged;
    public event Action? HideToTrayRequested;
    public event Action? ExitRequested;
    public event Action<bool>? HotkeyRecordingChanged;
    public event Func<string, (bool Success, string Error)>? HotkeyChangeRequested;
    public event Action<string>? UpdateAvailableDetected;

    public string Title => "外观与设置";
    public string Subtitle => "调整背景、快捷卡片尺寸、启动与全局快捷键";

    public void SetHotkeyStatus(string status, bool isError)
    {
        _hotkeyStatus = status ?? string.Empty;
        _hotkeyStatusError = isError;
        UpdateHotkeyUI();
    }

    public void Activate()
    {
        RefreshFromSettings();
    }

    public void Deactivate()
    {
    }

    private void RefreshFromSettings()
    {
        var settings = _data.Settings;
        var hasCustom = HasValidCustomBackground(settings);
        _initializing = true;
        DimSlider.Value = settings.BackgroundDim;
        BlurSlider.Value = settings.BackgroundBlur;
        CardScaleSlider.Value = settings.ShortcutCardScale;
        MinimizeToTrayCheck.IsChecked = settings.MinimizeToTrayOnClose;
        AutoStartCheck.IsChecked = AutoStartService.IsEnabled();
        AutoCheckUpdatesCheck.IsChecked = settings.AutoCheckUpdates;
        MirrorPrefixBox.Text = settings.UpdateMirrorPrefix;
        UpdateValueTexts();
        UpdateCardScaleReadout(settings.ShortcutCardScale);
        UpdateHotkeyUI();
        for (var i = 0; i < _presetTiles.Length; i++)
        {
            _presetTiles[i].IsChecked = !hasCustom && i == settings.BackgroundPreset;
        }

        var preset = BackgroundPresets.Items[Math.Clamp(settings.BackgroundPreset, 0, BackgroundPresets.Items.Count - 1)];
        CurrentBackgroundText.Text = hasCustom
            ? $"当前背景：{settings.BackgroundImageFile}"
            : $"当前预设：{preset.Name} · {preset.Hint}";
        RemoveBackgroundButton.IsEnabled = hasCustom || !string.IsNullOrWhiteSpace(settings.BackgroundImageFile);
        _initializing = false;
    }

    private bool HasValidCustomBackground(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.BackgroundImageFile))
        {
            return false;
        }

        var path = Path.Combine(_store.BackgroundsDirectory, Path.GetFileName(settings.BackgroundImageFile));
        return File.Exists(path);
    }

    private void UpdateValueTexts()
    {
        DimValueText.Text = $"{Math.Round(DimSlider.Value * 100):0}%";
        BlurValueText.Text = $"{Math.Round(BlurSlider.Value):0}";
    }

    private void UpdateCardScaleReadout(double scale)
    {
        var layout = new ShortcutCardLayoutViewModel(scale);
        CardScaleValueText.Text = $"{Math.Round(layout.Scale * 100):0}%";
        CardDimensionsText.Text = layout.DimensionsText;
        foreach (var preset in _cardSizePresets)
        {
            if (double.TryParse(preset.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var presetScale))
            {
                preset.IsChecked = Math.Abs(layout.Scale - presetScale) < 0.015;
            }
        }
    }

    private void PresetTile_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing || sender is not ToggleButton { Tag: string tag } || !int.TryParse(tag, out var index))
        {
            return;
        }

        index = Math.Clamp(index, 0, BackgroundPresets.Items.Count - 1);
        var settings = _data.Settings;
        var samePreset = string.IsNullOrWhiteSpace(settings.BackgroundImageFile) && settings.BackgroundPreset == index;
        if (!string.IsNullOrWhiteSpace(settings.BackgroundImageFile))
        {
            DeleteStoredBackground(settings.BackgroundImageFile);
            settings.BackgroundImageFile = string.Empty;
        }

        settings.BackgroundPreset = index;
        RefreshFromSettings();
        BackgroundChanged?.Invoke();
        _requestSave();
        if (!samePreset)
        {
            _toast($"已切换背景「{BackgroundPresets.Items[index].Name}」", false);
        }
    }

    private void ChooseBackground_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择背景图片",
            Filter = "图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.gif|所有文件|*.*",
            Multiselect = false,
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        var extension = Path.GetExtension(dialog.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif"))
        {
            _toast("请选择 JPG、PNG、BMP 或 GIF 图片。", true);
            return;
        }

        if (IconService.LoadBitmap(dialog.FileName) is null)
        {
            _toast("无法读取这张图片，请换一张试试。", true);
            return;
        }

        try
        {
            Directory.CreateDirectory(_store.BackgroundsDirectory);
            var newName = $"background_{DateTime.Now:yyyyMMdd-HHmmss}_{Guid.NewGuid().ToString("N")[..6]}{extension}";
            var newPath = Path.Combine(_store.BackgroundsDirectory, newName);
            File.Copy(dialog.FileName, newPath, overwrite: true);

            var oldName = _data.Settings.BackgroundImageFile;
            _data.Settings.BackgroundImageFile = newName;
            if (!string.IsNullOrWhiteSpace(oldName) && !string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase))
            {
                DeleteStoredBackground(oldName);
            }

            RefreshFromSettings();
            BackgroundChanged?.Invoke();
            _requestSave();
            _toast("背景图片已更换", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toast($"保存背景图片失败：{ex.Message}", true);
        }
    }

    private void RemoveBackground_Click(object sender, RoutedEventArgs e)
    {
        var fileName = _data.Settings.BackgroundImageFile;
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        DeleteStoredBackground(fileName);
        _data.Settings.BackgroundImageFile = string.Empty;
        RefreshFromSettings();
        BackgroundChanged?.Invoke();
        _requestSave();
        _toast("已移除自定义背景，恢复预设背景", false);
    }

    private void DimSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing)
        {
            return;
        }

        _data.Settings.BackgroundDim = Math.Round(DimSlider.Value, 2);
        UpdateValueTexts();
        BackgroundChanged?.Invoke();
        _requestSave();
    }

    private void BlurSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing)
        {
            return;
        }

        _data.Settings.BackgroundBlur = Math.Round(BlurSlider.Value);
        UpdateValueTexts();
        BackgroundChanged?.Invoke();
        _requestSave();
    }

    private void CardSizePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing || sender is not ToggleButton { Tag: string tag }
            || !double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale))
        {
            return;
        }

        _data.Settings.ShortcutCardScale = Math.Round(Math.Clamp(scale, 0.75, 1.25), 2);
        _initializing = true;
        CardScaleSlider.Value = _data.Settings.ShortcutCardScale;
        UpdateCardScaleReadout(_data.Settings.ShortcutCardScale);
        _initializing = false;
        CardScaleChanged?.Invoke();
        _requestSave();
    }

    private void CardScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing)
        {
            return;
        }

        _data.Settings.ShortcutCardScale = Math.Round(Math.Clamp(CardScaleSlider.Value, 0.75, 1.25), 2);
        UpdateCardScaleReadout(_data.Settings.ShortcutCardScale);
        CardScaleChanged?.Invoke();
        _requestSave();
    }

    private void MinimizeToTrayCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        _data.Settings.MinimizeToTrayOnClose = MinimizeToTrayCheck.IsChecked == true;
        TraySettingChanged?.Invoke();
        _requestSave();
        _toast(_data.Settings.MinimizeToTrayOnClose
            ? "已开启关闭时保持后台运行（系统托盘）"
            : "已关闭后台驻留，点击关闭按钮将直接退出", false);
    }

    private void AutoStartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        var enable = AutoStartCheck.IsChecked == true;
        if (!AutoStartService.SetEnabled(enable, out var error))
        {
            _initializing = true;
            AutoStartCheck.IsChecked = !enable;
            _initializing = false;
            _toast(error, true);
            return;
        }

        _toast(enable ? "已开启开机自动启动" : "已关闭开机自动启动", false);
    }

    private void UpdateHotkeyUI()
    {
        var hotkey = _data.Settings.ToggleHotkey;
        if (!_recordingHotkey)
        {
            HotkeyBox.Text = string.IsNullOrEmpty(hotkey) ? "未启用" : hotkey;
        }

        ClearHotkeyButton.IsEnabled = !string.IsNullOrEmpty(hotkey);
        HotkeyStatusText.Text = string.IsNullOrEmpty(_hotkeyStatus)
            ? (string.IsNullOrEmpty(hotkey) ? "当前未启用全局快捷键" : $"当前快捷键：{hotkey}")
            : _hotkeyStatus;
        HotkeyStatusText.Foreground = (System.Windows.Media.Brush)FindResource(
            _hotkeyStatusError ? "DangerBrush" : (string.IsNullOrEmpty(hotkey) ? "TextMutedBrush" : "SuccessBrush"));
    }

    private void HotkeyBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _recordingHotkey = true;
        HotkeyBox.Text = "请按下快捷键…";
        HotkeyRecordingChanged?.Invoke(true);
    }

    private void HotkeyBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_recordingHotkey)
        {
            return;
        }

        _recordingHotkey = false;
        UpdateHotkeyUI();
        HotkeyRecordingChanged?.Invoke(false);
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        var ctrl = (modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var alt = (modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        var shift = (modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        var win = (modifiers & ModifierKeys.Windows) == ModifierKeys.Windows
            || Keyboard.IsKeyDown(Key.LWin)
            || Keyboard.IsKeyDown(Key.RWin);

        if (!ctrl && !alt && !shift && !win && key == Key.Escape)
        {
            Keyboard.ClearFocus();
            return;
        }

        if (!ctrl && !alt && !shift && !win && key is Key.Back or Key.Delete)
        {
            _recordingHotkey = false;
            Keyboard.ClearFocus();
            ApplyHotkey(string.Empty);
            return;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (GlobalHotkeyCore.IsModifierKey(virtualKey))
        {
            var pending = new List<string>(4);
            if (ctrl) pending.Add("Ctrl");
            if (alt) pending.Add("Alt");
            if (shift) pending.Add("Shift");
            if (win) pending.Add("Win");
            HotkeyBox.Text = pending.Count > 0 ? string.Join("+", pending) + "+…" : "请按下快捷键…";
            return;
        }

        if (!GlobalHotkeyCore.TryCreateFromVirtualKey(ctrl, alt, shift, win, virtualKey, out var gesture, out var error) || gesture is null)
        {
            SetHotkeyStatus(error ?? "不支持该按键组合。", isError: true);
            HotkeyBox.Text = "请按下快捷键…";
            return;
        }

        _recordingHotkey = false;
        Keyboard.ClearFocus();
        ApplyHotkey(gesture.DisplayText);
    }

    private void ResetHotkey_Click(object sender, RoutedEventArgs e)
    {
        ApplyHotkey(GlobalHotkeyCore.DefaultHotkey);
    }

    private void ClearHotkey_Click(object sender, RoutedEventArgs e)
    {
        ApplyHotkey(string.Empty);
    }

    private void ApplyHotkey(string newHotkey)
    {
        var previous = _data.Settings.ToggleHotkey;
        var result = HotkeyChangeRequested?.Invoke(newHotkey) ?? (Success: true, Error: string.Empty);
        if (!result.Success)
        {
            HotkeyChangeRequested?.Invoke(previous);
            SetHotkeyStatus(result.Error, isError: true);
            _toast(result.Error, true);
            return;
        }

        _data.Settings.ToggleHotkey = newHotkey;
        _requestSave();
        UpdateHotkeyUI();
        _toast(string.IsNullOrEmpty(newHotkey) ? "已停用全局唤出快捷键" : $"全局唤出快捷键已设为 {newHotkey}", false);
    }

    private void HideToTray_Click(object sender, RoutedEventArgs e)
    {
        HideToTrayRequested?.Invoke();
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        ExitRequested?.Invoke();
    }

    public async Task CheckForUpdatesAsync(bool silent)
    {
        if (_checkingUpdate || _downloadCts is not null)
        {
            return;
        }

        _checkingUpdate = true;
        CheckUpdateButton.IsEnabled = false;
        CheckUpdateButton.Content = "检查中…";
        if (!silent)
        {
            UpdateStatusText.Text = "正在连接 GitHub 检查最新版本…";
        }

        try
        {
            var result = await _updateService.CheckForUpdatesAsync();
            if (result.HasUpdate && result.LatestRelease is not null)
            {
                ShowAvailableRelease(result.LatestRelease);
                UpdateAvailableDetected?.Invoke(result.LatestRelease.TagName);
                if (!silent)
                {
                    _toast($"发现新版本 {result.LatestRelease.TagName}", false);
                }
            }
            else
            {
                _availableRelease = null;
                UpdateAvailablePanel.Visibility = Visibility.Collapsed;
                UpdateStatusText.Text = $"当前已是最新版本（{_updateService.CurrentVersionText}）";
                if (!silent)
                {
                    _toast($"当前已是最新版本（{_updateService.CurrentVersionText}）", false);
                }
            }
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                UpdateStatusText.Text = $"检查更新失败：{ex.Message}";
                _toast($"检查更新失败：{ex.Message}", true);
            }
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateButton.IsEnabled = true;
            CheckUpdateButton.Content = "检查更新";
        }
    }

    private void ShowAvailableRelease(AppReleaseInfo release)
    {
        _availableRelease = release;
        UpdateStatusText.Text = $"发现新版本 {release.TagName}（当前 {_updateService.CurrentVersionText}）";
        UpdateReleaseTitle.Text = release.Title;
        var notes = string.IsNullOrWhiteSpace(release.Body)
            ? "点击「立即更新并重启」自动下载并替换程序，本地数据会完整保留。"
            : release.Body.Replace("\r\n", "\n").Trim();
        UpdateReleaseNotes.Text = notes.Length > 360 ? notes[..360] + "…" : notes;
        InstallUpdateButton.IsEnabled = release.Asset is not null;
        InstallUpdateButton.Content = release.Asset is not null ? "立即更新并重启" : "无可用 exe，请手动下载";
        UpdateAvailablePanel.Visibility = Visibility.Visible;
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(silent: false);
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        var release = _availableRelease;
        if (release?.Asset is null || _downloadCts is not null)
        {
            return;
        }

        var currentExe = AppUpdateService.GetCurrentExecutablePath();
        if (!AppUpdateService.CanReplaceExecutable(currentExe, out var reason))
        {
            _toast(reason, true);
            return;
        }

        var mirror = MirrorPrefixBox.Text.Trim();
        if (!AppUpdateCore.IsValidMirrorPrefix(mirror))
        {
            _toast("下载镜像前缀需以 http:// 或 https:// 开头，或留空直连。", true);
            return;
        }

        SaveMirrorPrefix(showToast: false);
        _downloadCts = new CancellationTokenSource();
        CheckUpdateButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        InstallUpdateButton.Content = "下载中…";
        CancelDownloadButton.Visibility = Visibility.Visible;
        DownloadProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.Value = 0;
        DownloadProgressText.Text = "正在连接下载服务器…";

        long speedSampleBytes = -1;
        var speedSampleTick = 0L;
        double smoothedBytesPerSec = 0;
        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            DownloadProgressBar.Value = p.Percentage;
            var now = Environment.TickCount64;
            if (speedSampleBytes < 0 || p.BytesReceived < speedSampleBytes)
            {
                speedSampleBytes = p.BytesReceived;
                speedSampleTick = now;
                smoothedBytesPerSec = 0;
            }
            else
            {
                var elapsedMs = now - speedSampleTick;
                if (elapsedMs >= 500)
                {
                    var instant = (p.BytesReceived - speedSampleBytes) * 1000.0 / elapsedMs;
                    smoothedBytesPerSec = smoothedBytesPerSec <= 0
                        ? instant
                        : smoothedBytesPerSec * 0.65 + instant * 0.35;
                    speedSampleBytes = p.BytesReceived;
                    speedSampleTick = now;
                }
            }

            var receivedMb = p.BytesReceived / (1024.0 * 1024.0);
            var suffix = p.Resumed ? " · 已续传" : string.Empty;
            var speedText = smoothedBytesPerSec >= 1024
                ? $" · {smoothedBytesPerSec / (1024.0 * 1024.0):0.00} MB/s"
                : string.Empty;
            if (p.TotalBytes > 0)
            {
                var totalMb = p.TotalBytes / (1024.0 * 1024.0);
                DownloadProgressText.Text = $"正在下载 {release.TagName}：{receivedMb:0.0} / {totalMb:0.0} MB（{p.Percentage:0}%）{speedText}{suffix}";
            }
            else
            {
                DownloadProgressText.Text = $"正在下载 {release.TagName}：{receivedMb:0.0} MB{speedText}{suffix}";
            }
        });

        try
        {
            var downloadedPath = await _updateService.DownloadAssetAsync(release.Asset, mirror, progress, _downloadCts.Token);
            DownloadProgressText.Text = "校验通过，正在退出并替换程序…";
            _updateService.LaunchUpdaterAndRestart(currentExe!, downloadedPath);
            ExitRequested?.Invoke();
        }
        catch (OperationCanceledException)
        {
            DownloadProgressText.Text = "已取消下载（已保留进度，下次可续传）";
            _toast("已取消更新下载，下次可继续下载", false);
        }
        catch (Exception ex)
        {
            DownloadProgressText.Text = $"下载失败：{ex.Message}";
            _toast($"更新下载失败：{ex.Message}", true);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            CheckUpdateButton.IsEnabled = true;
            InstallUpdateButton.IsEnabled = _availableRelease?.Asset is not null;
            InstallUpdateButton.Content = "立即更新并重启";
            CancelDownloadButton.Visibility = Visibility.Collapsed;
        }
    }

    private void CancelDownload_Click(object sender, RoutedEventArgs e)
    {
        _downloadCts?.Cancel();
    }

    private void OpenReleases_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var targetUrl = _availableRelease?.HtmlUrl ?? AppUpdateCore.ReleasesPageUrl;
            AppUpdateService.OpenUrl(targetUrl);
        }
        catch (Exception ex)
        {
            _toast($"无法打开浏览器：{ex.Message}", true);
        }
    }

    private void AutoCheckUpdatesCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        _data.Settings.AutoCheckUpdates = AutoCheckUpdatesCheck.IsChecked == true;
        _requestSave();
    }

    private void MirrorPrefixBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SaveMirrorPrefix(showToast: false);
    }

    private void MirrorPrefixBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveMirrorPrefix(showToast: true);
            Keyboard.ClearFocus();
        }
    }

    private void SaveMirrorPrefix_Click(object sender, RoutedEventArgs e)
    {
        SaveMirrorPrefix(showToast: true);
    }

    private void SaveMirrorPrefix(bool showToast)
    {
        if (_initializing)
        {
            return;
        }

        var value = MirrorPrefixBox.Text.Trim();
        if (!AppUpdateCore.IsValidMirrorPrefix(value))
        {
            if (showToast)
            {
                _toast("镜像前缀需以 http:// 或 https:// 开头，或留空直连。", true);
            }

            return;
        }

        if (string.Equals(_data.Settings.UpdateMirrorPrefix, value, StringComparison.Ordinal))
        {
            if (showToast)
            {
                _toast("下载镜像设置已保存", false);
            }

            return;
        }

        _data.Settings.UpdateMirrorPrefix = value;
        _requestSave();
        if (showToast)
        {
            _toast(string.IsNullOrEmpty(value) ? "已恢复直连 GitHub 下载" : "下载镜像设置已保存", false);
        }
    }

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_store.DataDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_store.DataDirectory}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _toast($"无法打开数据文件夹：{ex.Message}", true);
        }
    }

    private void ResetAppearance_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ConfirmDialog(
            "恢复默认外观",
            "将恢复默认预设背景、遮罩与模糊设置，并移除自定义背景图。\n其他数据不会受到影响。",
            "恢复默认",
            danger: false)
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() != true)
        {
            return;
        }

        DeleteStoredBackground(_data.Settings.BackgroundImageFile);
        _data.Settings.BackgroundImageFile = string.Empty;
        _data.Settings.BackgroundPreset = 0;
        _data.Settings.BackgroundDim = 0.38;
        _data.Settings.BackgroundBlur = 0;
        _data.Settings.ShortcutCardScale = 1.0;
        RefreshFromSettings();
        BackgroundChanged?.Invoke();
        CardScaleChanged?.Invoke();
        _requestSave();
        _toast("已恢复默认外观", false);
    }

    private void DeleteStoredBackground(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        try
        {
            var root = Path.GetFullPath(_store.BackgroundsDirectory) + Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(Path.Combine(_store.BackgroundsDirectory, Path.GetFileName(fileName)));
            if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch
        {
        }
    }
}
