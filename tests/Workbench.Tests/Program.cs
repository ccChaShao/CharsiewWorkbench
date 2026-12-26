using Workbench.Core.Models;
using Workbench.Core.Services;
using System.Diagnostics;

var tests = new List<(string Name, Action Body)>();

void Add(string name, Action body) => tests.Add((name, body));

Add("首次加载会创建欢迎便笺和周末节点", () =>
{
    var dir = TestDir();
    try
    {
        var now = new DateTime(2026, 12, 24, 10, 30, 0);
        var store = new DataStore(dir);
        var data = store.Load(now);

        Assert(data.Notes.Count == 1, "默认便笺数量应为 1");
        Assert(data.Notes[0].Title == "欢迎来到叉烧台", "默认便笺标题不正确");
        Assert(data.Countdowns.Count == 1, "默认节点数量应为 1");
        Assert(data.Countdowns[0].TargetAt == new DateTime(2026, 12, 25, 18, 0, 0), "默认周末节点应是下一个周五 18:00");
        Assert(!File.Exists(store.DataFilePath), "仅加载时不应写入数据文件");
    }
    finally { DeleteDir(dir); }
});

Add("保存后重新加载可以完整还原中文与所有数据", () =>
{
    var dir = TestDir();
    try
    {
        var store = new DataStore(dir);
        var data = store.Load(new DateTime(2026, 1, 1));
        var shortcut = new ShortcutItem { Name = "代码编辑器", TargetPath = @"C:\Tools\code.exe", Arguments = "--new-window", IconFile = "icons/a.png" };
        var note = new NoteItem { Title = "灵感", Content = "第一行\n第二行", ColorIndex = 4, IsPinned = true };
        var todo = new TodoItem { Title = "写周报" };
        var countdown = new CountdownEventItem { Name = "上线日", TargetAt = new DateTime(2027, 3, 1, 9, 0, 0), CreatedAt = new DateTime(2026, 12, 1) };
        data.Shortcuts.Add(shortcut);
        data.Notes.Add(note);
        data.Todos.Add(todo);
        data.Countdowns.Add(countdown);
        data.Settings.BackgroundPreset = 3;
        data.Settings.BackgroundImageFile = "bg.png";
        data.Settings.BackgroundDim = 0.55;
        data.Settings.BackgroundBlur = 12;
        data.Settings.Topmost = true;
        data.Settings.ShortcutCardScale = 0.85;
        data.Settings.MinimizeToTrayOnClose = false;
        data.Settings.FocusMinutes = 45;
        data.Settings.LastTab = 2;

        store.Save(data);
        var reloaded = store.Load();

        Assert(reloaded.Shortcuts.Count == 1, "快捷启动未还原");
        Assert(reloaded.Shortcuts[0].Name == "代码编辑器" && reloaded.Shortcuts[0].Arguments == "--new-window", "快捷启动内容不一致");
        Assert(reloaded.Notes.Any(n => n.Title == "灵感" && n.Content == "第一行\n第二行" && n.ColorIndex == 4 && n.IsPinned), "便笺未还原");
        Assert(reloaded.Todos.Any(t => t.Title == "写周报" && !t.IsCompleted), "待办未还原");
        Assert(reloaded.Countdowns.Any(c => c.Name == "上线日" && c.TargetAt == new DateTime(2027, 3, 1, 9, 0, 0)), "节点未还原");
        Assert(reloaded.Settings.BackgroundPreset == 3 && reloaded.Settings.BackgroundImageFile == "bg.png", "背景设置未还原");
        Assert(Math.Abs(reloaded.Settings.BackgroundDim - 0.55) < 0.0001 && Math.Abs(reloaded.Settings.BackgroundBlur - 12) < 0.0001, "背景数值未还原");
        Assert(reloaded.Settings.Topmost && reloaded.Settings.FocusMinutes == 45 && reloaded.Settings.LastTab == 2, "其他设置未还原");
        Assert(Math.Abs(reloaded.Settings.ShortcutCardScale - 0.85) < 0.0001 && !reloaded.Settings.MinimizeToTrayOnClose, "卡片尺寸与后台托盘设置未还原");
        Assert(!File.Exists(store.DataFilePath + ".tmp"), "保存后不应残留临时文件");
        Assert(File.ReadAllText(store.DataFilePath).Contains("代码编辑器"), "JSON 应保留可读中文");
    }
    finally { DeleteDir(dir); }
});

Add("损坏的 JSON 会备份并回退到默认数据", () =>
{
    var dir = TestDir();
    try
    {
        Directory.CreateDirectory(dir);
        var store = new DataStore(dir);
        File.WriteAllText(store.DataFilePath, "{ this is not valid json");

        var data = store.Load(new DateTime(2026, 6, 1, 8, 0, 0));

        Assert(store.LastLoadWasRecovered, "应标记为已恢复");
        Assert(store.LastBackupPath is not null && File.Exists(store.LastBackupPath), "损坏文件应被保留备份");
        Assert(!File.Exists(store.DataFilePath), "损坏的原数据文件应被移走");
        Assert(data.Notes.Count == 1, "应回退到默认数据");
    }
    finally { DeleteDir(dir); }
});

