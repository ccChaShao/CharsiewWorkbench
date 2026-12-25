using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Workbench.App.Services;
using Workbench.Core.Models;

namespace Workbench.App.Dialogs;

public partial class ShortcutDialog : Window
{
    private readonly bool _isEdit;
    private readonly string _originalTarget;
    private string? _customIconPath;
    private bool _iconChanged;
    private ImageSource? _previewImage;
    private Guid? _selectedCategoryId;

    public ShortcutDialog(
        IReadOnlyList<ShortcutCategory> categories,
        Guid? selectedCategoryId,
        string? existingName = null,
        string? existingTarget = null,
        string? existingArguments = null,
        ImageSource? existingIcon = null)
    {
        InitializeComponent();
        _isEdit = existingName is not null || existingTarget is not null;
        _originalTarget = existingTarget ?? string.Empty;
        _iconChanged = !_isEdit;
        BuildCategoryOptions(categories, selectedCategoryId);

        if (_isEdit)
        {
            DialogTitle.Text = "编辑快捷启动";
            SaveButton.Content = "保存修改";
            NameBox.Text = existingName ?? string.Empty;
            TargetBox.Text = existingTarget ?? string.Empty;
            ArgsBox.Text = existingArguments ?? string.Empty;
            SetPreview(existingIcon);
        }

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    public ShortcutDraft? Result { get; private set; }

    private void BuildCategoryOptions(IReadOnlyList<ShortcutCategory> categories, Guid? selectedCategoryId)
    {
        _selectedCategoryId = categories.Any(c => c.Id == selectedCategoryId) ? selectedCategoryId : null;
        CategorySection.Visibility = categories.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (categories.Count == 0)
        {
            return;
        }

        var style = (Style)FindResource("FilterRadioStyle");
        AddCategoryOption(style, "未分类", null);
        foreach (var category in categories)
        {
            AddCategoryOption(style, category.Name, category.Id);
        }
    }

    private void AddCategoryOption(Style style, string name, Guid? categoryId)
    {
        var option = new RadioButton
        {
            Style = style,
            Content = name,
            GroupName = "ShortcutCategory",
            Margin = new Thickness(0, 0, 8, 8),
            IsChecked = categoryId == _selectedCategoryId,
        };
        option.Checked += (_, _) => _selectedCategoryId = categoryId;
        CategoryPanel.Children.Add(option);
    }

    private void DragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void BrowseTarget_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要启动的程序",
            Filter = "程序和脚本|*.exe;*.lnk;*.bat;*.cmd;*.url;*.msc;*.ps1;*.appref-ms|所有文件|*.*",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            TargetBox.Text = dialog.FileName;
            if (string.IsNullOrWhiteSpace(NameBox.Text))
            {
                NameBox.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
            }

            if (_customIconPath is null)
            {
                _iconChanged = true;
                RefreshAutoPreview();
            }

            HideError();
        }
    }

    private void BrowseIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择图标图片",
            Filter = "图标与图片|*.ico;*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*",
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) == true)
        {
            if (!IconService.IsSupportedIconFile(dialog.FileName))
            {
                ShowError("请选择 ICO、PNG、JPG 或 BMP 格式的图标文件。");
                return;
            }

            var image = IconService.LoadBitmap(dialog.FileName);
            if (image is null)
            {
                ShowError("无法读取所选图标文件，请换一个文件试试。");
                return;
            }

            _customIconPath = dialog.FileName;
            _iconChanged = true;
            SetPreview(image);
            HideError();
        }
    }

    private void UseProgramIcon_Click(object sender, RoutedEventArgs e)
    {
        _customIconPath = null;
        _iconChanged = true;
        RefreshAutoPreview();
        HideError();
    }

    private void TargetBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        var normalized = TargetBox.Text.Trim();
        if (!_isEdit || !string.Equals(normalized, _originalTarget, StringComparison.OrdinalIgnoreCase))
        {
            if (_customIconPath is null)
            {
                _iconChanged = true;
                RefreshAutoPreview();
            }
        }

        HideError();
    }

    private void Input_Changed(object sender, TextChangedEventArgs e)
    {
        if (IconPreview.Visibility != Visibility.Visible)
        {
            IconFallback.Text = GetInitial(NameBox.Text);
        }

        HideError();
    }

    private void RefreshAutoPreview()
    {
        var target = TargetBox.Text.Trim();
        var image = File.Exists(target) || Directory.Exists(target) ? IconService.ExtractBitmap(target) : null;
        SetPreview(image);
    }

    private void SetPreview(ImageSource? image)
    {
        _previewImage = image;
        IconPreview.Source = image;
        IconPreview.Visibility = image is null ? Visibility.Collapsed : Visibility.Visible;
        IconFallback.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
        IconFallback.Text = GetInitial(NameBox.Text);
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

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var target = TargetBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowError("请填写显示名称。");
            NameBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(target))
        {
            ShowError("请选择或填写程序路径。");
            TargetBox.Focus();
            return;
        }

        if (!File.Exists(target) && !Directory.Exists(target))
        {
            ShowError("找不到目标程序，请检查路径是否正确。");
            TargetBox.Focus();
            return;
        }

        if (_isEdit && string.Equals(target, _originalTarget, StringComparison.OrdinalIgnoreCase) && _previewImage is null)
        {
            _iconChanged = false;
        }

        Result = new ShortcutDraft(name, target, ArgsBox.Text.Trim(), _customIconPath, _iconChanged, _selectedCategoryId);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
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
