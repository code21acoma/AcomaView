using AcomaView.Core.Models;

namespace AcomaView.Core.Settings;

public sealed class AppSettings
{
    public string? LastFolder { get; set; }
    public double WindowWidth { get; set; } = 1024;
    public double WindowHeight { get; set; } = 768;

    public int? LastSelectionX { get; set; }
    public int? LastSelectionY { get; set; }
    public int? LastSelectionWidth { get; set; }
    public int? LastSelectionHeight { get; set; }

    public double SlideshowDurationSeconds { get; set; } = 6;
    public SlideshowTransitionType SlideshowTransition { get; set; } = SlideshowTransitionType.Fade;
    public bool SlideshowDynamicZoom { get; set; } = true;
    public double SlideshowDynamicZoomStrength { get; set; } = 0.5;
    public bool SlideshowStopAtLast { get; set; }

    public double LastRotateDegrees { get; set; } = 90;
    public bool LastRotateCropToMaxRect { get; set; }

    public string? LastBatchConvertSourceFolder { get; set; }
    public string? LastBatchConvertOutputFolder { get; set; }
    public int LastBatchConvertTargetDimension { get; set; } = 1080;
    public string LastBatchConvertDimensionMode { get; set; } = "Height";
    public string LastBatchConvertFormat { get; set; } = "Jpeg";
    public int LastBatchConvertJpegQuality { get; set; } = 85;
    public string LastBatchConvertTiffCompression { get; set; } = "Lzw";
}
