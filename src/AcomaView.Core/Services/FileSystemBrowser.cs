using System.IO;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class FileSystemBrowser : IFileSystemBrowser
{
    private static readonly string[] SupportedExtensions =
        [".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tiff"];

    public IEnumerable<ImageFile> EnumerateImages(string folderPath)
    {
        return Directory.EnumerateFiles(folderPath)
            .Where(path => SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase)
            .Select(info => new ImageFile
            {
                FullPath = info.FullName,
                FileName = info.Name,
                SizeBytes = info.Length,
                LastModifiedUtc = info.LastWriteTimeUtc
            });
    }
}
