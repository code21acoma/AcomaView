using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using AcomaView.Core.Models;

namespace AcomaView.Views;

public partial class EbookReaderWindow : Window
{
    private const int ScrollStep = 100;
    private const string StyleElementId = "acomaview-style";
    private static readonly Regex ExistingStyleBlock = new(
        "<style id=\"acomaview-style\">.*?</style>", RegexOptions.Singleline);
    // Starší WebBrowser (IE ActiveX) hostovaný přes HwndHost nativní klávesové zprávy pro
    // stránku (když má fokus obsah, ne okno) do WPF PreviewKeyDown nespolehlivě/vůbec nepropustí -
    // proto se +/- zachytává přímo v JS a předává do C# přes ObjectForScripting.
    private static readonly Regex ExistingScriptBlock = new(
        "<script id=\"acomaview-keybridge\">.*?</script>", RegexOptions.Singleline);
    private static readonly Regex HeadCloseTag = new("</head>", RegexOptions.IgnoreCase);
    private static readonly Regex HeadOpenTag = new("<head[^>]*>", RegexOptions.IgnoreCase);
    private static readonly Regex HtmlOpenTag = new("<html[^>]*>", RegexOptions.IgnoreCase);
    private static readonly Regex ImgTagWithoutOverride = new("<img(?![^>]*data-acomaview-img)", RegexOptions.IgnoreCase);
    private static readonly Regex PreserveAspectRatioNone = new(
        "preserveAspectRatio\\s*=\\s*[\"']none[\"']", RegexOptions.IgnoreCase);
    // SVG s width/height="100%" je typicky celostránkový obal obálky (Calibre apod.) - takový
    // chceme skutečně roztáhnout na celou stránku; obyčejné vložené SVG ilustrace tyto atributy nemají.
    private static readonly Regex CoverSvgOpenTag = new(
        "<svg(?=[^>]*\\bwidth=[\"']100%[\"'])(?=[^>]*\\bheight=[\"']100%[\"'])(?![^>]*data-acomaview-svg)",
        RegexOptions.IgnoreCase);
    // Reálná navigace na file:// (Navigate/Refresh) blokuje spouštění <script> v obsahu (IE
    // "Local Machine Zone" omezení) a může uživateli zobrazit bezpečnostní dotaz na povolení
    // obsahu. Proto se u souborových kapitol (EPUB) všechny místní obrázky a CSS před zobrazením
    // vloží přímo do HTML (data: URI, inline <style>) a použije se NavigateToString - obsah pak
    // nic nedotahuje přes file://, takže není co blokovat ani na co se ptát.
    private static readonly Regex LinkStylesheetTag = new(
        "<link[^>]*\\brel=[\"']stylesheet[\"'][^>]*\\bhref=[\"']([^\"']+)[\"'][^>]*/?>", RegexOptions.IgnoreCase);
    private static readonly Regex ImgSrcAttribute = new(
        "(<img\\b[^>]*\\bsrc=)[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
    // Obálka bývá vložená jako SVG <image xlink:href="..."> (ne <img src="...">), typicky na titulní stránce.
    private static readonly Regex SvgImageHrefAttribute = new(
        "(<image\\b[^>]*\\b(?:xlink:href|href)=)[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);

    private readonly EbookDocument _document;
    private int _fontSizePercent = 100;
    private bool _suppressSelectionNavigation;

    private bool _isFullScreen;
    private WindowStyle _windowStyleBeforeFullScreen;
    private ResizeMode _resizeModeBeforeFullScreen;
    private WindowState _windowStateBeforeFullScreen;
    private Rect _boundsBeforeFullScreen;
    private GridLength _sidebarWidthBeforeFullScreen;

    public EbookReaderWindow(EbookDocument document)
    {
        InitializeComponent();
        _document = document;

        ContentBrowser.ObjectForScripting = new EbookScriptBridge(this);

        Title = $"{document.Title} — Čtečka e-knih";
        BookTitleText.Text = document.Title;

        // Styl se vkládá přímo do HTML před vykreslením (ne dodatečně přes DOM),
        // protože starší WebBrowser (IE) ovládací prvek dodatečné úpravy DOM nepřebírá spolehlivě.
        foreach (var chapter in document.Chapters)
        {
            if (chapter.FilePath is { } path)
                WriteStyleIntoFile(path, _fontSizePercent);
        }

        ChapterList.ItemsSource = document.Chapters
            .Select((chapter, index) => $"{index + 1}. {chapter.Title}")
            .ToList();

        if (document.Chapters.Count > 0)
            ChapterList.SelectedIndex = 0;

        UpdateNavigationButtons();
    }

    private void ChapterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionNavigation)
            return;

        NavigateToChapter(ChapterList.SelectedIndex);
    }

