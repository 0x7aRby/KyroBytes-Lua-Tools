using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KyroBytesLuaTools.Handlers;

public static class FileSelection
{
    public static IReadOnlyList<string> Collect(IEnumerable<string> paths, string[] extensions, Action<string>? warning = null)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>(paths.Reverse());
        while (pending.TryPop(out string? item))
        {
            try
            {
                string path = Path.GetFullPath(item);
                if (Directory.Exists(path))
                {
                    if (!visited.Add(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) continue;
                    foreach (string child in Directory.EnumerateFileSystemEntries(path).OrderByDescending(value => value, StringComparer.OrdinalIgnoreCase))
                        pending.Push(child);
                }
                else if (File.Exists(path) && extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                {
                    files.Add(path);
                    if (files.Count >= 10000) { warning?.Invoke("The selection is limited to 10,000 files per batch."); break; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warning?.Invoke($"Could not read {item}: {ex.Message}");
            }
        }
        return files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
