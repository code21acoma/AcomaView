namespace AcomaView.Core.Models;

public sealed class EbookChapter
{
    public required string Title { get; init; }

    /// <summary>Skutečný soubor na disku (umožňuje relativní odkazy mezi kapitolami fungovat nativně).</summary>
    public string? FilePath { get; init; }

    /// <summary>Přímý HTML obsah - používá se, když kapitola nemá vlastní soubor na disku (FB2, MOBI).</summary>
    public string? Html { get; init; }
}
