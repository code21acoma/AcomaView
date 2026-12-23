using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class EpubReader : IEbookReader
{
    public bool CanRead(string filePath) =>
        string.Equals(Path.GetExtension(filePath), ".epub", StringComparison.OrdinalIgnoreCase);

    public EbookDocument Read(string filePath)
    {
        var extractDir = GetExtractDirectory(filePath);
        if (!Directory.Exists(extractDir) || Directory.GetFiles(extractDir).Length == 0)
        {
            Directory.CreateDirectory(extractDir);
            ZipFile.ExtractToDirectory(filePath, extractDir, overwriteFiles: true);
        }

        var containerPath = Path.Combine(extractDir, "META-INF", "container.xml");
        if (!File.Exists(containerPath))
            throw new InvalidDataException("Soubor EPUB neobsahuje META-INF/container.xml.");

        XNamespace cns = "urn:oasis:names:tc:opendocument:xmlns:container";
        var containerDoc = XDocument.Load(containerPath);
        var opfRelativePath = containerDoc.Descendants(cns + "rootfile")
            .Select(e => (string?)e.Attribute("full-path"))
            .FirstOrDefault() ?? throw new InvalidDataException("Chybí odkaz na OPF soubor.");

        var opfPath = Path.Combine(extractDir, ToOsPath(opfRelativePath));
        if (!File.Exists(opfPath))
            throw new InvalidDataException($"OPF soubor '{opfRelativePath}' nebyl nalezen.");

        var opfDir = GetDirectory(opfRelativePath);
        var opfDoc = XDocument.Load(opfPath);

        XNamespace opf = "http://www.idpf.org/2007/opf";
        XNamespace dc = "http://purl.org/dc/elements/1.1/";

        var title = opfDoc.Descendants(dc + "title").FirstOrDefault()?.Value?.Trim();

        var manifest = opfDoc.Descendants(opf + "manifest").FirstOrDefault()?
            .Elements(opf + "item")
            .Where(e => e.Attribute("id") is not null && e.Attribute("href") is not null)
            .ToDictionary(
                e => (string)e.Attribute("id")!,
                e => CombinePath(opfDir, (string)e.Attribute("href")!));

        var spineIds = opfDoc.Descendants(opf + "spine").FirstOrDefault()?
            .Elements(opf + "itemref")
            .Select(e => (string?)e.Attribute("idref"))
            .Where(id => id is not null)
            .Select(id => id!)
            .ToList() ?? [];

        var chapters = new List<EbookChapter>();
        var index = 1;

        foreach (var id in spineIds)
        {
            if (manifest is null || !manifest.TryGetValue(id, out var href))
                continue;

            var fullPath = Path.Combine(extractDir, ToOsPath(href));
            if (!File.Exists(fullPath))
                continue;

            var xhtml = File.ReadAllText(fullPath);
            var chapterTitle = ExtractHeading(xhtml) ?? $"Kapitola {index}";

            chapters.Add(new EbookChapter { Title = chapterTitle, FilePath = fullPath, Html = null });
            index++;
        }

        if (chapters.Count == 0)
            throw new InvalidDataException("V EPUB souboru se nepodařilo najít žádnou kapitolu.");

        return new EbookDocument
        {
            Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(filePath) : title!,
            Chapters = chapters
        };
    }

    private static string GetExtractDirectory(string epubPath)
    {
        var hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(epubPath))))[..8];
        var name = $"{Path.GetFileNameWithoutExtension(epubPath)}_{hash}";
        return Path.Combine(Path.GetTempPath(), "AcomaView_Ebooks", name);
    }

    private static string ToOsPath(string zipRelativePath) =>
        zipRelativePath.Replace('/', Path.DirectorySeparatorChar);

    private static string GetDirectory(string path) =>
        Path.GetDirectoryName(path)?.Replace('\\', '/') ?? string.Empty;

    private static string CombinePath(string baseDir, string relative) =>
        string.IsNullOrEmpty(baseDir) ? NormalizePath(relative) : NormalizePath($"{baseDir}/{relative}");

    private static string NormalizePath(string path)
    {
        var stack = new Stack<string>();
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0 || part == ".")
                continue;
            if (part == "..")
            {
                if (stack.Count > 0)
                    stack.Pop();
                continue;
            }
            stack.Push(part);
        }

        return string.Join("/", stack.Reverse());
    }

    private static string? ExtractHeading(string xhtml)
    {
        var match = Regex.Match(xhtml, "<h[1-3][^>]*>(.*?)</h[1-3]>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
            return null;

        var text = Regex.Replace(match.Groups[1].Value, "<[^>]+>", string.Empty).Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
