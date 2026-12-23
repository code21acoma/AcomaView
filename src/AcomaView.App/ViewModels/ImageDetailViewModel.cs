using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using AcomaView.Core.Services;

namespace AcomaView.ViewModels;

public partial class ImageDetailViewModel : ObservableObject
{
    private const double MinZoom = 0.05;
    private const double MaxZoom = 10.0;
    private const double ZoomStep = 1.25;

    private readonly IImageLoader _imageLoader;
    private readonly Stack<BitmapSource> _undoStack = new();
    private readonly Stack<BitmapSource> _redoStack = new();

    [ObservableProperty]
    private BitmapSource? _currentImage;

    [ObservableProperty]
    private double _zoomFactor = 1.0;

    public int PixelWidth => CurrentImage?.PixelWidth ?? 0;
    public int PixelHeight => CurrentImage?.PixelHeight ?? 0;
    public double DisplayWidth => PixelWidth * ZoomFactor;
    public double DisplayHeight => PixelHeight * ZoomFactor;

    public string ResolutionText => CurrentImage is null ? string.Empty : $"{PixelWidth} × {PixelHeight}";
    public string ZoomPercentText => $"{ZoomFactor * 100:0}%";

    public ImageDetailViewModel(IImageLoader imageLoader)
    {
        _imageLoader = imageLoader;
    }

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public async Task ShowAsync(string path)
    {
        CurrentImage = await _imageLoader.LoadAsync(path);
        ResetHistory();
    }

    public void ShowCropped(BitmapSource image)
    {
        if (CurrentImage is { } current)
            _undoStack.Push(current);
        _redoStack.Clear();
        NotifyHistoryChanged();

        CurrentImage = image;
    }

    public void Clear()
    {
        CurrentImage = null;
        ResetHistory();
    }

    /// <summary>Dočasně zobrazí náhled (např. z editačního dialogu) bez zápisu do historie zpět/vpřed.</summary>
    public void SetPreview(BitmapSource image)
    {
        CurrentImage = image;
    }

    public void Undo()
    {
        if (_undoStack.Count == 0)
            return;

        if (CurrentImage is { } current)
            _redoStack.Push(current);
        CurrentImage = _undoStack.Pop();
        NotifyHistoryChanged();
    }

    public void Redo()
    {
        if (_redoStack.Count == 0)
            return;

        if (CurrentImage is { } current)
            _undoStack.Push(current);
        CurrentImage = _redoStack.Pop();
        NotifyHistoryChanged();
    }

    private void ResetHistory()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        NotifyHistoryChanged();
    }

    private void NotifyHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    public void ZoomIn() => SetZoom(ZoomFactor * ZoomStep);

    public void ZoomOut() => SetZoom(ZoomFactor / ZoomStep);

    public void SetZoom(double factor) => ZoomFactor = Math.Clamp(factor, MinZoom, MaxZoom);

    partial void OnCurrentImageChanged(BitmapSource? value)
    {
        OnPropertyChanged(nameof(PixelWidth));
        OnPropertyChanged(nameof(PixelHeight));
        OnPropertyChanged(nameof(DisplayWidth));
        OnPropertyChanged(nameof(DisplayHeight));
        OnPropertyChanged(nameof(ResolutionText));
    }

    partial void OnZoomFactorChanged(double value)
    {
        OnPropertyChanged(nameof(DisplayWidth));
        OnPropertyChanged(nameof(DisplayHeight));
        OnPropertyChanged(nameof(ZoomPercentText));
    }
}
