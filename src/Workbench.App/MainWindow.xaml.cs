using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Workbench.App.Services;
using Workbench.App.Views;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App;

public partial class MainWindow : Window
{
    private const int WmNcHitTest = 0x0084;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    private readonly DataStore _store;
    private readonly WorkbenchData _data;
    private readonly IWorkbenchView[] _views;
    private readonly LauncherView _launcherView;
    private readonly CountdownView _countdownView;
    private readonly AppearanceView _appearanceView;
    private readonly TrayService _trayService;
    private readonly GlobalHotkeyService _hotkeyService = new();
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly RadioButton[] _navButtons;
    private readonly bool _startHidden;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private string _loadedBackgroundFile = string.Empty;
    private bool _isMaximized;
    private Rect _restoreBounds;
    private NativeRect _restoreNativeRect;
    private bool _hasRestoreNativeRect;
    private bool _settingNavigation;
    private bool _loaded;
    private bool _closing;
    private bool _allowExit;
    private bool _shownTrayHint;
    private bool _hotkeyRecording;
    private int _currentIndex = -1;
    private int _toastVersion;

    public MainWindow(bool launchedFromAutoStart = false)
    {
        InitializeComponent();

        _store = new DataStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CharsiewWorkbench"));
        _data = _store.Load();
        _startHidden = launchedFromAutoStart && _data.Settings.MinimizeToTrayOnClose;

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveDataNow(showError: true);
        };
        _toastTimer = new DispatcherTimer();
        _toastTimer.Tick += ToastTimer_Tick;
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();

        _launcherView = new LauncherView(_store, _data, RequestSave, msg => ShowToast(msg), ShowToast);
        var notesView = new NotesView(_store, _data, RequestSave, msg => ShowToast(msg));
        var todoView = new TodoView(_data, RequestSave, msg => ShowToast(msg));
        _countdownView = new CountdownView(_data, RequestSave, msg => ShowToast(msg));
        _appearanceView = new AppearanceView(_store, _data, RequestSave, ShowToast);
        _appearanceView.BackgroundChanged += () => ApplyBackground();
        _appearanceView.CardScaleChanged += () => _launcherView.ApplyCardScale(_data.Settings.ShortcutCardScale);
        _appearanceView.TraySettingChanged += UpdateCloseButtonTooltip;
        _appearanceView.HideToTrayRequested += () => HideToTray(showHint: true);
        _appearanceView.ExitRequested += ExitApplication;
        _appearanceView.HotkeyRecordingChanged += OnHotkeyRecordingChanged;
        _appearanceView.HotkeyChangeRequested += ApplyGlobalHotkey;
        _appearanceView.UpdateAvailableDetected += tag =>
        {
            NavUpdateDot.Visibility = Visibility.Visible;
            ShowToast($"发现新版本 {tag}，可在「外观与设置」中一键更新");
        };
        _views = new IWorkbenchView[] { _launcherView, notesView, todoView, _countdownView, _appearanceView };
        _navButtons = new[] { Nav0, Nav1, Nav2, Nav3, Nav4 };

        _trayService = new TrayService(
            onShow: () => Dispatcher.BeginInvoke(ShowFromTray),
            onHide: () => Dispatcher.BeginInvoke(() => HideToTray(showHint: false)),
            onToggleTopmost: () => Dispatcher.BeginInvoke(ToggleTopmostFromTray),
            onExit: () => Dispatcher.BeginInvoke(ExitApplication));

        InitializeWindowBounds();
        Topmost = _data.Settings.Topmost;
        PinToggle.IsChecked = _data.Settings.Topmost;
        UpdateCloseButtonTooltip();
        _trayService.UpdateState(windowVisible: !_startHidden, topmost: Topmost);
        ApplyBackground(false);
        UpdateClock();

