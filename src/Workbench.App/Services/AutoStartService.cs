using System.IO;
using System.Security;
using Microsoft.Win32;
using Workbench.Core.Services;

namespace Workbench.App.Services;

public static class AutoStartService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CharsiewWorkbench";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var command = key?.GetValue(ValueName) as string;
            return AutoStartHelper.MatchesExecutable(command, Environment.ProcessPath);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, out string error)
    {
        error = string.Empty;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "无法打开当前用户的启动项注册表。";
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }

            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                error = "无法获取当前程序路径。";
                return false;
            }

            key.SetValue(ValueName, AutoStartHelper.BuildCommand(exePath), RegistryValueKind.String);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            error = $"写入开机自启设置失败：{ex.Message}";
            return false;
        }
    }
}
