using System.Text.Json;

namespace Workbench.Core.Services;

public sealed record ReleaseAssetInfo(string Name, string DownloadUrl, long SizeBytes);

public sealed record AppReleaseInfo(
    string TagName,
    Version Version,
    string Title,
    string Body,
    string HtmlUrl,
    ReleaseAssetInfo? Asset,
    bool IsPrerelease);

public sealed record UpdateCheckResult(bool HasUpdate, Version CurrentVersion, AppReleaseInfo? LatestRelease);

public enum DownloadResumeAction
{
    Restart,
    Append,
    AlreadyComplete,
}

public sealed record DownloadResumeDecision(DownloadResumeAction Action, long StartOffset, long TotalBytes);

public static class AppUpdateCore
{
    public const string DefaultRepository = "ccChaShao/CharsiewWorkbench";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{DefaultRepository}/releases/latest";
    public const string LatestReleaseRedirectUrl = $"https://github.com/{DefaultRepository}/releases/latest";
    public const string ReleasesPageUrl = $"https://github.com/{DefaultRepository}/releases";
    public const string ReleaseTagBaseUrl = $"https://github.com/{DefaultRepository}/releases/tag";
    public const string ReleaseDownloadBaseUrl = $"https://github.com/{DefaultRepository}/releases/download";

