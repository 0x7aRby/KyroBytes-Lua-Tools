using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers;

/// <summary>Recovers standard Lua chunks with unluac, then parses the result with the matching Lua compiler.</summary>
public sealed class LuaDecompilerEngine
{
    public event Action<string>? OnLogMessage;
    public const long MaximumInputBytes = 64 * 1024 * 1024;

    public async Task<DecompilationResult> DecompileAsync(string inputPath, DecompilationOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new DecompilationResult { InputFile = inputPath };
        string? workDirectory = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (options.OutputFormat != "Lua Source" && options.OutputFormat != "Pretty Print")
                throw new NotSupportedException("Choose Lua Source. Minification is not supported by the recovery engine.");

            // Work on an immutable snapshot. Native Java launchers on Windows can
            // misinterpret Unicode command-line paths, so use a short tool-work
            // directory and ASCII relative arguments for all Java file inputs.
            workDirectory = ToolPaths.CreateToolWorkDirectory();
            string snapshot = Path.Combine(workDirectory, "input.luac");
            await CopyInputAsync(inputPath, snapshot, cancellationToken).ConfigureAwait(false);
            byte[] header = new byte[12];
            using (var input = File.OpenRead(snapshot))
                await input.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            result.LuaVersion = DetectLuaVersion(header);
            if (result.LuaVersion == LuaVersion.LuaJIT)
                throw new NotSupportedException("LuaJIT bytecode is not supported. Select a standard Lua 5.1, 5.2, 5.3 or 5.4 chunk.");
            if (result.LuaVersion == LuaVersion.Unknown)
                throw new InvalidDataException("This is not a supported standard Lua 5.1–5.4 bytecode file.");
            if (header[5] != 0)
                throw new NotSupportedException("This chunk uses a custom Lua bytecode format. Standard format 0 is required.");

            OnLogMessage?.Invoke($"[info] format : {DescribeVersion(result.LuaVersion)}");
            string jar = ToolsDownloader.FindRecoveryComponent()
                ?? throw new FileNotFoundException("unluac.jar is missing. Repair the recovery tools from the startup window.");
            string java = ToolPaths.FindJava()
                ?? throw new FileNotFoundException("The Java recovery runtime is missing. Repair the recovery tools from the startup window.");
            string compiler = ToolPaths.FindTool(Path.Combine(GetRuntimeDirectory(result.LuaVersion), "luac.exe"))
                ?? throw new FileNotFoundException("The matching Lua compiler is missing; recovered source cannot be validated.");
            File.Copy(jar, Path.Combine(workDirectory, "unluac.jar"));
            if (!ToolsDownloader.IsValidRecoveryComponent(Path.Combine(workDirectory, "unluac.jar")))
                throw new InvalidDataException("The staged recovery component failed its integrity check.");
            var arguments = new List<string>
            {
                "-Xmx512m", "-Dfile.encoding=UTF-8", "-jar", "unluac.jar"
            };
            if (!options.RestoreVariableNames) arguments.Add("--nodebug");
            arguments.Add("input.luac");

            ProcessResult recovered = await ProcessRunner.RunAsync(java, arguments,
                cancellationToken: cancellationToken, workingDirectory: workDirectory).ConfigureAwait(false);
            if (recovered.ExitCode != 0)
                throw new InvalidDataException("unluac could not recover this chunk: " +
                    FormatDiagnostic(recovered.StandardError, recovered.StandardOutput));
            if (!string.IsNullOrWhiteSpace(recovered.StandardError))
                OnLogMessage?.Invoke("[warn] unluac: " + FormatDiagnostic(recovered.StandardError, string.Empty));

            // Compile, then compare the actual instruction/constant/function
            // structure. Syntax alone is insufficient: stripped chunks can
            // produce valid-looking source with changed multi-return behavior.
            // None of these steps executes the user's source or bytecode.
            ProcessResult validation = await ProcessRunner.RunAsync(compiler, new[] { "-o", "verified.luac", "-" },
                standardInput: recovered.StandardOutput, cancellationToken: cancellationToken,
                workingDirectory: workDirectory).ConfigureAwait(false);
            if (validation.ExitCode != 0)
                throw new InvalidDataException("The recovered output did not pass Lua syntax validation: " +
                    FormatDiagnostic(validation.StandardError, validation.StandardOutput));
            await VerifyRoundTripAsync(java, workDirectory, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            string notes = options.PreserveComments
                ? $"-- Recovered by KyroBytes Lua Tools using unluac.\n-- Input format: {DescribeVersion(result.LuaVersion)}. Original comments are not stored in bytecode.\n-- Names are available only when the chunk retains debug information.\n\n"
                : string.Empty;
            result.DecompiledCode = notes + recovered.StandardOutput;
            result.Success = true;
            OnLogMessage?.Invoke("[info] engine : unluac · round-trip bytecode structure verified");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            result.ErrorMessage = exception.Message;
            OnLogMessage?.Invoke("[error] " + result.ErrorMessage);
        }
        finally
        {
            if (workDirectory != null)
            {
                try { Directory.Delete(workDirectory, recursive: true); }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                { OnLogMessage?.Invoke("[warn] Could not remove recovery temporary files: " + exception.Message); }
            }
        }
        return result;
    }

