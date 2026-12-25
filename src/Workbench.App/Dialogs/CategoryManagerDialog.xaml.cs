using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workbench.App.ViewModels;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Dialogs;

public partial class CategoryManagerDialog : Window
{
    private readonly WorkbenchData _data;
    private readonly ObservableCollection<CategoryEditRowViewModel> _rows = new();

    public CategoryManagerDialog(WorkbenchData data)
    {
        InitializeComponent();
        _data = data;
        foreach (var category in data.ShortcutCategories)
        {
            var count = data.Shortcuts.Count(s => s.CategoryId == category.Id);
            _rows.Add(new CategoryEditRowViewModel(category.Id, category.Name, count));
        }

        CategoryRows.ItemsSource = _rows;
        UpdateEmptyState();
        Loaded += (_, _) => NewNameBox.Focus();
    }

    public CategoryEditResult? Result { get; private set; }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void NewNameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddCategory();
            e.Handled = true;
        }
    }

    private void NewNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        NewNamePlaceholder.Visibility = string.IsNullOrEmpty(NewNameBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        HideError();
    }

    private void RowName_TextChanged(object sender, TextChangedEventArgs e)
    {
        HideError();
    }

    private void AddCategory_Click(object sender, RoutedEventArgs e)
    {
        AddCategory();
    }

    private void AddCategory()
    {
        if (_rows.Count >= ShortcutOrganizer.MaxCategoryCount)
        {
            ShowError($"最多只能创建 {ShortcutOrganizer.MaxCategoryCount} 个分类。");
            return;
        }

        var error = ShortcutOrganizer.ValidateCategoryName(NewNameBox.Text, _rows.Select(r => r.Name));
        if (error is not null)
        {
            ShowError(error);
            NewNameBox.Focus();
            return;
        }

        _rows.Add(new CategoryEditRowViewModel(null, NewNameBox.Text.Trim(), 0));
        NewNameBox.Clear();
        NewNameBox.Focus();
        UpdateEmptyState();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
        MoveRow(sender, -1);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
        MoveRow(sender, 1);
    }

    private void MoveRow(object sender, int offset)
    {
        if (sender is not Button { Tag: CategoryEditRowViewModel row })
        {
            return;
        }

        var index = _rows.IndexOf(row);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= _rows.Count)
        {
            return;
        }

        _rows.Move(index, target);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: CategoryEditRowViewModel row })
        {
            return;
        }

        _rows.Remove(row);
        UpdateEmptyState();
        HideError();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(NewNameBox.Text))
        {
            var pendingError = ShortcutOrganizer.ValidateCategoryName(NewNameBox.Text, _rows.Select(r => r.Name));
            if (pendingError is not null)
            {
                ShowError(pendingError);
                NewNameBox.Focus();
                return;
            }

            _rows.Add(new CategoryEditRowViewModel(null, NewNameBox.Text.Trim(), 0));
            NewNameBox.Clear();
        }

        var result = ShortcutOrganizer.ApplyCategoryEdits(_data, _rows.Select(r => new CategoryEdit(r.Id, r.Name)).ToList());
        if (!result.Success)
        {
            ShowError(result.Error ?? "保存分类失败。");
            return;
        }

        Result = result;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void UpdateEmptyState()
    {
        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        ErrorText.Visibility = Visibility.Collapsed;
    }
}
