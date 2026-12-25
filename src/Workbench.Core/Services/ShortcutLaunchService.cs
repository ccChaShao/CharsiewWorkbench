using System.Diagnostics;

namespace Workbench.Core.Services;

public static class ShortcutLaunchService
{
    private static readonly string[] SupportedDropExtensions =
    {
        ".exe", ".lnk", ".bat", ".cmd", ".url", ".msc", ".ps1", ".com", ".appref-ms",
    };

    public static bool IsSupportedDropTarget(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (Directory.Exists(path))
        {
            return true;
        }

        if (!File.Exists(path))
        {
            return false;
        }

        return SupportedDropExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    public static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.Trim().Trim('"');
        try
        {
            return Path.GetFullPath(trimmed);
        }
        catch
        {
            return trimmed;
        }
    }

    public static string GetDefaultShortcutName(string path)
    {
        var normalized = NormalizePath(path);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return "未命名程序";
        }

        var trimmed = Path.TrimEndingDirectorySeparator(normalized);
        var name = Path.GetFileNameWithoutExtension(trimmed);
        return string.IsNullOrWhiteSpace(name) ? Path.GetFileName(trimmed) : name;
    }

    public static ProcessStartInfo CreateStartInfo(string targetPath, string? arguments)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ArgumentException("目标路径不能为空。", nameof(targetPath));
        }

        var fullPath = NormalizePath(targetPath);
        var argumentLine = (arguments ?? string.Empty).Trim();
        var workingDirectory = GetWorkingDirectory(fullPath);
        var extension = Path.GetExtension(fullPath).ToLowerInvariant();

        if (extension is ".bat" or ".cmd")
        {
            var command = $"\"{fullPath}\"";
            if (argumentLine.Length > 0)
            {
                command += " " + argumentLine;
            }

            var comSpec = Environment.GetEnvironmentVariable("ComSpec");
            return new ProcessStartInfo
            {
                FileName = string.IsNullOrWhiteSpace(comSpec) ? "cmd.exe" : comSpec,
                Arguments = $"/d /s /c \"{command}\"",
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = false,
            };
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = fullPath,
            UseShellExecute = true,
        };

        if (argumentLine.Length > 0)
        {
            startInfo.Arguments = argumentLine;
        }

        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        return startInfo;
    }

    private static string GetWorkingDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            return path;
        }

        return Path.GetDirectoryName(path) ?? string.Empty;
    }
}
