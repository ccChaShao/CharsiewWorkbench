using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Workbench.App.Controls;
using Workbench.App.Dialogs;
using Workbench.App.Services;
using Workbench.App.ViewModels;
using Workbench.Core.Models;
using Workbench.Core.Services;

namespace Workbench.App.Views;

public partial class LauncherView : UserControl, IWorkbenchView
{
    private const string ShortcutDragFormat = "CharsiewWorkbench.Shortcut";
    private const double AutoScrollEdge = 48;
    private const string UncategorizedName = "未分类";

    private readonly DataStore _store;
    private readonly WorkbenchData _data;
    private readonly Action _requestSave;
    private readonly Action<string> _toast;
    private readonly Action<string, bool> _toastWithKind;
    private readonly ObservableCollection<ShortcutSectionViewModel> _sections = new();
    private readonly ObservableCollection<ShortcutCategoryChipViewModel> _chips = new();
    private readonly Dictionary<Guid, ImageSource?> _iconCache = new();

    private ShortcutChipKind _filterKind = ShortcutChipKind.All;
    private Guid? _filterCategoryId;
    private string _searchQuery = string.Empty;

    private ShortcutItemViewModel? _pressedItem;
    private FrameworkElement? _pressedSlot;
    private Point _pressPoint;
    private Guid? _draggingId;
    private bool _justDragged;
    private (Guid? CategoryId, int Index)? _pendingDrop;
    private DragGhostAdorner? _ghost;
    private AdornerLayer? _ghostLayer;
    private ShortcutItemViewModel? _feedbackCard;
    private ShortcutSectionViewModel? _feedbackSection;
    private ShortcutCategoryChipViewModel? _feedbackChip;

    public LauncherView(DataStore store, WorkbenchData data, Action requestSave, Action<string> toast, Action<string, bool> toastWithKind)
    {
        CardLayout = new ShortcutCardLayoutViewModel(data.Settings.ShortcutCardScale);
        InitializeComponent();
        _store = store;
        _data = data;
        _requestSave = requestSave;
        _toast = toast;
        _toastWithKind = toastWithKind;
        SectionItems.ItemsSource = _sections;
        CategoryChips.ItemsSource = _chips;
        Refresh();
    }

    public ShortcutCardLayoutViewModel CardLayout { get; }
    public string Title => "快捷启动";
    public string Subtitle => "常用程序，一点即开";

    public void ApplyCardScale(double scale)
    {
        CardLayout.UpdateScale(scale);
    }

    private Guid? DefaultCategoryForAdd => _filterKind == ShortcutChipKind.Category ? _filterCategoryId : null;

    public void Activate()
    {
    }

    public void Deactivate()
    {
    }

    public void FocusSearchBox()
    {
        Dispatcher.BeginInvoke(() =>
        {
            SearchBox.Focus();
            if (!string.IsNullOrEmpty(SearchBox.Text))
            {
                SearchBox.SelectAll();
            }
        });
    }

