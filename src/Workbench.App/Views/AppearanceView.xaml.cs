using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    private readonly Action _requestSave;
    private readonly Action<string, bool> _toast;
    private readonly ToggleButton[] _presetTiles;
    private readonly ToggleButton[] _cardSizePresets;
    private bool _initializing = true;

    public AppearanceView(DataStore store, WorkbenchData data, Action requestSave, Action<string, bool> toast)
    {
        InitializeComponent();
        _store = store;
        _data = data;
        _requestSave = requestSave;
        _toast = toast;
        _presetTiles = PresetPanel.Children.OfType<ToggleButton>().OrderBy(b => int.Parse(b.Tag?.ToString() ?? "0")).ToArray();
        _cardSizePresets = CardSizePresetPanel.Children.OfType<ToggleButton>().ToArray();
        DataPathText.Text = _store.DataDirectory;
        RefreshFromSettings();
    }

    public event Action? BackgroundChanged;
    public event Action? CardScaleChanged;
    public event Action? TraySettingChanged;
    public event Action? HideToTrayRequested;
    public event Action? ExitRequested;

    public string Title => "外观与设置";
    public string Subtitle => "调整背景、快捷卡片尺寸与后台托盘运行";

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
        UpdateValueTexts();
        UpdateCardScaleReadout(settings.ShortcutCardScale);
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

    private void HideToTray_Click(object sender, RoutedEventArgs e)
    {
        HideToTrayRequested?.Invoke();
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        ExitRequested?.Invoke();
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