Add("规范化会修正越界值、空项与重复 ID", () =>
{
    var duplicate = Guid.NewGuid();
    var data = new WorkbenchData
    {
        Settings = new AppSettings
        {
            BackgroundPreset = 99,
            BackgroundDim = 5,
            BackgroundBlur = -3,
            ShortcutCardScale = 3.5,
            FocusMinutes = 0,
            LastTab = -5,
        },
        Shortcuts = new List<ShortcutItem>
        {
            new() { Id = duplicate, Name = "  ", TargetPath = @"C:\a.exe" },
            new() { Id = duplicate, Name = "重复", TargetPath = @"C:\b.exe" },
            new() { Name = "无效", TargetPath = "  " },
        },
        Notes = new List<NoteItem> { new() { ColorIndex = 42, Title = null!, Content = null! } },
        Todos = new List<TodoItem>
        {
            new() { Title = "  " },
            new() { Title = " 保留 ", IsCompleted = false, CompletedAt = DateTime.Now },
        },
        Countdowns = new List<CountdownEventItem> { new() { Name = "  " }, new() { Name = " 节点 ", TargetAt = default } },
    };

    DataStore.Normalize(data);

    Assert(data.Settings.BackgroundPreset == 5, "背景预设应夹紧到 5");
    Assert(data.Settings.BackgroundDim == 0.75 && data.Settings.BackgroundBlur == 0, "背景透明度/模糊应夹紧");
    Assert(Math.Abs(data.Settings.ShortcutCardScale - 1.25) < 0.0001, "卡片尺寸应夹紧到 1.25");
    Assert(data.Settings.FocusMinutes == 1 && data.Settings.LastTab == 0, "专注时长/页签应夹紧");
    Assert(data.Shortcuts.Count == 2, "空白目标应被过滤");
    Assert(data.Shortcuts.Single(s => s.TargetPath == @"C:\a.exe").Name == "a", "空名称应取程序文件名");
    Assert(data.Shortcuts[0].Id != data.Shortcuts[1].Id, "重复 ID 应被重新生成");
    Assert(data.Notes[0].ColorIndex == 5 && data.Notes[0].Title == string.Empty, "便笺应被规范化");
    Assert(data.Todos.Count == 1 && data.Todos[0].Title == "保留" && data.Todos[0].CompletedAt is null, "待办应被规范化");
    Assert(data.Countdowns.Count == 1 && data.Countdowns[0].Name == "节点" && data.Countdowns[0].TargetAt > DateTime.MinValue, "节点应被规范化");
});

Add("倒计时拆分与进度边界正确", () =>
{
    var parts = CountdownMath.Split(TimeSpan.FromDays(2) + TimeSpan.FromHours(3) + TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(5.9));
    Assert(parts == new CountdownParts(2, 3, 4, 5), "拆分结果不正确");
    Assert(CountdownMath.Split(TimeSpan.FromSeconds(-5)) == new CountdownParts(0, 0, 0, 0), "负数剩余时间应归零");
    Assert(CountdownMath.Split(TimeSpan.FromSeconds(0.4)) == new CountdownParts(0, 0, 0, 0), "不足一秒应归零");

    var start = new DateTime(2026, 1, 1, 10, 0, 0);
    var end = start.AddHours(2);
    Assert(CountdownMath.Progress(start, end, start.AddHours(-1)) == 0, "开始前进度应为 0");
    Assert(Math.Abs(CountdownMath.Progress(start, end, start.AddHours(1)) - 0.5) < 0.0001, "中点进度应为 0.5");
    Assert(CountdownMath.Progress(start, end, end.AddSeconds(10)) == 1, "过期进度应为 1");
    Assert(CountdownMath.Progress(end, end, end.AddSeconds(-1)) == 0, "无时长且未到点进度应为 0");
    Assert(CountdownMath.Progress(end, end, end) == 1, "无时长且到点进度应为 1");
    Assert(CountdownMath.Remaining(end, end.AddSeconds(1)) == TimeSpan.Zero, "过期剩余时间应为 0");
});

Add("专注计时格式在边界值上正确", () =>
{
    Assert(CountdownMath.FormatClock(TimeSpan.Zero) == "00:00", "0 秒格式错误");
    Assert(CountdownMath.FormatClock(TimeSpan.FromSeconds(-10)) == "00:00", "负秒应归零");
    Assert(CountdownMath.FormatClock(TimeSpan.FromMinutes(25)) == "25:00", "25 分钟格式错误");
    Assert(CountdownMath.FormatClock(TimeSpan.FromSeconds(59.1)) == "01:00", "不足一秒应向上取整");
    Assert(CountdownMath.FormatClock(TimeSpan.FromSeconds(60)) == "01:00", "60 秒格式错误");
    Assert(CountdownMath.FormatClock(TimeSpan.FromMinutes(60)) == "60:00", "60 分钟应显示 60:00");
});

Add("下一个周五 18:00 会避开已过期时间", () =>
{
    var thursday = new DateTime(2026, 12, 24, 20, 0, 0);
    Assert(CountdownMath.NextFridayEvening(thursday) == new DateTime(2026, 12, 25, 18, 0, 0), "周四应指向本周五");
    var fridayBefore = new DateTime(2026, 12, 25, 17, 59, 0);
    Assert(CountdownMath.NextFridayEvening(fridayBefore) == new DateTime(2026, 12, 25, 18, 0, 0), "周五 18:00 前应指向当天");
    var fridayAt = new DateTime(2026, 12, 25, 18, 0, 0);
    Assert(CountdownMath.NextFridayEvening(fridayAt) == new DateTime(2027, 1, 1, 18, 0, 0), "周五 18:00 整应跳到下周五");
    var saturday = new DateTime(2026, 12, 26, 9, 0, 0);
    Assert(CountdownMath.NextFridayEvening(saturday) == new DateTime(2027, 1, 1, 18, 0, 0), "周六应指向下周五");
});

