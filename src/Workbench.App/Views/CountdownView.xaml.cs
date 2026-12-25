using System.Collections.ObjectModel;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Workbench.App.Dialogs;
using Workbench.App.ViewModels;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Views;

public partial class CountdownView : UserControl, IWorkbenchView
{
    private enum FocusState
    {
        Idle,
        Running,
        Paused,
        Completed,
    }

    private static readonly int[] FocusPresetMinutes = { 15, 25, 45, 60 };

    private readonly WorkbenchData _data;
    private readonly Action _requestSave;
    private readonly Action<string> _toast;
    private readonly ObservableCollection<CountdownEventViewModel> _events = new();
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _focusTimer;

    private FocusState _focusState = FocusState.Idle;
    private int _focusMinutes = 25;
    private TimeSpan _focusTotal;
    private TimeSpan _focusRemaining;
    private DateTime _focusEndAt;
    private bool _ready;

    public CountdownView(WorkbenchData data, Action requestSave, Action<string> toast)
    {
        InitializeComponent();
        _data = data;
        _requestSave = requestSave;
        _toast = toast;
        CountdownItems.ItemsSource = _events;

        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _focusTimer.Tick += FocusTimer_Tick;
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += ClockTimer_Tick;

        var configured = _data.Settings.FocusMinutes;
        var nearest = FocusPresetMinutes.OrderBy(m => Math.Abs(m - configured)).First();
        SelectPreset(nearest, persist: false);
        RefreshEvents();

        _ready = true;
        _clockTimer.Start();
    }

    public string Title => "工作倒计时";
    public string Subtitle => "专注当下，也别忘了重要的日子";

    public void Activate()
    {
    }

    public void Deactivate()
    {
    }

    public void StopTimers()
    {
        _clockTimer.Stop();
        _focusTimer.Stop();
    }

    private void SelectPreset(int minutes, bool persist = true)
    {
        _focusMinutes = minutes;
        _focusTotal = TimeSpan.FromMinutes(minutes);
        _focusRemaining = _focusTotal;
        _focusEndAt = default;
        _focusState = FocusState.Idle;
        _focusTimer?.Stop();

        var buttons = new[] { Preset15, Preset25, Preset45, Preset60 };
        foreach (var button in buttons)
        {
            button.IsChecked = button.Tag is string tag && int.TryParse(tag, out var value) && value == minutes;
        }

        if (persist)
        {
            _data.Settings.FocusMinutes = minutes;
            _requestSave();
        }

        UpdateFocusUi();
    }

