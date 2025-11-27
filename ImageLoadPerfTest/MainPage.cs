using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using SkiaSharp;
using Microsoft.Maui.Layouts;


#if ANDROID
using NativeImageType = Android.Widget.ImageView;
using NativeBmpType = Android.Graphics.Bitmap;
#endif

#if IOS || MACCATALYST
using NativeImageType = UIKit.UIImageView;
using NativeBmpType = UIKit.UIImage;
#endif

#if WINDOWS
using NativeImageType = Microsoft.UI.Xaml.Controls.Image;
using NativeBmpType = Microsoft.UI.Xaml.Media.Imaging.BitmapImage;
using System.Runtime.InteropServices.WindowsRuntime;
#endif

namespace ImageLoadPerfTest;

public partial class MainPage : ContentPage {
    private const int Rows = 10;
    private const int Cols = 10;
    private const int SquareSize = 20;

    private CancellationTokenSource? _cts;

    private bool _useSkia;
    private double _refreshTimeMs = 16; // default 16 ms test (60 fps)

    // Toggle this in code to test native loader vs. default ImageSource pipeline
    private bool _useNativeImageLoader = true;
    private bool constructWithGrid = false;

    private readonly List<byte[]> _imageBytes = new();

    private readonly Random _random = new();
    private readonly List<Image> _mauiImages = new();
    private readonly List<SkiaImageView> _skiaImages = new();

    // Map Image -> behavior when native loader is enabled
    private readonly Dictionary<Image, NativeLoaderBehavior> _nativeLoaders = new();

    // DebugAbsolute root (for the DebugAbsolute build)
    private DebugAbsolute? rootAbs;

    // DebugGrid build fields
    private DebugGrid? rootGrid;
    private DebugGrid? _imagesGrid;

    // DebugAbsolute build image container
    private DebugAbsolute? _imagesAbs;

    // Shared UI elements
    private Label? _refreshLabel;
    private Slider? _refreshSlider;
    private Switch? _skiaSwitch;

    // For DebugAbsolute positioning
    private View? _fpsAbs;
    private View? _skiaAbs;
    private View? _sliderAbs;

    private enum LayoutMode {
        Grid,
        Absolute
    }

    private LayoutMode _layoutMode;

    public MainPage() {
        
        // Pre-generate PNG bytes for all squares
        GenerateImageBytes();

        // === Build layout based on current toggles
        RebuildLayout();

        // Initialize label text based on current refresh value
        UpdateRefreshLabel();

        // Build initial images and start timer
        Reset();
        ResetDispatchTimer();
    }

    private void GenerateImageBytes() {
        _imageBytes.Clear();

        for (int i = 0; i < Rows * Cols; i++) {
            var fill = new SKColor(
                (byte)_random.Next(256),
                (byte)_random.Next(256),
                (byte)_random.Next(256),
                255);

            using var bmp = new SKBitmap(4, 4);
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(fill);
            using SKImage? img = SKImage.FromBitmap(bmp);
            using SKData? data = img.Encode(SKEncodedImageFormat.Png, 100);
            _imageBytes.Add(data.ToArray());
        }
    }

    private void RebuildLayout() {
        // Disconnect any existing layout from the visual tree
        if (Content != null) {
            Content = null;
        }

        // If we were previously in Absolute mode, remove the SizeChanged handler
        if (_layoutMode == LayoutMode.Absolute) {
            SizeChanged -= OnAbsoluteLayoutSizeChanged;
        }

        // Clear references to previous roots/containers
        rootGrid = null;
        rootAbs = null;
        _imagesGrid = null;
        _imagesAbs = null;

        // Clear image collections & native loader map
        _skiaImages.Clear();
        _mauiImages.Clear();
        _nativeLoaders.Clear();

        // Choose which layout constructor to run
        if (constructWithGrid) {
            ConstructWithGrid();
        }
        else {
            ConstructWithAbs();
        }

        // Rebuild images for the new layout
        Reset();

        // force an Absolute layout pass immediately if we are in Abs mode
        if (_layoutMode == LayoutMode.Absolute && Width > 0 && Height > 0) {
            OnAbsoluteLayoutSizeChanged(this, EventArgs.Empty);
        }
    }

