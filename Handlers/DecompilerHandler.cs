using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers;

/// <summary>Processes recovery batches and writes only source that passed the recovery engine.</summary>
public sealed class DecompilerHandler
{
    public event Action<string>? OnLogMessage;
    public event Action<FileProcessingResult>? OnFileCompleted;
    private readonly LuaDecompilerEngine engine = new();

    public DecompilerHandler() => engine.OnLogMessage += message => OnLogMessage?.Invoke(message);

    public async Task<BatchResult> DecompileFilesAsync(IReadOnlyList<string> filePaths, DecompilationOptions options,
        string? outputDirectory = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        ArgumentNullException.ThrowIfNull(options);
        var batchOptions = new DecompilationOptions
        { OutputFormat = options.OutputFormat, PreserveComments = options.PreserveComments, RestoreVariableNames = options.RestoreVariableNames };
        string[] inputs = filePaths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string outputRoot = outputDirectory ?? OutputPaths.GetDefaultOutputDirectory("KyroBytesDecompilerOutput");
        if (inputs.Length == 0) return new BatchResult(Array.Empty<FileProcessingResult>(), outputRoot, false) { TotalCount = 0 };
        if (cancellationToken.IsCancellationRequested)
            return new BatchResult(Array.Empty<FileProcessingResult>(), outputRoot, true) { TotalCount = inputs.Length };
        string sessionDirectory = OutputPaths.CreateSessionDirectory(outputRoot);
        var completed = new List<FileProcessingResult>();
        bool cancelled = false;
        OnLogMessage?.Invoke($"[info] files  : {inputs.Length}");
        OnLogMessage?.Invoke($"[info] output : {sessionDirectory}");
        OnLogMessage?.Invoke("[info] Recovery reconstructs source; original comments and stripped names cannot be restored.");
        foreach (string input in inputs)
        {
            if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
            FileProcessingResult item;
            OnLogMessage?.Invoke($"[file] {Path.GetFileName(input)}");
            try
            {
                DecompilationResult recovery = await engine.DecompileAsync(input, batchOptions, cancellationToken).ConfigureAwait(false);
                if (!recovery.Success) item = new FileProcessingResult(input, null, false, recovery.ErrorMessage);
                else
                {
                    string output = await OutputPaths.WriteTextAsync(sessionDirectory,
                        Path.GetFileNameWithoutExtension(input) + "_decompiled.lua", recovery.DecompiledCode, cancellationToken).ConfigureAwait(false);
                    item = new FileProcessingResult(input, output, true, string.Empty);
                    OnLogMessage?.Invoke($"[ok]   saved  : {Path.GetFileName(output)}");
                }
            }
            catch (OperationCanceledException) { cancelled = true; break; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                item = new FileProcessingResult(input, null, false, exception.Message);
                OnLogMessage?.Invoke($"[error] {Path.GetFileName(input)}: {exception.Message}");
            }
            completed.Add(item);
            OnFileCompleted?.Invoke(item);
        }
        var result = new BatchResult(completed.AsReadOnly(), sessionDirectory, cancelled) { TotalCount = inputs.Length };
        OnLogMessage?.Invoke($"[{(cancelled ? "cancelled" : result.FailedCount > 0 ? "warn" : "ok")}] finished - {result.SucceededCount} succeeded, {result.FailedCount} failed");
        OnLogMessage?.Invoke($"[info] output : {sessionDirectory}");
        return result;
    }

    // Kept for existing callers; desktop controls use typed batch results.
    public async Task DecompileFiles(List<string> filePaths, string outputFormat, bool preserveComments, bool restoreNames)
        => await DecompileFilesAsync(filePaths, new DecompilationOptions
        { OutputFormat = outputFormat, PreserveComments = preserveComments, RestoreVariableNames = restoreNames }).ConfigureAwait(false);

    public bool ValidateLuacFile(string filePath)
    {
        try
        {
            using var file = File.OpenRead(filePath);
            Span<byte> header = stackalloc byte[12];
            file.ReadExactly(header);
            LuaVersion version = LuaDecompilerEngine.DetectLuaVersion(header);
            return (version is LuaVersion.Lua51 or LuaVersion.Lua52 or LuaVersion.Lua53 or LuaVersion.Lua54) && header[5] == 0;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
        { return false; }
    }

    public async Task<string> GetFileInfo(string filePath)
    {
        try
        {
            await using var file = File.OpenRead(filePath);
            byte[] header = new byte[12];
            int read = await file.ReadAsync(header).ConfigureAwait(false);
            var info = new StringBuilder();
            info.AppendLine($"File: {Path.GetFileName(filePath)}");
            info.AppendLine($"Size: {file.Length:N0} bytes");
            info.AppendLine($"Format: {LuaDecompilerEngine.DescribeVersion(LuaDecompilerEngine.DetectLuaVersion(header.AsSpan(0, read)))}");
            if (read >= 4) info.AppendLine($"Signature: {Convert.ToHexString(header.AsSpan(0, 4))}");
            return info.ToString();
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
        { return "Error: " + exception.Message; }
    }
}