    public void Refresh()
    {
        var categories = _data.ShortcutCategories;
        var hasCategories = categories.Count > 0;
        if (!hasCategories || (_filterKind == ShortcutChipKind.Category && !categories.Any(c => c.Id == _filterCategoryId)))
        {
            _filterKind = ShortcutChipKind.All;
            _filterCategoryId = null;
        }

        var ordered = ShortcutOrganizer.GetOrdered(_data);
        var uncategorized = ordered.Where(s => s.CategoryId is null).ToList();
        var isSearching = _searchQuery.Length > 0;
        var filteredAll = isSearching ? ShortcutOrganizer.FilterByName(ordered, _searchQuery) : ordered;

        _chips.Clear();
        if (hasCategories)
        {
            _chips.Add(new ShortcutCategoryChipViewModel(ShortcutChipKind.All, null, "全部", ordered.Count));
            foreach (var category in categories)
            {
                _chips.Add(new ShortcutCategoryChipViewModel(ShortcutChipKind.Category, category.Id, category.Name,
                    ordered.Count(s => s.CategoryId == category.Id)));
            }

            _chips.Add(new ShortcutCategoryChipViewModel(ShortcutChipKind.Uncategorized, null, UncategorizedName, uncategorized.Count));
            foreach (var chip in _chips)
            {
                chip.IsSelected = !isSearching && chip.Kind == _filterKind && chip.CategoryId == _filterCategoryId;
            }
        }

        CategoryChips.Visibility = hasCategories ? Visibility.Visible : Visibility.Collapsed;
        NoCategoryHint.Visibility = hasCategories ? Visibility.Collapsed : Visibility.Visible;
        ManageCategoriesText.Text = hasCategories ? "管理分类" : "＋ 新建分类";

        _sections.Clear();
        if (isSearching)
        {
            if (!hasCategories)
            {
                if (filteredAll.Count > 0)
                {
                    _sections.Add(CreateSection(null, UncategorizedName, false, filteredAll));
                }
            }
            else
            {
                foreach (var category in categories)
                {
                    var matches = filteredAll.Where(s => s.CategoryId == category.Id).ToList();
                    if (matches.Count > 0)
                    {
                        _sections.Add(CreateSection(category.Id, category.Name, true, matches));
                    }
                }

                var matchedUncategorized = filteredAll.Where(s => s.CategoryId is null).ToList();
                if (matchedUncategorized.Count > 0)
                {
                    _sections.Add(CreateSection(null, UncategorizedName, true, matchedUncategorized));
                }
            }
        }
        else
        {
            switch (_filterKind)
            {
                case ShortcutChipKind.All when !hasCategories:
                    if (ordered.Count > 0)
                    {
                        _sections.Add(CreateSection(null, UncategorizedName, false, ordered));
                    }

                    break;
                case ShortcutChipKind.All:
                    foreach (var category in categories)
                    {
                        _sections.Add(CreateSection(category.Id, category.Name, true, ordered.Where(s => s.CategoryId == category.Id)));
                    }

                    if (uncategorized.Count > 0)
                    {
                        _sections.Add(CreateSection(null, UncategorizedName, true, uncategorized));
                    }

                    break;
                default:
                    var filtered = ordered.Where(s => s.CategoryId == _filterCategoryId).ToList();
                    if (filtered.Count > 0)
                    {
                        _sections.Add(CreateSection(_filterCategoryId, GetCategoryDisplayName(_filterCategoryId), false, filtered));
                    }

                    break;
            }
        }

        var showList = _sections.Count > 0;
        ItemsScroll.Visibility = showList ? Visibility.Visible : Visibility.Collapsed;
        EmptyPanel.Visibility = showList ? Visibility.Collapsed : Visibility.Visible;
        if (!showList)
        {
            UpdateEmptyPanel();
        }

        HintText.Text = isSearching
            ? $"搜索「{_searchQuery}」：找到 {filteredAll.Count} / {ordered.Count} 个快捷方式 · 按 Esc 清空"
            : ordered.Count == 0
                ? "把程序拖到这里即可自动添加，也可以点击右侧按钮手动添加"
                : hasCategories
                    ? $"共 {ordered.Count} 个快捷方式 · 按住卡片拖动调整位置，拖到分类标签上即可归类"
                    : $"共 {ordered.Count} 个快捷方式 · 按住卡片拖动可调整位置，右上角可编辑名称和图标";
    }

