namespace Workbench.Core.Services;

public static class AutoStartHelper
{
    public const string AutoStartArgument = "--autostart";

    public static string BuildCommand(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new ArgumentException("可执行文件路径不能为空。", nameof(executablePath));
        }

        var fullPath = Path.GetFullPath(executablePath.Trim().Trim('"'));
        return $"\"{fullPath}\" {AutoStartArgument}";
    }

    public static bool TryExtractExecutablePath(string? command, out string executablePath)
    {
        executablePath = string.Empty;
        if (string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        var trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote <= 1)
            {
                return false;
            }

            executablePath = trimmed[1..endQuote];
            return !string.IsNullOrWhiteSpace(executablePath);
        }

        var spaceIndex = trimmed.IndexOf(' ');
        executablePath = spaceIndex < 0 ? trimmed : trimmed[..spaceIndex];
        return !string.IsNullOrWhiteSpace(executablePath);
    }

    public static bool MatchesExecutable(string? command, string? currentExecutablePath)
    {
        if (string.IsNullOrWhiteSpace(currentExecutablePath)
            || !TryExtractExecutablePath(command, out var registeredPath))
        {
            return false;
        }

        try
        {
            return string.Equals(
                Path.GetFullPath(registeredPath),
                Path.GetFullPath(currentExecutablePath),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(registeredPath, currentExecutablePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool HasAutoStartArgument(IEnumerable<string>? args)
    {
        if (args is null)
        {
            return false;
        }

        return args.Any(arg => string.Equals(arg?.Trim(), AutoStartArgument, StringComparison.OrdinalIgnoreCase));
    }
}
