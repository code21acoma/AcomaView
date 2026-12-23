namespace AcomaView.Core.Models;

public sealed class ImageFile
{
    public required string FullPath { get; init; }
    public required string FileName { get; init; }
    public long SizeBytes { get; init; }
    public DateTime LastModifiedUtc { get; init; }
}