    private void UpdateEmptyPanel()
    {
        if (_searchQuery.Length > 0)
        {
            EmptyTitle.Text = $"没有找到与「{_searchQuery}」匹配的程序";
            EmptyDescription.Text = "换个关键词试试，或按 Esc 清空搜索查看全部快捷启动。";
            EmptyAddButton.Visibility = Visibility.Collapsed;
            EmptyClearSearchButton.Visibility = Visibility.Visible;
            return;
        }

        EmptyAddButton.Visibility = Visibility.Visible;
        EmptyClearSearchButton.Visibility = Visibility.Collapsed;
        switch (_filterKind)
        {
            case ShortcutChipKind.Category:
                EmptyTitle.Text = $"「{GetCategoryDisplayName(_filterCategoryId)}」里还没有程序";
                EmptyDescription.Text = "把程序文件拖到这里即可添加到该分类，也可以把其他程序拖到上方的分类标签上归类。";
                EmptyAddButton.Content = "＋ 添加程序";
                break;
            case ShortcutChipKind.Uncategorized:
                EmptyTitle.Text = "没有未分类的程序";
                EmptyDescription.Text = "所有程序都已经归好类了。把程序拖到「未分类」标签上，可以把它移出分类。";
                EmptyAddButton.Content = "＋ 添加程序";
                break;
            default:
                EmptyTitle.Text = "还没有快捷启动";
                EmptyDescription.Text = "把程序直接拖到这里即可自动添加，支持 .exe、.lnk、.bat、.cmd 等程序和文件夹。";
                EmptyAddButton.Content = "＋ 添加第一个程序";
                break;
        }
    }

    private ShortcutSectionViewModel CreateSection(Guid? categoryId, string name, bool showHeader, IEnumerable<ShortcutItem> items)
    {
        return new ShortcutSectionViewModel(categoryId, name, showHeader, items.Select(CreateItemViewModel));
    }

    private ShortcutItemViewModel CreateItemViewModel(ShortcutItem item)
    {
        if (!_iconCache.TryGetValue(item.Id, out var icon))
        {
            icon = IconService.LoadStoredIcon(_store, item);
            _iconCache[item.Id] = icon;
        }

        return new ShortcutItemViewModel(item, icon);
    }

    private string GetCategoryDisplayName(Guid? categoryId)
    {
        return ShortcutOrganizer.GetCategoryName(_data, categoryId) ?? UncategorizedName;
    }