    private void FocusPreset_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { Tag: string tag } || !int.TryParse(tag, out var minutes))
        {
            return;
        }

        if (_focusState is FocusState.Running or FocusState.Paused)
        {
            return;
        }

        if (minutes == _focusMinutes && _focusState == FocusState.Idle)
        {
            return;
        }

        SelectPreset(minutes);
    }

    private void FocusToggle_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.Now;
        switch (_focusState)
        {
            case FocusState.Running:
                _focusRemaining = _focusEndAt - now;
                if (_focusRemaining < TimeSpan.Zero) _focusRemaining = TimeSpan.Zero;
                _focusState = FocusState.Paused;
                _focusTimer.Stop();
                break;
            case FocusState.Idle:
            case FocusState.Completed:
                _focusTotal = TimeSpan.FromMinutes(_focusMinutes);
                _focusRemaining = _focusTotal;
                _focusEndAt = now + _focusRemaining;
                _focusState = FocusState.Running;
                _focusTimer.Start();
                break;
            case FocusState.Paused:
                if (_focusRemaining <= TimeSpan.Zero)
                {
                    _focusRemaining = TimeSpan.FromMinutes(_focusMinutes);
                }

                _focusEndAt = now + _focusRemaining;
                _focusState = FocusState.Running;
                _focusTimer.Start();
                break;
        }

        UpdateFocusUi();
    }

    private void FocusReset_Click(object sender, RoutedEventArgs e)
    {
        _focusTimer.Stop();
        _focusTotal = TimeSpan.FromMinutes(_focusMinutes);
        _focusRemaining = _focusTotal;
        _focusEndAt = default;
        _focusState = FocusState.Idle;
        UpdateFocusUi();
    }

    private void FocusTimer_Tick(object? sender, EventArgs e)
    {
        if (_focusState != FocusState.Running)
        {
            return;
        }

        var remaining = _focusEndAt - DateTime.Now;
        if (remaining <= TimeSpan.Zero)
        {
            _focusRemaining = TimeSpan.Zero;
            _focusState = FocusState.Completed;
            _focusTimer.Stop();
            UpdateFocusUi();
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch
            {
            }

            _toast("专注完成，起来活动一下吧！");
            return;
        }

        _focusRemaining = remaining;
        UpdateFocusUi();
    }

    private void UpdateFocusUi()
    {
        FocusTimeText.Text = CountdownMath.FormatClock(_focusRemaining);
        var progress = _focusTotal.TotalSeconds <= 0
            ? 0
            : Math.Clamp(1 - _focusRemaining.TotalSeconds / _focusTotal.TotalSeconds, 0, 1);
        FocusRing.Value = progress;

        var secondary = (Brush)FindResource("TextSecondaryBrush");
        var accent = (Brush)FindResource("AccentBrush");
        var success = (Brush)FindResource("SuccessBrush");

        switch (_focusState)
        {
            case FocusState.Idle:
                FocusStateText.Text = "准备开始";
                FocusStateText.Foreground = secondary;
                FocusToggleButton.Content = "开始专注";
                break;
            case FocusState.Running:
                FocusStateText.Text = "专注中 · 保持节奏";
                FocusStateText.Foreground = accent;
                FocusToggleButton.Content = "暂停";
                break;
            case FocusState.Paused:
                FocusStateText.Text = "已暂停 · 随时继续";
                FocusStateText.Foreground = secondary;
                FocusToggleButton.Content = "继续专注";
                break;
            case FocusState.Completed:
                FocusStateText.Text = "已完成 · 做得很好";
                FocusStateText.Foreground = success;
                FocusToggleButton.Content = "再来一轮";
                break;
        }

        FocusResetButton.IsEnabled = _focusState != FocusState.Idle;
        PresetPanel.IsEnabled = _focusState is FocusState.Idle or FocusState.Completed;
    }

    private void RefreshEvents()
    {
        var now = DateTime.Now;
        _events.Clear();

        var active = _data.Countdowns.Where(c => c.TargetAt > now).OrderBy(c => c.TargetAt);
        var finished = _data.Countdowns.Where(c => c.TargetAt <= now).OrderByDescending(c => c.TargetAt);
        foreach (var item in active.Concat(finished))
        {
            _events.Add(new CountdownEventViewModel(item, now));
        }

        var hasItems = _events.Count > 0;
        CountdownScroll.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
        CountdownEmptyPanel.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ClockTimer_Tick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        string? newlyFinished = null;
        foreach (var item in _events)
        {
            var wasFinished = item.IsFinished;
            item.Refresh(now);
            if (!wasFinished && item.IsFinished)
            {
                newlyFinished ??= item.Name;
            }
        }

        if (newlyFinished is not null)
        {
            _toast($"节点「{newlyFinished}」已到达目标时间");
        }
    }

    private void AddCountdown_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CountdownDialog { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Result is null)
        {
            return;
        }

        var item = new CountdownEventItem
        {
            Name = dialog.Result.Name,
            TargetAt = dialog.Result.TargetAt,
            CreatedAt = DateTime.Now,
        };
        _data.Countdowns.Add(item);
        RefreshEvents();
        _requestSave();
        _toast($"已添加节点「{item.Name}」");
    }

    private void DeleteCountdown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CountdownEventViewModel vm })
        {
            return;
        }

        var confirm = new ConfirmDialog("删除节点", $"确定要删除「{vm.Name}」吗？\n删除后无法恢复。", "删除")
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() != true)
        {
            return;
        }

        _data.Countdowns.Remove(vm.Model);
        RefreshEvents();
        _requestSave();
        _toast($"已删除节点「{vm.Name}」");
    }
}
