using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class EbookService : IEbookService
{
    private readonly IReadOnlyList<IEbookReader> _readers =
    [
        new EpubReader(),
        new Fb2Reader(),
        new MobiReader()
    ];

    public bool IsSupported(string filePath) => _readers.Any(r => r.CanRead(filePath));

    public EbookDocument Open(string filePath)
    {
        var reader = _readers.FirstOrDefault(r => r.CanRead(filePath))
            ?? throw new NotSupportedException("Nepodporovaný formát e-knihy.");

        return reader.Read(filePath);
    }
}
