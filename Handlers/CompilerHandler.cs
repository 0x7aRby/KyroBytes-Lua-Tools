using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers
{
    public sealed class CompilerOptions
    {
        public LuaVersion TargetVersion { get; set; } = LuaVersion.Lua54;
        public bool StripDebug { get; set; }
        public bool ValidateOnly { get; set; }
    }

    /// <summary>Compiles source with the official Lua compiler. User code is parsed, never executed.</summary>
    public sealed class CompilerHandler
    {
        public event Action<string>? OnLogMessage;
        public event Action<FileProcessingResult>? OnFileCompleted;
        private const long MaximumInputBytes = 32 * 1024 * 1024;

        public async Task<BatchResult> CompileFilesAsync(IReadOnlyList<string> filePaths, CompilerOptions options,
            string? outputDirectory = null, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(filePaths);
            ArgumentNullException.ThrowIfNull(options);
            if (filePaths.Count == 0) throw new ArgumentException("Choose at least one Lua source file.", nameof(filePaths));
            var version = options.TargetVersion;
            var stripDebug = options.StripDebug;
            var validateOnly = options.ValidateOnly;
            string toolFolder = version switch
            {
                LuaVersion.Lua51 => "lua51",
                LuaVersion.Lua52 => "lua52",
                LuaVersion.Lua53 => "lua53",
                LuaVersion.Lua54 => "lua54",
                _ => throw new ArgumentException("Select Lua 5.1, 5.2, 5.3 or 5.4.", nameof(options))
            };
            string? compilerPath = ToolPaths.FindTool(Path.Combine(toolFolder, "luac.exe"));
            if (compilerPath == null || !File.Exists(compilerPath))
                throw new FileNotFoundException("The bundled Lua compiler is missing. Reinstall the application to restore it.");
            string sessionDirectory = OutputPaths.CreateSessionDirectory(
                outputDirectory ?? OutputPaths.GetDefaultOutputDirectory("KyroBytesOutput"));
            var results = new List<FileProcessingResult>();
            bool cancelled = false;
            OnLogMessage?.Invoke($"[info] files : {filePaths.Count} · {LuaDecompilerEngine.DescribeVersion(version)}");
            OnLogMessage?.Invoke(validateOnly ? "[info] syntax check only · no bytecode will be written"
                : stripDebug ? "[info] official Lua bytecode · debug symbols stripped" : "[info] official Lua bytecode · debug symbols retained");
            OnLogMessage?.Invoke($"[info] output : {sessionDirectory}");
            foreach (string inputPath in filePaths.ToArray())
            {
                if (token.IsCancellationRequested) { cancelled = true; break; }
                string? temporaryPath = null;
                FileProcessingResult item;
                try
                {
                    string absoluteInput = Path.GetFullPath(inputPath);
                    var info = new FileInfo(absoluteInput);
                    if (!info.Exists) throw new FileNotFoundException("The source file no longer exists.", absoluteInput);
                    if (!string.Equals(info.Extension, ".lua", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Only .lua source files can be compiled.");
                    if (info.Length > MaximumInputBytes) throw new InvalidDataException("The source file exceeds the 32 MiB limit.");
                    OnLogMessage?.Invoke($"[file] {info.Name}");
                    string temporaryName = ".compile-" + Guid.NewGuid().ToString("N") + ".tmp";
                    temporaryPath = Path.Combine(sessionDirectory, temporaryName);
                    var start = new ProcessStartInfo(compilerPath)
                    {
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true,
                        WorkingDirectory = sessionDirectory
                    };
                    if (validateOnly) start.ArgumentList.Add("-p");
                    else
                    {
                        if (stripDebug) start.ArgumentList.Add("-s");
                        start.ArgumentList.Add("-o");
                        start.ArgumentList.Add(temporaryName);
                    }
                    start.ArgumentList.Add("-");
                    var execution = await RunCompilerAsync(start, absoluteInput, token).ConfigureAwait(false);
                    if (execution.ExitCode != 0)
                        throw new InvalidDataException(string.IsNullOrWhiteSpace(execution.Error)
                            ? $"Lua compiler failed (exit {execution.ExitCode})." : execution.Error.Trim());
                    string? outputPath = null;
                    if (!validateOnly)
                    {
                        await ValidateBytecodeAsync(temporaryPath, version, token).ConfigureAwait(false);
                        outputPath = OutputPaths.CommitFile(temporaryPath, sessionDirectory,
                            Path.GetFileNameWithoutExtension(absoluteInput) + ".luac");
                    }
                    item = new FileProcessingResult(inputPath, outputPath, true, string.Empty);
                    OnLogMessage?.Invoke(validateOnly ? $"[ok] {info.Name} · valid Lua source"
                        : $"[ok] {info.Name} → {Path.GetFileName(outputPath)}");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }
                catch (Exception ex)
                {
                    item = new FileProcessingResult(inputPath, null, false, ex.Message);
                    OnLogMessage?.Invoke($"[error] {Path.GetFileName(inputPath)}: {ex.Message}");
                }
                finally
                {
                    if (temporaryPath != null)
                    {
                        try { File.Delete(temporaryPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                }
                results.Add(item);
                OnFileCompleted?.Invoke(item);
            }
            var batch = new BatchResult(results, sessionDirectory, cancelled) { TotalCount = filePaths.Count };
            OnLogMessage?.Invoke(cancelled
                ? $"[warn] cancelled · {batch.SucceededCount} completed, {batch.FailedCount} failed"
                : $"[{(batch.FailedCount == 0 ? "ok" : "warn")}] finished · {batch.SucceededCount} succeeded, {batch.FailedCount} failed");
            return batch;
        }

        // Compatibility for callers built against the previous preview handler.
        public void CompileFiles(List<string> filePaths, int obfuscationLevel, bool enableCompile, bool enableDebug)
        {
            if (obfuscationLevel > 0) OnLogMessage?.Invoke("[warn] source renaming is unsupported; preserving source semantics");
            CompileFilesAsync(filePaths, new CompilerOptions
            { TargetVersion = LuaVersion.Lua54, StripDebug = !enableDebug, ValidateOnly = !enableCompile }).GetAwaiter().GetResult();
        }

        private static async Task ValidateBytecodeAsync(string path, LuaVersion version, CancellationToken token)
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            byte[] header = new byte[5];
            await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
            byte expected = version switch
            { LuaVersion.Lua51 => 0x51, LuaVersion.Lua52 => 0x52, LuaVersion.Lua53 => 0x53, _ => 0x54 };
            if (stream.Length < 12 || header[0] != 0x1B || header[1] != 'L'
                || header[2] != 'u' || header[3] != 'a' || header[4] != expected)
                throw new InvalidDataException("The compiler did not produce valid bytecode for the selected Lua version.");
        }

        private static async Task<(int ExitCode, string Error)> RunCompilerAsync(
            ProcessStartInfo start, string sourcePath, CancellationToken token)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var process = new Process { StartInfo = start };
            if (!process.Start()) throw new IOException("The Lua compiler could not be started.");
            using var registration = timeout.Token.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            });
            Task<string> errorTask = ReadBoundedAsync(process.StandardError);
            Task<string> outputTask = ReadBoundedAsync(process.StandardOutput);
            try
            {
                await using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
                {
                    if (source.Length > MaximumInputBytes) throw new InvalidDataException("The source file exceeds the 32 MiB limit.");
                    // Lua 5.1/5.2 do not skip a UTF-8 BOM on stdin. Preserve all other source bytes.
                    byte[] prefix = new byte[3];
                    int prefixCount = await source.ReadAtLeastAsync(prefix, prefix.Length, throwOnEndOfStream: false, timeout.Token).ConfigureAwait(false);
                    if (!(prefixCount == 3 && prefix[0] == 0xEF && prefix[1] == 0xBB && prefix[2] == 0xBF))
                        await process.StandardInput.BaseStream.WriteAsync(prefix.AsMemory(0, prefixCount), timeout.Token).ConfigureAwait(false);
                    await source.CopyToAsync(process.StandardInput.BaseStream, timeout.Token).ConfigureAwait(false);
                }
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                string error = await errorTask.ConfigureAwait(false);
                await outputTask.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return (process.ExitCode, error);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("The Lua compiler exceeded its 30-second time limit.");
            }
            catch (IOException)
            {
                // Syntax errors can close stdin before a large source has finished writing.
                // Wait for the owned compiler's diagnostic rather than surfacing a pipe error.
                process.StandardInput.Close();
                try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                { throw new TimeoutException("The Lua compiler exceeded its 30-second time limit."); }
                string error = await errorTask.ConfigureAwait(false);
                await outputTask.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested) throw new TimeoutException("The Lua compiler exceeded its 30-second time limit.");
                if (process.ExitCode != 0) return (process.ExitCode, error);
                throw;
            }
            finally
            {
                try { process.StandardInput.Close(); } catch (IOException) { }
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                try { await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false); } catch (InvalidOperationException) { }
                await Task.WhenAll(errorTask, outputTask).ConfigureAwait(false);
            }
        }

        private static async Task<string> ReadBoundedAsync(StreamReader reader)
        {
            const int limit = 64 * 1024;
            var text = new StringBuilder();
            char[] buffer = new char[4096];
            int count;
            while ((count = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                if (text.Length < limit) text.Append(buffer, 0, Math.Min(count, limit - text.Length));
            return text.ToString();
        }
    }
}
