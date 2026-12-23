using System.IO;
using System.Net;
using System.Text;
using System.Xml.Linq;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class Fb2Reader : IEbookReader
{
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    public bool CanRead(string filePath) =>
        string.Equals(Path.GetExtension(filePath), ".fb2", StringComparison.OrdinalIgnoreCase);

    public EbookDocument Read(string filePath)
    {
        var doc = XDocument.Load(filePath);
        var root = doc.Root ?? throw new InvalidDataException("Neplatný FB2 soubor.");

        // Některé nástroje (typicky online konvertory) nekonzistentně "resetují" výchozí
        // namespace na vnitřních elementech (xmlns="") i když kořenový <FictionBook> má
        // namespace deklarovaný - takové elementy by pak zůstaly bez namespace a žádný
        // dotaz s fb2+"jméno" by je nenašel. Odstranění namespace úplně čte spolehlivě
        // jak takto poškozené soubory, tak běžné FB2 soubory se standardním namespace.
        foreach (var element in root.DescendantsAndSelf())
            element.Name = element.Name.LocalName;

        var bookTitle = root.Element("description")?
            .Element("title-info")?
            .Element("book-title")?
            .Value?.Trim();

        var body = root.Element("body")
            ?? throw new InvalidDataException("FB2 soubor neobsahuje <body>.");

        var images = root.Elements("binary")
            .Where(e => e.Attribute("id") is not null)
            .ToDictionary(
                e => (string)e.Attribute("id")!,
                e => ((string?)e.Attribute("content-type") ?? "image/jpeg", e.Value.Trim()));

        var chapters = new List<EbookChapter>();
        var index = 1;

        foreach (var section in body.Elements("section"))
        {
            var title = section.Element("title")?.Value?.Trim();
            var html = ConvertToHtml(section, images);
            chapters.Add(new EbookChapter
            {
                Title = string.IsNullOrWhiteSpace(title) ? $"Kapitola {index}" : title,
                Html = html
            });
            index++;
        }

        if (chapters.Count == 0)
            chapters.Add(new EbookChapter { Title = "Obsah", Html = ConvertToHtml(body, images) });

        return new EbookDocument
        {
            Title = string.IsNullOrWhiteSpace(bookTitle) ? Path.GetFileNameWithoutExtension(filePath) : bookTitle!,
            Chapters = chapters
        };
    }

    private static string ConvertToHtml(XElement element, Dictionary<string, (string MimeType, string Base64)> images)
    {
        var sb = new StringBuilder();
        // Explicitní meta charset je nutný, jinak si WebBrowser.NavigateToString u obsahu
        // s diakritikou domýšlí kódování špatně, i když je .NET string už správně dekódovaný.
        sb.Append("<html><head><meta charset=\"utf-8\"/></head><body>");
        AppendElement(element, images, sb);
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static void AppendElement(XElement element, Dictionary<string, (string MimeType, string Base64)> images, StringBuilder sb)
    {
        foreach (var child in element.Elements())
        {
            if (child.Name == "title")
                sb.Append("<h2>").Append(WebUtility.HtmlEncode(child.Value.Trim())).Append("</h2>");
            else if (child.Name == "subtitle")
                sb.Append("<h3>").Append(WebUtility.HtmlEncode(child.Value.Trim())).Append("</h3>");
            else if (child.Name == "p")
                sb.Append("<p>").Append(WebUtility.HtmlEncode(child.Value)).Append("</p>");
            else if (child.Name == "empty-line")
                sb.Append("<br/>");
            else if (child.Name == "image")
            {
                var href = (string?)child.Attribute(XLink + "href") ?? (string?)child.Attribute("href");
                var id = href?.TrimStart('#');
                if (id is not null && images.TryGetValue(id, out var image))
                    sb.Append($"<img src=\"data:{image.MimeType};base64,{image.Base64}\" style=\"max-width:100%\"/>");
            }
            else if (child.Name == "section")
                AppendElement(child, images, sb);
        }
    }
}
