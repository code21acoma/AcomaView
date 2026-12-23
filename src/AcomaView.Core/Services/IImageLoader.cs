using System.Windows.Media.Imaging;

namespace AcomaView.Core.Services;

public interface IImageLoader
{
    Task<BitmapSource> LoadAsync(string path, int? decodePixelWidth = null, CancellationToken cancellationToken = default);
}
