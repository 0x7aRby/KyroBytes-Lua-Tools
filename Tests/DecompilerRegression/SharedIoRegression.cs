using System.Diagnostics;
using System.Reflection;
using System.Text;
using KyroBytesLuaTools.Handlers;

internal static class SharedIoRegression
{
    internal static async Task RunAsync(string root, Action<bool, string> assert)
    {
        await CheckSelectionAsync(root, assert);
        await CheckOutputAsync(root, assert);
        CheckAssemblyValidation(assert);
    }

    private static async Task CheckSelectionAsync(string root, Action<bool, string> assert)
    {
        string selection = Path.Combine(root, "selection عربي");
        string nested = Path.Combine(selection, "one", "two");
        string empty = Path.Combine(root, "empty");
        string external = Path.Combine(root, "outside-selection");
        Directory.CreateDirectory(nested);
        Directory.CreateDirectory(empty);
        Directory.CreateDirectory(external);
        string first = Path.Combine(selection, "UPPER.LUA");
        string second = Path.Combine(nested, "ملف.lua");
        string third = Path.Combine(selection, "third.lUa");
        byte[] sourceBytes = Encoding.UTF8.GetBytes("-- الأصل لا يتغير\r\nprint('hello ; -- world')\n");
        await File.WriteAllBytesAsync(first, sourceBytes);
        await File.WriteAllTextAsync(second, "return 2");
        await File.WriteAllTextAsync(third, "return 3");
        await File.WriteAllTextAsync(Path.Combine(selection, "skip.txt"), "return 4");
        await File.WriteAllTextAsync(Path.Combine(external, "skip-linked.lua"), "return 5");
        string cycle = Path.Combine(nested, "loop");
        string outsideLink = Path.Combine(selection, "outside");
        try
        {
            CreateJunction(cycle, selection);
            CreateJunction(outsideLink, external);
            assert((File.GetAttributes(cycle) & FileAttributes.ReparsePoint) != 0, "Selection regression did not create a real reparse cycle");
            var found = FileSelection.Collect(new[] { selection, second, first.ToUpperInvariant(), Path.Combine(selection, "skip.txt") }, new[] { ".lua" });
            assert(found.Count == 3, "Recursive selection must deduplicate paths, ignore unsupported extensions and skip reparse links");
            assert(found.Contains(Path.GetFullPath(second), StringComparer.OrdinalIgnoreCase), "Selection missed a nested Unicode source file");
            assert(found.Contains(Path.GetFullPath(first), StringComparer.OrdinalIgnoreCase) && found.Contains(Path.GetFullPath(third), StringComparer.OrdinalIgnoreCase), "Extension matching must be case-insensitive");
            assert(!found.Any(path => path.Contains("skip-linked", StringComparison.Ordinal)), "Selection traversed a directory junction outside the selected tree");
            assert(found.SequenceEqual(found.OrderBy(path => path, StringComparer.OrdinalIgnoreCase)), "Selection order must remain deterministic");
            assert(FileSelection.Collect(new[] { empty, Path.Combine(root, "absent") }, new[] { ".lua" }).Count == 0, "Empty and absent inputs must produce an empty selection");
            assert(FileSelection.Collect(new[] { selection }, new[] { ".luac", ".luc" }).Count == 0, "Recovery selection accepted source files");
            assert((await File.ReadAllBytesAsync(first)).SequenceEqual(sourceBytes), "Selection changed source content");
        }
        finally
        {
            // Delete only the junction itself; never recursively delete its target.
            if (Directory.Exists(cycle)) Directory.Delete(cycle);
            if (Directory.Exists(outsideLink)) Directory.Delete(outsideLink);
        }
    }

