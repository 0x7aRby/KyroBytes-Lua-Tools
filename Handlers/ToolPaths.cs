using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using System.Collections.Generic;

namespace KyroBytesLuaTools.Handlers;

public static class ToolPaths
{
    private static readonly object JavaLock = new();
    private static string? cachedJava;
    public static string BundledToolsDirectory => Path.Combine(AppContext.BaseDirectory, "LuaTools");
    public static string UserToolsDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KyroBytesLuaTools", "Tools");

    public static string? FindTool(string relativePath)
    {
        if (Path.IsPathRooted(relativePath) || relativePath.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("Tool paths must be relative to the tools directory.", nameof(relativePath));
        foreach (string directory in new[] { BundledToolsDirectory, UserToolsDirectory })
        {
            string candidate = Path.Combine(directory, relativePath);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static string? FindJava()
    {
        lock (JavaLock) return cachedJava ??= ResolveJava();
    }

    private static string? ResolveJava()
    {
        string? bundled = FindTool(Path.Combine("java", "bin", "java.exe"));
        if (bundled != null)
        {
            // Java canonicalizes its home to the long path, so a short alias alone cannot
            // fix native DLL loading from a Unicode installation directory.
            string home = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(bundled)!, ".."));
            return IsAscii(home) ? bundled : StageJava(home);
        }
        string? javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome))
        {
            string candidate = Path.Combine(javaHome, "bin", "java.exe");
            if (File.Exists(candidate)) return NativePath(candidate);
        }
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
        {
            try
            {
                string candidate = Path.Combine(directory.Trim().Trim('"'), "java.exe");
                if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate)) return NativePath(candidate);
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    // The Windows Java launcher resolves its own DLLs through the active ANSI code page.
    // A short alias keeps bundled Java usable from Arabic and other Unicode install paths.
    public static string NativePath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!OperatingSystem.IsWindows() || IsAscii(fullPath)) return fullPath;
        var shortPath = new StringBuilder(32768);
        uint length = GetShortPathName(fullPath, shortPath, (uint)shortPath.Capacity);
        return length > 0 && length < shortPath.Capacity ? shortPath.ToString() : fullPath;
    }

    public static string CreateToolWorkDirectory()
    {
        string root = Path.GetTempPath();
        if (!IsAscii(root)) root = GetAsciiRuntimeCacheRoot();
        string directory = Path.Combine(root, "KyroBytesLuaTools", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return NativePath(directory);
    }

    private static bool IsAscii(string value)
    {
        foreach (char c in value) if (c > 127) return false;
        return true;
    }

    private static string StageJava(string source)
    {
        string manifestPath = Path.Combine(Path.GetDirectoryName(source)!, "java-manifest.json");
        if (!File.Exists(manifestPath)) throw new IOException("The bundled Java integrity manifest is missing. Restore the complete application package.");
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        var manifest = JsonSerializer.Deserialize<RuntimeManifest>(manifestBytes) ?? throw new IOException("The Java integrity manifest is invalid.");
        if (manifest.Files == null || manifest.Files.Count == 0) throw new IOException("The Java integrity manifest is empty.");
        string stamp = Convert.ToHexString(SHA256.HashData(manifestBytes))[..16];
        string cacheRoot = GetAsciiRuntimeCacheRoot();
        string destination = Path.Combine(cacheRoot, "java-" + stamp);
        if (Directory.Exists(destination))
        {
            VerifyRuntimeFiles(destination, manifest);
            return Path.Combine(destination, "bin", "java.exe");
        }
        string staging = Path.Combine(cacheRoot, "install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var entry in manifest.Files)
            {
                string relative = ValidateManifestPath(entry.Key);
                string target = Path.Combine(staging, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(source, relative), target, false);
            }
            VerifyRuntimeFiles(staging, manifest);
            try { Directory.Move(staging, destination); }
            catch (IOException) when (Directory.Exists(destination)) { VerifyRuntimeFiles(destination, manifest); }
            return Path.Combine(destination, "bin", "java.exe");
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static string GetAsciiRuntimeCacheRoot()
    {
        string local = Path.Combine(UserToolsDirectory, "RuntimeCache");
        if (IsAscii(local)) { Directory.CreateDirectory(local); return local; }
        // A Unicode account name can make LOCALAPPDATA unusable for Java's native loader.
        // Create an ASCII per-user directory with its DACL set atomically at creation.
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User ?? throw new IOException("The current Windows user could not be identified.");
        string common = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KyroBytes-Runtime-" + user.Value);
        if (!IsAscii(common)) throw new IOException("Java needs an ASCII installation path on this Windows configuration. Move the complete application to an ASCII path.");
        var access = new DirectorySecurity();
        access.SetOwner(user);
        access.SetAccessRuleProtection(true, false);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        access.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        access.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        var info = new DirectoryInfo(common);
        if (info.Exists && ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !user.Equals(info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))))
            throw new IOException("The private Java runtime cache has unexpected ownership. Use an ASCII application path.");
        if (!info.Exists) info.Create(access);
        info.Refresh();
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !user.Equals(info.GetAccessControl().GetOwner(typeof(SecurityIdentifier))))
            throw new IOException("The private Java runtime cache has unexpected ownership. Use an ASCII application path.");
        info.SetAccessControl(access);
        return common;
    }

    private static string ValidateManifestPath(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("..", StringComparison.Ordinal))
            throw new IOException("The Java integrity manifest contains an invalid path.");
        return relative.Replace('/', Path.DirectorySeparatorChar);
    }

    private static void VerifyRuntimeFiles(string directory, RuntimeManifest manifest)
    {
        foreach (var entry in manifest.Files!)
        {
            string file = Path.Combine(directory, ValidateManifestPath(entry.Key));
            using var stream = File.OpenRead(file);
            string observed = Convert.ToHexString(SHA256.HashData(stream));
            if (!observed.Equals(entry.Value, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The bundled Java runtime failed its integrity check. Restore the complete application package.");
        }
    }

    private sealed class RuntimeManifest
    {
        public Dictionary<string, string>? Files { get; set; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string path, StringBuilder shortPath, uint capacity);
}
