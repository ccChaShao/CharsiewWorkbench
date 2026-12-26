using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Workbench.Core.Models;

namespace Workbench.Core.Services;

public sealed class DataStore
{
    private const int BackgroundPresetCount = 6;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public DataStore(string dataDirectory)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
    }

    public string DataDirectory { get; }
    public string DataFilePath => Path.Combine(DataDirectory, "data.json");
    public string IconsDirectory => Path.Combine(DataDirectory, "assets", "icons");
    public string BackgroundsDirectory => Path.Combine(DataDirectory, "assets", "backgrounds");
    public bool LastLoadWasRecovered { get; private set; }
    public string? LastBackupPath { get; private set; }

    public WorkbenchData Load(DateTime? now = null)
    {
        LastLoadWasRecovered = false;
        LastBackupPath = null;

        if (!File.Exists(DataFilePath))
        {
            return CreateDefault(now ?? DateTime.Now);
        }

        try
        {
            var json = File.ReadAllText(DataFilePath, Encoding.UTF8);
            var data = JsonSerializer.Deserialize<WorkbenchData>(json, _jsonOptions);
            if (data is null)
            {
                throw new JsonException("数据文件内容为空。");
            }

            Normalize(data);
            return data;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            LastLoadWasRecovered = true;
            LastBackupPath = BackupCorruptFile();
            return CreateDefault(now ?? DateTime.Now);
        }
    }

    public void Save(WorkbenchData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Normalize(data);
        Directory.CreateDirectory(DataDirectory);

        var json = JsonSerializer.Serialize(data, _jsonOptions);
        var tempPath = DataFilePath + ".tmp";
        File.WriteAllText(tempPath, json, new UTF8Encoding(false));
        File.Move(tempPath, DataFilePath, overwrite: true);
    }

    public static void Normalize(WorkbenchData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.SchemaVersion = Math.Max(1, data.SchemaVersion);
        data.Settings ??= new AppSettings();
        data.Shortcuts ??= new List<ShortcutItem>();
        data.ShortcutCategories ??= new List<ShortcutCategory>();
        data.Notes ??= new List<NoteItem>();
        data.Todos ??= new List<TodoItem>();
        data.Countdowns ??= new List<CountdownEventItem>();

        var settings = data.Settings;
        settings.BackgroundPreset = Math.Clamp(settings.BackgroundPreset, 0, BackgroundPresetCount - 1);
        settings.BackgroundImageFile = (settings.BackgroundImageFile ?? string.Empty).Trim();
        settings.BackgroundDim = Math.Clamp(double.IsFinite(settings.BackgroundDim) ? settings.BackgroundDim : 0.38, 0.1, 0.75);
        settings.BackgroundBlur = Math.Clamp(double.IsFinite(settings.BackgroundBlur) ? settings.BackgroundBlur : 0, 0, 24);
        settings.ShortcutCardScale = Math.Round(
            Math.Clamp(double.IsFinite(settings.ShortcutCardScale) ? settings.ShortcutCardScale : 1.0, 0.75, 1.25),
            2);
        settings.ToggleHotkey = GlobalHotkeyCore.Normalize(settings.ToggleHotkey);
        settings.UpdateMirrorPrefix = (settings.UpdateMirrorPrefix ?? string.Empty).Trim();
        settings.FocusMinutes = Math.Clamp(settings.FocusMinutes, 1, 180);
        settings.LastTab = Math.Clamp(settings.LastTab, 0, 4);

        var usedIds = new HashSet<Guid>();
        var categoryIdsByName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var categoryRemap = new Dictionary<Guid, Guid>();
        var categories = new List<ShortcutCategory>();
        foreach (var category in data.ShortcutCategories)
        {
            if (category is null || string.IsNullOrWhiteSpace(category.Name))
            {
                continue;
            }

            var name = category.Name.Trim();
            if (name.Length > ShortcutOrganizer.MaxCategoryNameLength)
            {
                name = name[..ShortcutOrganizer.MaxCategoryNameLength];
            }

            if (categoryIdsByName.TryGetValue(name, out var existingId))
            {
                if (category.Id != Guid.Empty && category.Id != existingId)
                {
                    categoryRemap.TryAdd(category.Id, existingId);
                }

                continue;
            }

            category.Id = EnsureUniqueId(category.Id, usedIds);
            category.Name = name;
            categoryIdsByName[name] = category.Id;
            categories.Add(category);
        }

        data.ShortcutCategories = categories;
        var validCategoryIds = categories.Select(c => c.Id).ToHashSet();

        data.Shortcuts = data.Shortcuts
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.TargetPath))
            .OrderBy(item => item.SortOrder)
            .ThenByDescending(item => item.CreatedAt)
            .ToList();
        for (var index = 0; index < data.Shortcuts.Count; index++)
        {
            var item = data.Shortcuts[index];
            item.Id = EnsureUniqueId(item.Id, usedIds);
            item.Name = string.IsNullOrWhiteSpace(item.Name)
                ? Path.GetFileNameWithoutExtension(item.TargetPath)
                : item.Name.Trim();
            item.TargetPath = item.TargetPath.Trim();
            item.Arguments = item.Arguments ?? string.Empty;
            item.IconFile = (item.IconFile ?? string.Empty).Trim();
            item.SortOrder = index;
            if (item.CategoryId is Guid categoryId && categoryRemap.TryGetValue(categoryId, out var mappedId))
            {
                item.CategoryId = mappedId;
            }

            if (item.CategoryId is Guid finalId && !validCategoryIds.Contains(finalId))
            {
                item.CategoryId = null;
            }
        }

        foreach (var item in data.Notes)
        {
            item.Id = EnsureUniqueId(item.Id, usedIds);
            item.Title ??= string.Empty;
            item.Content ??= string.Empty;
            item.ColorIndex = Math.Clamp(item.ColorIndex, 0, 5);
        }

        data.Todos = data.Todos
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.Title))
            .ToList();
        foreach (var item in data.Todos)
        {
            item.Id = EnsureUniqueId(item.Id, usedIds);
            item.Title = item.Title.Trim();
            if (!item.IsCompleted)
            {
                item.CompletedAt = null;
            }
        }

        data.Countdowns = data.Countdowns
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.Name))
            .ToList();
        foreach (var item in data.Countdowns)
        {
            item.Id = EnsureUniqueId(item.Id, usedIds);
            item.Name = item.Name.Trim();
            if (item.TargetAt == default)
            {
                item.TargetAt = item.CreatedAt.AddDays(1);
            }
        }
    }

    public static WorkbenchData CreateDefault(DateTime now)
    {
        var data = new WorkbenchData();
        data.Notes.Add(new NoteItem
        {
            Title = "欢迎来到叉烧台",
            Content = "这是属于你的私人工作台。\n\n· 在「快捷启动」里添加常用程序，名称和图标都能自定义\n· 在「便笺」里随手记下灵感，内容会自动保存\n· 在「待办」和「专注」里安排今天，在「节点」里盯着重要日子\n· 想换个心情，就去「外观」换一张背景图吧",
            ColorIndex = 0,
            IsPinned = true,
            CreatedAt = now,
            UpdatedAt = now,
        });
        data.Countdowns.Add(new CountdownEventItem
        {
            Name = "周末下班",
            TargetAt = CountdownMath.NextFridayEvening(now),
            CreatedAt = now,
        });
        return data;
    }

    private string? BackupCorruptFile()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backupPath = Path.Combine(DataDirectory, $"data.corrupt-{stamp}.json");
            var suffix = 1;
            while (File.Exists(backupPath))
            {
                backupPath = Path.Combine(DataDirectory, $"data.corrupt-{stamp}-{suffix++}.json");
            }

            File.Move(DataFilePath, backupPath);
            return backupPath;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Guid EnsureUniqueId(Guid id, HashSet<Guid> usedIds)
    {
        if (id == Guid.Empty || !usedIds.Add(id))
        {
            id = Guid.NewGuid();
            usedIds.Add(id);
        }

        return id;
    }
}
