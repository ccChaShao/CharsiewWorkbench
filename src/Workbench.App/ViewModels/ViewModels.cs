using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.ViewModels;

public abstract class ObservableViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class ShortcutCardLayoutViewModel : ObservableViewModel
{
    private double _scale = 1.0;

    public ShortcutCardLayoutViewModel(double initialScale = 1.0)
    {
        UpdateScale(initialScale);
    }

    public double Scale => _scale;
    public double CardWidth { get; private set; }
    public double CardHeight { get; private set; }
    public double Gap { get; private set; }
    public double SlotWidth => CardWidth + Gap;
    public double SlotHeight => CardHeight + Gap;
    public double HalfWidth => CardWidth / 2.0;
    public CornerRadius CardCornerRadius { get; private set; }
    public Thickness CardPadding { get; private set; }
    public double IconBoxSize { get; private set; }
    public CornerRadius IconBoxCornerRadius { get; private set; }
    public double IconImageSize { get; private set; }
    public double FallbackFontSize { get; private set; }
    public Thickness TitleMargin { get; private set; }
    public double NameFontSize { get; private set; }
    public double PathFontSize { get; private set; }
    public double LaunchFontSize { get; private set; }
    public double LaunchArrowSize { get; private set; }
    public string LaunchText { get; private set; } = "单击启动";
    public double ActionButtonSize { get; private set; }
    public double ActionIconSize { get; private set; }
    public Thickness ActionPanelMargin { get; private set; }
    public double InsertIndicatorHeight => Math.Max(40, CardHeight - 12);
    public Thickness InsertBeforeMargin => new(-(Gap / 2.0) - 2, 6, 0, 0);
    public Thickness InsertAfterMargin => new(CardWidth + (Gap / 2.0) - 2, 6, 0, 0);
    public string DimensionsText => $"{CardWidth:0} × {CardHeight:0} px";

    public void UpdateScale(double scale)
    {
        var clamped = Math.Round(Math.Clamp(double.IsFinite(scale) ? scale : 1.0, 0.75, 1.25), 2);
        _scale = clamped;
        var delta = clamped - 0.75;

        CardWidth = Math.Round(160 + delta * 152);
        CardHeight = Math.Round(82 + delta * 80);
        Gap = clamped < 0.90 ? 10 : 12;

        CardCornerRadius = new CornerRadius(Math.Round(13 + delta * 8));
        var padH = Math.Round(10 + delta * 12);
        var padTop = Math.Round(9 + delta * 8);
        var padBottom = Math.Round(8 + delta * 8);
        CardPadding = new Thickness(padH, padTop, padH, padBottom);

        IconBoxSize = Math.Round(34 + delta * 28);
        IconBoxCornerRadius = new CornerRadius(Math.Round(9 + delta * 10));
        IconImageSize = Math.Round(IconBoxSize * 0.62);
        FallbackFontSize = Math.Round(IconBoxSize * 0.44);

        TitleMargin = new Thickness(Math.Round(9 + delta * 8), 0, 0, 0);
        NameFontSize = Math.Round(12.5 + delta * 4, 1);
        PathFontSize = Math.Round(9.5 + delta * 2.5, 1);
        LaunchFontSize = Math.Round(10.0 + delta * 3, 1);
        LaunchArrowSize = Math.Round(11.5 + delta * 4, 1);
        LaunchText = clamped < 0.85 ? "启动" : "单击启动";

        ActionButtonSize = Math.Round(22 + delta * 12);
        ActionIconSize = Math.Round(ActionButtonSize * 0.50, 1);
        ActionPanelMargin = new Thickness(0, 0, Math.Max(6, padH - 2), Math.Max(5, padBottom - 2));

        OnPropertyChanged(string.Empty);
    }
}

public sealed class ShortcutItemViewModel : ObservableViewModel
{
    private bool _isDragging;
    private bool _showInsertBefore;
    private bool _showInsertAfter;

    public ShortcutItemViewModel(ShortcutItem model, ImageSource? icon)
    {
        Model = model;
        Icon = icon;
        FallbackInitial = GetInitial(model.Name);
    }

    public ShortcutItem Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string TargetPath => Model.TargetPath;
    public ImageSource? Icon { get; }
    public bool HasIcon => Icon is not null;
    public string FallbackInitial { get; }
    public string ToolTipText => $"{Model.TargetPath}\n单击启动 · 按住拖动可调整位置或归类";

    public bool IsDragging
    {
        get => _isDragging;
        set => SetField(ref _isDragging, value);
    }

    public bool ShowInsertBefore
    {
        get => _showInsertBefore;
        set => SetField(ref _showInsertBefore, value);
    }

    public bool ShowInsertAfter
    {
        get => _showInsertAfter;
        set => SetField(ref _showInsertAfter, value);
    }

