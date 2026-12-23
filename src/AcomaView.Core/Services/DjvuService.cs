using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;
using OfficeIMO.DjVu;
using OfficeIMO.Drawing;

namespace AcomaView.Core.Services;

public sealed class DjvuService : IDjvuService
{
    public bool IsSupported(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext is ".djvu" or ".djv";
    }

    public IDjvuBook Open(string filePath)
    {
        var document = DjVuDocument.Load(filePath, new DjVuLoadOptions(), CancellationToken.None);
        return new DjvuBook(document, Path.GetFileNameWithoutExtension(filePath));
    }

    private sealed class DjvuBook : IDjvuBook
    {
        private readonly DjVuDocument _document;
        private readonly Dictionary<int, BitmapSource> _pageCache = new();

        public DjvuBook(DjVuDocument document, string fallbackTitle)
        {
            _document = document;
            Title = fallbackTitle;
            Bookmarks = MapBookmarks(document.Bookmarks);
        }

        public string Title { get; }

        public int PageCount => _document.Pages.Count;

        public IReadOnlyList<DjvuBookmark> Bookmarks { get; }

        public BitmapSource RenderPage(int pageNumber)
        {
            if (_pageCache.TryGetValue(pageNumber, out var cached))
                return cached;

            if (pageNumber < 1 || pageNumber > _document.Pages.Count)
                throw new ArgumentOutOfRangeException(nameof(pageNumber));

            var page = _document.Pages[pageNumber - 1];
            BitmapSource bitmap;

            try
            {
                var exported = page.ToImage(
                    new OfficeImageExportOptions { Format = OfficeImageExportFormat.Png },
                    renderOptions: null,
                    CancellationToken.None);

                using var stream = new MemoryStream(exported.Bytes);
                var decoded = new BitmapImage();
                decoded.BeginInit();
                decoded.CacheOption = BitmapCacheOption.OnLoad;
                decoded.StreamSource = stream;
                decoded.EndInit();
                decoded.Freeze();
                bitmap = decoded;
            }
            catch (InvalidDataException)
            {
                // Některé (zřejmě poškozené nebo nekompletně naskenované) stránky v souboru mají
                // jen INFO chunk bez jakékoli obrazové vrstvy (Sjbz/BG44/FG44) - knihovna v tom
                // případě hlásí "no supported image layer". Místo chyby se zobrazí prázdná bílá
                // stránka ve správném rozměru, aby čtení plynule pokračovalo dál.
                bitmap = CreateBlankPage(page.Width, page.Height);
            }

            _pageCache[pageNumber] = bitmap;
            return bitmap;
        }

        private static BitmapSource CreateBlankPage(int width, int height)
        {
            width = Math.Max(width, 1);
            height = Math.Max(height, 1);

            var blank = new DrawingVisual();
            using (var context = blank.RenderOpen())
                context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(blank);
            bitmap.Freeze();
            return bitmap;
        }

        private static IReadOnlyList<DjvuBookmark> MapBookmarks(IReadOnlyList<OfficeIMO.DjVu.DjVuBookmark> bookmarks) =>
            bookmarks
                .Select(b => new DjvuBookmark
                {
                    Title = b.Title,
                    PageNumber = b.PageNumber,
                    Children = MapBookmarks(b.Children)
                })
                .ToList();
    }
}
