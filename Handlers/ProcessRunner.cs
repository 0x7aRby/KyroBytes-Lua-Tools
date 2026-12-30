using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers;

public sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

public static class ProcessRunner
{
    private const int MaximumOutputCharacters = 16 * 1024 * 1024;

    public static async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> arguments,
        string? standardInput = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default, string? workingDirectory = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, RedirectStandardInput = standardInput != null,
            StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
        };
        if (standardInput != null) info.StandardInputEncoding = new UTF8Encoding(false);
        if (workingDirectory != null) info.WorkingDirectory = workingDirectory;
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = info };
        if (!process.Start()) throw new IOException("The processing tool could not start.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(60));
        using var killOnCancel = deadline.Token.Register(() => Kill(process));
        Task<(string Text, bool Truncated)> output = ReadBoundedAsync(process.StandardOutput, deadline.Token);
        Task<(string Text, bool Truncated)> error = ReadBoundedAsync(process.StandardError, deadline.Token);
        try
        {
            if (standardInput != null)
            {
                try { await process.StandardInput.WriteAsync(standardInput.AsMemory(), deadline.Token).ConfigureAwait(false); }
                catch (IOException) { /* Syntax errors may close stdin before all source is written. */ }
                finally { process.StandardInput.Close(); }
            }
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var stdout = await output.ConfigureAwait(false);
            var stderr = await error.ConfigureAwait(false);
            if (stdout.Truncated || stderr.Truncated) throw new IOException("The processing tool exceeded its 16 MB output limit.");
            return new ProcessResult(process.ExitCode, stdout.Text, stderr.Text);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The processing tool exceeded its time limit.");
        }
        finally
        {
            Kill(process);
            // Observe both readers even when cancellation interrupts the process.
            try { await Task.WhenAll(output, error).ConfigureAwait(false); } catch { }
        }
    }

    private static async Task<(string Text, bool Truncated)> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var result = new StringBuilder();
        var buffer = new char[8192];
        bool truncated = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            int remaining = MaximumOutputCharacters - result.Length;
            if (count > remaining) truncated = true;
            if (remaining > 0) result.Append(buffer, 0, Math.Min(count, remaining));
        }
        return (result.ToString(), truncated);
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
