using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public interface IImageEditor
{
    BitmapSource Rotate90(BitmapSource source, bool clockwise);
    BitmapSource Rotate(BitmapSource source, double degrees);
    BitmapSource Resize(BitmapSource source, int width, int height);
    BitmapSource ChangeCanvasSize(BitmapSource source, int width, int height, Color background);
    BitmapSource ToGrayscale(BitmapSource source);
    BitmapSource Invert(BitmapSource source);
    BitmapSource AdjustColors(BitmapSource source, ColorAdjustment adjustment);
    BitmapSource Sharpen(BitmapSource source, double amount);

    byte[] BuildCurveLut(IReadOnlyList<Point> controlPoints);
    BitmapSource ApplyCurve(BitmapSource source, IReadOnlyList<Point> controlPoints);

    byte[] BuildLevelsLut(LevelsAdjustment levels);
    BitmapSource ApplyLevels(BitmapSource source, LevelsAdjustment levels);
    int[] ComputeHistogram(BitmapSource source);

    BitmapSource Crop(BitmapSource source, Int32Rect rect);
    Int32Rect ComputeMaxCropAfterRotate(int originalWidth, int originalHeight, double degrees);
}
