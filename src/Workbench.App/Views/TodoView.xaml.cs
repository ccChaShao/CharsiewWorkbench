using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workbench.App.Dialogs;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Views;

public partial class TodoView : UserControl, IWorkbenchView
{
    private readonly WorkbenchData _data;
    private readonly Action _requestSave;
    private readonly Action<string> _toast;
    private readonly ObservableCollection<TodoItem> _visibleItems = new();
    private string _filter = "All";
    private bool _ready;

    public TodoView(WorkbenchData data, Action requestSave, Action<string> toast)
    {
        InitializeComponent();
        _data = data;
        _requestSave = requestSave;
        _toast = toast;
        TodoItems.ItemsSource = _visibleItems;
        _ready = true;
        Refresh();
    }

    public string Title => "待办清单";
    public string Subtitle => "把今天要做的事，一件件划掉";

    public void Activate()
    {
        Refresh();
    }

    public void Deactivate()
    {
    }

    public void Refresh()
    {
        IEnumerable<TodoItem> query = _filter switch
        {
            "Active" => _data.Todos.Where(t => !t.IsCompleted),
            "Completed" => _data.Todos.Where(t => t.IsCompleted),
            _ => _data.Todos,
        };

        var ordered = query
            .OrderBy(t => t.IsCompleted)
            .ThenByDescending(t => t.IsCompleted ? t.CompletedAt ?? t.CreatedAt : t.CreatedAt)
            .ToList();

        _visibleItems.Clear();
        foreach (var item in ordered)
        {
            _visibleItems.Add(item);
        }

        var total = _data.Todos.Count;
        var completed = _data.Todos.Count(t => t.IsCompleted);
        var active = total - completed;
        var percent = total == 0 ? 0 : completed * 100.0 / total;
        TodoProgress.Value = percent / 100.0;
        ProgressText.Text = $"{Math.Round(percent):0}%";
        SummaryText.Text = total == 0
            ? "新的一天，从一件小事开始"
            : active == 0
                ? "太棒了，全部完成"
                : $"还有 {active} 项待完成";
        ClearCompletedButton.IsEnabled = completed > 0;

        var isEmpty = _visibleItems.Count == 0;
        ListScroll.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        EmptyPanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (isEmpty)
        {
            (EmptyTitle.Text, EmptyDescription.Text) = _filter switch
            {
                "Active" when total > 0 => ("进行中的事项清空啦", "已完成的事项可以在「已完成」里查看。"),
                "Completed" when total > 0 => ("还没有已完成的事项", "完成一条待办后，它会出现在这里。"),
                _ => ("还没有待办", "在上方输入框写下一件要做的事，按 Enter 就能快速添加。"),
            };
        }
    }

    private void TodoInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddCurrentTodo();
            e.Handled = true;
        }
    }

    private void TodoInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        InputPlaceholder.Visibility = string.IsNullOrEmpty(TodoInput.Text) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddTodo_Click(object sender, RoutedEventArgs e)
    {
        AddCurrentTodo();
    }

    private void AddCurrentTodo()
    {
        var title = TodoInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            TodoInput.Focus();
            return;
        }

        var item = new TodoItem
        {
            Title = title,
            CreatedAt = DateTime.Now,
        };
        _data.Todos.Insert(0, item);
        TodoInput.Clear();

        if (!FilterAll.IsChecked.GetValueOrDefault())
        {
            FilterAll.IsChecked = true;
        }
        else
        {
            Refresh();
        }

        _requestSave();
        TodoInput.Focus();
    }

    private void TodoCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not CheckBox checkBox || checkBox.DataContext is not TodoItem item)
        {
            return;
        }

        var completed = checkBox.IsChecked == true;
        if (item.IsCompleted == completed && (item.CompletedAt is not null) == completed)
        {
            return;
        }

        item.IsCompleted = completed;
        item.CompletedAt = completed ? DateTime.Now : null;
        Refresh();
        _requestSave();
        if (completed)
        {
            _toast($"完成「{item.Title}」");
        }
    }

    private void TodoDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TodoItem item })
        {
            return;
        }

        _data.Todos.Remove(item);
        Refresh();
        _requestSave();
        _toast("已删除待办");
    }

    private void ClearCompleted_Click(object sender, RoutedEventArgs e)
    {
        var completed = _data.Todos.Count(t => t.IsCompleted);
        if (completed == 0)
        {
            return;
        }

        var confirm = new ConfirmDialog("清除已完成", $"将删除 {completed} 项已完成的待办，删除后无法恢复。", "清除")
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() != true)
        {
            return;
        }

        _data.Todos.RemoveAll(t => t.IsCompleted);
        Refresh();
        _requestSave();
        _toast($"已清除 {completed} 项已完成待办");
    }

    private void Filter_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { Tag: string tag })
        {
            return;
        }

        _filter = tag;
        Refresh();
    }
}
