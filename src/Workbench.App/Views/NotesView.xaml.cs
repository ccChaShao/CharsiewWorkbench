using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Workbench.App.Dialogs;
using Workbench.App.Services;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Views;

public partial class NotesView : UserControl, IWorkbenchView
{
    private readonly DataStore _store;
    private readonly WorkbenchData _data;
    private readonly Action _requestSave;
    private readonly Action<string> _toast;
    private readonly ObservableCollection<NoteItem> _notes = new();
    private NoteItem? _selected;
    private bool _suppressSelection;
    private bool _suppressEditor;

    public NotesView(DataStore store, WorkbenchData data, Action requestSave, Action<string> toast)
    {
        InitializeComponent();
        _store = store;
        _data = data;
        _requestSave = requestSave;
        _toast = toast;

        NoteList.ItemsSource = _notes;
        LoadNotes();
    }

    public string Title => "便笺";
    public string Subtitle => "随手记下灵感，内容自动保存";

    public void Activate()
    {
    }

    public void Deactivate()
    {
    }

    private void LoadNotes()
    {
        _suppressSelection = true;
        _notes.Clear();
        foreach (var note in _data.Notes.OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.UpdatedAt))
        {
            _notes.Add(note);
        }

        _suppressSelection = false;
        UpdateListState();
        if (_notes.Count > 0)
        {
            NoteList.SelectedIndex = 0;
        }
        else
        {
            OpenSelected(null);
        }
    }

    private void UpdateListState()
    {
        NoteCountText.Text = $"共 {_notes.Count} 条";
        NoteList.Visibility = _notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ListEmptyHint.Visibility = _notes.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OpenSelected(NoteItem? note)
    {
        _selected = note;
        _suppressEditor = true;
        if (note is null)
        {
            EditorHost.DataContext = null;
            PaperCard.Visibility = Visibility.Collapsed;
            EmptyEditor.Visibility = Visibility.Visible;
            _suppressEditor = false;
            return;
        }

        PaperCard.Visibility = Visibility.Visible;
        EmptyEditor.Visibility = Visibility.Collapsed;
        EditorHost.DataContext = note;
        ApplyPalette(note.ColorIndex);
        PinButtonText.Text = note.IsPinned ? "取消置顶" : "置顶";
        TitlePlaceholder.Visibility = string.IsNullOrEmpty(note.Title) ? Visibility.Visible : Visibility.Collapsed;
        ContentPlaceholder.Visibility = string.IsNullOrEmpty(note.Content) ? Visibility.Visible : Visibility.Collapsed;
        UpdateUpdatedText();
        _suppressEditor = false;
    }

    private void ApplyPalette(int index)
    {
        var palette = NotePalettes.Get(index);
        PaperCard.Background = NotePalettes.CreatePaperBrush(index);
        var ink = NotePalettes.GetInkBrush(index);
        var inkSoft = NotePalettes.GetInkSoftBrush(index);

        NoteTitleBox.Foreground = ink;
        NoteTitleBox.CaretBrush = ink;
        NoteContentBox.Foreground = ink;
        NoteContentBox.CaretBrush = ink;
        TitlePlaceholder.Foreground = inkSoft;
        ContentPlaceholder.Foreground = inkSoft;
        NoteUpdatedText.Foreground = inkSoft;
        PinButton.Foreground = ink;
        DeleteNoteButton.Foreground = ink;

        var swatches = new[] { Swatch0, Swatch1, Swatch2, Swatch3, Swatch4, Swatch5 };
        for (var i = 0; i < swatches.Length; i++)
        {
            swatches[i].IsChecked = i == Math.Clamp(index, 0, swatches.Length - 1);
        }
    }

    private void UpdateUpdatedText()
    {
        if (_selected is null)
        {
            return;
        }

        var elapsed = DateTime.Now - _selected.UpdatedAt;
        NoteUpdatedText.Text = elapsed.TotalSeconds < 60
            ? "刚刚更新"
            : $"{_selected.UpdatedAt:M月d日 HH:mm} 更新";
    }

    private void NoteList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection)
        {
            return;
        }

        OpenSelected(NoteList.SelectedItem as NoteItem);
    }

    private void NewNote_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.Now;
        var note = new NoteItem
        {
            ColorIndex = _data.Notes.Count % NotePalettes.Items.Count,
            CreatedAt = now,
            UpdatedAt = now,
        };

        _data.Notes.Insert(0, note);
        var insertIndex = 0;
        while (insertIndex < _notes.Count && _notes[insertIndex].IsPinned)
        {
            insertIndex++;
        }

        _suppressSelection = true;
        _notes.Insert(insertIndex, note);
        NoteList.SelectedItem = note;
        _suppressSelection = false;

        UpdateListState();
        OpenSelected(note);
        NoteList.ScrollIntoView(note);
        _requestSave();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            NoteTitleBox.Focus();
            NoteTitleBox.SelectAll();
        }), DispatcherPriority.Input);
    }

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditor || _selected is null)
        {
            return;
        }

        _selected.UpdatedAt = DateTime.Now;
        TitlePlaceholder.Visibility = string.IsNullOrEmpty(_selected.Title) ? Visibility.Visible : Visibility.Collapsed;
        ContentPlaceholder.Visibility = string.IsNullOrEmpty(_selected.Content) ? Visibility.Visible : Visibility.Collapsed;
        UpdateUpdatedText();
        _requestSave();
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null || sender is not ToggleButton { Tag: string tag } || !int.TryParse(tag, out var index))
        {
            return;
        }

        _selected.ColorIndex = Math.Clamp(index, 0, NotePalettes.Items.Count - 1);
        _selected.UpdatedAt = DateTime.Now;
        ApplyPalette(_selected.ColorIndex);
        UpdateUpdatedText();
        _requestSave();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            return;
        }

        _selected.IsPinned = !_selected.IsPinned;
        _selected.UpdatedAt = DateTime.Now;
        PinButtonText.Text = _selected.IsPinned ? "取消置顶" : "置顶";
        UpdateUpdatedText();
        ReorderNotes();
        _requestSave();
        _toast(_selected.IsPinned ? "便笺已置顶" : "已取消置顶");
    }

    private void ReorderNotes()
    {
        var ordered = _notes.OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.UpdatedAt).ToList();
        if (ordered.SequenceEqual(_notes))
        {
            return;
        }

        _suppressSelection = true;
        _notes.Clear();
        foreach (var note in ordered)
        {
            _notes.Add(note);
        }

        NoteList.SelectedItem = _selected;
        _suppressSelection = false;
    }

    private void DeleteNote_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null)
        {
            return;
        }

        var note = _selected;
        var title = string.IsNullOrWhiteSpace(note.Title) ? "无标题便笺" : note.Title;
        var confirm = new ConfirmDialog("删除便笺", $"确定要删除「{title}」吗？\n删除后无法恢复。", "删除")
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() != true)
        {
            return;
        }

        var oldIndex = _notes.IndexOf(note);
        _data.Notes.Remove(note);
        _suppressSelection = true;
        _notes.Remove(note);
        _suppressSelection = false;

        UpdateListState();
        if (_notes.Count > 0)
        {
            NoteList.SelectedIndex = Math.Min(oldIndex, _notes.Count - 1);
        }
        else
        {
            NoteList.SelectedItem = null;
            OpenSelected(null);
        }

        _requestSave();
        _toast("便笺已删除");
    }
}
