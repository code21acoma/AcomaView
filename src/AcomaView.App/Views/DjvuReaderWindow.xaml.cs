using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using AcomaView.Core.Models;
using AcomaView.Core.Services;

namespace AcomaView.Views;

public partial class DjvuReaderWindow : Window
{
    private const double MinZoom = 0.1;
    private const double MaxZoom = 6.0;
    private const double ZoomStep = 1.25;

    private readonly IDjvuBook _book;
    private readonly List<(string Label, int Page)> _pageEntries;

    private int _currentPage = 1;
    private double _zoomFactor = 1.0;
    private bool _isFitMode = true;
    private bool _suppressSelectionNavigation;

    private bool _isFullScreen;
    private WindowStyle _windowStyleBeforeFullScreen;
    private ResizeMode _resizeModeBeforeFullScreen;
    private WindowState _windowStateBeforeFullScreen;
    private Rect _boundsBeforeFullScreen;
    private GridLength _sidebarWidthBeforeFullScreen;

    public DjvuReaderWindow(IDjvuBook book)
    {
        InitializeComponent();
        _book = book;

        Title = $"{book.Title} — Čtečka DjVu";
        BookTitleText.Text = book.Title;

        _pageEntries = BuildPageEntries(book);
        PageList.ItemsSource = _pageEntries.Select(e => e.Label).ToList();

        Loaded += (_, _) => ShowPage(1);
    }

    private static List<(string Label, int Page)> BuildPageEntries(IDjvuBook book)
    {
        var entries = new List<(string Label, int Page)>();
        if (book.Bookmarks.Count > 0)
            AppendBookmarks(book.Bookmarks, 0, entries);

        if (entries.Count == 0)
        {
            for (var i = 1; i <= book.PageCount; i++)
                entries.Add(($"Strana {i}", i));
        }

        return entries;
    }

    private static void AppendBookmarks(IReadOnlyList<DjvuBookmark> bookmarks, int depth, List<(string Label, int Page)> entries)
    {
        foreach (var bookmark in bookmarks)
        {
            if (bookmark.PageNumber is int page)
                entries.Add((new string(' ', depth * 2) + bookmark.Title, page));

            AppendBookmarks(bookmark.Children, depth + 1, entries);
        }
    }

    private void ShowPage(int pageNumber)
    {
        pageNumber = Math.Clamp(pageNumber, 1, _book.PageCount);
        _currentPage = pageNumber;

        try
        {
            var bitmap = _book.RenderPage(pageNumber);
            PageImage.Source = bitmap;
            PageImage.Visibility = Visibility.Visible;
            PageErrorText.Visibility = Visibility.Collapsed;
            ApplyZoom(bitmap);
        }
        catch (Exception ex)
        {
            // Některé DjVu soubory obsahují stránky s nepodporovanou/poškozenou obrazovou
            // vrstvou - taková stránka se jen oznámí, aby to nestrhlo celou čtečku.
            PageImage.Source = null;
            PageImage.Visibility = Visibility.Collapsed;
            PageErrorText.Text = $"Stránku {pageNumber} se nepodařilo zobrazit: {ex.Message}";
            PageErrorText.Visibility = Visibility.Visible;
        }

        PageIndicatorText.Text = $"Strana {pageNumber} / {_book.PageCount}";
        UpdateNavigationButtons();
        SyncPageSelection();

        // Při přepnutí stránky chceme vidět její začátek, ne stejné místo scrollu jako na předchozí.
        PageScrollViewer.ScrollToHome();
    }

    private void ApplyZoom(BitmapSource bitmap)
    {
        if (_isFitMode)
        {
            var viewportWidth = PageScrollViewer.ViewportWidth;
            var viewportHeight = PageScrollViewer.ViewportHeight;
            _zoomFactor = viewportWidth > 0 && viewportHeight > 0
                ? Math.Min(viewportWidth / bitmap.PixelWidth, viewportHeight / bitmap.PixelHeight)
                : 1.0;
        }

        PageImage.Width = bitmap.PixelWidth * _zoomFactor;
        PageImage.Height = bitmap.PixelHeight * _zoomFactor;
    }

    private void SetZoom(double factor)
    {
        if (PageImage.Source is not BitmapSource bitmap)
            return;

        _isFitMode = false;
        _zoomFactor = Math.Clamp(factor, MinZoom, MaxZoom);
        PageImage.Width = bitmap.PixelWidth * _zoomFactor;
        PageImage.Height = bitmap.PixelHeight * _zoomFactor;
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor * ZoomStep);