    private static string GetInitial(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "程";
        }

        var trimmed = name.Trim();
        return char.IsSurrogate(trimmed[0]) && trimmed.Length > 1 ? trimmed[..2] : trimmed[..1].ToUpperInvariant();
    }
}

public sealed class ShortcutSectionViewModel : ObservableViewModel
{
    private bool _isDropTarget;

    public ShortcutSectionViewModel(Guid? categoryId, string name, bool showHeader, IEnumerable<ShortcutItemViewModel> items)
    {
        CategoryId = categoryId;
        Name = name;
        ShowHeader = showHeader;
        Items = new System.Collections.ObjectModel.ObservableCollection<ShortcutItemViewModel>(items);
    }

    public Guid? CategoryId { get; }
    public string Name { get; }
    public bool ShowHeader { get; }
    public System.Collections.ObjectModel.ObservableCollection<ShortcutItemViewModel> Items { get; }
    public bool IsEmpty => Items.Count == 0;
    public string CountText => $"{Items.Count} 个";
    public string EmptyText => CategoryId is null ? "拖动程序到这里，移出分类" : $"拖动程序到这里，归入「{Name}」";

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetField(ref _isDropTarget, value);
    }
}

public enum ShortcutChipKind
{
    All,
    Category,
    Uncategorized,
}

public sealed class ShortcutCategoryChipViewModel : ObservableViewModel
{
    private bool _isSelected;
    private bool _isDropTarget;

    public ShortcutCategoryChipViewModel(ShortcutChipKind kind, Guid? categoryId, string name, int count)
    {
        Kind = kind;
        CategoryId = categoryId;
        Name = name;
        Count = count;
    }

    public ShortcutChipKind Kind { get; }
    public Guid? CategoryId { get; }
    public string Name { get; }
    public int Count { get; }
    public bool AcceptsShortcuts => Kind != ShortcutChipKind.All;
    public string ToolTipText => Kind switch
    {
        ShortcutChipKind.All => "显示全部快捷启动",
        ShortcutChipKind.Uncategorized => "未归类的程序 · 可把程序拖到这里移出分类",
        _ => $"只看「{Name}」 · 可把程序拖到这里归类",
    };

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetField(ref _isDropTarget, value);
    }
}

public sealed class CategoryEditRowViewModel : ObservableViewModel
{
    private string _name;

    public CategoryEditRowViewModel(Guid? id, string name, int shortcutCount)
    {
        Id = id;
        _name = name;
        ShortcutCount = shortcutCount;
    }

    public Guid? Id { get; }
    public int ShortcutCount { get; }
    public string CountText => Id is null ? "新分类" : $"{ShortcutCount} 个程序";

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value ?? string.Empty);
    }
}

public sealed class CountdownEventViewModel : INotifyPropertyChanged
{
    private string _days = "0";
    private string _hours = "00";
    private string _minutes = "00";
    private string _seconds = "00";
    private string _statusText = string.Empty;
    private double _progress;
    private bool _isFinished;

    public CountdownEventViewModel(CountdownEventItem model, DateTime now)
    {
        Model = model;
        Refresh(now);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CountdownEventItem Model { get; }
    public Guid Id => Model.Id;
    public string Name => Model.Name;
    public string TargetText => Model.TargetAt.ToString("yyyy年M月d日 HH:mm");
    public string DaysText { get => _days; private set => SetField(ref _days, value); }
    public string HoursText { get => _hours; private set => SetField(ref _hours, value); }
    public string MinutesText { get => _minutes; private set => SetField(ref _minutes, value); }
    public string SecondsText { get => _seconds; private set => SetField(ref _seconds, value); }
    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }
    public double Progress { get => _progress; private set => SetField(ref _progress, value); }
    public bool IsFinished { get => _isFinished; private set => SetField(ref _isFinished, value); }

    public void Refresh(DateTime now)
    {
        var remaining = CountdownMath.Remaining(Model.TargetAt, now);
        var parts = CountdownMath.Split(remaining);
        DaysText = parts.Days.ToString();
        HoursText = parts.Hours.ToString("00");
        MinutesText = parts.Minutes.ToString("00");
        SecondsText = parts.Seconds.ToString("00");
        Progress = CountdownMath.Progress(Model.CreatedAt, Model.TargetAt, now);
        IsFinished = remaining <= TimeSpan.Zero;
        if (IsFinished)
        {
            StatusText = "目标时间已到";
        }
        else if (parts.Days > 0)
        {
            StatusText = $"还有 {parts.Days} 天 {parts.Hours} 小时";
        }
        else if (parts.Hours > 0)
        {
            StatusText = $"还有 {parts.Hours} 小时 {parts.Minutes} 分钟";
        }
        else
        {
            StatusText = $"最后 {parts.Minutes} 分钟，加油";
        }
    }

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