Add("拖放支持程序、脚本与文件夹并过滤其他文件", () =>
{
    var dir = TestDir();
    try
    {
        Directory.CreateDirectory(dir);
        var exe = Path.Combine(dir, "tool.exe");
        var bat = Path.Combine(dir, "deploy.BAT");
        var cmd = Path.Combine(dir, "run.cmd");
        var lnk = Path.Combine(dir, "入口.lnk");
        var txt = Path.Combine(dir, "readme.txt");
        var folder = Path.Combine(dir, "资料");
        File.WriteAllText(exe, "");
        File.WriteAllText(bat, "");
        File.WriteAllText(cmd, "");
        File.WriteAllText(lnk, "");
        File.WriteAllText(txt, "");
        Directory.CreateDirectory(folder);

        Assert(ShortcutLaunchService.IsSupportedDropTarget(exe), ".exe 应支持拖放");
        Assert(ShortcutLaunchService.IsSupportedDropTarget(bat), "大写扩展名的 .BAT 应支持拖放");
        Assert(ShortcutLaunchService.IsSupportedDropTarget(cmd), ".cmd 应支持拖放");
        Assert(ShortcutLaunchService.IsSupportedDropTarget(lnk), ".lnk 应支持拖放");
        Assert(ShortcutLaunchService.IsSupportedDropTarget(folder), "文件夹应支持拖放");
        Assert(!ShortcutLaunchService.IsSupportedDropTarget(txt), ".txt 不应支持拖放");
        Assert(!ShortcutLaunchService.IsSupportedDropTarget(Path.Combine(dir, "missing.exe")), "不存在的文件不应支持拖放");
        Assert(!ShortcutLaunchService.IsSupportedDropTarget("  "), "空路径不应支持拖放");
        Assert(ShortcutLaunchService.GetDefaultShortcutName(bat) == "deploy", "默认名称应取文件名");
        Assert(ShortcutLaunchService.GetDefaultShortcutName(folder) == "资料", "文件夹默认名称应取目录名");
        Assert(ShortcutLaunchService.GetDefaultShortcutName("\"C:\\Tools\\App 1.0.exe\"") == "App 1.0", "带引号的名称应正确解析");
    }
    finally { DeleteDir(dir); }
});

Add("快捷启动为程序和批处理生成正确的启动参数", () =>
{
    var dir = Path.Combine(TestDir(), "带 空格 的目录");
    try
    {
        Directory.CreateDirectory(dir);
        var exe = Path.Combine(dir, "tool.exe");
        var bat = Path.Combine(dir, "deploy.bat");
        File.WriteAllText(exe, "");
        File.WriteAllText(bat, "");

        var exeInfo = ShortcutLaunchService.CreateStartInfo(exe, "--new-window");
        Assert(exeInfo.FileName == Path.GetFullPath(exe) && exeInfo.UseShellExecute, "程序应通过 ShellExecute 启动");
        Assert(exeInfo.Arguments == "--new-window", "程序参数未保留");
        Assert(exeInfo.WorkingDirectory == Path.GetFullPath(dir), "程序工作目录应为所在目录");

        var batInfo = ShortcutLaunchService.CreateStartInfo(bat, "\"第一个参数\" 第二个");
        Assert(!batInfo.UseShellExecute, "批处理应直接交给 cmd.exe 启动");
        Assert(!batInfo.CreateNoWindow, "批处理应显示控制台窗口");
        Assert(Path.GetFileName(batInfo.FileName).Equals("cmd.exe", StringComparison.OrdinalIgnoreCase), "批处理应由 cmd.exe 执行");
        Assert(batInfo.Arguments.StartsWith("/d /s /c \"\"") && batInfo.Arguments.EndsWith("\" 第二个\""), "批处理命令与参数引号不正确");
        Assert(batInfo.WorkingDirectory == Path.GetFullPath(dir), "批处理工作目录应为脚本所在目录");
    }
    finally { DeleteDir(Path.GetDirectoryName(dir)!); }
});

Add("批处理快捷方式可以实际运行并传递参数", () =>
{
    var dir = Path.Combine(TestDir(), "bat test");
    try
    {
        Directory.CreateDirectory(dir);
        var bat = Path.Combine(dir, "write-arg.bat");
        var output = Path.Combine(dir, "result.txt");
        File.WriteAllText(bat, "@echo off\r\n> \"%~dp0result.txt\" echo %~1\r\n");

        var startInfo = ShortcutLaunchService.CreateStartInfo(bat, "\"hello world\"");
        using var process = Process.Start(startInfo);
        Assert(process is not null, "批处理进程未能启动");
        Assert(process!.WaitForExit(8000), "批处理未在预期时间内结束");
        Assert(File.Exists(output), "批处理没有产生输出文件");
        Assert(File.ReadAllText(output).Trim() == "hello world", "批处理参数或工作目录不正确");
    }
    finally { DeleteDir(Path.GetDirectoryName(dir)!); }
});

