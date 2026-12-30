using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers;

public sealed record RecoveryComponentStatus(bool IsReady, bool HasComponent, bool HasJava, string Detail);

/// <summary>Explicit repair of the pinned recovery component. Processing never downloads tools.</summary>
public sealed class ToolsDownloader : IDisposable
{
    public const string UnluacVersion = "1.2.3.569 (2025-12-23)";
    public const string UnluacSha256 = "98be0fa84ac73ca66dce2842a2e4512226f4c611b6500dc96415571fc5538fcc";
    public const string UnluacUrl = "https://downloads.sourceforge.net/project/unluac/Unstable/unluac_2025_12_23.jar";
    private const long MaximumComponentBytes = 4 * 1024 * 1024;
    private static readonly SemaphoreSlim InstallGate = new(1, 1);
    private readonly string _toolsDirectory;
    private readonly bool _useSharedLocations;
    private readonly HttpClient _httpClient;

    public event Action<string>? OnLogMessage;
    public event Action<string, double>? OnDownloadProgress;

    public ToolsDownloader(string? toolsDirectory = null, HttpMessageHandler? httpHandler = null)
    {
        _toolsDirectory = Path.GetFullPath(toolsDirectory ?? ToolPaths.UserToolsDirectory);
        _useSharedLocations = toolsDirectory == null;
        _httpClient = httpHandler == null ? new HttpClient() : new HttpClient(httpHandler);
        _httpClient.Timeout = TimeSpan.FromMinutes(2);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("KyroBytesLuaTools/1.0");
    }

    public static bool IsValidRecoveryComponent(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length == 0 || file.Length > MaximumComponentBytes) return false;
            string hash = Convert.ToHexString(SHA256.HashData(file));
            if (!hash.Equals(UnluacSha256, StringComparison.OrdinalIgnoreCase)) return false;
            file.Position = 0;
            using var archive = new ZipArchive(file, ZipArchiveMode.Read);
            if (archive.GetEntry("unluac/Main.class") == null) return false;
            var manifest = archive.GetEntry("META-INF/MANIFEST.MF");
            if (manifest == null || manifest.Length > 4096) return false;
            using var reader = new StreamReader(manifest.Open());
            return reader.ReadToEnd().Contains("Main-Class: unluac.Main", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return false; }
    }

    public static string? FindRecoveryComponent()
    {
        foreach (string directory in new[] { ToolPaths.BundledToolsDirectory, ToolPaths.UserToolsDirectory })
        {
            string candidate = Path.Combine(directory, "unluac.jar");
            if (IsValidRecoveryComponent(candidate)) return candidate;
        }
        return null;
    }

    public static async Task<RecoveryComponentStatus> CheckRecoveryStatusAsync(CancellationToken token = default)
    {
        string? jar = FindRecoveryComponent();
        try
        {
            string? java = ToolPaths.FindJava();
            if (jar == null) return new(false, false, java != null, "The recovery helper is missing or damaged. Repair downloads the verified component to your user profile.");
            if (java == null) return new(false, true, false, "The Java runtime is missing. Restore the complete application package or install Java 8 or newer.");
            await VerifyRuntimeAsync(java, jar, token).ConfigureAwait(false);
            return new(true, true, true, "Lua 5.1–5.4 recovery is available offline. Original comments cannot be recovered from bytecode.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new(false, jar != null, false, "The recovery runtime could not start. Restore the complete package. " + ex.Message);
        }
    }

    public async Task EnsureToolsExistAsync(CancellationToken token = default)
    {
        await InstallGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string? existing = _useSharedLocations ? FindRecoveryComponent() : null;
            string ownTarget = Path.Combine(_toolsDirectory, "unluac.jar");
            if (existing == null && IsValidRecoveryComponent(ownTarget)) existing = ownTarget;
            if (existing == null)
            {
                Directory.CreateDirectory(_toolsDirectory);
                await DownloadComponentAsync(ownTarget, token).ConfigureAwait(false);
                existing = ownTarget;
            }
            string java = ToolPaths.FindJava() ?? throw new IOException("Java is missing. Restore the complete application package (including LuaTools/java) or install Java 8 or newer.");
            await VerifyRuntimeAsync(java, existing, token).ConfigureAwait(false);
            OnLogMessage?.Invoke("[ok] recovery helper and Java runtime verified");
        }
        finally { InstallGate.Release(); }
    }

    private async Task DownloadComponentAsync(string outputPath, CancellationToken token)
    {
        string temporaryPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".download";
        try
        {
            OnLogMessage?.Invoke("[download] unluac.jar");
            using var response = await _httpClient.GetAsync(UnluacUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                throw new IOException("The component server redirected to an insecure address.");
            long? totalBytes = response.Content.Headers.ContentLength;
            if (totalBytes > MaximumComponentBytes) throw new IOException("The component download is larger than expected.");
            await using (var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var target = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int count;
                while ((count = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    received += count;
                    if (received > MaximumComponentBytes) throw new IOException("The component download is larger than expected.");
                    await target.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    if (totalBytes > 0) OnDownloadProgress?.Invoke("unluac.jar", Math.Min(99, (double)received / totalBytes.Value * 100));
                }
                await target.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            if (!IsValidRecoveryComponent(temporaryPath))
                throw new InvalidDataException("The recovery component failed its SHA-256 integrity check. Nothing was installed.");
            File.Move(temporaryPath, outputPath, true);
            OnDownloadProgress?.Invoke("unluac.jar", 100);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task VerifyRuntimeAsync(string java, string jar, CancellationToken token)
    {
        string work = ToolPaths.CreateToolWorkDirectory();
        try
        {
            File.Copy(jar, Path.Combine(work, "unluac.jar"));
            var result = await ProcessRunner.RunAsync(java, new[] { "-jar", "unluac.jar", "--help" },
                timeout: TimeSpan.FromSeconds(10), cancellationToken: token, workingDirectory: work).ConfigureAwait(false);
            if (result.ExitCode != 0 || !(result.StandardOutput + result.StandardError).Contains("unluac v1.2.3.569", StringComparison.Ordinal))
                throw new IOException("The bundled Java runtime did not pass its startup check.");
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
