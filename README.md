# 叉烧工作台

一个 Windows 桌面个人工作台，使用 .NET 8 + WPF 开发。

## 直接使用

运行 `dist\叉烧工作台.exe`，无需安装 .NET 运行时。

## 功能

- 快捷启动：把 `.exe`、`.lnk`、`.bat`、`.cmd` 等程序或文件夹直接拖进来即可自动添加（支持一次拖入多个），也可手动添加并自定义名称、图标、启动参数与分类；支持按自定义分类筛选与管理，按住卡片拖动可调整排序或跨分类移动（也可拖到分类标签上快速归类）；支持在设置中自由调整卡片尺寸；点击卡片即可启动
- 便笺：新建、编辑、删除、置顶、切换配色，自动保存
- 待办清单：添加、完成、删除、筛选、清除已完成，并显示完成进度
- 工作倒计时：15 / 25 / 45 / 60 分钟专注计时，以及重要节点目标倒计时
- 外观与设置：6 套渐变背景、本地图片背景、暗化遮罩与模糊调节、快捷卡片尺寸缩放，以及关闭窗口时保持在后台（系统托盘驻留与单实例唤出）

## 数据位置

所有数据保存在 `%LOCALAPPDATA%\CharsiewWorkbench\data.json`，自定义图标与背景图保存在同目录的 `assets` 文件夹中。

## 重新构建

```powershell
dotnet run --project tests\Workbench.Tests\Workbench.Tests.csproj -c Release
dotnet publish src\Workbench.App\Workbench.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -o dist
```