    // ---------------- GRID BUILD ----------------
    // ---------------- GRID BUILD ----------------
    private void ConstructWithGrid() {
        _layoutMode = LayoutMode.Grid;

        rootGrid = new("root grid") {
            RowDefinitions =
            {
            new RowDefinition { Height = GridLength.Auto }, // FPS
            new RowDefinition { Height = GridLength.Auto }, // Skia toggle
            new RowDefinition { Height = GridLength.Auto }, // Grid/Abs toggle
            new RowDefinition { Height = GridLength.Auto }, // Native loader toggle
            new RowDefinition { Height = GridLength.Auto }, // Refresh label + slider
            new RowDefinition { Height = GridLength.Star }  // Images
        },
            ColumnDefinitions =
            {
            new ColumnDefinition { Width = GridLength.Star },
            new ColumnDefinition { Width = GridLength.Auto },
            new ColumnDefinition { Width = GridLength.Star }
        },
            RowSpacing = 8
        };

        // Row 0: FPS bar
        var fpsGrid = new Grid {
            BackgroundColor = Colors.Black,
            Padding = 16,
            HorizontalOptions = LayoutOptions.Center
        };
        Grid.SetColumnSpan(fpsGrid, 3);

        fpsGrid.Children.Add(new FpsDisplay {
            HorizontalTextAlignment = TextAlignment.Center,
            FontSize = 25,
            TextColor = Colors.Lime
        });

        // Row 1: Skia toggle (own row)
        var skiaRow = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8
        };
        Grid.SetRow(skiaRow, 1);
        Grid.SetColumn(skiaRow, 1);

        var skiaLabel = new Label { Text = "Image or Skia:" };

        _skiaSwitch = new Switch { IsToggled = _useSkia };
        _skiaSwitch.Toggled += (s, e) => SetUseSkia(e.Value);

        skiaRow.Children.Add(skiaLabel);
        skiaRow.Children.Add(_skiaSwitch);

