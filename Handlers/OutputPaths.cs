using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytesLuaTools.Handlers;

public static class OutputPaths
{
    public static string GetDefaultOutputDirectory(string folderName)
    {
        string parent = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(parent)) parent = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(parent)) parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KyroBytesLuaTools", "Results");
        return Path.Combine(parent, folderName);
    }

    public static string CreateSessionDirectory(string rootDirectory)
    {
        string directory = Path.Combine(Path.GetFullPath(rootDirectory), $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    public static string CommitFile(string temporaryPath, string directory, string suggestedFileName)
    {
        Directory.CreateDirectory(directory);
        string name = Path.GetFileName(suggestedFileName);
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An output file name is required.", nameof(suggestedFileName));
        string stem = Path.GetFileNameWithoutExtension(name);
        string extension = Path.GetExtension(name);
        if (stem.Length > 120) stem = stem.Substring(0, 120);
        for (int index = 0; ; index++)
        {
            string destination = Path.Combine(directory, index == 0 ? stem + extension : $"{stem} ({index + 1}){extension}");
            try { File.Move(temporaryPath, destination, overwrite: false); return destination; }
            catch (IOException) when (File.Exists(destination)) { }
        }
    }

    public static async Task<string> WriteTextAsync(string directory, string name, string text, CancellationToken token = default)
    {
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.partial");
        try
        {
            await File.WriteAllTextAsync(temporaryPath, text, new UTF8Encoding(false), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return CommitFile(temporaryPath, directory, name);
        }
        finally { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
    }
}
