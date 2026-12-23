using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

/// <summary>
/// Základní čtečka starších MOBI6/PRC souborů (PalmDOC) a - pokud má kompatibilní obsah -
/// i obecných Palm Database (.pdb) e-knih (prostý PalmDOC text, typ/tvůrce "TEXtREAd").
/// Novější KF8/AZW3 obsah (pokud je uložen jen v nové sekci bez kompatibilní MOBI6 části)
/// nemusí přečíst, stejně jako DRM chráněné eReader (.pdb, "PNRdPPrs") soubory.
/// Kniha se zobrazí jako jedna dlouhá kapitola - MOBI/PalmDOC nemá spolehlivé dělení na
/// kapitoly bez hlubší analýzy formátu.
/// </summary>
public sealed class MobiReader : IEbookReader
{
    // Prostý PalmDOC (bez deklarovaného kódování) je u českých titulů téměř vždy ve Windows-1250 -
    // na rozdíl od Latin1/CP1252 obsahuje správné bajty pro č/ř/š/ž/ě apod. CP1250 není v .NET
    // zabudované, proto je potřeba poskytovatele kódových stránek zaregistrovat explicitně - static
    // field initializer (ne static konstruktor) zaručuje, že registrace proběhne před použitím.
    private static readonly Encoding FallbackEncoding = CreateFallbackEncoding();