        // Row 2: Grid/Abs toggle (own row)
        var layoutRow = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8
        };
        Grid.SetRow(layoutRow, 2);
        Grid.SetColumn(layoutRow, 1);

        var layoutToggleLabel = new Label { Text = "Abs or Grid:" };
        var layoutToggleSwitch = new Switch { IsToggled = constructWithGrid };
        layoutToggleSwitch.Toggled += (s, e) => {
            constructWithGrid = e.Value;
            RebuildLayout();
        };

        layoutRow.Children.Add(layoutToggleLabel);
        layoutRow.Children.Add(layoutToggleSwitch);

        // Row 3: Native loader toggle (own row)
        var loaderRow = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8
        };
        Grid.SetRow(loaderRow, 3);
        Grid.SetColumn(loaderRow, 1);

        var loaderToggleLabel = new Label { Text = "Use Native Loader:" };
        var loaderToggleSwitch = new Switch { IsToggled = _useNativeImageLoader };
        loaderToggleSwitch.Toggled += (s, e) => {
            _useNativeImageLoader = e.Value;
            RebuildLayout();
        };

        loaderRow.Children.Add(loaderToggleLabel);
        loaderRow.Children.Add(loaderToggleSwitch);

        // Row 4: refresh label + slider (own row)
        var refreshLayout = new VerticalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 4
        };
        Grid.SetRow(refreshLayout, 4);
        Grid.SetColumn(refreshLayout, 1);

        _refreshLabel = new Label {
            HorizontalTextAlignment = TextAlignment.Center
        };

        _refreshSlider = new Slider {
            Minimum = 8,
            Maximum = 100,
            WidthRequest = 300,
            Value = _refreshTimeMs
        };
        _refreshSlider.ValueChanged += (s, e) => SetRefreshTime(e.NewValue);

        refreshLayout.Children.Add(_refreshLabel);
        refreshLayout.Children.Add(_refreshSlider);

        // Row 5: image grid container
        _imagesGrid = new("images grid") {
            BackgroundColor = Colors.DarkGray,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        Grid.SetRow(_imagesGrid, 5);
        Grid.SetColumn(_imagesGrid, 1);

        _imagesGrid.HeightRequest = Rows * SquareSize;
        _imagesGrid.WidthRequest = Cols * SquareSize;

        rootGrid.Children.Add(fpsGrid);
        rootGrid.Children.Add(skiaRow);
        rootGrid.Children.Add(layoutRow);
        rootGrid.Children.Add(loaderRow);
        rootGrid.Children.Add(refreshLayout);
        rootGrid.Children.Add(_imagesGrid);

        Content = rootGrid;
    }


    // ---------------- ABSOLUTE BUILD (no Grid) ----------------
    private void ConstructWithAbs() {
        _layoutMode = LayoutMode.Absolute;

        rootAbs = new("root");
        Content = rootAbs;

        // FPS bar (fpsAbs)
        var fpsDisplay = new FpsDisplay {
            HorizontalTextAlignment = TextAlignment.Center,
            FontSize = 25,
            TextColor = Colors.Lime,
            BackgroundColor = Colors.Black
        };

        var fpsAbs = new ContentView {
            BackgroundColor = Colors.Black,
            Content = fpsDisplay
        };
        _fpsAbs = fpsAbs;
        rootAbs.Children.Add(fpsAbs);

        // Row 1: Skia toggle (own row)
        var skiaLabel = new Label { Text = "Image or Skia:" };

        _skiaSwitch = new Switch { IsToggled = _useSkia };
        _skiaSwitch.Toggled += (s, e) => SetUseSkia(e.Value);

        var skiaAbs = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8,
            Children =
            {
            skiaLabel,
            _skiaSwitch
        }
        };
        _skiaAbs = skiaAbs;
        rootAbs.Children.Add(skiaAbs);

        // Row 2: Grid/Abs toggle (own row)
        var layoutToggleLabel = new Label { Text = "Abs or Grid:" };
        var layoutToggleSwitch = new Switch { IsToggled = constructWithGrid };
        layoutToggleSwitch.Toggled += (s, e) => {
            constructWithGrid = e.Value;
            RebuildLayout();
        };

        var layoutRow = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8,
            Children =
            {
            layoutToggleLabel,
            layoutToggleSwitch
        }
        };

        // Row 3: Native loader toggle (own row)
        var loaderToggleLabel = new Label { Text = "Use Native Loader:" };
        var loaderToggleSwitch = new Switch { IsToggled = _useNativeImageLoader };
        loaderToggleSwitch.Toggled += (s, e) => {
            _useNativeImageLoader = e.Value;
            RebuildLayout();
        };

        var loaderRow = new HorizontalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 8,
            Children =
            {
            loaderToggleLabel,
            loaderToggleSwitch
        }
        };

        // Row 4: refresh label + slider
        _refreshLabel = new Label {
            HorizontalTextAlignment = TextAlignment.Center
        };

        _refreshSlider = new Slider {
            Minimum = 8,
            Maximum = 100,
            WidthRequest = 300,
            Value = _refreshTimeMs
        };
        _refreshSlider.ValueChanged += (s, e) => SetRefreshTime(e.NewValue);

        var refreshLayout = new VerticalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 4,
            Children =
            {
            _refreshLabel,
            _refreshSlider
        }
        };

        // Stack all the non-FPS rows (layoutRow, loaderRow, refreshLayout)
        var sliderLayout = new VerticalStackLayout {
            HorizontalOptions = LayoutOptions.Center,
            Spacing = 4,
            Children =
            {
            layoutRow,
            loaderRow,
            refreshLayout
        }
        };
        _sliderAbs = sliderLayout;
        rootAbs.Children.Add(sliderLayout);

        // Images container (absolute)
        _imagesAbs = new("images abs") {
            BackgroundColor = Colors.DarkGray
        };
        rootAbs.Children.Add(_imagesAbs);

        // Manual layout when page size changes
        SizeChanged += OnAbsoluteLayoutSizeChanged;
    }

    // Manual layout for DebugAbsolute build
    private void OnAbsoluteLayoutSizeChanged(object? sender, EventArgs e) {
        if (_layoutMode != LayoutMode.Absolute || rootAbs == null)
            return;

        double width = Width;
        double height = Height;

        if (width <= 0 || height <= 0)
            return;

        double padding = 16;
        double fpsHeight = 60;
        double controlsHeight = 40;

        // Measure the full slider/toggles stack so we don't guess its height
        double sliderHeight;
        if (_sliderAbs is View sliderView) {
            var desired = sliderView.Measure(width, double.PositiveInfinity);
            sliderHeight = desired.Height;
        }
        else {
            sliderHeight = 80; // fallback
        }

        // FPS bar at top
        if (_fpsAbs != null) {
            DebugAbsolute.SetLayoutBounds(_fpsAbs, new Rect(0, 0, width, fpsHeight));
            DebugAbsolute.SetLayoutFlags(_fpsAbs, AbsoluteLayoutFlags.None);
        }

        // Skia toggle row under FPS
        if (_skiaAbs != null) {
            double skiaWidth = 200;
            double x = (width - skiaWidth) / 2;
            double y = fpsHeight + padding;

            DebugAbsolute.SetLayoutBounds(_skiaAbs, new Rect(x, y, skiaWidth, controlsHeight));
            DebugAbsolute.SetLayoutFlags(_skiaAbs, AbsoluteLayoutFlags.None);
        }

        // Slider + toggles stack under Skia row
        if (_sliderAbs != null) {
            double sliderWidth = width - 2 * padding; // give it most of the width
            double x = padding;
            double y = fpsHeight + padding + controlsHeight + padding;

            DebugAbsolute.SetLayoutBounds(_sliderAbs, new Rect(x, y, sliderWidth, sliderHeight));
            DebugAbsolute.SetLayoutFlags(_sliderAbs, AbsoluteLayoutFlags.None);
        }

        // Images area under slider/toggles
        if (_imagesAbs != null) {
            double imagesWidth = Cols * SquareSize;
            double imagesHeight = Rows * SquareSize;
            double x = (width - imagesWidth) / 2;
            double y = fpsHeight + padding + controlsHeight + padding + sliderHeight + padding;

            DebugAbsolute.SetLayoutBounds(_imagesAbs, new Rect(x, y, imagesWidth, imagesHeight));
            DebugAbsolute.SetLayoutFlags(_imagesAbs, AbsoluteLayoutFlags.None);
        }
    }

    // ---------------- Shared logic ----------------

    private void SetUseSkia(bool value) {
        if (_useSkia == value)
            return;

        _useSkia = value;
        Reset();
    }

    private void SetRefreshTime(double value) {
        if (Math.Abs(_refreshTimeMs - value) < 0.5)
            return;

        _refreshTimeMs = value;
        UpdateRefreshLabel();
        ResetDispatchTimer();
    }

    private void UpdateRefreshLabel() {
        if (_refreshLabel != null) {
            _refreshLabel.Text = $"{(int)_refreshTimeMs}ms";
        }
    }

    private void ResetDispatchTimer() {
        _cts?.Cancel();

        var cts = new CancellationTokenSource();
        _cts = cts;

        Dispatcher.StartTimer(TimeSpan.FromMilliseconds(_refreshTimeMs), () => {
            UpdateImageSources();
            return !cts.IsCancellationRequested;
        });
    }

    private void Reset() {
        _skiaImages.Clear();
        _mauiImages.Clear();
        _nativeLoaders.Clear();

        switch (_layoutMode) {
            case LayoutMode.Grid:
                ResetGridImages();
                break;
            case LayoutMode.Absolute:
                ResetAbsImages();
                break;
        }
    }

    private void ResetGridImages() {
        if (_imagesGrid == null)
            return;

        _imagesGrid.Children.Clear();
        _imagesGrid.RowDefinitions.Clear();
        _imagesGrid.ColumnDefinitions.Clear();

        for (int i = 0; i < Rows; i++) {
            _imagesGrid.RowDefinitions.Add(
                new RowDefinition { Height = new GridLength(SquareSize, GridUnitType.Absolute) });
        }

        for (int j = 0; j < Cols; j++) {
            _imagesGrid.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(SquareSize, GridUnitType.Absolute) });
        }

        for (int i = 0; i < Rows; i++) {
            for (int j = 0; j < Cols; j++) {
                if (_useSkia) {
                    var image = new SkiaImageView {
                        HeightRequest = SquareSize,
                        WidthRequest = SquareSize
                    };

                    _skiaImages.Add(image);
                    _imagesGrid.Children.Add(image);
                    Grid.SetRow(image, i);
                    Grid.SetColumn(image, j);
                }
                else {
                    var image = new Image {
                        HeightRequest = SquareSize,
                        WidthRequest = SquareSize
                    };

                    if (_useNativeImageLoader) {
                        var loader = new NativeLoaderBehavior();
                        image.Behaviors.Add(loader);
                        _nativeLoaders[image] = loader;
                    }

                    _mauiImages.Add(image);
                    _imagesGrid.Children.Add(image);
                    Grid.SetRow(image, i);
                    Grid.SetColumn(image, j);
                }
            }
        }
    }

    private void ResetAbsImages() {
        if (_imagesAbs == null)
            return;

        _imagesAbs.Children.Clear();

        double imagesWidth = Cols * SquareSize;
        double imagesHeight = Rows * SquareSize;

        _imagesAbs.WidthRequest = imagesWidth;
        _imagesAbs.HeightRequest = imagesHeight;

        for (int i = 0; i < Rows; i++) {
            for (int j = 0; j < Cols; j++) {
                double x = j * SquareSize;
                double y = i * SquareSize;

                if (_useSkia) {
                    var image = new SkiaImageView {
                        HeightRequest = SquareSize,
                        WidthRequest = SquareSize
                    };

                    _skiaImages.Add(image);
                    _imagesAbs.Children.Add(image);
                    DebugAbsolute.SetLayoutBounds(image, new Rect(x, y, SquareSize, SquareSize));
                    DebugAbsolute.SetLayoutFlags(image, AbsoluteLayoutFlags.None);
                }
                else {
                    var image = new Image {
                        HeightRequest = SquareSize,
                        WidthRequest = SquareSize
                    };

                    if (_useNativeImageLoader) {
                        var loader = new NativeLoaderBehavior();
                        image.Behaviors.Add(loader);
                        _nativeLoaders[image] = loader;
                    }

                    _mauiImages.Add(image);
                    _imagesAbs.Children.Add(image);
                    DebugAbsolute.SetLayoutBounds(image, new Rect(x, y, SquareSize, SquareSize));
                    DebugAbsolute.SetLayoutFlags(image, AbsoluteLayoutFlags.None);
                }
            }
        }
    }

    private void UpdateImageSources() {
        try {
            if (_useSkia) {
                foreach (var image in _skiaImages.ToArray()) {
                    byte[] pngBytes = _imageBytes[_random.Next(_imageBytes.Count)];
                    image.Source = ImageSource.FromStream(() => new MemoryStream(pngBytes));
                }
            }
            else {
                if (_useNativeImageLoader) {
                    foreach (var image in _mauiImages.ToArray()) {
                        byte[] pngBytes = _imageBytes[_random.Next(_imageBytes.Count)];

                        if (_nativeLoaders.TryGetValue(image, out var loader)) {
                            loader.SetImageBytes(pngBytes);
                        }
                        else {
                            // Fallback to regular MAUI image pipeline
                            image.Source = ImageSource.FromStream(() => new MemoryStream(pngBytes));
                        }
                    }
                }
                else {
                    foreach (var image in _mauiImages.ToArray()) {
                        byte[] pngBytes = _imageBytes[_random.Next(_imageBytes.Count)];
                        image.Source = ImageSource.FromStream(() => new MemoryStream(pngBytes));
                    }
                }
            }
        }
        catch (Exception ex) {
            Console.WriteLine(ex);
        }
    }
}

