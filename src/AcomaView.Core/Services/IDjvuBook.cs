using System.Windows.Media.Imaging;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

/// <summary>
/// Otevřený DjVu dokument - stránky jsou (na rozdíl od epub/fb2/mobi) naskenované obrázky,
/// proto se vykreslují na vyžádání a výsledek se mezipaměťuje v rámci instance.
/// </summary>
public interface IDjvuBook
{
    string Title { get; }

    int PageCount { get; }

    IReadOnlyList<DjvuBookmark> Bookmarks { get; }

    /// <summary>Vykreslí stránku (1-based číslo) jako bitmapu. Výsledek je mezipaměťovaný.</summary>
    BitmapSource RenderPage(int pageNumber);
}
