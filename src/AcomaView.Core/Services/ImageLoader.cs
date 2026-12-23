using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AcomaView.Core.Services;

public sealed class ImageLoader : IImageLoader
{
    private const string OrientationQuery = "/app1/ifd/{ushort=274}";

    public Task<BitmapSource> LoadAsync(string path, int? decodePixelWidth = null, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var orientation = ReadExifOrientation(path);

            BitmapSource bitmap;
            try
            {
                bitmap = CreateBitmap(new Uri(path), decodePixelWidth, orientation);
            }
            catch (Exception) when (IsJpeg(path))
            {
                // Některé nástroje (např. Photopea) umí do JPEGu zapsat poškozená XMP/EXIF
                // metadata, na která je WPF/WIC dekodér přísný a shodí se, i když soubor je
                // jako obrázek v pořádku (GDI+ i prohlížeče ho načtou bez problémů). Záchranná
                // varianta proto odřízne veškeré APPn metadatové bloky a dekóduje jen čistá
                // obrazová data.
                var stripped = StripMetadataSegments(File.ReadAllBytes(path));
                bitmap = CreateBitmap(new MemoryStream(stripped), decodePixelWidth, orientation);
            }

            if (bitmap.CanFreeze)
                bitmap.Freeze();

            BitmapSource result = bitmap;
            if (IsMirrored(orientation))
            {
                var mirrored = new TransformedBitmap(bitmap, new ScaleTransform(-1, 1));
                mirrored.Freeze();
                result = mirrored;
            }

            return result;
        }, cancellationToken);
    }

    private static bool IsJpeg(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg";
    }

    private static BitmapImage CreateBitmap(Uri uri, int? decodePixelWidth, int orientation)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodePixelWidth is int width)
            bitmap.DecodePixelWidth = width;
        bitmap.Rotation = GetRotation(orientation);
        bitmap.UriSource = uri;
        bitmap.EndInit();
        return bitmap;
    }

    private static BitmapImage CreateBitmap(Stream stream, int? decodePixelWidth, int orientation)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodePixelWidth is int width)
            bitmap.DecodePixelWidth = width;
        bitmap.Rotation = GetRotation(orientation);
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        return bitmap;
    }

    /// <summary>
    /// Odřízne všechny APPn (0xFFE0-0xFFEF) a COM (0xFFFE) segmenty z JPEGu - zachová jen
    /// segmenty nutné pro dekódování obrazu (DQT/DHT/SOF/DRI/SOS a vlastní obrazová data).
    /// </summary>
    private static byte[] StripMetadataSegments(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
            return bytes;

        using var result = new MemoryStream(bytes.Length);
        result.WriteByte(bytes[0]);
        result.WriteByte(bytes[1]);

        var i = 2;
        while (i < bytes.Length - 1)
        {
            if (bytes[i] != 0xFF)
                break;

            var marker = bytes[i + 1];

            // SOS (Start of Scan) - za ní následují už jen entropově kódovaná obrazová data
            // a EOI, bez délkového prefixu; zkopírovat zbytek souboru beze zpracování.
            if (marker == 0xDA)
            {
                if (i + 4 > bytes.Length)
                    break;

                var sosLen = (bytes[i + 2] << 8) | bytes[i + 3];
                result.Write(bytes, i, 2 + sosLen);
                result.Write(bytes, i + 2 + sosLen, bytes.Length - (i + 2 + sosLen));
                break;
            }

            // Markery bez délkového pole (SOI, EOI, RSTn, TEM a bajty 0x01) - zkopírovat a dál.
            if (marker == 0xD8 || marker == 0xD9 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                result.WriteByte(bytes[i]);
                result.WriteByte(bytes[i + 1]);
                i += 2;
                continue;
            }

            if (i + 4 > bytes.Length)
                break;

            var len = (bytes[i + 2] << 8) | bytes[i + 3];
            var isMetadata = (marker >= 0xE0 && marker <= 0xEF) || marker == 0xFE;

            if (!isMetadata)
                result.Write(bytes, i, 2 + len);

            i += 2 + len;
        }

        return result.ToArray();
    }

    private static int ReadExifOrientation(string path)
    {
        try
        {
            var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count == 0)
                return 1;

            if (decoder.Frames[0].Metadata is BitmapMetadata metadata &&
                metadata.ContainsQuery(OrientationQuery) &&
                metadata.GetQuery(OrientationQuery) is ushort value)
            {
                return value;
            }
        }
        catch
        {
            // obrázek nemá EXIF orientaci nebo ji nelze přečíst - bez otočení
        }

        return 1;
    }

    private static Rotation GetRotation(int orientation) => orientation switch
    {
        3 or 4 => Rotation.Rotate180,
        5 or 6 => Rotation.Rotate90,
        7 or 8 => Rotation.Rotate270,
        _ => Rotation.Rotate0
    };

    private static bool IsMirrored(int orientation) => orientation is 2 or 4 or 5 or 7;
}