// =======================================================================
// Native loader behavior: decodes PNG bytes to platform-native bitmap
// and applies directly to the underlying native ImageView.
// =======================================================================

public class NativeLoaderBehavior : Behavior<Image> {
    private Image? _imageView;
    private NativeImageType? _nativeImageView;
    private NativeBmpType? _nativeBitmap;
    private byte[]? _pendingBytes;

    protected override void OnAttachedTo(Image bindable) {
        base.OnAttachedTo(bindable);

        _imageView = bindable;

        if (bindable.Handler is ImageHandler handler) {
            _nativeImageView = handler.PlatformView as NativeImageType;
        }

        bindable.HandlerChanged += OnHandlerChanged;

        if (_pendingBytes != null && _nativeImageView != null) {
            ApplyBytes(_pendingBytes);
        }
    }

    private void OnHandlerChanged(object? sender, EventArgs e) {
        if (_imageView?.Handler is ImageHandler handler) {
            _nativeImageView = handler.PlatformView as NativeImageType;
            if (_pendingBytes != null && _nativeImageView != null) {
                ApplyBytes(_pendingBytes);
            }
        }
    }

    protected override void OnDetachingFrom(Image bindable) {
        bindable.HandlerChanged -= OnHandlerChanged;
        _imageView = null;
        _nativeImageView = null;
        DisposeBitmap();
        base.OnDetachingFrom(bindable);
    }

