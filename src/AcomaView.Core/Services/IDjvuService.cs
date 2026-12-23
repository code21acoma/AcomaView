namespace AcomaView.Core.Services;

public interface IDjvuService
{
    bool IsSupported(string filePath);

    IDjvuBook Open(string filePath);
}