    private void NavigateToChapter(int index)
    {
        if (index < 0 || index >= _document.Chapters.Count)
            return;

        var chapter = _document.Chapters[index];
        if (chapter.FilePath is { } path)
            LoadChapterFile(path);
        else
            ContentBrowser.NavigateToString(BuildStyledHtml(chapter.Html ?? string.Empty, _fontSizePercent));

        UpdateNavigationButtons();
    }

    private void LoadChapterFile(string path)
    {
        string html;
        try
        {
            html = File.ReadAllText(path);
        }
        catch
        {
            ContentBrowser.Navigate(new Uri(path));
            return;
        }

        var baseDirectory = Path.GetDirectoryName(path);
        if (baseDirectory is not null)
            html = InlineLocalResources(html, baseDirectory);

        ContentBrowser.NavigateToString(BuildStyledHtml(html, _fontSizePercent));
    }

    private static string InlineLocalResources(string html, string baseDirectory)
    {
        html = LinkStylesheetTag.Replace(html, m =>
        {
            var href = m.Groups[1].Value;
            if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return m.Value;

            try
            {
                var cssPath = Path.GetFullPath(Path.Combine(baseDirectory, Uri.UnescapeDataString(href)));
                return $"<style>{File.ReadAllText(cssPath)}</style>";
            }
            catch
            {
                return string.Empty;
            }
        });

        html = ImgSrcAttribute.Replace(html, m => InlineImageSource(m, baseDirectory));
        return SvgImageHrefAttribute.Replace(html, m => InlineImageSource(m, baseDirectory));
    }

    private static string InlineImageSource(Match m, string baseDirectory)
    {
        var prefix = m.Groups[1].Value;
        var src = m.Groups[2].Value;
        if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return m.Value;

        try
        {
            var imgPath = Path.GetFullPath(Path.Combine(baseDirectory, Uri.UnescapeDataString(src)));
            var mime = Path.GetExtension(imgPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".svg" => "image/svg+xml",
                ".webp" => "image/webp",
                _ => "application/octet-stream"
            };
            var base64 = Convert.ToBase64String(File.ReadAllBytes(imgPath));
            return $"{prefix}\"data:{mime};base64,{base64}\"";
        }
        catch
        {
            return m.Value;
        }
    }

    private void Previous_Click(object sender, RoutedEventArgs e)
    {
        if (ChapterList.SelectedIndex > 0)
            ChapterList.SelectedIndex--;
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (ChapterList.SelectedIndex < _document.Chapters.Count - 1)
            ChapterList.SelectedIndex++;
    }

    private void FontDecrease_Click(object sender, RoutedEventArgs e) => ChangeFontSize(-10);

    private void FontIncrease_Click(object sender, RoutedEventArgs e) => ChangeFontSize(10);

    private void ChangeFontSize(int delta)
    {
        _fontSizePercent = Math.Clamp(_fontSizePercent + delta, 60, 250);

        foreach (var chapter in _document.Chapters)
        {
            if (chapter.FilePath is { } chapterPath)
                WriteStyleIntoFile(chapterPath, _fontSizePercent);
        }

        if (ChapterList.SelectedIndex < 0 || ChapterList.SelectedIndex >= _document.Chapters.Count)
            return;

        var current = _document.Chapters[ChapterList.SelectedIndex];
        if (current.FilePath is { } path)
            LoadChapterFile(path);
        else
            ContentBrowser.NavigateToString(BuildStyledHtml(current.Html ?? string.Empty, _fontSizePercent));
    }

    private void ContentBrowser_LoadCompleted(object sender, NavigationEventArgs e)
    {
        SyncChapterSelectionWithCurrentPage(e.Uri);
    }