Add("旧版快捷启动数据按添加时间倒序迁移为自定义顺序", () =>
{
    var baseTime = new DateTime(2026, 1, 1, 9, 0, 0);
    var data = new WorkbenchData
    {
        Shortcuts = new List<ShortcutItem>
        {
            new() { Name = "最早", TargetPath = @"C:\1.exe", CreatedAt = baseTime },
            new() { Name = "中间", TargetPath = @"C:\2.exe", CreatedAt = baseTime.AddMinutes(1) },
            new() { Name = "最新", TargetPath = @"C:\3.exe", CreatedAt = baseTime.AddMinutes(2) },
        },
    };

    DataStore.Normalize(data);

    Assert(string.Join(",", data.Shortcuts.Select(s => s.Name)) == "最新,中间,最早", "旧数据应保持原来的显示顺序");
    Assert(string.Join(",", data.Shortcuts.Select(s => s.SortOrder)) == "0,1,2", "迁移后应重新编号");

    data.Shortcuts.Add(new ShortcutItem { Name = "追加", TargetPath = @"C:\4.exe", SortOrder = ShortcutOrganizer.NextSortOrder(data), CreatedAt = baseTime.AddMinutes(-5) });
    DataStore.Normalize(data);
    Assert(data.Shortcuts[^1].Name == "追加", "新添加的快捷启动应排在末尾");
});

Add("拖动可以在分类内调整位置并跨分类移动", () =>
{
    var work = new ShortcutCategory { Name = "工作" };
    var tools = new ShortcutCategory { Name = "工具" };
    var data = new WorkbenchData { ShortcutCategories = new List<ShortcutCategory> { work, tools } };
    ShortcutItem Make(string name, Guid? category)
    {
        var item = new ShortcutItem { Name = name, TargetPath = $@"C:\{name}.exe", CategoryId = category, SortOrder = ShortcutOrganizer.NextSortOrder(data) };
        data.Shortcuts.Add(item);
        return item;
    }

    var a = Make("A", work.Id);
    var b = Make("B", work.Id);
    var c = Make("C", work.Id);
    var x = Make("X", null);
    var t = Make("T", tools.Id);
    string Names(Guid? category) => string.Join(",", ShortcutOrganizer.GetItems(data, category).Select(s => s.Name));

    Assert(ShortcutOrganizer.Move(data, c.Id, work.Id, 0), "移到首位应产生变化");
    Assert(Names(work.Id) == "C,A,B", "分类内前移结果不正确");
    Assert(ShortcutOrganizer.Move(data, c.Id, work.Id, 2), "移到末尾应产生变化");
    Assert(Names(work.Id) == "A,B,C", "分类内后移结果不正确");
    Assert(!ShortcutOrganizer.Move(data, c.Id, work.Id, 2), "放回原位不应视为变化");
    Assert(!ShortcutOrganizer.Move(data, c.Id, work.Id, 99) && Names(work.Id) == "A,B,C", "越界索引应夹紧到末尾");

    Assert(ShortcutOrganizer.Move(data, a.Id, tools.Id, 0), "跨分类移动应产生变化");
    Assert(Names(work.Id) == "B,C" && Names(tools.Id) == "A,T", "跨分类移动结果不正确");
    Assert(a.CategoryId == tools.Id, "移动后分类应更新");

    Assert(ShortcutOrganizer.Move(data, x.Id, work.Id, 1), "未分类移入分类应产生变化");
    Assert(Names(work.Id) == "B,X,C" && Names(null) == string.Empty, "未分类移入分类结果不正确");
    Assert(ShortcutOrganizer.Move(data, b.Id, null, 0), "移回未分类应产生变化");
    Assert(Names(null) == "B" && b.CategoryId is null, "移回未分类结果不正确");

    Assert(!ShortcutOrganizer.Move(data, t.Id, Guid.NewGuid(), 0), "不存在的分类应拒绝移动");
    Assert(!ShortcutOrganizer.Move(data, Guid.NewGuid(), work.Id, 0), "不存在的快捷启动应拒绝移动");
    Assert(data.Shortcuts.Select(s => s.SortOrder).SequenceEqual(Enumerable.Range(0, data.Shortcuts.Count)), "移动后排序号应连续");
});

