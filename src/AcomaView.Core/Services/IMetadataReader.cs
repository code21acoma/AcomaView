using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public interface IMetadataReader
{
    ImageMetadata Read(string path);

    IReadOnlyDictionary<string, string> ReadAll(string path);
}
