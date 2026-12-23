namespace AcomaView.Core.Models;

public sealed class DjvuBookmark
{
    public required string Title { get; init; }

    public int? PageNumber { get; init; }

    public IReadOnlyList<DjvuBookmark> Children { get; init; } = [];
}
