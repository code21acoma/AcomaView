using System.Windows;

namespace AcomaView.Views;

public partial class PreciseSelectionDialog : Window
{
    private readonly int _imageWidth;
    private readonly int _imageHeight;

    public int ResultX { get; private set; }
    public int ResultY { get; private set; }
    public int ResultWidth { get; private set; }
    public int ResultHeight { get; private set; }

    public PreciseSelectionDialog(int imageWidth, int imageHeight, int x, int y, int width, int height)
    {
        InitializeComponent();
        _imageWidth = imageWidth;
        _imageHeight = imageHeight;

        BoundsHint.Text = $"Obrázek má {imageWidth} × {imageHeight} px";

        XBox.Text = Math.Clamp(x, 0, Math.Max(imageWidth - 1, 0)).ToString();
        YBox.Text = Math.Clamp(y, 0, Math.Max(imageHeight - 1, 0)).ToString();
        WidthBox.Text = Math.Clamp(width, 1, imageWidth).ToString();
        HeightBox.Text = Math.Clamp(height, 1, imageHeight).ToString();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(XBox.Text, out var x) ||
            !int.TryParse(YBox.Text, out var y) ||
            !int.TryParse(WidthBox.Text, out var width) ||
            !int.TryParse(HeightBox.Text, out var height) ||
            width <= 0 || height <= 0)
        {
            MessageBox.Show("Zadejte platná čísla.", "Chyba", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        x = Math.Clamp(x, 0, _imageWidth - 1);
        y = Math.Clamp(y, 0, _imageHeight - 1);
        width = Math.Clamp(width, 1, _imageWidth - x);
        height = Math.Clamp(height, 1, _imageHeight - y);

        ResultX = x;
        ResultY = y;
        ResultWidth = width;
        ResultHeight = height;
        DialogResult = true;
    }
}
