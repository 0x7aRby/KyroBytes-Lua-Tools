using System.Collections.Generic;
using System.Linq;

namespace KyroBytesLuaTools.Handlers;

public sealed record FileProcessingResult(string InputPath, string? OutputPath, bool Success, string ErrorMessage);

public sealed record BatchResult(IReadOnlyList<FileProcessingResult> Files, string OutputDirectory, bool Cancelled)
{
    public int TotalCount { get; init; }
    public int SucceededCount => Files.Count(file => file.Success);
    public int FailedCount => Files.Count(file => !file.Success);
    public int CompletedCount => Files.Count;
}