    private void ZoomOut_Click(object sender, RoutedEventArgs e) => SetZoom(_zoomFactor / ZoomStep);

    private void ZoomFit_Click(object sender, RoutedEventArgs e)
    {
        _isFitMode = true;
        if (PageImage.Source is BitmapSource bitmap)
            ApplyZoom(bitmap);
    }

    private void PageScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isFitMode && PageImage.Source is BitmapSource bitmap)
            ApplyZoom(bitmap);
    }

    private void PageScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;

        e.Handled = true;
        SetZoom(e.Delta > 0 ? _zoomFactor * ZoomStep : _zoomFactor / ZoomStep);
    }

    private void PageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionNavigation || PageList.SelectedIndex < 0)
            return;

        ShowPage(_pageEntries[PageList.SelectedIndex].Page);
    }

    private void Previous_Click(object sender, RoutedEventArgs e) => ShowPage(_currentPage - 1);

    private void Next_Click(object sender, RoutedEventArgs e) => ShowPage(_currentPage + 1);

    private void UpdateNavigationButtons()
    {
        PreviousButton.IsEnabled = _currentPage > 1;
        NextButton.IsEnabled = _currentPage < _book.PageCount;
    }

    private void SyncPageSelection()
    {
        var index = _pageEntries.FindLastIndex(e => e.Page <= _currentPage);
        if (index < 0 || PageList.SelectedIndex == index)
            return;

        _suppressSelectionNavigation = true;
        PageList.SelectedIndex = index;
        _suppressSelectionNavigation = false;
    }

    private void FullScreen_Click(object sender, RoutedEventArgs e) => ToggleFullScreen();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11 || e.Key == Key.Enter)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _isFullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Left)
        {
            ShowPage(_currentPage - 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Right)
        {
            ShowPage(_currentPage + 1);
            e.Handled = true;
        }
        else if (KeyboardLayoutHelper.IsPlusMinusKey(e.Key, '+'))
        {
            SetZoom(_zoomFactor * ZoomStep);
            e.Handled = true;
        }
        else if (KeyboardLayoutHelper.IsPlusMinusKey(e.Key, '-'))
        {
            SetZoom(_zoomFactor / ZoomStep);
            e.Handled = true;
        }
    }

    private void ToggleFullScreen()
    {
        _isFullScreen = !_isFullScreen;

        if (_isFullScreen)
        {
            _windowStyleBeforeFullScreen = WindowStyle;
            _resizeModeBeforeFullScreen = ResizeMode;
            _windowStateBeforeFullScreen = WindowState;
            _boundsBeforeFullScreen = new Rect(Left, Top, Width, Height);
            _sidebarWidthBeforeFullScreen = SidebarColumn.Width;

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;

            var bounds = MonitorHelper.GetCurrentMonitorBoundsInDips(this);
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;

            RootGrid.Margin = new Thickness(0);
            SidebarColumn.Width = new GridLength(0);
            TopBarGrid.Visibility = Visibility.Collapsed;
            SidebarPanel.Visibility = Visibility.Collapsed;
            BottomButtonsPanel.Visibility = Visibility.Collapsed;
            PageIndicatorText.Visibility = Visibility.Collapsed;
            ContentBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            WindowStyle = _windowStyleBeforeFullScreen;
            ResizeMode = _resizeModeBeforeFullScreen;

            if (_windowStateBeforeFullScreen == WindowState.Normal)
            {
                Left = _boundsBeforeFullScreen.Left;
                Top = _boundsBeforeFullScreen.Top;
                Width = _boundsBeforeFullScreen.Width;
                Height = _boundsBeforeFullScreen.Height;
            }

            WindowState = _windowStateBeforeFullScreen;

            RootGrid.Margin = new Thickness(8);
            SidebarColumn.Width = _sidebarWidthBeforeFullScreen;
            TopBarGrid.Visibility = Visibility.Visible;
            SidebarPanel.Visibility = Visibility.Visible;
            BottomButtonsPanel.Visibility = Visibility.Visible;
            PageIndicatorText.Visibility = Visibility.Visible;
            ContentBorder.BorderThickness = new Thickness(1);
        }

        // Přepočet "přizpůsobit" zoomu proběhne přes PageScrollViewer_SizeChanged, jakmile
        // layout dokončí přepočet po změně viditelnosti okolních prvků.
    }
}