    public static Version NormalizeVersion(Version version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return new Version(
            Math.Max(0, version.Major),
            Math.Max(0, version.Minor),
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));
    }

    public static string FormatVersionTag(Version version)
    {
        var normalized = NormalizeVersion(version);
        return normalized.Revision > 0
            ? $"v{normalized.Major}.{normalized.Minor}.{normalized.Build}.{normalized.Revision}"
            : $"v{normalized.Major}.{normalized.Minor}.{normalized.Build}";
    }

    public static bool TryExtractTagFromReleaseUrl(string? url, out string tag)
    {
        tag = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        var text = url.Trim();
        var queryIndex = text.IndexOfAny(['?', '#']);
        if (queryIndex >= 0)
        {
            text = text[..queryIndex];
        }

        const string marker = "/releases/tag/";
        var markerIndex = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0)
        {
            return false;
        }

        var rawTag = text[(markerIndex + marker.Length)..].Trim('/');
        if (string.IsNullOrWhiteSpace(rawTag) || rawTag.Contains('/'))
        {
            return false;
        }

        tag = Uri.UnescapeDataString(rawTag);
        return true;
    }

    public static ReleaseAssetInfo BuildExpectedAsset(string tag, long sizeBytes = 0)
    {
        var fileName = $"CharsiewWorkbench-{tag}-win-x64.exe";
        var url = $"{ReleaseDownloadBaseUrl}/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(fileName)}";
        return new ReleaseAssetInfo(fileName, url, Math.Max(0, sizeBytes));
    }

    public static UpdateCheckResult BuildFallbackCheckResult(string tag, Version currentVersion, long assetSizeBytes = 0)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        if (!TryParseVersion(tag, out var releaseVersion))
        {
            return new UpdateCheckResult(false, normalizedCurrent, null);
        }

        var htmlUrl = $"{ReleaseTagBaseUrl}/{Uri.EscapeDataString(tag)}";
        var asset = BuildExpectedAsset(tag, assetSizeBytes);
        var info = new AppReleaseInfo(tag, releaseVersion, $"{tag} 叉烧工作台", string.Empty, htmlUrl, asset, IsPrerelease: false);
        return new UpdateCheckResult(releaseVersion > normalizedCurrent, normalizedCurrent, info);
    }

    public static bool TryParseVersion(string? raw, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        var metaIndex = text.IndexOfAny(['-', '+']);
        if (metaIndex >= 0)
        {
            text = text[..metaIndex];
        }

        if (!Version.TryParse(text, out var parsed) || parsed is null)
        {
            return false;
        }

        version = NormalizeVersion(parsed);
        return true;
    }

    public static UpdateCheckResult ParseLatestRelease(string json, Version currentVersion)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object)
        {
            return new UpdateCheckResult(false, normalizedCurrent, null);
        }

        if (root.TryGetProperty("draft", out var draftProp) && draftProp.ValueKind == JsonValueKind.True)
        {
            return new UpdateCheckResult(false, normalizedCurrent, null);
        }

        var tagName = GetString(root, "tag_name");
        if (!TryParseVersion(tagName, out var releaseVersion))
        {
            return new UpdateCheckResult(false, normalizedCurrent, null);
        }

        var isPrerelease = root.TryGetProperty("prerelease", out var preProp) && preProp.ValueKind == JsonValueKind.True;
        var title = GetString(root, "name");
        if (string.IsNullOrWhiteSpace(title))
        {
            title = tagName;
        }

        var body = GetString(root, "body");
        var htmlUrl = GetString(root, "html_url");
        if (string.IsNullOrWhiteSpace(htmlUrl))
        {
            htmlUrl = ReleasesPageUrl;
        }

        ReleaseAssetInfo? asset = null;
        if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
        {
            asset = SelectExecutableAsset(assetsProp);
        }

        var info = new AppReleaseInfo(tagName, releaseVersion, title, body, htmlUrl, asset, isPrerelease);
        var hasUpdate = !isPrerelease && releaseVersion > normalizedCurrent;
        return new UpdateCheckResult(hasUpdate, normalizedCurrent, info);
    }

    public static string ApplyMirrorPrefix(string url, string? mirrorPrefix)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var prefix = mirrorPrefix?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(prefix))
        {
            return url;
        }

        if (!Uri.TryCreate(prefix, UriKind.Absolute, out var prefixUri)
            || (prefixUri.Scheme != Uri.UriSchemeHttp && prefixUri.Scheme != Uri.UriSchemeHttps))
        {
            return url;
        }

        return prefix.EndsWith('/') ? prefix + url : prefix + "/" + url;
    }

    public static bool IsValidMirrorPrefix(string? mirrorPrefix)
    {
        var prefix = mirrorPrefix?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(prefix))
        {
            return true;
        }

        return Uri.TryCreate(prefix, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static bool IsValidExecutableHeader(ReadOnlySpan<byte> header)
    {
        return header.Length >= 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
    }

    public static bool ShouldResetPartialDownload(long existingBytes, long expectedSizeBytes)
    {
        return existingBytes <= 0 || (expectedSizeBytes > 0 && existingBytes > expectedSizeBytes);
    }

    public static DownloadResumeDecision ResolveDownloadResume(
        int statusCode,
        long existingBytes,
        long? contentLength,
        long? contentRangeFrom,
        long? contentRangeTotal,
        long expectedSizeBytes)
    {
        var normalizedExpected = Math.Max(0, expectedSizeBytes);
        if (statusCode == 206)
        {
            if (existingBytes > 0 && contentRangeFrom == existingBytes)
            {
                var total = contentRangeTotal
                    ?? (contentLength.HasValue ? existingBytes + contentLength.Value : 0);
                if (total <= 0)
                {
                    total = normalizedExpected;
                }

                if (normalizedExpected > 0 && total > 0 && total != normalizedExpected)
                {
                    return new DownloadResumeDecision(DownloadResumeAction.Restart, 0, normalizedExpected);
                }

                return new DownloadResumeDecision(DownloadResumeAction.Append, existingBytes, total);
            }

            return new DownloadResumeDecision(
                DownloadResumeAction.Restart,
                0,
                contentLength ?? normalizedExpected);
        }

        if (statusCode == 416)
        {
            var matchesExpected = normalizedExpected > 0 && existingBytes == normalizedExpected;
            var matchesRangeTotal = contentRangeTotal.HasValue && existingBytes == contentRangeTotal.Value;
            if (existingBytes > 0 && (matchesExpected || matchesRangeTotal))
            {
                return new DownloadResumeDecision(DownloadResumeAction.AlreadyComplete, existingBytes, existingBytes);
            }

            return new DownloadResumeDecision(DownloadResumeAction.Restart, 0, normalizedExpected);
        }

        return new DownloadResumeDecision(
            DownloadResumeAction.Restart,
            0,
            contentLength ?? normalizedExpected);
    }

    public static string BuildSelfUpdateScript(int currentPid, string currentExePath, string downloadedExePath)
    {
        var escapedTarget = EscapeBatchValue(Path.GetFullPath(currentExePath));
        var escapedNew = EscapeBatchValue(Path.GetFullPath(downloadedExePath));
        var escapedBackup = EscapeBatchValue(Path.GetFullPath(currentExePath) + ".bak");

        var lines = new[]
        {
            "@echo off",
            "chcp 65001 >nul",
            "setlocal",
            $"set \"TARGET={escapedTarget}\"",
            $"set \"NEWFILE={escapedNew}\"",
            $"set \"BACKUP={escapedBackup}\"",
            $"set \"OLDPID={currentPid}\"",
            "set /a WAIT_COUNT=0",
            ":wait_exit",
            "tasklist /FI \"PID eq %OLDPID%\" 2>nul | find \"%OLDPID%\" >nul",
            "if not errorlevel 1 (",
            "    set /a WAIT_COUNT+=1",
            "    if %WAIT_COUNT% GEQ 30 goto do_replace",
            "    ping -n 2 127.0.0.1 >nul",
            "    goto wait_exit",
            ")",
            ":do_replace",
            "if not exist \"%NEWFILE%\" goto cleanup",
            "copy /y \"%TARGET%\" \"%BACKUP%\" >nul 2>&1",
            "set /a COPY_COUNT=0",
            ":retry_copy",
            "copy /y \"%NEWFILE%\" \"%TARGET%\" >nul 2>&1",
            "if errorlevel 1 (",
            "    set /a COPY_COUNT+=1",
            "    if %COPY_COUNT% GEQ 15 goto restore_backup",
            "    ping -n 2 127.0.0.1 >nul",
            "    goto retry_copy",
            ")",
            "del /f /q \"%BACKUP%\" >nul 2>&1",
            "del /f /q \"%NEWFILE%\" >nul 2>&1",
            "start \"\" \"%TARGET%\"",
            "goto cleanup",
            ":restore_backup",
            "if exist \"%BACKUP%\" copy /y \"%BACKUP%\" \"%TARGET%\" >nul 2>&1",
            "del /f /q \"%BACKUP%\" >nul 2>&1",
            "start \"\" \"%TARGET%\"",
            ":cleanup",
            "(goto) 2>nul & del \"%~f0\"",
        };

        return string.Join("\r\n", lines) + "\r\n";
    }

    private static ReleaseAssetInfo? SelectExecutableAsset(JsonElement assets)
    {
        ReleaseAssetInfo? preferred = null;
        ReleaseAssetInfo? fallback = null;

        foreach (var item in assets.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = GetString(item, "name");
            var url = GetString(item, "browser_download_url");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var size = item.TryGetProperty("size", out var sizeProp) && sizeProp.TryGetInt64(out var parsedSize)
                ? Math.Max(0, parsedSize)
                : 0;
            var info = new ReleaseAssetInfo(name, url, size);

            if (name.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
            {
                preferred = info;
                break;
            }

            fallback ??= info;
        }

        return preferred ?? fallback;
    }

    private static string GetString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string EscapeBatchValue(string value)
    {
        return value.Replace("%", "%%");
    }
}
