using System.Net;
using System.Net.Http;
using KyroBytesLuaTools.Handlers;

string root = AppContext.BaseDirectory;
byte[] good = await File.ReadAllBytesAsync(Path.Combine(root, "LuaTools/unluac.jar"));
string fixture = Path.Combine(AppContext.BaseDirectory, "LuaTools");
Directory.CreateDirectory(fixture);

int checks=0;
void Check(bool condition,string name) { if(!condition) throw new Exception(name); checks++; Console.WriteLine("PASS "+name); }
Check(ToolsDownloader.IsValidRecoveryComponent(Path.Combine(fixture,"unluac.jar")),"genuine pinned jar");
string cases=Path.Combine(Path.GetTempPath(),"KyroDependencyCases-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(cases);
string corrupt=Path.Combine(cases,"invalid.jar"); await File.WriteAllTextAsync(corrupt,"<html>server error</html>");
Check(!ToolsDownloader.IsValidRecoveryComponent(corrupt),"HTML rejected");
byte[] changed=(byte[])good.Clone(); changed[^1]^=1; await File.WriteAllBytesAsync(corrupt,changed);
Check(!ToolsDownloader.IsValidRecoveryComponent(corrupt),"tampered jar rejected");
var status=await ToolsDownloader.CheckRecoveryStatusAsync(); Check(status.IsReady,"offline Java and jar startup probe");
string restored=Path.Combine(cases,"restore"); var handler=new ResponseHandler(good); using(var downloader=new ToolsDownloader(restored,handler)) {await downloader.EnsureToolsExistAsync(); await downloader.EnsureToolsExistAsync();}
Check(handler.Calls==1,"verified repeat avoids network"); Check(ToolsDownloader.IsValidRecoveryComponent(Path.Combine(restored,"unluac.jar")),"repair verified jar");
string failures=Path.Combine(cases,"failures"); var badHandler=new ResponseHandler(changed); using(var downloader=new ToolsDownloader(failures,badHandler)) {try {await downloader.EnsureToolsExistAsync();throw new Exception("bad accepted");}catch(InvalidDataException){checks++;}}
Check(!File.Exists(Path.Combine(failures,"unluac.jar")),"tampered download never installed"); Check(!Directory.EnumerateFiles(failures).Any(),"failure leaves no partial download");
string cancelled=Path.Combine(cases,"cancel"); using(var downloader=new ToolsDownloader(cancelled,new ResponseHandler(good))) { using var cts=new CancellationTokenSource();cts.Cancel();try{await downloader.EnsureToolsExistAsync(cts.Token);throw new Exception("cancel accepted");}catch(OperationCanceledException){checks++;}}
Check(!Directory.Exists(cancelled),"cancellation writes nothing");
Check(ToolPaths.CreateToolWorkDirectory().All(c=>c<128),"ASCII work directory");
Console.WriteLine("DEPENDENCY CHECKS PASSED: "+checks);
static void CopyDirectory(string source,string target) {Directory.CreateDirectory(target); foreach(string file in Directory.GetFiles(source))File.Copy(file,Path.Combine(target,Path.GetFileName(file)),true);foreach(string dir in Directory.GetDirectories(source)) CopyDirectory(dir,Path.Combine(target,Path.GetFileName(dir)));}
sealed class ResponseHandler(byte[] bytes):HttpMessageHandler {public int Calls;protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes),RequestMessage=request});}}