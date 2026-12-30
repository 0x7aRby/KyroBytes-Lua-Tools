using System.Diagnostics;
using System.Text;
using KyroBytesLuaTools.Handlers;

int assertions = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAILED: " + description);
    assertions++;
}
string directory = Path.Combine(Path.GetTempPath(), "KyroBytes-compiler-regression-" + Guid.NewGuid().ToString("N"), "مسار عربي with spaces");
Directory.CreateDirectory(directory);
string source = Path.Combine(directory, "تجربة.lua");
const string sourceText = "local label = 'مرحبا'\nlocal values = {1,2,3,4}\nlocal function sum(v) local total=0 for _, n in ipairs(v) do total=total+n end return total end\nassert(label == 'مرحبا')\nprint('sum=' .. sum(values))\n";
await File.WriteAllTextAsync(source, sourceText, new UTF8Encoding(true));
string invalid = Path.Combine(directory, "invalid.lua");
await File.WriteAllTextAsync(invalid, "local function = ???");
string empty = Path.Combine(directory, "empty.lua");
await File.WriteAllTextAsync(empty, string.Empty);
string first = Path.Combine(directory, "one", "same.lua");
string second = Path.Combine(directory, "two", "same.lua");
Directory.CreateDirectory(Path.GetDirectoryName(first)!);
Directory.CreateDirectory(Path.GetDirectoryName(second)!);
await File.WriteAllTextAsync(first, "print('one')");
await File.WriteAllTextAsync(second, "print('two')");
var handler = new CompilerHandler();
int progress = 0;
handler.OnFileCompleted += _ => progress++;
foreach (LuaVersion version in new[] { LuaVersion.Lua51, LuaVersion.Lua52, LuaVersion.Lua53, LuaVersion.Lua54 })
{
    var batch = await handler.CompileFilesAsync(new[] { source, invalid, empty }, new CompilerOptions
    { TargetVersion = version, StripDebug = false }, directory);
    Check(batch.SucceededCount == 2 && batch.FailedCount == 1 && batch.CompletedCount == 3 && batch.TotalCount == 3, version + " real partial batch");
    Check(batch.Files[1].ErrorMessage.Contains("stdin", StringComparison.OrdinalIgnoreCase), version + " returns syntax diagnostic");
    string output = batch.Files[0].OutputPath!;
    Check(File.Exists(output), version + " output exists");
    byte[] bytes = await File.ReadAllBytesAsync(output);
    Check(bytes[0] == 0x1B && bytes[4] == 0x51 + ((int)version - (int)LuaVersion.Lua51), version + " real versioned bytecode");
    string toolFolder = version.ToString().ToLowerInvariant();
    string runtime = ToolPaths.FindTool(Path.Combine(toolFolder, "lua.exe"))!;
    var execution = await RunLuaAsync(runtime, output);
    Check(execution.ExitCode == 0 && execution.Text.Trim() == "sum=10", version + " runnable output with Unicode source and closures");
    var stripped = await handler.CompileFilesAsync(new[] { source }, new CompilerOptions { TargetVersion = version, StripDebug = true }, directory);
    Check(new FileInfo(stripped.Files[0].OutputPath!).Length < bytes.Length, version + " strip debug takes effect");
    var checkedOnly = await handler.CompileFilesAsync(new[] { source }, new CompilerOptions { TargetVersion = version, ValidateOnly = true }, directory);
    Check(checkedOnly.SucceededCount == 1 && checkedOnly.Files[0].OutputPath == null && !Directory.EnumerateFiles(checkedOnly.OutputDirectory).Any(), version + " syntax only produces no fake output");
    Check(!Directory.EnumerateFiles(batch.OutputDirectory, "*.tmp").Any(), version + " no partial outputs");
}
Check(progress == 20, "one completion event per completed input");
var collisions = await handler.CompileFilesAsync(new[] { first, second, first }, new CompilerOptions(), directory);
Check(collisions.SucceededCount == 3 && collisions.Files.Select(f => f.OutputPath).Distinct().Count() == 3, "same filenames and repeated inputs never overwrite");
var secondSession = await handler.CompileFilesAsync(new[] { first }, new CompilerOptions(), directory);
Check(secondSession.OutputDirectory != collisions.OutputDirectory, "runs use independent output sessions");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
var cancelledBatch = await handler.CompileFilesAsync(new[] { source }, new CompilerOptions(), directory, cancelled.Token);
Check(cancelledBatch.Cancelled && cancelledBatch.CompletedCount == 0, "cancel before first input");
using var cancelDuringBatch = new CancellationTokenSource();
var stoppingHandler = new CompilerHandler();
stoppingHandler.OnFileCompleted += _ => cancelDuringBatch.Cancel();
var stopped = await stoppingHandler.CompileFilesAsync(new[] { source, source }, new CompilerOptions(), directory, cancelDuringBatch.Token);
Check(stopped.Cancelled && stopped.CompletedCount == 1 && stopped.SucceededCount == 1, "cancel retains finished output and skips remaining inputs");
var missing = await handler.CompileFilesAsync(new[] { Path.Combine(directory, "gone.lua") }, new CompilerOptions(), directory);
Check(missing.FailedCount == 1 && !Directory.EnumerateFiles(missing.OutputDirectory).Any(), "missing file creates no output");
string wrongExtension = Path.Combine(directory, "source.txt");
await File.WriteAllTextAsync(wrongExtension, "print(1)");
var wrong = await handler.CompileFilesAsync(new[] { wrongExtension }, new CompilerOptions(), directory);
Check(wrong.FailedCount == 1, "source extension validation");
string oversized = Path.Combine(directory, "oversized.lua");
await using (var file = File.Create(oversized)) file.SetLength(32L * 1024 * 1024 + 1);
var tooBig = await handler.CompileFilesAsync(new[] { oversized }, new CompilerOptions(), directory);
Check(tooBig.FailedCount == 1 && tooBig.Files[0].ErrorMessage.Contains("32 MiB"), "oversized input rejected");
bool rejected = false;
try { await handler.CompileFilesAsync(Array.Empty<string>(), new CompilerOptions(), directory); }
catch (ArgumentException) { rejected = true; }
Check(rejected, "empty selection rejected");
rejected = false;
try { await handler.CompileFilesAsync(new[] { source }, new CompilerOptions { TargetVersion = LuaVersion.LuaJIT }, directory); }
catch (ArgumentException) { rejected = true; }
Check(rejected, "unsupported target rejected");
File.SetAttributes(source, File.GetAttributes(source) | FileAttributes.ReadOnly);
var readOnlySource = await handler.CompileFilesAsync(new[] { source }, new CompilerOptions(), directory);
Check(readOnlySource.SucceededCount == 1 && File.Exists(readOnlySource.Files[0].OutputPath), "read-only inputs compile without modifying source");
Check((File.GetAttributes(source) & FileAttributes.ReadOnly) != 0, "read-only source attribute preserved");
string largeInvalid = Path.Combine(directory, "large-invalid.lua");
await File.WriteAllTextAsync(largeInvalid, "local function = ???\n" + new string(' ', 2 * 1024 * 1024));
var earlyFailure = await handler.CompileFilesAsync(new[] { largeInvalid }, new CompilerOptions(), directory);
Check(earlyFailure.FailedCount == 1 && earlyFailure.Files[0].ErrorMessage.Contains("stdin", StringComparison.OrdinalIgnoreCase), "early syntax failure during pipe write returns Lua diagnostic");
Check(!Directory.EnumerateFiles(earlyFailure.OutputDirectory).Any(), "early syntax failure leaves no partial output");
Console.WriteLine($"PASS {assertions} compiler regression assertions; fixtures: {directory}");

static async Task<(int ExitCode, string Text)> RunLuaAsync(string runtime, string inputPath)
{
    string temporaryName = "runtime-" + Guid.NewGuid().ToString("N") + ".luac";
    string temporaryPath = Path.Combine(Path.GetDirectoryName(inputPath)!, temporaryName);
    File.Copy(inputPath, temporaryPath);
    var start = new ProcessStartInfo(runtime)
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(inputPath)! };
    start.ArgumentList.Add(temporaryName);
    using var process = Process.Start(start)!;
    Task<string> stdout = process.StandardOutput.ReadToEndAsync();
    Task<string> stderr = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    File.Delete(temporaryPath);
    string text = await stdout;
    string error = await stderr;
    if (error.Length > 0) text += error;
    return (process.ExitCode, text);
}
