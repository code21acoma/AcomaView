using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;

namespace AcomaView.Core.Services;

public sealed class ImageEditor : IImageEditor
{
    public BitmapSource Rotate90(BitmapSource source, bool clockwise)
    {
        var rotated = new TransformedBitmap(source, new RotateTransform(clockwise ? 90 : -90));
        rotated.Freeze();
        return rotated;
    }

    public BitmapSource Rotate(BitmapSource source, double degrees)
    {
        var normalized = ((degrees % 360) + 360) % 360;

        if (normalized < 0.01)
            return source;
        if (Math.Abs(normalized - 90) < 0.01)
            return Rotate90(source, clockwise: true);
        if (Math.Abs(normalized - 180) < 0.01)
            return Rotate90(Rotate90(source, true), true);
        if (Math.Abs(normalized - 270) < 0.01)
            return Rotate90(source, clockwise: false);

        // Ruční výpočet po pixelech (inverzní mapování + bilineární interpolace), ne přes
        // DrawingVisual/RenderTargetBitmap - to je citlivé na DPI metadata zdroje a snadno vede
        // k nesymetrickému/chybnému rozšíření plátna. Takhle je geometrie čistě pixelová a
        // rozšíření na všechny 4 strany je zaručeně symetrické vůči středu obrázku.
        var (src, w, h, srcStride) = CopyAsBgra32(source);

        var radians = normalized * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);

        var newWidth = (int)Math.Ceiling(w * Math.Abs(cos) + h * Math.Abs(sin));
        var newHeight = (int)Math.Ceiling(w * Math.Abs(sin) + h * Math.Abs(cos));
        var dstStride = newWidth * 4;
        var dst = new byte[newHeight * dstStride];

        var srcCenterX = w / 2.0;
        var srcCenterY = h / 2.0;
        var dstCenterX = newWidth / 2.0;
        var dstCenterY = newHeight / 2.0;

        for (var oy = 0; oy < newHeight; oy++)
        {
            var cy = oy + 0.5 - dstCenterY;
            for (var ox = 0; ox < newWidth; ox++)
            {
                var cx = ox + 0.5 - dstCenterX;

                var sx = cx * cos + cy * sin + srcCenterX - 0.5;
                var sy = -cx * sin + cy * cos + srcCenterY - 0.5;

                if (sx < -0.5 || sy < -0.5 || sx > w - 0.5 || sy > h - 0.5)
                    continue;

                SampleBilinear(src, w, h, srcStride, sx, sy, dst, oy * dstStride + ox * 4);
            }
        }

