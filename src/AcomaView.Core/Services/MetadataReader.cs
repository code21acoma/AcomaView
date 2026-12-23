using System.Windows.Media.Imaging;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class MetadataReader : IMetadataReader
{
    private static readonly Dictionary<int, string> IfdTagNames = new()
    {
        [256] = "Šířka obrazu",
        [257] = "Výška obrazu",
        [271] = "Výrobce fotoaparátu",
        [272] = "Model fotoaparátu",
        [274] = "Orientace",
        [282] = "Rozlišení X (DPI)",
        [283] = "Rozlišení Y (DPI)",
        [296] = "Jednotka rozlišení",
        [305] = "Software",
        [306] = "Datum a čas úpravy",
        [315] = "Autor",
        [33432] = "Autorská práva"
    };

    private static readonly Dictionary<int, string> ExifTagNames = new()
    {
        [33434] = "Expoziční čas",
        [33437] = "Clonové číslo (f/)",
        [34850] = "Expoziční program",
        [34855] = "ISO citlivost",
        [36867] = "Datum a čas pořízení",
        [36868] = "Datum a čas digitalizace",
        [37377] = "Rychlost závěrky (EV)",
        [37378] = "Hodnota clony (EV)",
        [37380] = "Korekce expozice (EV)",
        [37381] = "Max. clona objektivu",
        [37383] = "Režim měření expozice",
        [37384] = "Zdroj světla",
        [37385] = "Blesk",
        [37386] = "Ohnisková vzdálenost (mm)",
        [37500] = "Poznámka výrobce",
        [37510] = "Komentář uživatele",
        [40961] = "Barevný prostor",
        [40962] = "Šířka obrazu (EXIF)",
        [40963] = "Výška obrazu (EXIF)",
        [41986] = "Režim expozice",
        [41987] = "Vyvážení bílé",
        [41988] = "Digitální zoom",
        [41989] = "Ohnisko (ekvivalent 35 mm)",
        [41990] = "Typ scény",
        [42036] = "Model objektivu"
    };

    private static readonly Dictionary<int, string> GpsTagNames = new()
    {
        [1] = "GPS - sever/jih",
        [2] = "GPS - zeměpisná šířka",
        [3] = "GPS - východ/západ",
        [4] = "GPS - zeměpisná délka",
        [5] = "GPS - reference nadmořské výšky",
        [6] = "GPS - nadmořská výška",
        [7] = "GPS - čas (UTC)"
    };

    private static readonly HashSet<int> RationalExifTags =
        [33434, 33437, 37377, 37378, 37380, 37381, 37386, 41988, 282, 283];

    public ImageMetadata Read(string path)
    {
        var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        var metadata = frame.Metadata as BitmapMetadata;

        DateTime? dateTaken = null;
        if (metadata?.DateTaken is string dateTakenText && DateTime.TryParse(dateTakenText, out var parsed))
            dateTaken = parsed;

        return new ImageMetadata
        {
            DateTaken = dateTaken,
            CameraModel = metadata?.CameraModel,
            Width = frame.PixelWidth,
            Height = frame.PixelHeight
        };
    }

    public IReadOnlyDictionary<string, string> ReadAll(string path)
    {
        var result = new Dictionary<string, string>();

        var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (decoder.Frames.Count == 0)
            return result;

        if (decoder.Frames[0].Metadata is BitmapMetadata metadata)
            CollectMetadata(metadata, string.Empty, result);

        return result;
    }

    private static void CollectMetadata(BitmapMetadata metadata, string prefix, IDictionary<string, string> result)
    {
        foreach (var item in metadata)
        {
            if (item is not string query)
                continue;

            object? value;
            try
            {
                value = metadata.GetQuery(query);
            }
            catch
            {
                continue;
            }

            var fullPath = prefix + query;

            if (value is BitmapMetadata nested)
            {
                CollectMetadata(nested, fullPath + "/", result);
            }
            else if (value is not null)
            {
                var tagId = ExtractTagId(query);
                var label = GetFriendlyLabel(fullPath, tagId);
                if (result.ContainsKey(label))
                    label = $"{label} ({CleanKey(fullPath)})";

                result[label] = FormatValue(value, tagId);
            }
        }
    }

    private static string GetFriendlyLabel(string fullPath, int? tagId)
    {
        if (tagId is int id)
        {
            if (fullPath.Contains("/gps/", StringComparison.OrdinalIgnoreCase) && GpsTagNames.TryGetValue(id, out var gpsName))
                return gpsName;
            if (fullPath.Contains("/exif/", StringComparison.OrdinalIgnoreCase) && ExifTagNames.TryGetValue(id, out var exifName))
                return exifName;
            if (IfdTagNames.TryGetValue(id, out var ifdName))
                return ifdName;
        }

        return CleanKey(fullPath);
    }

    private static int? ExtractTagId(string query)
    {
        var start = query.IndexOf('=');
        var end = query.IndexOf('}');
        if (start >= 0 && end > start && int.TryParse(query[(start + 1)..end], out var id))
            return id;
        return null;
    }

    private static string CleanKey(string key) =>
        key.Replace("{ushort=", "#").Replace("{long=", "#").Replace("{ulong=", "#").Replace("}", string.Empty);

    private static string FormatValue(object value, int? tagId) => value switch
    {
        ulong packed when tagId is int id && RationalExifTags.Contains(id) => FormatRational(packed),
        byte[] bytes => bytes.Length <= 16
            ? string.Join(" ", bytes.Select(b => b.ToString("X2")))
            : $"{bytes.Length} bajtů",
        Array array => string.Join(", ", array.Cast<object>()),
        _ => value.ToString() ?? string.Empty
    };

    private static string FormatRational(ulong packed)
    {
        var numerator = (uint)(packed & 0xFFFFFFFF);
        var denominator = (uint)(packed >> 32);

        if (denominator == 0)
            return numerator.ToString();
        if (numerator % denominator == 0)
            return (numerator / denominator).ToString();

        return $"{numerator}/{denominator} ({(double)numerator / denominator:0.###})";
    }
}