        SourceInitialized += MainWindow_SourceInitialized;
        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        SizeChanged += (_, _) => UpdateShellGeometry();
        PreviewKeyDown += MainWindow_PreviewKeyDown;
        _clockTimer.Start();
    }

    public bool ShouldStartHidden => _startHidden;

    public void InitializeHidden()
    {
        new WindowInteropHelper(this).EnsureHandle();
        _trayService.UpdateState(windowVisible: false, topmost: Topmost);
        if (_data.Settings.AutoCheckUpdates)
        {
            _ = CheckUpdatesOnStartupAsync();
        }
    }

    private void InitializeWindowBounds()
    {
        var workArea = SystemParameters.WorkArea;
        var settings = _data.Settings;
        var minWidth = Math.Min(MinWidth, workArea.Width);
        var minHeight = Math.Min(MinHeight, workArea.Height);
        var width = settings.WindowWidth is > 0
            ? Math.Clamp(settings.WindowWidth.Value, minWidth, workArea.Width)
            : Math.Min(1240, workArea.Width);
        var height = settings.WindowHeight is > 0
            ? Math.Clamp(settings.WindowHeight.Value, minHeight, workArea.Height)
            : Math.Min(820, workArea.Height);

        Width = width;
        Height = height;

        var left = settings.WindowLeft;
        var top = settings.WindowTop;
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
        var virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;
        var savedPositionIsVisible = left.HasValue && top.HasValue
            && left.Value + width > virtualLeft + 120
            && left.Value < virtualRight - 120
            && top.Value + height > virtualTop + 100
            && top.Value < virtualBottom - 100
            && top.Value >= virtualTop - 20;

        if (savedPositionIsVisible)
        {
            Left = left!.Value;
            Top = top!.Value;
        }
        else
        {
            Left = workArea.Left + (workArea.Width - width) / 2.0;
            Top = workArea.Top + (workArea.Height - height) / 2.0;
        }
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
        _hotkeyService.AttachWindow(_hwnd);
        ApplyGlobalHotkey(_data.Settings.ToggleHotkey);
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateShellGeometry();
        _loaded = true;
        SetPage(Math.Clamp(_data.Settings.LastTab, 0, _views.Length - 1), persist: false);
        UpdateClock();

        if (_store.LastLoadWasRecovered)
        {
            ShowToast("检测到数据文件异常，已备份并恢复默认数据", true);
        }

        if (_data.Settings.AutoCheckUpdates)
        {
            _ = CheckUpdatesOnStartupAsync();
        }
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (_closing)
        {
            return;
        }

        await _appearanceView.CheckForUpdatesAsync(silent: true);
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_allowExit && _data.Settings.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            CaptureWindowState();
            SaveDataNow(showError: false);
            HideToTray(showHint: !_shownTrayHint);
            _shownTrayHint = true;
            return;
        }

        _closing = true;
        _clockTimer.Stop();
        _saveTimer.Stop();
        _toastTimer.Stop();
        _countdownView.StopTimers();
        _hotkeyService.Dispose();
        _trayService.Dispose();
        _hwndSource?.RemoveHook(WndProc);

        CaptureWindowState();
        SaveDataNow(showError: false);
    }

    private void CaptureWindowState()
    {
        if (!_isMaximized && WindowState == WindowState.Normal)
        {
            _data.Settings.WindowLeft = Left;
            _data.Settings.WindowTop = Top;
            _data.Settings.WindowWidth = Width;
            _data.Settings.WindowHeight = Height;
        }

        _data.Settings.LastTab = _currentIndex >= 0 ? _currentIndex : 0;
        _data.Settings.Topmost = Topmost;
    }

    public void ShowFromTray()
    {
        if (_closing)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        var previousTopmost = Topmost;
        Topmost = true;
        Topmost = previousTopmost;
        Activate();
        Focus();
        _trayService.UpdateState(windowVisible: true, topmost: Topmost);
    }

    private void ToggleFromHotkey()
    {
        if (_closing)
        {
            return;
        }

        if (IsVisible && WindowState != WindowState.Minimized && IsActive)
        {
            HideToTray(showHint: false);
            return;
        }

        ShowFromTray();
        var targetTab = _currentIndex >= 0 ? _currentIndex : Math.Clamp(_data.Settings.LastTab, 0, _views.Length - 1);
        if (targetTab == 0)
        {
            _launcherView.FocusSearchBox();
        }
    }

    private void OnHotkeyRecordingChanged(bool recording)
    {
        _hotkeyRecording = recording;
        if (recording)
        {
            _hotkeyService.Unregister();
        }
        else
        {
            ApplyGlobalHotkey(_data.Settings.ToggleHotkey);
        }
    }

    private (bool Success, string Error) ApplyGlobalHotkey(string hotkeyText)
    {
        var normalized = GlobalHotkeyCore.Normalize(hotkeyText);
        if (string.IsNullOrEmpty(normalized))
        {
            _hotkeyService.Unregister();
            _appearanceView.SetHotkeyStatus("当前未启用全局快捷键", isError: false);
            return (true, string.Empty);
        }

        if (_hotkeyService.TryRegister(normalized, out var error))
        {
            _appearanceView.SetHotkeyStatus($"已生效：{normalized}", isError: false);
            return (true, string.Empty);
        }

        _appearanceView.SetHotkeyStatus(error, isError: true);
        return (false, error);
    }

    public void HideToTray(bool showHint)
    {
        if (_closing)
        {
            return;
        }

        Hide();
        _trayService.UpdateState(windowVisible: false, topmost: Topmost);
        if (showHint)
        {
            _trayService.ShowBalloon("叉烧工作台仍在后台运行", "点击系统托盘图标可随时打开，右键托盘图标可彻底退出。");
        }
    }

    public void ExitApplication()
    {
        if (_closing)
        {
            return;
        }

        _allowExit = true;
        Close();
    }

    private void UpdateCloseButtonTooltip()
    {
        CloseButton.ToolTip = _data.Settings.MinimizeToTrayOnClose
            ? "隐藏到后台（右键系统托盘可退出）"
            : "关闭";
    }

    private void ToggleTopmostFromTray()
    {
        if (_closing)
        {
            return;
        }

        Topmost = !Topmost;
        PinToggle.IsChecked = Topmost;
        _data.Settings.Topmost = Topmost;
        _trayService.UpdateState(windowVisible: IsVisible, topmost: Topmost);
        RequestSave();
        if (IsVisible)
        {
            ShowToast(Topmost ? "窗口已置顶" : "已取消窗口置顶");
        }
    }

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key is >= Key.D1 and <= Key.D5)
        {
            var index = (int)e.Key - (int)Key.D1;
            SetPage(index, persist: true);
            e.Handled = true;
        }
    }

    private void SetPage(int index, bool persist)
    {
        if (index < 0 || index >= _views.Length || index == _currentIndex)
        {
            return;
        }

        if (_currentIndex >= 0)
        {
            _views[_currentIndex].Deactivate();
        }

        _settingNavigation = true;
        for (var i = 0; i < _navButtons.Length; i++)
        {
            _navButtons[i].IsChecked = i == index;
        }

        _settingNavigation = false;
        _currentIndex = index;
        var view = _views[index];
        PageHost.Content = view;
        PageTitle.Text = view.Title;
        PageSubtitle.Text = view.Subtitle;
        view.Activate();

        if (persist)
        {
            _data.Settings.LastTab = index;
            RequestSave();
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_settingNavigation || !_loaded || sender is not RadioButton { IsChecked: true, Tag: string tag } radio || !int.TryParse(tag, out var index))
        {
            return;
        }

        SetPage(index, persist: true);
    }

    private void BrandArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        HandleDragArea(e);
    }

    private void HeaderArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        HandleDragArea(e);
    }

    private void HandleDragArea(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (!_isMaximized && e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch
            {
            }
        }
    }

    private void PinToggle_Click(object sender, RoutedEventArgs e)
    {
        Topmost = PinToggle.IsChecked == true;
        _data.Settings.Topmost = Topmost;
        _trayService.UpdateState(windowVisible: IsVisible, topmost: Topmost);
        RequestSave();
        ShowToast(Topmost ? "窗口已置顶" : "已取消窗口置顶");
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMaximize()
    {
        if (!_isMaximized)
        {
            if (_hwnd != IntPtr.Zero
                && GetWindowRect(_hwnd, out var currentRect)
                && TryGetCurrentMonitorWorkArea(_hwnd, out var workArea))
            {
                _restoreNativeRect = currentRect;
                _hasRestoreNativeRect = true;
                SetWindowPos(
                    _hwnd,
                    IntPtr.Zero,
                    workArea.Left,
                    workArea.Top,
                    workArea.Right - workArea.Left,
                    workArea.Bottom - workArea.Top,
                    SwpNoZOrder | SwpNoActivate);
            }
            else
            {
                _hasRestoreNativeRect = false;
                _restoreBounds = new Rect(Left, Top, Width, Height);
                var fallbackWorkArea = SystemParameters.WorkArea;
                Left = fallbackWorkArea.Left;
                Top = fallbackWorkArea.Top;
                Width = fallbackWorkArea.Width;
                Height = fallbackWorkArea.Height;
            }

            _isMaximized = true;
            MaximizeIcon.Data = Geometry.Parse("M8,8 H19 V19 H8 Z M8,8 V5 H16 V8");
            MaximizeButton.ToolTip = "还原";
        }
        else
        {
            if (_hasRestoreNativeRect && _hwnd != IntPtr.Zero)
            {
                SetWindowPos(
                    _hwnd,
                    IntPtr.Zero,
                    _restoreNativeRect.Left,
                    _restoreNativeRect.Top,
                    _restoreNativeRect.Right - _restoreNativeRect.Left,
                    _restoreNativeRect.Bottom - _restoreNativeRect.Top,
                    SwpNoZOrder | SwpNoActivate);
                _hasRestoreNativeRect = false;
            }
            else
            {
                Left = _restoreBounds.Left;
                Top = _restoreBounds.Top;
                Width = _restoreBounds.Width;
                Height = _restoreBounds.Height;
            }

            _isMaximized = false;
            MaximizeIcon.Data = Geometry.Parse("M5,5 H19 V19 H5 Z");
            MaximizeButton.ToolTip = "最大化";
        }

        Dispatcher.BeginInvoke(new Action(UpdateShellGeometry), DispatcherPriority.Loaded);
    }

    private static bool TryGetCurrentMonitorWorkArea(IntPtr hwnd, out NativeRect workArea)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor != IntPtr.Zero)
        {
            var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                workArea = info.RcWork;
                return true;
            }
        }

        workArea = default;
        return false;
    }

    private void UpdateShellGeometry()
    {
        var margin = _isMaximized ? new Thickness(0) : new Thickness(14);
        OuterShadow.Margin = margin;
        RootShell.Margin = margin;
        OuterShadow.CornerRadius = _isMaximized ? new CornerRadius(0) : new CornerRadius(20);
        OuterShadow.Background = _isMaximized ? new SolidColorBrush(Color.FromRgb(0x13, 0x14, 0x21)) : new SolidColorBrush(Color.FromArgb(0xE6, 0x0C, 0x0D, 0x17));
        OuterShadow.Effect = _isMaximized
            ? null
            : new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.58, Color = Colors.Black };

        if (RootShell.ActualWidth <= 0 || RootShell.ActualHeight <= 0)
        {
            return;
        }

        var radius = _isMaximized ? 0 : 20;
        RootShell.Clip = new RectangleGeometry(new Rect(0, 0, RootShell.ActualWidth, RootShell.ActualHeight), radius, radius);
    }

    private void ApplyBackground(bool unused = true)
    {
        var settings = _data.Settings;
        var fileName = string.IsNullOrWhiteSpace(settings.BackgroundImageFile)
            ? string.Empty
            : Path.GetFileName(settings.BackgroundImageFile);

        ImageSource? customImage = null;
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var fullPath = Path.Combine(_store.BackgroundsDirectory, fileName);
            if (string.Equals(_loadedBackgroundFile, fileName, StringComparison.OrdinalIgnoreCase) && BackgroundImage.Source is not null)
            {
                customImage = BackgroundImage.Source;
            }
            else
            {
                customImage = IconService.LoadBitmap(fullPath);
                if (customImage is not null)
                {
                    _loadedBackgroundFile = fileName;
                    BackgroundImage.Source = customImage;
                }
            }

            if (customImage is null)
            {
                settings.BackgroundImageFile = string.Empty;
                _loadedBackgroundFile = string.Empty;
                BackgroundImage.Source = null;
            }
        }

        if (customImage is not null)
        {
            BackgroundImage.Visibility = Visibility.Visible;
            BackgroundImage.Effect = settings.BackgroundBlur > 0.25
                ? new BlurEffect { Radius = settings.BackgroundBlur, KernelType = KernelType.Gaussian }
                : null;
            BackgroundImage.Margin = new Thickness(-(24 + settings.BackgroundBlur * 3));
            PresetLayer.Visibility = Visibility.Collapsed;
        }
        else
        {
            BackgroundImage.Source = null;
            BackgroundImage.Visibility = Visibility.Collapsed;
            BackgroundImage.Effect = null;
            _loadedBackgroundFile = string.Empty;
            PresetLayer.Visibility = Visibility.Visible;
            var presetIndex = Math.Clamp(settings.BackgroundPreset, 0, BackgroundPresets.Items.Count - 1);
            PresetLayer.Background = BackgroundPresets.Items[presetIndex].CreateBrush();
        }

        DimOverlay.Opacity = Math.Clamp(settings.BackgroundDim, 0.1, 0.75);
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        SidebarTime.Text = now.ToString("HH:mm:ss");
        SidebarDate.Text = $"{now:M月d日} {GetChineseDayOfWeek(now.DayOfWeek)}";
    }

    private static string GetChineseDayOfWeek(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "星期一",
        DayOfWeek.Tuesday => "星期二",
        DayOfWeek.Wednesday => "星期三",
        DayOfWeek.Thursday => "星期四",
        DayOfWeek.Friday => "星期五",
        DayOfWeek.Saturday => "星期六",
        _ => "星期日",
    };

    private void RequestSave()
    {
        if (_closing)
        {
            return;
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveDataNow(bool showError)
    {
        try
        {
            _store.Save(_data);
        }
        catch (Exception ex)
        {
            if (showError)
            {
                ShowToast($"保存失败：{ex.Message}", true);
            }
        }
    }

    private void ShowToast(string message, bool error = false)
    {
        if (_closing)
        {
            return;
        }

        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            _trayService.ShowBalloon("叉烧工作台", message);
            return;
        }

        ToastText.Text = message;
        ToastDot.Fill = (Brush)FindResource(error ? "DangerBrush" : "SuccessBrush");
        _toastVersion++;
        ToastBar.Visibility = Visibility.Visible;
        ToastBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromMilliseconds(error ? 3900 : 2300);
        _toastTimer.Start();
    }

    private void ToastTimer_Tick(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        var version = _toastVersion;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (version != _toastVersion)
            {
                return;
            }

            ToastBar.Visibility = Visibility.Collapsed;
            ToastBar.BeginAnimation(OpacityProperty, null);
        };
        ToastBar.BeginAnimation(OpacityProperty, fade);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == GlobalHotkeyService.WmHotKey && wParam.ToInt32() == GlobalHotkeyService.ToggleHotKeyId)
        {
            if (!_hotkeyRecording)
            {
                handled = true;
                ToggleFromHotkey();
            }

            return IntPtr.Zero;
        }

        if (msg != WmNcHitTest || _isMaximized || WindowState != WindowState.Normal)
        {
            return IntPtr.Zero;
        }

        var value = lParam.ToInt64();
        var screenPoint = new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
        var point = PointFromScreen(screenPoint);
        var width = ActualWidth;
        var height = ActualHeight;
        const double edge = 8;
        const double corner = 16;

        if (point.X < 0 || point.Y < 0 || point.X > width || point.Y > height)
        {
            return IntPtr.Zero;
        }

        var left = point.X <= edge;
        var right = point.X >= width - edge;
        var top = point.Y <= edge;
        var bottom = point.Y >= height - edge;

        if (left && point.Y <= corner) return new IntPtr(13);
        if (right && point.Y <= corner) return new IntPtr(14);
        if (left && point.Y >= height - corner) return new IntPtr(16);
        if (right && point.Y >= height - corner) return new IntPtr(17);
        if (left) return new IntPtr(10);
        if (right) return new IntPtr(11);
        if (top) return new IntPtr(12);
        if (bottom) return new IntPtr(15);
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public NativeRect RcMonitor;
        public NativeRect RcWork;
        public uint DwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);
}
