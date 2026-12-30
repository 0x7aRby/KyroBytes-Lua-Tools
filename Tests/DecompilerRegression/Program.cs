using KyroBytesLuaTools.Handlers;

// These fixtures are authored test programs. Only this harness executes them;
// the desktop recovery engine validates syntax and never executes user code.
var root = Path.Combine(Path.GetTempPath(), "KyroBytes-Recovery-Regression-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int assertions = 0;
void Assert(bool value, string message)
{
    if (!value) throw new Exception(message);
    assertions++;
}
var compile = new CompilerHandler();
var recover = new LuaDecompilerEngine();
string[] fixtures =
{
    "local total = 0; for i = 1, 7 do if i % 2 == 0 then total = total + i else total = total - i end end; print(total)",
    "local function outer(seed) local function inner(...) local args = {...}; local sum=seed; for _,v in ipairs(args) do sum=sum+v end; seed=sum; return sum end; return inner end; local next=outer(8); print(next(2,3)); print(next(4))",
    """local s = [==[one--two three]==]; local quoted = '--hello world'; print(s, quoted, 'مرحبا'); local t={'a','b'}; print(table.concat(t,'-'))""",
    "local i = 0; repeat i=i+1 until i==4; while i<9 do i=i+1; if i==7 then break end end; local function pair() return i,i+1 end; local a,b=pair(); print(a,b)",
    "local object={value=9}; function object:add(n) self.value=self.value+n; return self.value end; print(object:add(4)); local ok,value=pcall(function() return object.value*2 end); print(ok,value)",
    "-- an empty program still produces a valid empty recovered chunk\n",
    """print("quoted \" ; -- marker", "backslash \\ ; two  spaces", '\"single quoted\"', 'مرحبا', "\000\001\255")""",
    """
    local text = [==[
    .line 999 return r0 3 ; literal text
    .upvalue "seed\" ; quoted" 9 false
    .constant k0 " ; -- "
    ]==]
    local function capture() return text end
    print(capture())
    """
};
try
{
    bool edgeOnly = args.Contains("--edge-only", StringComparer.Ordinal);
    if (!edgeOnly) await SharedIoRegression.RunAsync(root, Assert);
    if (args.Contains("--io-only", StringComparer.Ordinal))
    {
        Console.WriteLine($"PASS: {assertions} shared I/O and recovery-validation regressions.");
        return;
    }
    foreach (LuaVersion version in new[] { LuaVersion.Lua51, LuaVersion.Lua52, LuaVersion.Lua53, LuaVersion.Lua54 })
    {
        string folder = version switch { LuaVersion.Lua51 => "lua51", LuaVersion.Lua52 => "lua52", LuaVersion.Lua53 => "lua53", _ => "lua54" };
        string runtime = ToolPaths.FindTool(Path.Combine(folder, "lua.exe"))!;
        for (int index = edgeOnly ? 6 : 0; index < fixtures.Length; index++)
        {
            string source = Path.Combine(root, $"ملف {version} {index}.lua");
            await File.WriteAllTextAsync(source, fixtures[index]);
            var built = await compile.CompileFilesAsync(new[] { source }, new CompilerOptions { TargetVersion = version, StripDebug = false }, Path.Combine(root, "compiled"));
            Assert(built.SucceededCount == 1, $"{version}/{index} compile failed: {built.Files.FirstOrDefault()?.ErrorMessage}");
            string chunk = built.Files[0].OutputPath!;
            var output = await recover.DecompileAsync(chunk, new DecompilationOptions { PreserveComments = true, RestoreVariableNames = true });
            Assert(output.Success, $"{version}/{index} recovery failed: {output.ErrorMessage}");
            var originalRun = await ProcessRunner.RunAsync(runtime, new[] { "-" }, fixtures[index]);
            var recoveredRun = await ProcessRunner.RunAsync(runtime, new[] { "-" }, output.DecompiledCode);
            Assert(originalRun.ExitCode == 0 && recoveredRun.ExitCode == 0 && originalRun.StandardOutput == recoveredRun.StandardOutput,
                $"{version}/{index} recovered behavior differs: {recoveredRun.StandardError}\n{output.DecompiledCode}");
        }
        if (edgeOnly) continue;
        // A real regression: unluac can change multi-return behavior for stripped
        // closures. The production gate must reject it instead of saving source.
        string strippedSource = Path.Combine(root, $"stripped-{version}.lua");
        await File.WriteAllTextAsync(strippedSource, fixtures[1]);
        var stripped = await compile.CompileFilesAsync(new[] { strippedSource }, new CompilerOptions { TargetVersion = version, StripDebug = true }, Path.Combine(root, "compiled"));
        var strippedResult = await recover.DecompileAsync(stripped.Files[0].OutputPath!, new DecompilationOptions { RestoreVariableNames = false });
        Assert(!strippedResult.Success && strippedResult.DecompiledCode.Length == 0 && strippedResult.ErrorMessage.Contains("structure"),
            $"{version} unsafe stripped closure was accepted");
    }
    if (edgeOnly)
    {
        Console.WriteLine($"PASS: {assertions} new real-chunk escaping and assembly-literal regressions across Lua 5.1–5.4.");
        return;
    }
    string valid = Directory.GetFiles(Path.Combine(root, "compiled"), "*.luac", SearchOption.AllDirectories).First();
    string malformed = Path.Combine(root, "corrupt.luac");
    await File.WriteAllBytesAsync(malformed, new byte[] { 0x1b, 0x4c, 0x75, 0x61, 0x54, 0, 0, 0, 0, 0, 0, 0 });
    var failed = await recover.DecompileAsync(malformed, new DecompilationOptions());
    Assert(!failed.Success && failed.DecompiledCode.Length == 0, "Malformed chunks must not become successful dumps");
    string fake = Path.Combine(root, "mock.luac");
    await File.WriteAllTextAsync(fake, "-- KyroBytes Lua Compiled Bytecode\n" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(fixtures[0])));
    Assert(!(await recover.DecompileAsync(fake, new DecompilationOptions())).Success, "Legacy simulation must not masquerade as bytecode");
    string jit = Path.Combine(root, "jit.luac");
    await File.WriteAllBytesAsync(jit, new byte[] { 0x1b, 0x4c, 0x4a, 2, 0, 0, 0, 0, 0, 0, 0, 0 });
    Assert(!(await recover.DecompileAsync(jit, new DecompilationOptions())).Success, "LuaJIT must fail explicitly");
    Assert(!(await recover.DecompileAsync(valid, new DecompilationOptions { OutputFormat = "Minified" })).Success, "Unsupported transforms must fail explicitly");
    var handler = new DecompilerHandler();
    int completedEvents = 0;
    handler.OnFileCompleted += _ => completedEvents++;
    string left = Path.Combine(root, "left", "same.luac");
    string right = Path.Combine(root, "right", "same.luac");
    Directory.CreateDirectory(Path.GetDirectoryName(left)!);
    Directory.CreateDirectory(Path.GetDirectoryName(right)!);
    File.Copy(valid, left); File.Copy(valid, right);
    var batch = await handler.DecompileFilesAsync(new[] { left, right, malformed }, new DecompilationOptions(), Path.Combine(root, "output عربي"));
    Assert(batch.SucceededCount == 2 && batch.FailedCount == 1 && batch.TotalCount == 3 && completedEvents == 3, "Mixed batch counts/events inaccurate");
    Assert(batch.Files[0].OutputPath != batch.Files[1].OutputPath && Directory.GetFiles(batch.OutputDirectory).Length == 2, "Duplicate base names overwrite outputs or corrupt output saved");
    Assert(handler.ValidateLuacFile(valid) && !handler.ValidateLuacFile(fake) && !handler.ValidateLuacFile(jit), "Signature validation inaccurate");
    var second = await handler.DecompileFilesAsync(new[] { valid }, new DecompilationOptions(), Path.Combine(root, "output عربي"));
    Assert(second.OutputDirectory != batch.OutputDirectory && File.Exists(batch.Files[0].OutputPath), "Sessions overwrite prior output");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    var stopped = await handler.DecompileFilesAsync(new[] { valid }, new DecompilationOptions(), Path.Combine(root, "output"), cancelled.Token);
    Assert(stopped.Cancelled && stopped.CompletedCount == 0, "Pre-cancelled batch is not cancelled");
    using var midCancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
    var midStopped = await handler.DecompileFilesAsync(new[] { valid, left, right }, new DecompilationOptions(), Path.Combine(root, "output"), midCancel.Token);
    Assert(midStopped.Cancelled && midStopped.CompletedCount < 3, "Active recovery failed to cancel");
    string ownedRuntime = ToolPaths.FindTool(Path.Combine("lua54", "lua.exe"))!;
    const string longFixture = "local started=os.clock(); while os.clock()-started<1.5 do end; local f=assert(io.open('unexpected-marker.txt','w')); f:write('escaped'); f:close()";
    using var runnerCancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));
    bool runnerCancelled = false;
    try { await ProcessRunner.RunAsync(ownedRuntime, new[] { "-" }, longFixture, cancellationToken: runnerCancel.Token, workingDirectory: root); }
    catch (OperationCanceledException) { runnerCancelled = true; }
    Assert(runnerCancelled, "Shared runner must report caller cancellation");
    bool timedOut = false;
    try { await ProcessRunner.RunAsync(ownedRuntime, new[] { "-" }, longFixture, timeout: TimeSpan.FromMilliseconds(80), workingDirectory: root); }
    catch (TimeoutException) { timedOut = true; }
    Assert(timedOut, "Shared runner must report timeout separately");
    await Task.Delay(1700);
    Assert(!File.Exists(Path.Combine(root, "unexpected-marker.txt")), "Cancelled/timed-out tool continued executing");
    Console.WriteLine($"PASS: {assertions} recovery/pipeline assertions; real Lua 5.1–5.4 compile, recover and execute authored fixtures.");
}
finally { Directory.Delete(root, true); }
