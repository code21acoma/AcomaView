using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using AcomaView.Core.Models;

namespace AcomaView.ViewModels;

public partial class ImageItemViewModel : ObservableObject
{
    public ImageFile File { get; }
    public string FileName => File.FileName;
    public string FullPath => File.FullPath;
    public string FileSizeText => FormatSize(File.SizeBytes);
    public string ModifiedText => File.LastModifiedUtc.ToLocalTime().ToString("dd.MM.yyyy / HH:mm:ss");
    public string FileTypeText => GetFileTypeDescription(Path.GetExtension(FullPath));
    public string CompressionText => GetCompressionDescription(Path.GetExtension(FullPath));

    public ImageItemViewModel(ImageFile file)
    {
        File = file;
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / 1024.0 / 1024.0:0.#} MB"
    };

    private static string GetFileTypeDescription(string extension) => extension.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "JPEG",
        ".jfif" => "JFIF (JPEG)",
        ".png" => "PNG",
        ".bmp" => "Bitmap (BMP)",
        ".gif" => "GIF",
        ".tiff" or ".tif" => "TIFF",
        _ => extension.TrimStart('.').ToUpperInvariant()
    };

    private static string GetCompressionDescription(string extension) => extension.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".jfif" => "JPEG (ztrátová)",
        ".png" => "Deflate (bezztrátová)",
        ".bmp" => "bez komprese",
        ".gif" => "LZW (bezztrátová)",
        ".tiff" or ".tif" => "proměnlivá (dle souboru)",
        _ => "neznámá"
    };
}
