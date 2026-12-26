using Workbench.Core.Models;

namespace Workbench.Core.Services;

public sealed record CategoryEdit(Guid? Id, string Name);

public sealed record CategoryEditResult(bool Success, string? Error, int MovedShortcutCount);

public static class ShortcutOrganizer
{
    public const int MaxCategoryNameLength = 16;
    public const int MaxCategoryCount = 30;

    public static IReadOnlyList<ShortcutItem> GetOrdered(WorkbenchData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Shortcuts.OrderBy(s => s.SortOrder).ToList();
    }

    public static IReadOnlyList<ShortcutItem> GetItems(WorkbenchData data, Guid? categoryId)
    {
        return GetOrdered(data).Where(s => s.CategoryId == categoryId).ToList();
    }

    public static IReadOnlyList<ShortcutItem> FilterByName(IEnumerable<ShortcutItem> items, string? query)
    {
        ArgumentNullException.ThrowIfNull(items);
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return items.ToList();
        }

        return items
            .Where(item => !string.IsNullOrEmpty(item.Name)
                && item.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public static bool CategoryExists(WorkbenchData data, Guid? categoryId)
    {
        ArgumentNullException.ThrowIfNull(data);
        return categoryId is null || data.ShortcutCategories.Any(c => c.Id == categoryId);
    }

    public static string? GetCategoryName(WorkbenchData data, Guid? categoryId)
    {
        ArgumentNullException.ThrowIfNull(data);
        return categoryId is null ? null : data.ShortcutCategories.FirstOrDefault(c => c.Id == categoryId)?.Name;
    }

    public static int NextSortOrder(WorkbenchData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Shortcuts.Count == 0 ? 0 : data.Shortcuts.Max(s => s.SortOrder) + 1;
    }

    public static bool Move(WorkbenchData data, Guid shortcutId, Guid? targetCategoryId, int targetIndex)
    {
        ArgumentNullException.ThrowIfNull(data);
        var item = data.Shortcuts.FirstOrDefault(s => s.Id == shortcutId);
        if (item is null || !CategoryExists(data, targetCategoryId))
        {
            return false;
        }

        var ordered = GetOrdered(data).ToList();
        var beforeCategory = item.CategoryId;
        var beforeIndex = ordered.Where(s => s.CategoryId == beforeCategory).ToList().IndexOf(item);

        ordered.Remove(item);
        var siblings = ordered.Where(s => s.CategoryId == targetCategoryId).ToList();
        var index = Math.Clamp(targetIndex, 0, siblings.Count);
        int insertAt;
        if (index < siblings.Count)
        {
            insertAt = ordered.IndexOf(siblings[index]);
        }
        else if (siblings.Count > 0)
        {
            insertAt = ordered.IndexOf(siblings[^1]) + 1;
        }
        else
        {
            insertAt = ordered.Count;
        }

        ordered.Insert(insertAt, item);
        item.CategoryId = targetCategoryId;
        ApplyOrder(data, ordered);
        return beforeCategory != targetCategoryId || beforeIndex != index;
    }

    public static string? ValidateCategoryName(string? name, IEnumerable<string> otherNames)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return "分类名称不能为空。";
        }

        if (trimmed.Length > MaxCategoryNameLength)
        {
            return $"分类名称最多 {MaxCategoryNameLength} 个字。";
        }

        if (trimmed is "全部" or "未分类")
        {
            return $"「{trimmed}」是保留名称，请换一个。";
        }

        if (otherNames.Any(n => string.Equals(n?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return $"已经有名为「{trimmed}」的分类了。";
        }

        return null;
    }

    public static CategoryEditResult ApplyCategoryEdits(WorkbenchData data, IReadOnlyList<CategoryEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(edits);

        if (edits.Count > MaxCategoryCount)
        {
            return new CategoryEditResult(false, $"最多只能创建 {MaxCategoryCount} 个分类。", 0);
        }

        var existing = data.ShortcutCategories.ToDictionary(c => c.Id);
        var acceptedNames = new List<string>();
        var seenIds = new HashSet<Guid>();
        foreach (var edit in edits)
        {
            var error = ValidateCategoryName(edit.Name, acceptedNames);
            if (error is not null)
            {
                return new CategoryEditResult(false, error, 0);
            }

            if (edit.Id is Guid id && (!existing.ContainsKey(id) || !seenIds.Add(id)))
            {
                return new CategoryEditResult(false, "分类数据已变化，请重新打开分类管理。", 0);
            }

            acceptedNames.Add(edit.Name.Trim());
        }

        var categories = new List<ShortcutCategory>();
        foreach (var edit in edits)
        {
            var category = edit.Id is Guid id ? existing[id] : new ShortcutCategory();
            category.Name = edit.Name.Trim();
            categories.Add(category);
        }

        var keptIds = categories.Select(c => c.Id).ToHashSet();
        var moved = 0;
        var ordered = GetOrdered(data).ToList();
        foreach (var shortcut in ordered)
        {
            if (shortcut.CategoryId is Guid categoryId && !keptIds.Contains(categoryId))
            {
                shortcut.CategoryId = null;
                moved++;
            }
        }

        data.ShortcutCategories = categories;
        ApplyOrder(data, ordered);
        return new CategoryEditResult(true, null, moved);
    }

    private static void ApplyOrder(WorkbenchData data, List<ShortcutItem> ordered)
    {
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SortOrder = i;
        }

        data.Shortcuts = ordered;
    }
}