        return CreateBitmap(dst, newWidth, newHeight, dstStride, source);
    }

    private static void SampleBilinear(byte[] src, int w, int h, int stride, double sx, double sy, byte[] dst, int dstIndex)
    {
        var x0 = (int)Math.Floor(sx);
        var y0 = (int)Math.Floor(sy);
        var fx = sx - x0;
        var fy = sy - y0;

        var x1 = Math.Clamp(x0 + 1, 0, w - 1);
        var y1 = Math.Clamp(y0 + 1, 0, h - 1);
        x0 = Math.Clamp(x0, 0, w - 1);
        y0 = Math.Clamp(y0, 0, h - 1);

        for (var c = 0; c < 4; c++)
        {
            var p00 = src[y0 * stride + x0 * 4 + c];
            var p10 = src[y0 * stride + x1 * 4 + c];
            var p01 = src[y1 * stride + x0 * 4 + c];
            var p11 = src[y1 * stride + x1 * 4 + c];

            var top = p00 + (p10 - p00) * fx;
            var bottom = p01 + (p11 - p01) * fx;
            var value = top + (bottom - top) * fy;

            dst[dstIndex + c] = (byte)Math.Clamp(Math.Round(value), 0, 255);
        }
    }

    public BitmapSource Resize(BitmapSource source, int width, int height)
    {
        var scaleX = (double)width / source.PixelWidth;
        var scaleY = (double)height / source.PixelHeight;
        var resized = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
        resized.Freeze();
        return resized;
    }

    public BitmapSource ChangeCanvasSize(BitmapSource source, int width, int height, Color background)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, width, height));
            var offsetX = (width - source.PixelWidth) / 2.0;
            var offsetY = (height - source.PixelHeight) / 2.0;
            dc.DrawImage(source, new Rect(offsetX, offsetY, source.PixelWidth, source.PixelHeight));
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    public BitmapSource ToGrayscale(BitmapSource source)
    {
        var gray = new FormatConvertedBitmap();
        gray.BeginInit();
        gray.Source = source;
        gray.DestinationFormat = PixelFormats.Gray8;
        gray.EndInit();
        gray.Freeze();
        return gray;
    }

    public BitmapSource Invert(BitmapSource source)
    {
        var (pixels, width, height, stride) = CopyAsBgra32(source);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(255 - pixels[i]);
            pixels[i + 1] = (byte)(255 - pixels[i + 1]);
            pixels[i + 2] = (byte)(255 - pixels[i + 2]);
        }

        return CreateBitmap(pixels, width, height, stride, source);
    }

    public BitmapSource AdjustColors(BitmapSource source, ColorAdjustment adjustment)
    {
        var (pixels, width, height, stride) = CopyAsBgra32(source);

        var redLut = BuildChannelLut(adjustment.RedBalance, adjustment.Contrast, adjustment.Brightness, adjustment.Gamma);
        var greenLut = BuildChannelLut(adjustment.GreenBalance, adjustment.Contrast, adjustment.Brightness, adjustment.Gamma);
        var blueLut = BuildChannelLut(adjustment.BlueBalance, adjustment.Contrast, adjustment.Brightness, adjustment.Gamma);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = redLut[pixels[i + 2]];
            pixels[i + 1] = greenLut[pixels[i + 1]];
            pixels[i] = blueLut[pixels[i]];
        }

        return CreateBitmap(pixels, width, height, stride, source);
    }

    private static byte[] BuildChannelLut(double balance, double contrast, double brightness, double gamma)
    {
        var lut = new byte[256];
        for (var i = 0; i < 256; i++)
            lut[i] = AdjustChannel((byte)i, balance, contrast, brightness, gamma);
        return lut;
    }

    public BitmapSource Sharpen(BitmapSource source, double amount)
    {
        var (src, width, height, stride) = CopyAsBgra32(source);
        var dst = new byte[src.Length];
        double[] kernel = { 0, -amount, 0, -amount, 1 + 4 * amount, -amount, 0, -amount, 0 };

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var sum = 0.0;
                    var k = 0;
                    for (var ky = -1; ky <= 1; ky++)
                    {
                        var sy = Math.Clamp(y + ky, 0, height - 1);
                        for (var kx = -1; kx <= 1; kx++)
                        {
                            var sx = Math.Clamp(x + kx, 0, width - 1);
                            sum += src[sy * stride + sx * 4 + c] * kernel[k++];
                        }
                    }
                    dst[y * stride + x * 4 + c] = (byte)Math.Clamp(sum, 0, 255);
                }
                dst[y * stride + x * 4 + 3] = src[y * stride + x * 4 + 3];
            }
        }

        return CreateBitmap(dst, width, height, stride, source);
    }

    private static byte AdjustChannel(byte value, double balance, double contrast, double brightness, double gamma)
    {
        var v = value * balance;
        v = (v - 128) * contrast + 128;
        v += brightness;
        v = Math.Clamp(v, 0, 255);
        v = 255.0 * Math.Pow(v / 255.0, 1.0 / gamma);
        return (byte)Math.Clamp(v, 0, 255);
    }

    private static (byte[] Pixels, int Width, int Height, int Stride) CopyAsBgra32(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[height * stride];
        converted.CopyPixels(pixels, stride, 0);
        return (pixels, width, height, stride);
    }

    private static BitmapSource CreateBitmap(byte[] pixels, int width, int height, int stride, BitmapSource reference)
    {
        var result = BitmapSource.Create(width, height, reference.DpiX, reference.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        result.Freeze();
        return result;
    }

    public byte[] BuildCurveLut(IReadOnlyList<Point> controlPoints)
    {
        var points = controlPoints.OrderBy(p => p.X).ToList();
        if (points.Count < 2)
            points = [new Point(0, 0), new Point(255, 255)];

        var lut = new byte[256];
        for (var x = 0; x <= 255; x++)
            lut[x] = (byte)Math.Clamp(Math.Round(EvaluateCurve(points, x)), 0, 255);

        return lut;
    }

    public BitmapSource ApplyCurve(BitmapSource source, IReadOnlyList<Point> controlPoints)
    {
        var lut = BuildCurveLut(controlPoints);
        var (pixels, width, height, stride) = CopyAsBgra32(source);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = lut[pixels[i + 2]];
            pixels[i + 1] = lut[pixels[i + 1]];
            pixels[i] = lut[pixels[i]];
        }

        return CreateBitmap(pixels, width, height, stride, source);
    }

    private static double EvaluateCurve(List<Point> points, double x)
    {
        if (x <= points[0].X) return points[0].Y;
        if (x >= points[^1].X) return points[^1].Y;

        var i = 0;
        while (i < points.Count - 2 && points[i + 1].X < x)
            i++;

        var p0 = points[Math.Max(i - 1, 0)];
        var p1 = points[i];
        var p2 = points[i + 1];
        var p3 = points[Math.Min(i + 2, points.Count - 1)];

        if (p2.X - p1.X < 0.0001)
            return p1.Y;

        var t = (x - p1.X) / (p2.X - p1.X);
        return CatmullRom(p0.Y, p1.Y, p2.Y, p3.Y, t);
    }

    private static double CatmullRom(double y0, double y1, double y2, double y3, double t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5 * (
            2 * y1 +
            (-y0 + y2) * t +
            (2 * y0 - 5 * y1 + 4 * y2 - y3) * t2 +
            (-y0 + 3 * y1 - 3 * y2 + y3) * t3);
    }

    public byte[] BuildLevelsLut(LevelsAdjustment levels)
    {
        var lut = new byte[256];
        var black = levels.BlackPoint;
        var white = Math.Max(levels.WhitePoint, black + 1);

        for (var i = 0; i < 256; i++)
        {
            var t = (i - black) / (white - black);
            t = Math.Clamp(t, 0, 1);

            t *= Math.Pow(2, levels.Exposure);

            if (t < 0.5)
                t += levels.Shadows * (0.5 - t) * 0.6;
            else
                t += levels.Highlights * (t - 0.5) * 0.6;

            t = (t - 0.5) * levels.Contrast + 0.5;
            t = Math.Clamp(t, 0, 1);

            lut[i] = (byte)Math.Round(t * 255);
        }

        return lut;
    }

    public BitmapSource ApplyLevels(BitmapSource source, LevelsAdjustment levels)
    {
        var lut = BuildLevelsLut(levels);
        var (pixels, width, height, stride) = CopyAsBgra32(source);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = lut[pixels[i + 2]];
            pixels[i + 1] = lut[pixels[i + 1]];
            pixels[i] = lut[pixels[i]];
        }

        return CreateBitmap(pixels, width, height, stride, source);
    }

    public int[] ComputeHistogram(BitmapSource source)
    {
        var (pixels, _, _, _) = CopyAsBgra32(source);
        var histogram = new int[256];

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var luminance = (int)(0.299 * pixels[i + 2] + 0.587 * pixels[i + 1] + 0.114 * pixels[i]);
            histogram[Math.Clamp(luminance, 0, 255)]++;
        }

        return histogram;
    }

    public BitmapSource Crop(BitmapSource source, Int32Rect rect)
    {
        var cropped = new CroppedBitmap(source, rect);
        cropped.Freeze();
        return cropped;
    }

    public Int32Rect ComputeMaxCropAfterRotate(int originalWidth, int originalHeight, double degrees)
    {
        var normalized = ((degrees % 360) + 360) % 360;
        var radians = normalized * Math.PI / 180.0;
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));

        var canvasWidth = (int)Math.Ceiling(originalWidth * cos + originalHeight * sin);
        var canvasHeight = (int)Math.Ceiling(originalWidth * sin + originalHeight * cos);

        var (cropWidth, cropHeight) = ComputeLargestInscribedRect(originalWidth, originalHeight, radians);

        var width = Math.Clamp((int)Math.Round(cropWidth), 1, canvasWidth);
        var height = Math.Clamp((int)Math.Round(cropHeight), 1, canvasHeight);
        var left = (canvasWidth - width) / 2;
        var top = (canvasHeight - height) / 2;

        return new Int32Rect(left, top, width, height);
    }

    private static (double Width, double Height) ComputeLargestInscribedRect(double w, double h, double angleRadians)
    {
        if (w <= 0 || h <= 0)
            return (0, 0);

        var sinA = Math.Abs(Math.Sin(angleRadians));
        var cosA = Math.Abs(Math.Cos(angleRadians));

        if (sinA < 1e-9 || cosA < 1e-9)
            return (w, h);

        var widthIsLonger = w >= h;
        var sideLong = widthIsLonger ? w : h;
        var sideShort = widthIsLonger ? h : w;

        if (sideShort <= 2 * sinA * cosA * sideLong || Math.Abs(sinA - cosA) < 1e-10)
        {
            var x = 0.5 * sideShort;
            return widthIsLonger ? (x / sinA, x / cosA) : (x / cosA, x / sinA);
        }

        var cos2A = cosA * cosA - sinA * sinA;
        var wr = (w * cosA - h * sinA) / cos2A;
        var hr = (h * cosA - w * sinA) / cos2A;
        return (wr, hr);
    }
}