    public void SetImageBytes(byte[] bytes) {
        _pendingBytes = bytes;

        if (_nativeImageView == null)
            return;

        ApplyBytes(bytes);
    }

    private void ApplyBytes(byte[] bytes) {
        DisposeBitmap();

        _nativeBitmap = CreateBitmap(bytes);

        if (_nativeBitmap == null || _nativeImageView == null)
            return;

#if ANDROID
        _nativeImageView.SetImageBitmap(_nativeBitmap);
#elif IOS || MACCATALYST
        _nativeImageView.Image = _nativeBitmap;
#elif WINDOWS
        _nativeImageView.Source = _nativeBitmap;
#endif
    }

    private NativeBmpType? CreateBitmap(byte[] bytes) {
#if ANDROID
        return Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length);
#elif IOS || MACCATALYST
        using var data = Foundation.NSData.FromArray(bytes);
        return UIKit.UIImage.LoadFromData(data);
#elif WINDOWS
        var bmp = new NativeBmpType();
        using var ms = new MemoryStream(bytes);
        Windows.Storage.Streams.IRandomAccessStream ras = ms.AsRandomAccessStream();
        bmp.CreateOptions = Microsoft.UI.Xaml.Media.Imaging.BitmapCreateOptions.None;
        bmp.SetSource(ras);
        return bmp;
#else
        return default;
#endif
    }

    private void DisposeBitmap() {
#if ANDROID || IOS || MACCATALYST
        _nativeBitmap?.Dispose();
        _nativeBitmap = null;
#elif WINDOWS
        _nativeBitmap = null;
#endif
    }
}