    private static async Task VerifyRoundTripAsync(string java, string directory, CancellationToken token)
    {
        var arguments = new[] { "-Xmx512m", "-Dfile.encoding=UTF-8", "-jar", "unluac.jar", "--disassemble", "input.luac" };
        ProcessResult original = await ProcessRunner.RunAsync(java, arguments, cancellationToken: token, workingDirectory: directory).ConfigureAwait(false);
        arguments[^1] = "verified.luac";
        ProcessResult rebuilt = await ProcessRunner.RunAsync(java, arguments, cancellationToken: token, workingDirectory: directory).ConfigureAwait(false);
        if (original.ExitCode != 0 || rebuilt.ExitCode != 0)
            throw new InvalidDataException("The recovered source could not be checked against the original bytecode. No source was saved.");
        string before = NormalizeDisassembly(original.StandardOutput);
        string after = NormalizeDisassembly(rebuilt.StandardOutput);
        if (before.Length == 0 || !string.Equals(before, after, StringComparison.Ordinal))
            throw new InvalidDataException("Recovery could not preserve the original bytecode structure. The chunk may be stripped, modified, or use a different compiler layout. No source was saved.");
    }

    // This transforms only unluac's assembly metadata, never recovered source.
    // Debug source paths, line positions and local/upvalue names do not affect
    // execution; upvalue capture fields, constants and every opcode do.
    private static string NormalizeDisassembly(string disassembly)
    {
        var result = new StringBuilder();
        foreach (string raw in disassembly.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            string directive = TakeField(ref line);
            if (directive is ".source" or ".linedefined" or ".lastlinedefined" or ".local") continue;
            if (directive == ".line")
            {
                TakeField(ref line); // line number
                directive = TakeField(ref line); // opcode
            }
            if (directive == ".upvalue") TakeField(ref line); // debug name, retain capture data
            if (!directive.StartsWith(".", StringComparison.Ordinal))
            {
                int comment = line.IndexOf(" ;", StringComparison.Ordinal);
                if (comment >= 0) line = line.Substring(0, comment);
                line = string.Join(" ", line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            }
            result.Append(directive).Append(' ').AppendLine(line.Trim());
        }
        return result.ToString();
    }

    private static string TakeField(ref string text)
    {
        text = text.TrimStart();
        int length = 0;
        if (text.StartsWith('\"'))
        {
            bool escaped = false;
            for (length = 1; length < text.Length; length++)
            {
                char value = text[length];
                if (!escaped && value == '\"') { length++; break; }
                if (!escaped && value == '\\') escaped = true;
                else escaped = false;
            }
        }
        else while (length < text.Length && !char.IsWhiteSpace(text[length])) length++;
        string field = text.Substring(0, length);
        text = text.Substring(length).TrimStart();
        return field;
    }

    private static async Task CopyInputAsync(string inputPath, string snapshot, CancellationToken token)
    {
        await using var source = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        if (source.Length < 12) throw new InvalidDataException("The bytecode file is empty or its header is incomplete.");
        if (source.Length > MaximumInputBytes) throw new InvalidDataException("The bytecode file exceeds the 64 MB processing limit.");
        await using var destination = new FileStream(snapshot, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await source.CopyToAsync(destination, token).ConfigureAwait(false);
    }

    public static LuaVersion DetectLuaVersion(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0x1B && bytes[1] == 0x4C && bytes[2] == 0x4A) return LuaVersion.LuaJIT;
        if (bytes.Length < 6 || bytes[0] != 0x1B || bytes[1] != 0x4C || bytes[2] != 0x75 || bytes[3] != 0x61)
            return LuaVersion.Unknown;
        return bytes[4] switch
        {
            0x51 => LuaVersion.Lua51, 0x52 => LuaVersion.Lua52,
            0x53 => LuaVersion.Lua53, 0x54 => LuaVersion.Lua54, _ => LuaVersion.Unknown
        };
    }

    public static string DescribeVersion(LuaVersion version) => version switch
    {
        LuaVersion.Lua51 => "Lua 5.1", LuaVersion.Lua52 => "Lua 5.2",
        LuaVersion.Lua53 => "Lua 5.3", LuaVersion.Lua54 => "Lua 5.4",
        LuaVersion.LuaJIT => "LuaJIT", _ => "unknown format"
    };

    private static string GetRuntimeDirectory(LuaVersion version) => version switch
    {
        LuaVersion.Lua51 => "lua51", LuaVersion.Lua52 => "lua52",
        LuaVersion.Lua53 => "lua53", LuaVersion.Lua54 => "lua54",
        _ => throw new NotSupportedException("The selected bytecode version is not supported.")
    };

    private static string FormatDiagnostic(string error, string output)
    {
        string text = (string.IsNullOrWhiteSpace(error) ? output : error).Trim();
        if (string.IsNullOrWhiteSpace(text)) return "The engine returned no diagnostic details.";
        return text.Length > 2000 ? text.Substring(0, 2000) + "…" : text;
    }
}

public sealed class DecompilationResult
{
    public bool Success { get; set; }
    public string InputFile { get; set; } = string.Empty;
    public string DecompiledCode { get; set; } = string.Empty;
    public LuaVersion LuaVersion { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
}

public sealed class DecompilationOptions
{
    public string OutputFormat { get; set; } = "Lua Source";
    /// <summary>Includes recovery notes; original source comments cannot be recovered from standard bytecode.</summary>
    public bool PreserveComments { get; set; } = true;
    /// <summary>Uses debug names when they exist. False asks unluac to ignore debug information.</summary>
    public bool RestoreVariableNames { get; set; } = true;
}

public enum LuaVersion { Unknown, Lua51, Lua52, Lua53, Lua54, LuaJIT }
