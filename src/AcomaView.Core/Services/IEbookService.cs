using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public interface IEbookService
{
    bool IsSupported(string filePath);
    EbookDocument Open(string filePath);
}
