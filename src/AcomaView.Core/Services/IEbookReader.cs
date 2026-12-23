using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public interface IEbookReader
{
    bool CanRead(string filePath);
    EbookDocument Read(string filePath);
}
