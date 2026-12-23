using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public interface IFileSystemBrowser
{
    IEnumerable<ImageFile> EnumerateImages(string folderPath);
}
