namespace AcomaView.Core.Models;

public sealed class EbookDocument
{
    public required string Title { get; init; }
    public required IReadOnlyList<EbookChapter> Chapters { get; init; }
}
