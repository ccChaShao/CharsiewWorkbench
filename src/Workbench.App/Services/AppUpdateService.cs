using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using Workbench.Core.Services;

namespace Workbench.App.Services;

public sealed record UpdateDownloadProgress(long BytesReceived, long TotalBytes)
{
    public double Percentage => TotalBytes > 0 ? Math.Clamp(BytesReceived * 100.0 / TotalBytes, 0, 100) : 0;
}

public sealed class AppUpdateService
{
    private static readonly HttpClient HttpClient = CreateHttpClient();
    private static readonly HttpClient NoRedirectClient = CreateNoRedirectClient();
    private readonly string _updatesDirectory;

    public AppUpdateService(string dataDirectory)
    {
        _updatesDirectory = Path.Combine(Path.GetFullPath(dataDirectory), "updates");
    }

    public Version CurrentVersion { get; } = ReadCurrentVersion();
    public string CurrentVersionText => AppUpdateCore.FormatVersionTag(CurrentVersion);

    public static string? GetCurrentExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
        {
            return null;
        }

        var fileName = Path.GetFileName(processPath);
        if (fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processPath : null;
    }

    public static bool CanReplaceExecutable(string? exePath, out string reason)
    {
        if (string.IsNullOrWhiteSpace(exePath))
        {
            reason = "当前运行方式不支持自动替换，请点击「打开 Releases」手动下载。";
            return false;
        }

        var dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            reason = "无法定位程序所在目录，请手动下载替换。";
            return false;
        }

        var probePath = Path.Combine(dir, $".charsiew-write-test-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(probePath, string.Empty);
            File.Delete(probePath);
            reason = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            reason = "当前目录没有写入权限（例如 Program Files），请手动下载替换。";
            return false;
        }
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        string? redirectTag = null;
        try
        {
            redirectTag = await TryGetLatestTagViaRedirectAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
        }

        if (!string.IsNullOrWhiteSpace(redirectTag) && AppUpdateCore.TryParseVersion(redirectTag, out var latestVersion))
        {
            if (latestVersion <= CurrentVersion)
            {
                var upToDate = AppUpdateCore.BuildFallbackCheckResult(redirectTag, CurrentVersion);
                return upToDate;
            }

            try
            {
                using var apiCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                apiCts.CancelAfter(TimeSpan.FromSeconds(6));
                var enriched = await CheckViaGitHubApiAsync(apiCts.Token);
                if (enriched.LatestRelease is not null)
                {
                    return enriched;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
            }

            return AppUpdateCore.BuildFallbackCheckResult(redirectTag, CurrentVersion);
        }

        return await CheckViaGitHubApiAsync(cancellationToken);
    }

    private async Task<string?> TryGetLatestTagViaRedirectAsync(CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        using var request = new HttpRequestMessage(HttpMethod.Get, AppUpdateCore.LatestReleaseRedirectUrl);
        using var response = await NoRedirectClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);

        var location = response.Headers.Location?.OriginalString;
        if (AppUpdateCore.TryExtractTagFromReleaseUrl(location, out var tag))
        {
            return tag;
        }

        var finalUri = response.RequestMessage?.RequestUri?.OriginalString;
        return AppUpdateCore.TryExtractTagFromReleaseUrl(finalUri, out tag) ? tag : null;
    }

    private async Task<UpdateCheckResult> CheckViaGitHubApiAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AppUpdateCore.LatestReleaseApiUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            if ((int)response.StatusCode == 403)
            {
                throw new InvalidOperationException("GitHub API 请求受限（HTTP 403），请稍后再试或点击「打开 Releases」");
            }

            throw new InvalidOperationException($"检查更新失败（HTTP {(int)response.StatusCode}）");
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return AppUpdateCore.ParseLatestRelease(json, CurrentVersion);
    }

    public async Task<string> DownloadAssetAsync(
        ReleaseAssetInfo asset,
        string? mirrorPrefix,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);
        Directory.CreateDirectory(_updatesDirectory);

        var safeName = SanitizeFileName(asset.Name);
        if (!safeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            safeName += ".exe";
        }

        var tempPath = Path.Combine(_updatesDirectory, safeName + ".download");
        var finalPath = Path.Combine(_updatesDirectory, safeName);
        TryDelete(tempPath);
        TryDelete(finalPath);

        var downloadUrl = AppUpdateCore.ApplyMirrorPrefix(asset.DownloadUrl, mirrorPrefix);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
            using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? asset.SizeBytes;
            await using (var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var targetStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long received = 0;
                var lastReportTick = Environment.TickCount64;
                int bytesRead;
                while ((bytesRead = await sourceStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await targetStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    received += bytesRead;
                    var now = Environment.TickCount64;
                    if (now - lastReportTick >= 80 || (totalBytes > 0 && received >= totalBytes))
                    {
                        lastReportTick = now;
                        progress?.Report(new UpdateDownloadProgress(received, totalBytes));
                    }
                }

                progress?.Report(new UpdateDownloadProgress(received, totalBytes > 0 ? totalBytes : received));
            }

            var fileInfo = new FileInfo(tempPath);
            if (asset.SizeBytes > 0 && fileInfo.Length != asset.SizeBytes)
            {
                throw new InvalidOperationException("下载文件大小校验不一致，请重试或换用镜像地址。");
            }

            var header = new byte[2];
            await using (var checkStream = File.OpenRead(tempPath))
            {
                var read = await checkStream.ReadAsync(header, cancellationToken);
                if (!AppUpdateCore.IsValidExecutableHeader(header.AsSpan(0, read)))
                {
                    throw new InvalidOperationException("下载内容不是有效的 Windows 程序，可能镜像地址异常。");
                }
            }

            File.Move(tempPath, finalPath, overwrite: true);
            return finalPath;
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public void LaunchUpdaterAndRestart(string currentExePath, string downloadedExePath)
    {
        Directory.CreateDirectory(_updatesDirectory);
        var scriptPath = Path.Combine(_updatesDirectory, "apply-update.cmd");
        var scriptContent = AppUpdateCore.BuildSelfUpdateScript(Environment.ProcessId, currentExePath, downloadedExePath);
        File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /c \"{scriptPath}\"",
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }

    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true,
        });
    }

    private static Version ReadCurrentVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return AppUpdateCore.NormalizeVersion(version ?? new Version(1, 0, 0, 0));
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(15),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"CharsiewWorkbench/{ReadCurrentVersion()}");
        return client;
    }

    private static HttpClient CreateNoRedirectClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(20),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"CharsiewWorkbench/{ReadCurrentVersion()}");
        return client;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            builder.Append(invalid.Contains(ch) ? '_' : ch);
        }

        return builder.Length > 0 ? builder.ToString() : "update.exe";
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }
}
