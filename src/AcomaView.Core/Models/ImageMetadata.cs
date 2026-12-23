namespace AcomaView.Core.Models;

public sealed class ImageMetadata
{
    public DateTime? DateTaken { get; init; }
    public string? CameraModel { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
}