Add("分类编辑支持新建、重命名、排序与删除", () =>
{
    var work = new ShortcutCategory { Name = "工作" };
    var game = new ShortcutCategory { Name = "游戏" };
    var data = new WorkbenchData { ShortcutCategories = new List<ShortcutCategory> { work, game } };
    data.Shortcuts.Add(new ShortcutItem { Name = "IDE", TargetPath = @"C:\ide.exe", CategoryId = work.Id, SortOrder = 0 });
    data.Shortcuts.Add(new ShortcutItem { Name = "Steam", TargetPath = @"C:\steam.exe", CategoryId = game.Id, SortOrder = 1 });
    data.Shortcuts.Add(new ShortcutItem { Name = "Epic", TargetPath = @"C:\epic.exe", CategoryId = game.Id, SortOrder = 2 });

    var result = ShortcutOrganizer.ApplyCategoryEdits(data, new[]
    {
        new CategoryEdit(null, " 设计 "),
        new CategoryEdit(work.Id, "开发"),
    });

    Assert(result.Success && result.MovedShortcutCount == 2, "删除分类应把其中的程序移到未分类");
    Assert(string.Join(",", data.ShortcutCategories.Select(c => c.Name)) == "设计,开发", "分类新建、排序或重命名结果不正确");
    Assert(data.ShortcutCategories[1].Id == work.Id, "重命名应保留原分类 ID");
    Assert(data.Shortcuts.Single(s => s.Name == "IDE").CategoryId == work.Id, "保留分类中的程序不应受影响");
    Assert(data.Shortcuts.Where(s => s.Name is "Steam" or "Epic").All(s => s.CategoryId is null), "被删除分类中的程序应变为未分类");
    Assert(string.Join(",", ShortcutOrganizer.GetItems(data, null).Select(s => s.Name)) == "Steam,Epic", "移到未分类后应保持原顺序");

    var snapshot = string.Join(",", data.ShortcutCategories.Select(c => c.Name));
    Assert(!ShortcutOrganizer.ApplyCategoryEdits(data, new[] { new CategoryEdit(null, "开发"), new CategoryEdit(work.Id, " 开发 ") }).Success, "重复名称应被拒绝");
    Assert(!ShortcutOrganizer.ApplyCategoryEdits(data, new[] { new CategoryEdit(null, "   ") }).Success, "空名称应被拒绝");
    Assert(!ShortcutOrganizer.ApplyCategoryEdits(data, new[] { new CategoryEdit(null, new string('长', ShortcutOrganizer.MaxCategoryNameLength + 1)) }).Success, "过长名称应被拒绝");
    Assert(!ShortcutOrganizer.ApplyCategoryEdits(data, new[] { new CategoryEdit(null, "未分类") }).Success, "保留名称应被拒绝");
    Assert(!ShortcutOrganizer.ApplyCategoryEdits(data, new[] { new CategoryEdit(Guid.NewGuid(), "未知") }).Success, "未知分类 ID 应被拒绝");
    Assert(string.Join(",", data.ShortcutCategories.Select(c => c.Name)) == snapshot, "校验失败时不应修改数据");
});

Add("分类数据规范化并可完整保存还原", () =>
{
    var dir = TestDir();
    try
    {
        var keep = new ShortcutCategory { Name = " 常用 " };
        var duplicate = new ShortcutCategory { Name = "常用" };
        var data = new WorkbenchData
        {
            ShortcutCategories = new List<ShortcutCategory>
            {
                keep,
                duplicate,
                new() { Name = "   " },
                new() { Name = new string('名', ShortcutOrganizer.MaxCategoryNameLength + 4) },
            },
            Shortcuts = new List<ShortcutItem>
            {
                new() { Name = "甲", TargetPath = @"C:\a.exe", CategoryId = duplicate.Id, SortOrder = 5 },
                new() { Name = "乙", TargetPath = @"C:\b.exe", CategoryId = Guid.NewGuid(), SortOrder = 1 },
                new() { Name = "丙", TargetPath = @"C:\c.exe", CategoryId = Guid.Empty, SortOrder = 3 },
            },
        };

        DataStore.Normalize(data);

        Assert(data.ShortcutCategories.Count == 2, "空白与重复分类应被移除");
        Assert(data.ShortcutCategories[0].Name == "常用", "分类名称应去除空白");
        Assert(data.ShortcutCategories[1].Name.Length == ShortcutOrganizer.MaxCategoryNameLength, "过长分类名应被截断");
        Assert(string.Join(",", data.Shortcuts.Select(s => s.Name)) == "乙,丙,甲", "应按排序号整理顺序");
        Assert(data.Shortcuts.Single(s => s.Name == "甲").CategoryId == keep.Id, "引用重复分类的程序应合并到同名分类");
        Assert(data.Shortcuts.Where(s => s.Name is "乙" or "丙").All(s => s.CategoryId is null), "无效分类引用应回到未分类");

        var store = new DataStore(dir);
        store.Save(data);
        var reloaded = store.Load();
        Assert(reloaded.ShortcutCategories.Select(c => (c.Id, c.Name)).SequenceEqual(data.ShortcutCategories.Select(c => (c.Id, c.Name))), "分类保存后应完整还原");
        Assert(reloaded.Shortcuts.Select(s => (s.Name, s.CategoryId, s.SortOrder)).SequenceEqual(data.Shortcuts.Select(s => (s.Name, s.CategoryId, s.SortOrder))), "快捷启动的分类与顺序应完整还原");
    }
    finally { DeleteDir(dir); }
});

Add("旧版设置缺少新字段时会使用默认卡片尺寸和后台托盘选项", () =>
{
    var dir = TestDir();
    try
    {
        Directory.CreateDirectory(dir);
        var store = new DataStore(dir);
        File.WriteAllText(store.DataFilePath, """
        {
          "schemaVersion": 1,
          "shortcuts": [],
          "settings": { "backgroundPreset": 1 }
        }
        """);

        var loaded = store.Load();
        Assert(Math.Abs(loaded.Settings.ShortcutCardScale - 1.0) < 0.0001, "缺少 shortcutCardScale 时应默认为 1.0");
        Assert(loaded.Settings.MinimizeToTrayOnClose, "缺少 minimizeToTrayOnClose 时应默认开启后台托盘");

        loaded.Settings.ShortcutCardScale = 0.2;
        DataStore.Normalize(loaded);
        Assert(Math.Abs(loaded.Settings.ShortcutCardScale - 0.75) < 0.0001, "过小卡片尺寸应夹紧到 0.75");
        Assert(loaded.Settings.AutoCheckUpdates, "缺少 autoCheckUpdates 时应默认开启自动检查更新");
        Assert(loaded.Settings.UpdateMirrorPrefix == string.Empty, "缺少 updateMirrorPrefix 时应默认为空");
    }
    finally { DeleteDir(dir); }
});

