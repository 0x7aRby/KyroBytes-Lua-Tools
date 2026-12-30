namespace KyroBytesLuaTools.Handlers;
// The production enum belongs to LuaDecompilerEngine.cs; this test project isolates compiler behavior.
public enum LuaVersion { Unknown, Lua51, Lua52, Lua53, Lua54, LuaJIT }
public static class LuaDecompilerEngine
{
    public static string DescribeVersion(LuaVersion version) => version.ToString();
}
