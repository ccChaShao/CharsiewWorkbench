using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Workbench.Core.Models;

public sealed class ShortcutItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string IconFile { get; set; } = string.Empty;
    public Guid? CategoryId { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public sealed class ShortcutCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
}

public sealed class NoteItem : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private string _content = string.Empty;
    private int _colorIndex;
    private bool _isPinned;
    private DateTime _updatedAt = DateTime.Now;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title
    {
        get => _title;
        set => SetField(ref _title, value ?? string.Empty);
    }

    public string Content
    {
        get => _content;
        set => SetField(ref _content, value ?? string.Empty);
    }

    public int ColorIndex
    {
        get => _colorIndex;
        set => SetField(ref _colorIndex, value);
    }

    public bool IsPinned
    {
        get => _isPinned;
        set => SetField(ref _isPinned, value);
    }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt
    {
        get => _updatedAt;
        set => SetField(ref _updatedAt, value);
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

public sealed class TodoItem : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private bool _isCompleted;
    private DateTime? _completedAt;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title
    {
        get => _title;
        set
        {
            var next = value ?? string.Empty;
            if (_title == next) return;
            _title = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        }
    }

    public bool IsCompleted
    {
        get => _isCompleted;
        set
        {
            if (_isCompleted == value) return;
            _isCompleted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCompleted)));
        }
    }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CompletedAt
    {
        get => _completedAt;
        set
        {
            if (_completedAt == value) return;
            _completedAt = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CompletedAt)));
        }
    }
}

public sealed class CountdownEventItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DateTime TargetAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public sealed class AppSettings
{
    public int BackgroundPreset { get; set; }
    public string BackgroundImageFile { get; set; } = string.Empty;
    public double BackgroundDim { get; set; } = 0.38;
    public double BackgroundBlur { get; set; }
    public bool Topmost { get; set; }
    public double ShortcutCardScale { get; set; } = 1.0;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public string ToggleHotkey { get; set; } = Services.GlobalHotkeyCore.DefaultHotkey;
    public bool AutoCheckUpdates { get; set; } = true;
    public string UpdateMirrorPrefix { get; set; } = string.Empty;
    public int FocusMinutes { get; set; } = 25;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public int LastTab { get; set; }
}

public sealed class WorkbenchData
{
    public int SchemaVersion { get; set; } = 1;
    public List<ShortcutItem> Shortcuts { get; set; } = new();
    public List<ShortcutCategory> ShortcutCategories { get; set; } = new();
    public List<NoteItem> Notes { get; set; } = new();
    public List<TodoItem> Todos { get; set; } = new();
    public List<CountdownEventItem> Countdowns { get; set; } = new();
    public AppSettings Settings { get; set; } = new();
}