Add("更新版本号解析与 GitHub Release 解析正确", () =>
{
    Assert(AppUpdateCore.TryParseVersion("v1.2.3", out var v1) && v1 == new Version(1, 2, 3, 0), "应支持带 v 前缀的版本号");
    Assert(AppUpdateCore.TryParseVersion("V2.0", out var v2) && v2 == new Version(2, 0, 0, 0), "应支持两位版本号");
    Assert(AppUpdateCore.TryParseVersion("1.3.4-beta.1+meta", out var v3) && v3 == new Version(1, 3, 4, 0), "应忽略预发布与构建后缀");
    Assert(!AppUpdateCore.TryParseVersion("not-a-version", out _), "非法版本号应返回 false");
    Assert(AppUpdateCore.FormatVersionTag(new Version(1, 1, 0, 0)) == "v1.1.0", "版本标签格式化不正确");

    const string releaseJson = """
    {
      "tag_name": "v1.2.0",
      "name": "v1.2.0 更新",
      "body": "新增自动更新",
      "html_url": "https://github.com/ccChaShao/CharsiewWorkbench/releases/tag/v1.2.0",
      "draft": false,
      "prerelease": false,
      "assets": [
        { "name": "other.exe", "browser_download_url": "https://example.com/other.exe", "size": 100 },
        { "name": "CharsiewWorkbench-v1.2.0-win-x64.exe", "browser_download_url": "https://example.com/win-x64.exe", "size": 123456 }
      ]
    }
    """;

    var newer = AppUpdateCore.ParseLatestRelease(releaseJson, new Version(1, 0, 0));
    Assert(newer.HasUpdate, "1.2.0 应高于 1.0.0");
    Assert(newer.LatestRelease?.Asset?.Name == "CharsiewWorkbench-v1.2.0-win-x64.exe", "应优先选择 win-x64 exe 附件");
    Assert(newer.LatestRelease?.Asset?.SizeBytes == 123456, "附件大小解析不正确");

    var same = AppUpdateCore.ParseLatestRelease(releaseJson, new Version(1, 2, 0, 0));
    Assert(!same.HasUpdate, "相同版本不应提示更新");

    var older = AppUpdateCore.ParseLatestRelease(releaseJson, new Version(2, 0, 0));
    Assert(!older.HasUpdate, "低于当前版本不应提示更新");
});

Add("镜像前缀拼接、PE 文件头校验与自更新脚本生成正确", () =>
{
    const string raw = "https://github.com/ccChaShao/CharsiewWorkbench/releases/download/v1.2.0/app.exe";
    Assert(AppUpdateCore.ApplyMirrorPrefix(raw, "") == raw, "空镜像应保留原链接");
    Assert(AppUpdateCore.ApplyMirrorPrefix(raw, "https://ghproxy.net") == $"https://ghproxy.net/{raw}", "缺少斜杠时应自动补全");
    Assert(AppUpdateCore.ApplyMirrorPrefix(raw, "https://ghproxy.net/") == $"https://ghproxy.net/{raw}", "已有斜杠时不应重复拼接");
    Assert(AppUpdateCore.ApplyMirrorPrefix(raw, "invalid-url") == raw, "非法镜像地址应回退原链接");
    Assert(AppUpdateCore.IsValidMirrorPrefix("") && AppUpdateCore.IsValidMirrorPrefix("https://ghproxy.net/"), "合法镜像校验失败");
    Assert(!AppUpdateCore.IsValidMirrorPrefix("ftp://mirror.local/"), "非 HTTP/HTTPS 镜像应拒绝");

    Assert(AppUpdateCore.IsValidExecutableHeader([(byte)'M', (byte)'Z', 0x90]), "合法 PE 头应通过校验");
    Assert(!AppUpdateCore.IsValidExecutableHeader([(byte)'<', (byte)'!', (byte)'D']), "HTML 响应应被拒绝");

    var script = AppUpdateCore.BuildSelfUpdateScript(12345, @"D:\工具\叉烧工作台.exe", @"C:\temp\new%1.exe");
    Assert(script.Contains("chcp 65001 >nul"), "脚本应启用 UTF-8 以支持中文路径");
    Assert(script.Contains("OLDPID=12345"), "脚本应等待旧进程 PID");
    Assert(script.Contains(@"D:\工具\叉烧工作台.exe"), "脚本应包含目标中文 exe 路径");
    Assert(script.Contains(@"C:\temp\new%%1.exe"), "脚本应转义百分号");
    Assert(script.Contains("ping -n 2 127.0.0.1 >nul") && !script.Contains("timeout /t"), "后台等待应使用 ping 而非 timeout");
    Assert(script.Contains("del \"%~f0\""), "脚本完成后应自动清理自身");
});