    private void SyncChapterSelectionWithCurrentPage(Uri? uri)
    {
        if (uri is null || !uri.IsFile)
            return;

        var index = -1;
        for (var i = 0; i < _document.Chapters.Count; i++)
        {
            if (string.Equals(_document.Chapters[i].FilePath, uri.LocalPath, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0 || ChapterList.SelectedIndex == index)
            return;

        _suppressSelectionNavigation = true;
        ChapterList.SelectedIndex = index;
        _suppressSelectionNavigation = false;
        UpdateNavigationButtons();
    }

    private static void WriteStyleIntoFile(string filePath, int fontSizePercent)
    {
        try
        {
            var html = File.ReadAllText(filePath);
            var updated = BuildStyledHtml(html, fontSizePercent);
            if (updated != html)
                File.WriteAllText(filePath, updated);
        }
        catch
        {
            // Pokud se styl nepodaří zapsat, kapitola se zobrazí ve výchozím vzhledu knihy.
        }
    }

    private static string BuildStyledHtml(string html, int fontSizePercent)
    {
        var css =
            // html/body potřebují explicitní výšku, jinak se % výška SVG obalu u titulní stránky
            // propočítá jako 0 (procentní výška bez explicitní výšky rodiče se v CSS ignoruje).
            "html, body { height: 100% !important; } " +
            "html body, html body p, html body div, html body span, html body li { " +
            "font-family: Georgia, Cambria, 'Segoe UI', serif !important; " +
            "font-size: " + fontSizePercent + "% !important; line-height: 1.6 !important; } " +
            "html body { margin: 24px 32px !important; color: #202020 !important; background: #fdfdf6 !important; } " +
            "html body img { max-width: 100% !important; width: auto !important; " +
            "height: auto !important; display: block !important; } " +
            // Obyčejné (nepokrývající) vložené SVG ilustrace jen omezit, aby nepřetekly stránku.
            "html body svg { max-width: 100% !important; height: auto !important; }";
        var styleBlock = $"<style id=\"{StyleElementId}\">{css}</style>";

        html = ExistingStyleBlock.IsMatch(html)
            ? ExistingStyleBlock.Replace(html, styleBlock)
            : InsertStyleBlock(html, styleBlock);

        const string script =
            "<script id=\"acomaview-keybridge\">document.addEventListener('keydown', function(e) { " +
            "try { window.external.HandleContentKeyDown(e.key, e.ctrlKey, e.altKey); } catch (ex) {} " +
            "});</script>";

        html = ExistingScriptBlock.IsMatch(html)
            ? ExistingScriptBlock.Replace(html, script)
            : InsertStyleBlock(html, script);

        // Vlastní inline styl na každém <img> má nejvyšší možnou prioritu a porazí jakékoliv
        // CSS knihy bez ohledu na jeho specificitu - zachová původní poměr stran obrázku.
        html = ImgTagWithoutOverride.Replace(html,
            "<img data-acomaview-img=\"1\" style=\"max-width:100% !important;width:auto !important;height:auto !important;\"");

        // Cover stránky (typicky od Calibre) často vkládají obrázek jako <svg><image .../></svg>
        // s preserveAspectRatio="none", což SVG motor nutí roztáhnout obrázek bez ohledu na CSS.
        html = PreserveAspectRatioNone.Replace(html, "preserveAspectRatio=\"xMidYMid meet\"");

        // Celostránkové cover SVG (width/height="100%") polohovat fixně vůči celé stránce -
        // obchází problém, že % výška bez explicitní výšky rodičovských <div> jinak nefunguje.
        return CoverSvgOpenTag.Replace(html,
            "<svg data-acomaview-svg=\"1\" style=\"position:fixed !important;top:0 !important;left:0 !important;" +
            "right:0 !important;bottom:0 !important;margin:auto !important;width:auto !important;" +
            "height:auto !important;max-width:100% !important;max-height:100% !important;display:block !important;\"");
    }

    private static string InsertStyleBlock(string html, string styleBlock)
    {
        // Vložit na konec <head>, aby bylo v pořadí zdroje poslední a při shodné specificitě
        // přebilo vlastní CSS knihy (mezi !important pravidly rozhoduje pořadí jen při shodné specificitě).
        var headCloseMatch = HeadCloseTag.Match(html);
        if (headCloseMatch.Success)
            return html.Insert(headCloseMatch.Index, styleBlock);

        var headOpenMatch = HeadOpenTag.Match(html);
        if (headOpenMatch.Success)
            return html.Insert(headOpenMatch.Index + headOpenMatch.Length, styleBlock);

        var htmlMatch = HtmlOpenTag.Match(html);
        if (htmlMatch.Success)
            return html.Insert(htmlMatch.Index + htmlMatch.Length, $"<head>{styleBlock}</head>");

        return styleBlock + html;
    }

    private void UpdateNavigationButtons()
    {
        PreviousButton.IsEnabled = ChapterList.SelectedIndex > 0;
        NextButton.IsEnabled = ChapterList.SelectedIndex < _document.Chapters.Count - 1;
    }

    private void FullScreen_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11 || e.Key == Key.Enter)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _isFullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            Previous_Click(this, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Right)
        {
            Next_Click(this, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            ScrollContent(ScrollStep);
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            ScrollContent(-ScrollStep);
            e.Handled = true;
        }
        else if (IsPlusMinusKey(e.Key, '+'))
        {
            ChangeFontSize(10);
            e.Handled = true;
        }
        else if (IsPlusMinusKey(e.Key, '-'))
        {
            ChangeFontSize(-10);
            e.Handled = true;
        }
    }

    private static bool IsPlusMinusKey(Key key, char expected) =>
        KeyboardLayoutHelper.IsPlusMinusKey(key, expected);

    // Volá JS vložený do kapitoly (BuildStyledHtml) - PreviewKeyDown klávesu nezachytí, když má fokus obsah WebBrowser.
    internal void HandleContentKeyDown(string key, bool ctrlKey, bool altKey)
    {
        if (ctrlKey || altKey)
            return;

        if (key is "+" or "Add")
            ChangeFontSize(10);
        else if (key is "-" or "Subtract")
            ChangeFontSize(-10);
    }

    private void ScrollContent(int deltaY)
    {
        try
        {
            // WebBrowser (IE ActiveX) nemá přímý WPF API pro scroll - "eval" je vždy dostupná
            // globální funkce stránky, přes kterou lze zavolat window.scrollBy jako u kolečka myši.
            ContentBrowser.InvokeScript("eval", $"window.scrollBy(0, {deltaY});");
        }
        catch (Exception)
        {
            // Stránka ještě nemusí být načtená (např. hned po navigaci) - šipka se jen ignoruje.
        }
    }

    private void ToggleFullScreen()
    {
        _isFullScreen = !_isFullScreen;

        if (_isFullScreen)
        {
            _windowStyleBeforeFullScreen = WindowStyle;
            _resizeModeBeforeFullScreen = ResizeMode;
            _windowStateBeforeFullScreen = WindowState;
            _boundsBeforeFullScreen = new Rect(Left, Top, Width, Height);
            _sidebarWidthBeforeFullScreen = SidebarColumn.Width;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;

            var bounds = MonitorHelper.GetCurrentMonitorBoundsInDips(this);
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;

            RootGrid.Margin = new Thickness(0);
            SidebarColumn.Width = new GridLength(0);
            TopBarGrid.Visibility = Visibility.Collapsed;
            SidebarPanel.Visibility = Visibility.Collapsed;
            BottomButtonsPanel.Visibility = Visibility.Collapsed;
            ContentBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            WindowStyle = _windowStyleBeforeFullScreen;
            ResizeMode = _resizeModeBeforeFullScreen;

            if (_windowStateBeforeFullScreen == WindowState.Normal)
            {
                Left = _boundsBeforeFullScreen.Left;
                Top = _boundsBeforeFullScreen.Top;
                Width = _boundsBeforeFullScreen.Width;
                Height = _boundsBeforeFullScreen.Height;
            }

            WindowState = _windowStateBeforeFullScreen;

            RootGrid.Margin = new Thickness(8);
            SidebarColumn.Width = _sidebarWidthBeforeFullScreen;
            TopBarGrid.Visibility = Visibility.Visible;
            SidebarPanel.Visibility = Visibility.Visible;
            BottomButtonsPanel.Visibility = Visibility.Visible;
            ContentBorder.BorderThickness = new Thickness(1);
        }
    }
}

// ObjectForScripting vyžaduje veřejnou, COM-visible třídu - voláno z JS přes window.external.
[ComVisible(true)]
public sealed class EbookScriptBridge
{
    private readonly EbookReaderWindow _owner;

    public EbookScriptBridge(EbookReaderWindow owner) => _owner = owner;

    public void HandleContentKeyDown(string key, bool ctrlKey, bool altKey) =>
        _owner.HandleContentKeyDown(key, ctrlKey, altKey);
}