    private static Encoding CreateFallbackEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1250);
    }

    public bool CanRead(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext is ".mobi" or ".prc" or ".azw" or ".pdb";
    }

    public EbookDocument Read(string filePath)
    {
        try
        {
            return ReadInternal(filePath);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidDataException(
                "MOBI soubor se nepodařilo přečíst - má nejspíš poškozenou nebo nepodporovanou strukturu (např. novější KF8/AZW3 formát).", ex);
        }
    }

    private static EbookDocument ReadInternal(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        if (bytes.Length < 78)
            throw new InvalidDataException("Soubor je příliš malý na platný MOBI formát.");

        var title = ReadPdbName(bytes);
        var declaredRecordCount = ReadUInt16BE(bytes, 76);
        if (declaredRecordCount == 0)
            throw new InvalidDataException("MOBI soubor neobsahuje žádné záznamy.");

        // Tabulka záznamů má 8 bajtů na položku; omezit se jen na to, co se do souboru skutečně vejde.
        var recordCount = Math.Min(declaredRecordCount, (bytes.Length - 78) / 8);
        if (recordCount == 0)
            throw new InvalidDataException("MOBI soubor má poškozenou tabulku záznamů.");

        var offsets = new int[recordCount];
        for (var i = 0; i < recordCount; i++)
            offsets[i] = (int)ReadUInt32BE(bytes, 78 + i * 8);

        // Typ/tvůrce PDB (offset 60 a 64, po 4 bajtech) rozlišuje DRM chráněný eReader formát
        // ("PNRd"/"PNPd" + tvůrce "PPrs"), který tato čtečka neumí dekomprimovat (jiné,
        // proprietární schéma komprese/šifrování).
        if (bytes.Length >= 68)
        {
            var pdbType = Encoding.ASCII.GetString(bytes, 60, 4);
            var pdbCreator = Encoding.ASCII.GetString(bytes, 64, 4);
            if (pdbCreator == "PPrs" && pdbType is "PNRd" or "PNPd")
                throw new InvalidDataException(
                    "Soubor je DRM chráněná e-kniha ve formátu eReader (.pdb) - ten tato čtečka nepodporuje.");
        }

        var record0Start = offsets[0];
        if (record0Start < 0 || record0Start + 10 > bytes.Length)
            throw new InvalidDataException("MOBI soubor má poškozenou hlavičku prvního záznamu.");

        var compression = ReadUInt16BE(bytes, record0Start);

        // Skutečný MOBI header (s kódováním, "extra flags" apod.) navazuje na základní 12bajtový
        // PalmDOC header jen tehdy, pokud na offsetu 16 je signatura "MOBI" - prostý PalmDOC .pdb
        // (typ/tvůrce "TEXtREAd") tuto rozšířenou hlavičku nemá a za offsetem 12 je přímo text.
        var hasMobiHeader = record0Start + 20 <= bytes.Length &&
            Encoding.ASCII.GetString(bytes, record0Start + 16, 4) == "MOBI";

        var textRecordCount = ReadUInt16BE(bytes, record0Start + 8);

        // Text encoding (offset 28 v MOBI hlavičce): 65001 = UTF-8, jinak se předpokládá Windows-1250.
        // Prostý PalmDOC bez MOBI hlavičky kódování nedeklaruje - použije se taky Windows-1250.
        var textEncoding = hasMobiHeader && record0Start + 32 <= bytes.Length && ReadUInt32BE(bytes, record0Start + 28) == 65001
            ? Encoding.UTF8
            : FallbackEncoding;

        // "Extra Record Data Flags" (offset 242 v MOBI hlavičce): pokud je nenulové, má každý
        // textový záznam na konci přídavné bajty (např. info o multibyte znaku na hranici
        // záznamu), které NEJSOU součástí komprimovaného textu a musí se před dekompresí odříznout.
        var extraFlags = hasMobiHeader && record0Start + 246 <= bytes.Length ? ReadUInt32BE(bytes, record0Start + 242) : 0u;

        // Dekomprimované bajty se musí spojit přes VŠECHNY záznamy a dekódovat až napoté -
        // vícebajtový UTF-8 znak může ležet přesně na hranici dvou záznamů.
        using var textBytes = new MemoryStream();
        for (var i = 1; i <= textRecordCount && i < recordCount; i++)
        {
            var start = offsets[i];
            var end = i + 1 < offsets.Length ? offsets[i + 1] : bytes.Length;
            var length = Math.Max(0, end - start);
            if (start < 0 || start >= bytes.Length || length == 0 || start + length > bytes.Length)
                continue;

            var recordBytes = new byte[length];
            Array.Copy(bytes, start, recordBytes, 0, length);

            var decoded = DecompressRecord(recordBytes, extraFlags, compression, textEncoding);
            textBytes.Write(decoded, 0, decoded.Length);
        }

        var text = textEncoding.GetString(textBytes.ToArray());
        // Skutečný MOBI (s MOBI hlavičkou) má text uložený přímo jako HTML - na rozdíl od
        // prostého PalmDOC (.pdb), který je čistý text bez značkování a bez převodu na
        // <p>/<br/> by se (protože HTML bílé znaky slučuje) zobrazil jako jeden slitý blok.
        var bodyContent = hasMobiHeader ? text : ConvertPlainTextToHtml(text);
        // Explicitní meta charset je nutný, jinak si WebBrowser.NavigateToString u obsahu
        // s diakritikou domýšlí kódování špatně, i když je .NET string už správně dekódovaný.
        var html = $"<html><head><meta charset=\"utf-8\"/></head><body>{bodyContent}</body></html>";

        // PDB název (prvních 32 bajtů souboru) je jen ASCII identifikátor - skutečný název
        // knihy je v MOBI hlavičce ("Full name offset/length", relativně k začátku záznamu 0).
        // Prostý PalmDOC (.pdb) bez MOBI hlavičky toto pole nemá - název se vezme jen z PDB jména.
        var fullTitle = hasMobiHeader ? ReadFullTitle(bytes, record0Start, textEncoding) : null;

        return new EbookDocument
        {
            Title = fullTitle ?? (string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(filePath) : title),
            Chapters = [new EbookChapter { Title = "Celá kniha", Html = html }]
        };
    }

    /// <summary>
    /// MOBI/PalmDOC je prostý text bez značkování - bez převodu na &lt;p&gt;/&lt;br/&gt; by
    /// HTML (které bílé znaky slučuje) zobrazilo celou knihu jako jeden slitý blok bez mezer
    /// mezi odstavci. Prázdný řádek (dva nebo víc po sobě jdoucích zalomení) oddělí odstavce,
    /// osamocené zalomení uvnitř odstavce se převede na &lt;br/&gt;.
    /// </summary>
    private static string ConvertPlainTextToHtml(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var sb = new StringBuilder();

        foreach (var paragraph in Regex.Split(text, "\n{2,}"))
        {
            var trimmed = paragraph.Trim('\n');
            if (trimmed.Length == 0)
                continue;

            sb.Append("<p>")
                .Append(WebUtility.HtmlEncode(trimmed).Replace("\n", "<br/>"))
                .Append("</p>");
        }

        return sb.ToString();
    }

    private static string? ReadFullTitle(byte[] bytes, int record0Start, Encoding encoding)
    {
        if (record0Start + 92 > bytes.Length)
            return null;

        var nameOffset = (int)ReadUInt32BE(bytes, record0Start + 84);
        var nameLength = (int)ReadUInt32BE(bytes, record0Start + 88);
        var absoluteOffset = record0Start + nameOffset;

        if (nameLength <= 0 || nameOffset < 0 || absoluteOffset + nameLength > bytes.Length)
            return null;

        var name = encoding.GetString(bytes, absoluteOffset, nameLength).Trim();
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static string ReadPdbName(byte[] bytes)
    {
        var raw = Encoding.ASCII.GetString(bytes, 0, 32);
        return raw.TrimEnd('\0').Trim();
    }

    private static ushort ReadUInt16BE(byte[] data, int offset) =>
        (ushort)((data[offset] << 8) | data[offset + 1]);

    private static uint ReadUInt32BE(byte[] data, int offset) =>
        ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];

    /// <summary>
    /// Dekomprimuje jeden textový záznam a odřízne případné "trailing bytes" (přídavná,
    /// nekomprimovaná metadata za koncem skutečného textu). Některé nástroje pro tvorbu MOBI
    /// nastavují bity v "Extra Record Data Flags", které NEODPOVÍDAJÍ obecnému schématu
    /// proměnné délky (zpětné skenování pak najde nesmyslně velké číslo, nebo naopak malé,
    /// ale chybné číslo) - proto se každá kandidátní délka ověří tím, že výsledek musí dát
    /// validní UTF-8 (případně jen neúplný vícebajtový znak na úplném konci, což je
    /// legitimní - znak může ležet přesně na hranici dvou záznamů).
    /// </summary>
    private static byte[] DecompressRecord(byte[] record, uint extraFlags, int compression, Encoding textEncoding)
    {
        if (extraFlags == 0)
            return compression == 2 ? DecompressPalmDoc(record) : record;

        var candidates = GetCandidateTrailingLengths(record, extraFlags);

        // Pro Latin1 je každá bajtová sekvence "validní" - bez UTF-8 ověření prostě vezmeme
        // nejdelší (nejpravděpodobnější) kandidátní délku.
        if (textEncoding != Encoding.UTF8)
        {
            var trailingLength = candidates[^1];
            var candidateRecord = trailingLength > 0 && trailingLength < record.Length
                ? record[..^trailingLength]
                : record;
            return compression == 2 ? DecompressPalmDoc(candidateRecord) : candidateRecord;
        }

        // Nejmenší kandidát, který dá validní UTF-8, vyhrává - "ořezání" moc bajtů navíc totiž
        // taky často vyjde jako validní UTF-8 (prostě uřízne kus reálného textu), takže větší
        // délka sama o sobě není důkazem správnosti.
        for (var i = 0; i < candidates.Count; i++)
        {
            var trailingLength = candidates[i];
            var candidateRecord = trailingLength > 0 && trailingLength < record.Length
                ? record[..^trailingLength]
                : record;
            var decoded = compression == 2 ? DecompressPalmDoc(candidateRecord) : candidateRecord;

            if (DecodesAsValidUtf8(decoded) && !HasSuspiciousTrailingBytes(decoded))
                return decoded;
        }

        return compression == 2 ? DecompressPalmDoc(record) : record;
    }

    /// <summary>
    /// Nedoříznutá "trailing entry" bývá tvořena bajty, které jsou samy o sobě strukturálně
    /// validní UTF-8 (např. NUL nebo jiný řídicí znak), takže je samotná UTF-8 validace
    /// nezachytí - v reálném textu knihy se ale (mimo tabulátor/nový řádek) nevyskytují.
    /// </summary>
    private static bool HasSuspiciousTrailingBytes(byte[] data)
    {
        var from = Math.Max(0, data.Length - 12);
        for (var i = from; i < data.Length; i++)
        {
            var b = data[i];
            if (b < 0x20 && b != '\t' && b != '\n' && b != '\r')
                return true;
        }

        return false;
    }

    private static bool DecodesAsValidUtf8(byte[] data)
    {
        // Záznam může legitimně ZAČÍNAT osamocenými pokračovacími bajty (0x80-0xBF), pokud
        // předchozí záznam skončil přesně uprostřed vícebajtového znaku - to není chyba.
        var start = 0;
        while (start < data.Length && start < 3 && (data[start] & 0xC0) == 0x80)
            start++;

        try
        {
            var decoder = Encoding.UTF8.GetDecoder();
            decoder.Fallback = new DecoderExceptionFallback();
            var chars = new char[data.Length + 1];
            // flush=false: neúplný vícebajtový znak na úplném konci (hranice záznamu) se tiše
            // ponechá nedekódovaný, místo aby vyhodil výjimku - to je žádoucí.
            decoder.Convert(data, start, data.Length - start, chars, 0, chars.Length, false, out _, out _, out _);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static List<int> GetCandidateTrailingLengths(byte[] record, uint extraFlags)
    {
        var candidates = new List<int> { 0 };
        var num = 0;
        var length = record.Length;

        var testFlags = extraFlags >> 1;
        while (testFlags != 0)
        {
            if ((testFlags & 1) != 0)
            {
                var entrySize = SizeOfTrailingEntry(record, length - num);
                if (entrySize > 0 && entrySize <= length - num)
                {
                    num += entrySize;
                    candidates.Add(num);
                }
            }

            testFlags >>= 1;
        }

        if ((extraFlags & 1) != 0 && length - num - 1 >= 0)
        {
            num += (record[length - num - 1] & 0x3) + 1;
            candidates.Add(num);
        }

        return candidates;
    }

    private static int SizeOfTrailingEntry(byte[] record, int length)
    {
        var bitPosition = 0;
        var result = 0;
        var bytesConsumed = 0;

        while (true)
        {
            length--;
            if (length < 0)
                break;

            bytesConsumed++;
            var value = record[length];
            if ((value & 0x80) != 0)
                bitPosition = 0;

            result |= (value & 0x7F) << bitPosition;
            bitPosition += 7;

            if ((value & 0x80) != 0 || bitPosition >= 28 || length == 0)
                break;
        }

        // Výsledná hodnota kóduje jen velikost užitečných dat záznamu - bajty použité
        // k jejímu zakódování (nalezené při zpětném skenování) je nutné přičíst, jinak
        // se poslední bajt této "trailing entry" nechá omylem dekomprimovat jako text.
        return result + bytesConsumed;
    }

    private static byte[] DecompressPalmDoc(byte[] input)
    {
        var output = new List<byte>(input.Length * 2);
        var i = 0;

        while (i < input.Length)
        {
            var c = input[i++];

            if (c is >= 1 and <= 8)
            {
                for (var j = 0; j < c && i < input.Length; j++)
                    output.Add(input[i++]);
            }
            else if (c <= 0x7F)
            {
                output.Add(c);
            }
            else if (c >= 0xC0)
            {
                output.Add((byte)' ');
                output.Add((byte)(c ^ 0x80));
            }
            else if (i < input.Length)
            {
                var next = input[i++];
                var combined = (c << 8) | next;
                var distance = (combined >> 3) & 0x7FF;
                var length = (combined & 0x07) + 3;
                var start = output.Count - distance;

                if (distance == 0 || start < 0)
                    continue;

                for (var j = 0; j < length; j++)
                {
                    var sourceIndex = start + j;
                    if (sourceIndex >= output.Count)
                        break;

                    output.Add(output[sourceIndex]);
                }
            }
        }

        return output.ToArray();
    }
}
