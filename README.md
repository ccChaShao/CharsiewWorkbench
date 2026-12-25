# 叉烧工作台

一个轻量、顺手的 Windows 桌面个人工作台，使用 .NET 8 + WPF 开发，集成了快捷启动、便笺、待办清单、工作倒计时与个性化背景。

## 下载与运行

- **推荐下载（免安装单文件）**：前往 [GitHub Releases](https://github.com/ccChaShao/CharsiewWorkbench/releases/latest) 下载最新版本，或直接下载 [v1.0.0 (`叉烧工作台.exe`)](https://github.com/ccChaShao/CharsiewWorkbench/releases/download/v1.0.0/CharsiewWorkbench-v1.0.0-win-x64.exe)。
- **运行环境**：Windows 10 / 11 (x64)，内置 .NET 8 运行时，下载后双击即可运行，无需额外安装依赖。
- 本地自行打包时，产物位于 `dist\叉烧工作台.exe`。

## 功能与使用说明

### 1. 快捷启动
- **拖放添加**：直接把 `.exe`、`.lnk`、`.bat`、`.cmd` 等程序或文件夹拖入窗口即可自动添加（支持一次拖入多个）；拖到顶部的某个分类标签上会直接归入该分类。
- **手动添加与自定义**：点击右上角「＋ 添加快捷启动」或卡片右下角编辑按钮，可自定义名称、图标、启动参数与所属分类。
- **分类管理**：点击「管理分类」可新建、重命名、调整顺序或删除分类（删除分类后，原分类下的程序会自动回到「未分类」）；点击顶部分类标签可快速筛选。
- **拖动排序与归类**：按住卡片拖动可在分类内调整位置，也可以直接跨分类拖动，或拖到顶部分类标签 /「未分类」标签上快速归类。
- **启动程序**：单击卡片即可启动；`.bat` / `.cmd` 脚本会自动以脚本所在目录作为工作目录并在控制台窗口中运行。

### 2. 便笺
- 支持新建、编辑、删除、置顶与 6 种便笺配色，输入内容实时自动保存。

### 3. 待办清单
- 支持快速添加待办、勾选完成、按状态筛选、查看完成进度条以及一键清除已完成项。

### 4. 工作倒计时
- **专注计时**：内置 15 / 25 / 45 / 60 分钟专注倒计时，支持开始、暂停与重置。
- **节点倒计时**：可添加重要目标日期与时间，实时显示剩余天/时/分/秒与进度；程序在后台驻留时，到点也会通过系统托盘弹出提醒。

### 5. 外观与后台设置
- **背景更换**：提供 6 套内置渐变主题，并支持导入本地图片作为背景，可自由调节暗化遮罩与高斯模糊。
- **快捷卡片尺寸**：在「外观与设置 → 快捷启动与后台」中可选择预设（迷你 / 紧凑 / 标准 / 宽松）或拖动滑块在 `75% ~ 125%` 之间实时调节卡片大小。
- **后台驻留（系统托盘）**：默认开启「关闭窗口时保持在后台运行」。点击右上角关闭按钮后程序会隐藏到系统托盘；左键点击托盘图标或再次双击 exe 可立即唤出主窗口（单实例防重复打开）；右键托盘图标可切换窗口置顶或彻底退出程序。

### 常用操作
- `Ctrl + 1` ~ `Ctrl + 5`：快速切换左侧 5 个功能页
- 右上角图钉按钮：切换窗口置顶
- 拖动顶部标题栏：移动窗口；双击标题栏：最大化 / 还原

## 数据位置

所有配置与内容均自动保存在本机，不依赖云端：
- 数据文件：`%LOCALAPPDATA%\CharsiewWorkbench\data.json`
- 自定义图标与背景图：`%LOCALAPPDATA%\CharsiewWorkbench\assets\`

也可在「外观与设置」页面点击「打开数据文件夹」快速定位。

## 从源码构建

前置要求：[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows）。

```powershell
# 运行单元测试
dotnet run --project tests\Workbench.Tests\Workbench.Tests.csproj -c Release

# 发布单文件独立 exe 到 dist\叉烧工作台.exe
dotnet publish src\Workbench.App\Workbench.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o dist
```