    private static void CreateJunction(string link, string target)
    {
        // The fixture paths are generated below one unique task-owned temp root.
        // mklink creates an NTFS junction without requiring symbolic-link privileges.
        var start = new ProcessStartInfo("cmd.exe")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Arguments = $"/d /c mklink /J \"{link}\" \"{target}\"";
        using var process = Process.Start(start) ?? throw new IOException("Could not start the NTFS fixture setup.");
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(10000))
        { process.Kill(true); throw new IOException("NTFS fixture setup timed out."); }
        if (process.ExitCode != 0) throw new IOException("NTFS fixture setup failed: " + error + output);
    }

    private static async Task CheckOutputAsync(string root, Action<bool, string> assert)
    {
        string directory = Path.Combine(root, "output invariants عربي");
        Directory.CreateDirectory(directory);
        string source = Path.Combine(directory, "result.lua");
        byte[] sourceBytes = Encoding.UTF8.GetBytes("-- existing input\r\nprint('مرحبا ; -- \"quoted\"')\r\n");
        await File.WriteAllBytesAsync(source, sourceBytes);
        string[] payloads = Enumerable.Range(0, 24).Select(index => $"unique-payload-{index}: \nمرحبا\t\" ; --").ToArray();
        var outputs = await Task.WhenAll(payloads.Select(payload => Task.Run(async () =>
            await OutputPaths.WriteTextAsync(directory, "result.lua", payload))));
        assert(outputs.Distinct(StringComparer.OrdinalIgnoreCase).Count() == payloads.Length, "Concurrent output commits reused an output name");
        assert((await File.ReadAllBytesAsync(source)).SequenceEqual(sourceBytes), "Concurrent output writing overwrote an existing input file");
        for (int index = 0; index < payloads.Length; index++)
            assert(await File.ReadAllTextAsync(outputs[index]) == payloads[index], $"Concurrent commit lost or mixed payload {index}");
        assert(!Directory.EnumerateFiles(directory, "*.partial").Any(), "Successful output commits left partial files");
        assert(Directory.GetFiles(directory).Length == payloads.Length + 1, "Concurrent output commits lost a result or created extra files");

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        bool beforeCancelled = false;
        try { await OutputPaths.WriteTextAsync(directory, "never-created.lua", "cancelled", preCancelled.Token); }
        catch (OperationCanceledException) { beforeCancelled = true; }
        assert(beforeCancelled && !File.Exists(Path.Combine(directory, "never-created.lua")), "Pre-cancelled text output was committed");

        // A large asynchronous write must also clean its temporary file after
        // cancellation, preserving already-written results and the input bytes.
        using var midCancelled = new CancellationTokenSource();
        Task<string> writing = OutputPaths.WriteTextAsync(directory, "cancel-during-write.lua", new string('x', 64 * 1024 * 1024), midCancelled.Token);
        assert(!writing.IsCompleted, "Mid-write cancellation fixture completed before cancellation could be observed");
        midCancelled.Cancel();
        bool duringCancelled = false;
        try { await writing; }
        catch (OperationCanceledException) { duringCancelled = true; }
        assert(duringCancelled && !File.Exists(Path.Combine(directory, "cancel-during-write.lua")), "Cancelled partial output was published");
        assert(!Directory.EnumerateFiles(directory, "*.partial").Any(), "Cancelled output left a partial file");
        assert((await File.ReadAllBytesAsync(source)).SequenceEqual(sourceBytes), "Cancelled output changed the original input bytes");
        assert(outputs.All(File.Exists), "Cancelled output removed a previously committed result");

        string staged = Path.Combine(root, "staged.tmp");
        await File.WriteAllTextAsync(staged, "committed from a separate directory");
        string path = OutputPaths.CommitFile(staged, directory, Path.Combine("ignored-subdirectory", "result.lua"));
        assert(Path.GetDirectoryName(path) == directory && !File.Exists(staged), "Output commit escaped its destination or retained the staging file");
        assert(await File.ReadAllTextAsync(path) == "committed from a separate directory", "Staged output was not preserved");
    }

    private static void CheckAssemblyValidation(Action<bool, string> assert)
    {
        MethodInfo normalize = typeof(LuaDecompilerEngine).GetMethod("NormalizeDisassembly", BindingFlags.NonPublic | BindingFlags.Static)!;
        string Normalize(string text) => (string)normalize.Invoke(null, new object[] { text })!;
        const string before = """
            .version 5.4
            .function main
            .source "@path with spaces.lua"
            .linedefined 1
            .lastlinedefined 12
            .local "a\" ; name" 0 4
            .upvalue "seed\" ; quoted" 1 true
            .constant k0 "two  spaces ; -- \"quoted\" مرحبا"
            .constant k1 "\n\t\\ long [==[ bracket ]==]"
            .line 3 loadk r0 k0 ; k0 = "two  spaces ; -- quoted"
            .line 4 return r0 2
            """;
        string debugChanged = before.Replace("@path with spaces.lua", "@other.lua")
            .Replace(".linedefined 1", ".linedefined 90").Replace(".lastlinedefined 12", ".lastlinedefined 100")
            .Replace(".line 3", ".line 91").Replace(".line 4", ".line 92")
            .Replace("seed\\\" ; quoted", "different-name");
        assert(Normalize(before) == Normalize(debugChanged), "Debug paths, positions or escaped upvalue names affect structural comparison");
        assert(Normalize(before) != Normalize(before.Replace("1 true", "2 true")), "Upvalue capture-index changes were discarded");
        assert(Normalize(before) != Normalize(before.Replace("1 true", "1 false")), "Upvalue capture-kind changes were discarded");
        assert(Normalize(before) != Normalize(before.Replace("two  spaces", "two spaces")), "Whitespace inside a string constant was collapsed");
        assert(Normalize(before) != Normalize(before.Replace("; --", "; changed --")), "Semicolons inside string constants were treated as comments");
        assert(Normalize(before) != Normalize(before.Replace("مرحبا", "مختلف")), "Unicode string constant changes were ignored");
        assert(Normalize(before) != Normalize(before.Replace("return r0 2", "return r0 3")), "Opcode operand changes were ignored");
        assert(Normalize(before) == Normalize(before.Replace(" ; k0 = \"two  spaces ; -- quoted\"", " ; comment changed")), "Diagnostic opcode comments affected structural comparison");
    }
}