    private string DescribeTarget(Guid? categoryId)
    {
        return _data.ShortcutCategories.Count == 0 ? string.Empty : $"到「{GetCategoryDisplayName(categoryId)}」";
    }

    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShortcutCategoryChipViewModel chip })
        {
            return;
        }

        _filterKind = chip.Kind;
        _filterCategoryId = chip.CategoryId;
        if (_searchQuery.Length > 0)
        {
            SearchBox.Clear();
            return;
        }

        Refresh();
        ItemsScroll.ScrollToTop();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var text = SearchBox.Text ?? string.Empty;
        SearchPlaceholder.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearchButton.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _searchQuery = text.Trim();
        Refresh();
        ItemsScroll.ScrollToTop();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !string.IsNullOrEmpty(SearchBox.Text))
        {
            SearchBox.Clear();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && _searchQuery.Length > 0)
        {
            var firstMatch = _sections.SelectMany(s => s.Items).FirstOrDefault();
            if (firstMatch is not null)
            {
                LaunchShortcut(firstMatch);
                e.Handled = true;
            }
        }
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void ManageCategories_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CategoryManagerDialog(_data) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Result is null)
        {
            return;
        }

        _requestSave();
        Refresh();
        _toast(dialog.Result.MovedShortcutCount > 0
            ? $"分类已保存，{dialog.Result.MovedShortcutCount} 个程序回到了「未分类」"
            : "分类已保存");
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ShortcutDialog(_data.ShortcutCategories, DefaultCategoryForAdd) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.Result is null)
        {
            return;
        }

        var draft = dialog.Result;
        var item = new ShortcutItem
        {
            Name = draft.Name,
            TargetPath = draft.TargetPath,
            Arguments = draft.Arguments,
            CategoryId = ShortcutOrganizer.CategoryExists(_data, draft.CategoryId) ? draft.CategoryId : null,
            SortOrder = ShortcutOrganizer.NextSortOrder(_data),
            CreatedAt = DateTime.Now,
        };

        try
        {
            item.IconFile = IconService.CacheIcon(_store, item.Id, draft.CustomIconPath, item.TargetPath);
        }
        catch
        {
            item.IconFile = string.Empty;
        }

        _data.Shortcuts.Add(item);
        _requestSave();
        Refresh();
        _toast($"已添加「{item.Name}」{DescribeTarget(item.CategoryId)}");
    }

    private void Shortcut_Edit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShortcutItemViewModel vm })
        {
            return;
        }

        var item = vm.Model;
        var dialog = new ShortcutDialog(_data.ShortcutCategories, item.CategoryId, vm.Name, vm.TargetPath, item.Arguments, vm.Icon)
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true || dialog.Result is null)
        {
            return;
        }

        var draft = dialog.Result;
        item.Name = draft.Name;
        item.TargetPath = draft.TargetPath;
        item.Arguments = draft.Arguments;
        if (draft.IconChanged)
        {
            try
            {
                item.IconFile = IconService.CacheIcon(_store, item.Id, draft.CustomIconPath, item.TargetPath);
            }
            catch
            {
                item.IconFile = string.Empty;
            }

            _iconCache.Remove(item.Id);
        }

        if (draft.CategoryId != item.CategoryId && ShortcutOrganizer.CategoryExists(_data, draft.CategoryId))
        {
            ShortcutOrganizer.Move(_data, item.Id, draft.CategoryId, int.MaxValue);
        }

        _requestSave();
        Refresh();
        _toast($"已更新「{item.Name}」");
    }

    private void Shortcut_Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ShortcutItemViewModel vm })
        {
            return;
        }

        var confirm = new ConfirmDialog("删除快捷启动", $"确定要删除「{vm.Name}」吗？\n只会移除工作台里的入口，不会删除原程序。", "删除")
        {
            Owner = Window.GetWindow(this),
        };
        if (confirm.ShowDialog() != true)
        {
            return;
        }

        _data.Shortcuts.Remove(vm.Model);
        IconService.RemoveCachedIcon(_store, vm.Id);
        _iconCache.Remove(vm.Id);
        _requestSave();
        Refresh();
        _toast($"已删除「{vm.Name}」");
    }

    private void Shortcut_Launch_Click(object sender, RoutedEventArgs e)
    {
        if (_justDragged)
        {
            _justDragged = false;
            return;
        }

        if (sender is not Button { Tag: ShortcutItemViewModel vm })
        {
            return;
        }

        LaunchShortcut(vm);
    }

    private void LaunchShortcut(ShortcutItemViewModel vm)
    {
        var item = vm.Model;
        if (!System.IO.File.Exists(item.TargetPath) && !System.IO.Directory.Exists(item.TargetPath))
        {
            _toastWithKind($"找不到目标：{item.TargetPath}", true);
            return;
        }

        try
        {
            var startInfo = ShortcutLaunchService.CreateStartInfo(item.TargetPath, item.Arguments);
            Process.Start(startInfo);
            _toast($"已启动「{item.Name}」");
        }
        catch (Exception ex)
        {
            _toastWithKind($"启动失败：{ex.Message}", true);
        }
    }

    private void CardSlot_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _justDragged = false;
        if (IsInsideCardActions(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (sender is FrameworkElement { Tag: ShortcutItemViewModel vm } slot)
        {
            _pressedItem = vm;
            _pressedSlot = slot;
            _pressPoint = e.GetPosition(slot);
        }
    }

    private static bool IsInsideCardActions(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FrameworkElement { Name: "CardActionsPanel" })
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void CardSlot_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_searchQuery.Length > 0 || _pressedItem is null || _pressedSlot is null || _draggingId is not null)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressedItem = null;
            _pressedSlot = null;
            return;
        }

        var position = e.GetPosition(_pressedSlot);
        if (Math.Abs(position.X - _pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        StartDrag(_pressedItem, _pressedSlot, _pressPoint);
    }

    private void CardSlot_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _pressedItem = null;
        _pressedSlot = null;
    }

    private void StartDrag(ShortcutItemViewModel vm, FrameworkElement slot, Point grabOffset)
    {
        _pressedItem = null;
        _pressedSlot = null;
        Mouse.Capture(null);

        var body = slot is Panel { Children.Count: > 0 } panel && panel.Children[0] is FrameworkElement first ? first : slot;
        ShowGhost(body, slot, grabOffset);

        var shortcutId = vm.Id;
        _draggingId = shortcutId;
        _pendingDrop = null;
        vm.IsDragging = true;
        try
        {
            DragDrop.DoDragDrop(slot, new DataObject(ShortcutDragFormat, shortcutId.ToString()), DragDropEffects.Move);
        }
        finally
        {
            vm.IsDragging = false;
            RemoveGhost();
            ClearDropFeedback();
            var drop = _pendingDrop;
            _pendingDrop = null;
            _draggingId = null;
            _justDragged = true;
            if (drop is { } target)
            {
                ApplyMove(shortcutId, target.CategoryId, target.Index);
            }
        }
    }

    private void ApplyMove(Guid shortcutId, Guid? categoryId, int index)
    {
        var item = _data.Shortcuts.FirstOrDefault(s => s.Id == shortcutId);
        if (item is null)
        {
            return;
        }

        var previousCategory = item.CategoryId;
        if (!ShortcutOrganizer.Move(_data, shortcutId, categoryId, index))
        {
            return;
        }

        _requestSave();
        Refresh();
        if (previousCategory != categoryId)
        {
            _toast($"已将「{item.Name}」移到「{GetCategoryDisplayName(categoryId)}」");
        }
    }

    private void ShowGhost(FrameworkElement body, FrameworkElement slot, Point grabOffset)
    {
        RemoveGhost();
        var snapshot = CreateSnapshot(body);
        _ghostLayer = AdornerLayer.GetAdornerLayer(DropRoot);
        if (snapshot is null || _ghostLayer is null)
        {
            return;
        }

        var start = slot.TranslatePoint(grabOffset, DropRoot);
        _ghost = new DragGhostAdorner(DropRoot, snapshot, new Size(body.ActualWidth, body.ActualHeight), grabOffset, start);
        _ghostLayer.Add(_ghost);
    }

    private void RemoveGhost()
    {
        if (_ghost is not null)
        {
            _ghostLayer?.Remove(_ghost);
        }

        _ghost = null;
        _ghostLayer = null;
    }

    private static ImageSource? CreateSnapshot(FrameworkElement element)
    {
        var width = element.ActualWidth;
        var height = element.ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var dpi = VisualTreeHelper.GetDpi(element);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(width * dpi.DpiScaleX),
            (int)Math.Ceiling(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(element), null, new Rect(0, 0, width, height));
        }

        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static bool TryGetDraggedId(DragEventArgs e, out Guid shortcutId)
    {
        shortcutId = Guid.Empty;
        return e.Data.GetDataPresent(ShortcutDragFormat) && Guid.TryParse(e.Data.GetData(ShortcutDragFormat) as string, out shortcutId);
    }

    private void CardSlot_DragOver(object sender, DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out var draggedId) || sender is not FrameworkElement { Tag: ShortcutItemViewModel target } slot)
        {
            return;
        }

        e.Handled = true;
        e.Effects = DragDropEffects.Move;
        if (target.Id == draggedId)
        {
            ClearDropFeedback();
            return;
        }

        SetDropFeedback(target, e.GetPosition(slot).X < CardLayout.HalfWidth, null, null);
    }

    private void CardSlot_Drop(object sender, DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out var draggedId) || sender is not FrameworkElement { Tag: ShortcutItemViewModel target } slot)
        {
            return;
        }

        e.Handled = true;
        if (target.Id == draggedId)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        var categoryId = target.Model.CategoryId;
        var siblings = ShortcutOrganizer.GetItems(_data, categoryId).Where(s => s.Id != draggedId).ToList();
        var index = siblings.FindIndex(s => s.Id == target.Id);
        if (index < 0)
        {
            e.Effects = DragDropEffects.None;
            return;
        }

        if (e.GetPosition(slot).X >= CardLayout.HalfWidth)
        {
            index++;
        }

        _pendingDrop = (categoryId, index);
        e.Effects = DragDropEffects.Move;
    }

    private void Section_DragOver(object sender, DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out _) || sender is not FrameworkElement { Tag: ShortcutSectionViewModel section })
        {
            return;
        }

        e.Handled = true;
        e.Effects = DragDropEffects.Move;
        SetDropFeedback(null, false, section, null);
    }

    private void Section_Drop(object sender, DragEventArgs e)
    {
        if (!TryGetDraggedId(e, out _) || sender is not FrameworkElement { Tag: ShortcutSectionViewModel section })
        {
            return;
        }

        e.Handled = true;
        e.Effects = DragDropEffects.Move;
        _pendingDrop = (section.CategoryId, int.MaxValue);
    }

    private void Chip_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ShortcutCategoryChipViewModel chip })
        {
            return;
        }

        e.Handled = true;
        if (TryGetDraggedId(e, out _))
        {
            e.Effects = chip.AcceptsShortcuts ? DragDropEffects.Move : DragDropEffects.None;
            SetDropFeedback(null, false, null, chip.AcceptsShortcuts ? chip : null);
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            SetDropFeedback(null, false, null, chip);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void Chip_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ShortcutCategoryChipViewModel chip } && ReferenceEquals(_feedbackChip, chip))
        {
            SetDropFeedback(_feedbackCard, _feedbackCard?.ShowInsertBefore ?? false, _feedbackSection, null);
        }
    }

    private void Chip_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ShortcutCategoryChipViewModel chip })
        {
            return;
        }

        e.Handled = true;
        if (TryGetDraggedId(e, out _))
        {
            if (chip.AcceptsShortcuts)
            {
                _pendingDrop = (chip.CategoryId, int.MaxValue);
                e.Effects = DragDropEffects.Move;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }

            return;
        }

        HideFileOverlay();
        ClearDropFeedback();
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            AddDroppedPaths(paths, chip.Kind == ShortcutChipKind.Category ? chip.CategoryId : null);
        }
    }

    private void DropRoot_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (_draggingId is null)
        {
            return;
        }

        _ghost?.UpdatePosition(e.GetPosition(DropRoot));
        if (ItemsScroll.Visibility != Visibility.Visible)
        {
            return;
        }

        var position = e.GetPosition(ItemsScroll);
        if (position.X < 0 || position.X > ItemsScroll.ActualWidth)
        {
            return;
        }

        if (position.Y < AutoScrollEdge)
        {
            ItemsScroll.ScrollToVerticalOffset(ItemsScroll.VerticalOffset - Math.Max(3, (AutoScrollEdge - position.Y) / 3));
        }
        else if (position.Y > ItemsScroll.ActualHeight - AutoScrollEdge)
        {
            ItemsScroll.ScrollToVerticalOffset(ItemsScroll.VerticalOffset + Math.Max(3, (position.Y - ItemsScroll.ActualHeight + AutoScrollEdge) / 3));
        }
    }

    private void DropRoot_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        ClearDropFeedback();
        if (TryGetDraggedId(e, out _))
        {
            HideFileOverlay();
            e.Effects = _filterKind == ShortcutChipKind.All ? DragDropEffects.None : DragDropEffects.Move;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            ShowFileOverlay();
        }
        else
        {
            e.Effects = DragDropEffects.None;
            HideFileOverlay();
        }
    }

    private void DropRoot_DragLeave(object sender, DragEventArgs e)
    {
        var position = e.GetPosition(DropRoot);
        if (position.X < 0 || position.Y < 0 || position.X > DropRoot.ActualWidth || position.Y > DropRoot.ActualHeight)
        {
            HideFileOverlay();
            ClearDropFeedback();
        }
    }

    private void DropRoot_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        HideFileOverlay();
        ClearDropFeedback();

        if (TryGetDraggedId(e, out _))
        {
            if (_filterKind != ShortcutChipKind.All)
            {
                _pendingDrop = (_filterCategoryId, int.MaxValue);
                e.Effects = DragDropEffects.Move;
            }

            return;
        }

        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            AddDroppedPaths(paths, DefaultCategoryForAdd);
        }
    }

    private void ShowFileOverlay()
    {
        if (_data.ShortcutCategories.Count == 0)
        {
            DropOverlayTitle.Text = "松开即可添加快捷启动";
            DropOverlayDescription.Text = "支持 .exe、.lnk、.bat、.cmd 等程序和文件夹，可一次拖入多个";
        }
        else
        {
            DropOverlayTitle.Text = $"松开添加到「{GetCategoryDisplayName(DefaultCategoryForAdd)}」";
            DropOverlayDescription.Text = "也可以拖到上方的分类标签上，直接添加到对应分类";
        }

        DropOverlay.Visibility = Visibility.Visible;
    }

    private void HideFileOverlay()
    {
        DropOverlay.Visibility = Visibility.Collapsed;
    }

    private void SetDropFeedback(ShortcutItemViewModel? card, bool before, ShortcutSectionViewModel? section, ShortcutCategoryChipViewModel? chip)
    {
        if (_feedbackCard is not null && !ReferenceEquals(_feedbackCard, card))
        {
            _feedbackCard.ShowInsertBefore = false;
            _feedbackCard.ShowInsertAfter = false;
        }

        if (card is not null)
        {
            card.ShowInsertBefore = before;
            card.ShowInsertAfter = !before;
        }

        _feedbackCard = card;

        if (_feedbackSection is not null && !ReferenceEquals(_feedbackSection, section))
        {
            _feedbackSection.IsDropTarget = false;
        }

        if (section is not null)
        {
            section.IsDropTarget = true;
        }

        _feedbackSection = section;

        if (_feedbackChip is not null && !ReferenceEquals(_feedbackChip, chip))
        {
            _feedbackChip.IsDropTarget = false;
        }

        if (chip is not null)
        {
            chip.IsDropTarget = true;
        }

        _feedbackChip = chip;
    }

    private void ClearDropFeedback()
    {
        SetDropFeedback(null, false, null, null);
    }

    private void AddDroppedPaths(IEnumerable<string> rawPaths, Guid? categoryId)
    {
        if (!ShortcutOrganizer.CategoryExists(_data, categoryId))
        {
            categoryId = null;
        }

        var existingPaths = new HashSet<string>(
            _data.Shortcuts.Select(s => ShortcutLaunchService.NormalizePath(s.TargetPath)).Where(p => p.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        var addedNames = new List<string>();
        var duplicates = 0;
        var unsupported = 0;
        var nextSortOrder = ShortcutOrganizer.NextSortOrder(_data);

        foreach (var rawPath in rawPaths)
        {
            var fullPath = ShortcutLaunchService.NormalizePath(rawPath);
            if (!ShortcutLaunchService.IsSupportedDropTarget(fullPath))
            {
                unsupported++;
                continue;
            }

            if (!existingPaths.Add(fullPath))
            {
                duplicates++;
                continue;
            }

            var item = new ShortcutItem
            {
                Name = ShortcutLaunchService.GetDefaultShortcutName(fullPath),
                TargetPath = fullPath,
                CategoryId = categoryId,
                SortOrder = nextSortOrder++,
                CreatedAt = DateTime.Now,
            };

            try
            {
                item.IconFile = IconService.CacheIcon(_store, item.Id, null, fullPath);
            }
            catch
            {
                item.IconFile = string.Empty;
            }

            _data.Shortcuts.Add(item);
            addedNames.Add(item.Name);
        }

        if (addedNames.Count > 0)
        {
            _requestSave();
            Refresh();
        }

        var target = DescribeTarget(categoryId);
        var skipped = duplicates + unsupported;
        var skippedText = skipped == 0 ? string.Empty : $"，跳过 {skipped} 项";
        if (addedNames.Count == 1)
        {
            _toast($"已添加「{addedNames[0]}」{target}{skippedText}");
        }
        else if (addedNames.Count > 1)
        {
            _toast($"已添加 {addedNames.Count} 个快捷启动{target}{skippedText}");
        }
        else if (duplicates > 0 && unsupported == 0)
        {
            _toast("这些程序已经在快捷启动里了");
        }
        else
        {
            _toastWithKind("仅支持 .exe、.lnk、.bat、.cmd 等程序或文件夹", true);
        }
    }
}