Add("Release 重定向 URL 解析与无 API 兜底结果正确", () =>
{
    Assert(AppUpdateCore.TryExtractTagFromReleaseUrl("https://github.com/ccChaShao/CharsiewWorkbench/releases/tag/v1.2.3", out var t1) && t1 == "v1.2.3", "绝对重定向地址解析失败");
    Assert(AppUpdateCore.TryExtractTagFromReleaseUrl("/ccChaShao/CharsiewWorkbench/releases/tag/v1.2.3?ref=1", out var t2) && t2 == "v1.2.3", "相对重定向地址解析失败");
    Assert(!AppUpdateCore.TryExtractTagFromReleaseUrl("https://github.com/ccChaShao/CharsiewWorkbench/releases", out _), "无 tag 的地址不应匹配");
    Assert(!AppUpdateCore.TryExtractTagFromReleaseUrl("https://github.com/ccChaShao/CharsiewWorkbench/releases/tag/v1/extra", out _), "包含多余路径的地址不应匹配");

    var fallbackNewer = AppUpdateCore.BuildFallbackCheckResult("v1.2.0", new Version(1, 1, 0));
    Assert(fallbackNewer.HasUpdate, "兜底解析应识别更高版本");
    Assert(fallbackNewer.LatestRelease?.Asset?.Name == "CharsiewWorkbench-v1.2.0-win-x64.exe", "兜底附件文件名应与发版工作流一致");
    Assert(fallbackNewer.LatestRelease?.Asset?.DownloadUrl == "https://github.com/ccChaShao/CharsiewWorkbench/releases/download/v1.2.0/CharsiewWorkbench-v1.2.0-win-x64.exe", "兜底下载链接不正确");

    var fallbackSame = AppUpdateCore.BuildFallbackCheckResult("v1.1.0", new Version(1, 1, 0));
    Assert(!fallbackSame.HasUpdate, "相同版本不应提示更新");
});

Add("断点续传状态决策正确", () =>
{
    Assert(AppUpdateCore.ShouldResetPartialDownload(0, 1000), "空文件应重置");
    Assert(AppUpdateCore.ShouldResetPartialDownload(1001, 1000), "超出预期大小应重置");
    Assert(!AppUpdateCore.ShouldResetPartialDownload(500, 1000), "合法部分文件应保留");
    Assert(!AppUpdateCore.ShouldResetPartialDownload(500, 0), "未知总大小时应保留部分文件");

    var append = AppUpdateCore.ResolveDownloadResume(206, 500, 500, 500, 1000, 1000);
    Assert(append.Action == DownloadResumeAction.Append && append.StartOffset == 500 && append.TotalBytes == 1000, "匹配的 206 应追加下载");

    var fallback200 = AppUpdateCore.ResolveDownloadResume(200, 500, 1000, null, null, 1000);
    Assert(fallback200.Action == DownloadResumeAction.Restart && fallback200.StartOffset == 0 && fallback200.TotalBytes == 1000, "服务端返回 200 应从头覆盖下载");

    var mismatchRange = AppUpdateCore.ResolveDownloadResume(206, 500, 800, 200, 1000, 1000);
    Assert(mismatchRange.Action == DownloadResumeAction.Restart && mismatchRange.StartOffset == 0, "Range 起始偏移不匹配时应从头下载");

    var changedAsset = AppUpdateCore.ResolveDownloadResume(206, 500, 700, 500, 1200, 1000);
    Assert(changedAsset.Action == DownloadResumeAction.Restart && changedAsset.StartOffset == 0, "远端总大小与预期不一致时应从头下载");

    var complete416 = AppUpdateCore.ResolveDownloadResume(416, 1000, null, null, 1000, 1000);
    Assert(complete416.Action == DownloadResumeAction.AlreadyComplete, "416 且大小一致应直接校验完成");

    var stale416 = AppUpdateCore.ResolveDownloadResume(416, 1200, null, null, 1000, 1000);
    Assert(stale416.Action == DownloadResumeAction.Restart && stale416.StartOffset == 0, "416 且大小不一致应从头重试");
});

Add("全局快捷键解析、规范化与持久化正确", () =>
{
    Assert(GlobalHotkeyCore.TryParse("alt + ctrl + space", out var g1) && g1 is not null, "应支持乱序与大小写不敏感解析");
    Assert(g1!.DisplayText == "Ctrl+Alt+Space", "规范化顺序应为 Ctrl+Alt+Shift+Win+Key");
    Assert(g1.VirtualKey == 0x20, "Space 虚拟键码应为 0x20");
    Assert(g1.Win32Modifiers == (GlobalHotkeyCore.ModControl | GlobalHotkeyCore.ModAlt | GlobalHotkeyCore.ModNoRepeat), "Win32 修饰键位掩码不正确");

    Assert(GlobalHotkeyCore.TryParse("shift+win+k", out var g2) && g2!.DisplayText == "Shift+Win+K", "Win+Shift 组合解析失败");
    Assert(GlobalHotkeyCore.TryParse("f8", out var g3) && g3!.DisplayText == "F8", "功能键应允许单独绑定");
    Assert(GlobalHotkeyCore.TryParse("ctrl+spacebar", out var g4) && g4!.DisplayText == "Ctrl+Space", "Spacebar 别名应规范化");
    Assert(GlobalHotkeyCore.TryParse("alt+return", out var g5) && g5!.DisplayText == "Alt+Enter", "Return 别名应规范化");

    Assert(!GlobalHotkeyCore.TryParse("Space", out _), "无修饰键的 Space 不应允许");
    Assert(!GlobalHotkeyCore.TryParse("A", out _), "无修饰键的字母键不应允许");
    Assert(!GlobalHotkeyCore.TryParse("Ctrl+Alt", out _), "纯修饰键不应允许");
    Assert(!GlobalHotkeyCore.TryParse("", out _), "空字符串不应解析成功");
    Assert(!GlobalHotkeyCore.TryCreateFromVirtualKey(true, false, false, false, 0x11, out _, out _), "Ctrl 本身不能作为主键");

    Assert(GlobalHotkeyCore.Normalize("  invalid+key ") == string.Empty, "非法快捷键规范化应为空");
    Assert(GlobalHotkeyCore.Normalize("ALT+SHIFT+q") == "Alt+Shift+Q", "合法快捷键规范化失败");

    var dir = TestDir();
    try
    {
        var store = new DataStore(dir);
        var data = store.Load(new DateTime(2026, 12, 26));
        Assert(data.Settings.ToggleHotkey == GlobalHotkeyCore.DefaultHotkey, "默认快捷键应为 Ctrl+Alt+Space");

        data.Settings.ToggleHotkey = "win+shift+o";
        store.Save(data);
        var reloaded = store.Load();
        Assert(reloaded.Settings.ToggleHotkey == "Shift+Win+O", "快捷键保存后应规范化并完整还原");

        reloaded.Settings.ToggleHotkey = string.Empty;
        store.Save(reloaded);
        var disabled = store.Load();
        Assert(disabled.Settings.ToggleHotkey == string.Empty, "清空后的停用状态不应被默认值覆盖");
    }
    finally { DeleteDir(dir); }
});

Add("开机自启命令生成、路径解析与参数检测正确", () =>
{
    var exePath = @"D:\我的 工具\叉烧工作台.exe";
    var cmd = AutoStartHelper.BuildCommand(exePath);
    Assert(cmd == $"\"{Path.GetFullPath(exePath)}\" {AutoStartHelper.AutoStartArgument}", "命令应包含引号包裹路径与 --autostart 参数");
    Assert(AutoStartHelper.TryExtractExecutablePath(cmd, out var extracted) && extracted == Path.GetFullPath(exePath), "应能从带引号命令提取路径");
    Assert(AutoStartHelper.MatchesExecutable(cmd, exePath.ToUpperInvariant()), "路径匹配应忽略大小写");
    Assert(!AutoStartHelper.MatchesExecutable(cmd, @"D:\其他\叉烧工作台.exe"), "不同路径不应匹配");
    Assert(AutoStartHelper.TryExtractExecutablePath(@"C:\App\tool.exe --autostart", out var unquoted) && unquoted == @"C:\App\tool.exe", "无引号命令解析失败");
    Assert(!AutoStartHelper.TryExtractExecutablePath("\"C:\\broken.exe", out _), "未闭合引号应解析失败");
    Assert(AutoStartHelper.HasAutoStartArgument(new[] { "--foo", "--AUTOSTART" }), "应忽略大小写识别 --autostart 参数");
    Assert(!AutoStartHelper.HasAutoStartArgument(new[] { "--foo" }), "无自启参数应返回 false");
    Assert(!AutoStartHelper.HasAutoStartArgument(null), "空参数数组应返回 false");
});

Add("快捷启动支持按名称忽略大小写搜索", () =>
{
    var items = new List<ShortcutItem>
    {
        new() { Name = "VS Code", TargetPath = @"C:\Tools\code.exe", SortOrder = 0 },
        new() { Name = "微信办公版", TargetPath = @"C:\Tools\WeChat.exe", SortOrder = 1 },
        new() { Name = "Chrome 浏览器", TargetPath = @"C:\Tools\chrome.exe", SortOrder = 2 },
    };

    Assert(ShortcutOrganizer.FilterByName(items, "").Count == 3, "空搜索应返回全部");
    Assert(ShortcutOrganizer.FilterByName(items, "   ").Count == 3, "空白搜索应返回全部");
    Assert(string.Join(",", ShortcutOrganizer.FilterByName(items, "code").Select(i => i.Name)) == "VS Code", "英文子串应忽略大小写匹配");
    Assert(string.Join(",", ShortcutOrganizer.FilterByName(items, " 微信 ").Select(i => i.Name)) == "微信办公版", "中文搜索应去除首尾空白");
    Assert(ShortcutOrganizer.FilterByName(items, "WeChat").Count == 0, "按名称搜索不应匹配文件路径");
    Assert(ShortcutOrganizer.FilterByName(items, "不存在").Count == 0, "无匹配时应返回空列表");
});

var failed = 0;
foreach (var (name, body) in tests)
{
    try
    {
        body();
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL  {name}");
        Console.WriteLine($"      {ex.Message}");
    }
}

Console.WriteLine();
Console.WriteLine($"结果: {tests.Count - failed}/{tests.Count} 通过");
Environment.ExitCode = failed == 0 ? 0 : 1;
return;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string TestDir() => Path.Combine(Path.GetTempPath(), "charsiew-workbench-tests", Guid.NewGuid().ToString("N"));

static void DeleteDir(string dir)
{
    try
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }
    catch
    {
    }
}
