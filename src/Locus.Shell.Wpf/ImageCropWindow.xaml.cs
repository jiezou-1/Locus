using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Locus.Shell.Wpf;

/// <summary>
/// 图片背景自由裁切窗口：
/// 1. 严格锁定 3:2（1248:832）与 Locus 主窗口相同的黄金长宽比。
/// 2. 支持在图片上自由拖拽框体平移、拖拽四角等比缩放选区。
/// 3. 输出高精度裁切图片并保存至本地。
/// </summary>
public partial class ImageCropWindow : Window
{
    private const double TargetAspectRatio = 1.5; // 1248 / 832 = 1.5 (3:2)

    private readonly BitmapImage _sourceBitmap;
    private double _imgX, _imgY, _imgW, _imgH;
    private double _cropX, _cropY, _cropW, _cropH;
    private bool _initialized;

    private bool _isDraggingMove;
    private string? _activeHandleTag;
    private Point _dragStartPoint;
    private double _startCropX, _startCropY, _startCropW, _startCropH;

    public string? CroppedImagePath { get; private set; }

    public ImageCropWindow(string sourceImagePath)
    {
        InitializeComponent();

        _sourceBitmap = new BitmapImage();
        _sourceBitmap.BeginInit();
        _sourceBitmap.UriSource = new Uri(sourceImagePath);
        _sourceBitmap.CacheOption = BitmapCacheOption.OnLoad;
        _sourceBitmap.EndInit();
        _sourceBitmap.Freeze();

        ImgDisplay.Source = _sourceBitmap;
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (CropCanvas.ActualWidth <= 0 || CropCanvas.ActualHeight <= 0) return;
        RecalculateLayout(!_initialized);
        _initialized = true;
    }

    private void RecalculateLayout(bool resetCropFrame)
    {
        var canvasW = CropCanvas.ActualWidth;
        var canvasH = CropCanvas.ActualHeight;
        var bmpW = (double)_sourceBitmap.PixelWidth;
        var bmpH = (double)_sourceBitmap.PixelHeight;

        if (bmpW <= 0 || bmpH <= 0) return;

        // Uniform 适应画布计算
        var scale = Math.Min(canvasW / bmpW, canvasH / bmpH);
        _imgW = bmpW * scale;
        _imgH = bmpH * scale;
        _imgX = (canvasW - _imgW) / 2.0;
        _imgY = (canvasH - _imgH) / 2.0;

        Canvas.SetLeft(ImgDisplay, _imgX);
        Canvas.SetTop(ImgDisplay, _imgY);
        ImgDisplay.Width = _imgW;
        ImgDisplay.Height = _imgH;

        if (resetCropFrame)
        {
            // 初始裁切框：取最大 1.5 比例居中选区
            if (_imgW / _imgH > TargetAspectRatio)
            {
                _cropH = _imgH * 0.9;
                _cropW = _cropH * TargetAspectRatio;
            }
            else
            {
                _cropW = _imgW * 0.9;
                _cropH = _cropW / TargetAspectRatio;
            }

            _cropX = _imgX + (_imgW - _cropW) / 2.0;
            _cropY = _imgY + (_imgH - _cropH) / 2.0;
        }

        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        // 限制在图像边界内
        _cropW = Math.Max(60 * TargetAspectRatio, Math.Min(_cropW, _imgW));
        _cropH = _cropW / TargetAspectRatio;

        if (_cropH > _imgH)
        {
            _cropH = _imgH;
            _cropW = _cropH * TargetAspectRatio;
        }

        _cropX = Math.Max(_imgX, Math.Min(_cropX, _imgX + _imgW - _cropW));
        _cropY = Math.Max(_imgY, Math.Min(_cropY, _imgY + _imgH - _cropH));

        // 裁切框定位
        Canvas.SetLeft(CropFrame, _cropX);
        Canvas.SetTop(CropFrame, _cropY);
        CropFrame.Width = _cropW;
        CropFrame.Height = _cropH;

        // 4 个遮罩层定位
        Canvas.SetLeft(MaskTop, _imgX);
        Canvas.SetTop(MaskTop, _imgY);
        MaskTop.Width = _imgW;
        MaskTop.Height = Math.Max(0, _cropY - _imgY);

        Canvas.SetLeft(MaskBottom, _imgX);
        Canvas.SetTop(MaskBottom, _cropY + _cropH);
        MaskBottom.Width = _imgW;
        MaskBottom.Height = Math.Max(0, (_imgY + _imgH) - (_cropY + _cropH));

        Canvas.SetLeft(MaskLeft, _imgX);
        Canvas.SetTop(MaskLeft, _cropY);
        MaskLeft.Width = Math.Max(0, _cropX - _imgX);
        MaskLeft.Height = _cropH;

        Canvas.SetLeft(MaskRight, _cropX + _cropW);
        Canvas.SetTop(MaskRight, _cropY);
        MaskRight.Width = Math.Max(0, (_imgX + _imgW) - (_cropX + _cropW));
        MaskRight.Height = _cropH;

        // 4 个手柄定位 (中心对准框角)
        Canvas.SetLeft(HandleNW, _cropX - 6);
        Canvas.SetTop(HandleNW, _cropY - 6);

        Canvas.SetLeft(HandleNE, _cropX + _cropW - 6);
        Canvas.SetTop(HandleNE, _cropY - 6);

        Canvas.SetLeft(HandleSW, _cropX - 6);
        Canvas.SetTop(HandleSW, _cropY + _cropH - 6);

        Canvas.SetLeft(HandleSE, _cropX + _cropW - 6);
        Canvas.SetTop(HandleSE, _cropY + _cropH - 6);
    }

    // =========================================================================
    //  拖拽与缩放手势交互
    // =========================================================================

    private void OnCropFrameMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isDraggingMove = true;
            _dragStartPoint = e.GetPosition(CropCanvas);
            _startCropX = _cropX;
            _startCropY = _cropY;
            CropCanvas.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement handle && e.LeftButton == MouseButtonState.Pressed)
        {
            _activeHandleTag = handle.Tag as string;
            _dragStartPoint = e.GetPosition(CropCanvas);
            _startCropX = _cropX;
            _startCropY = _cropY;
            _startCropW = _cropW;
            _startCropH = _cropH;
            CropCanvas.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        var current = e.GetPosition(CropCanvas);
        var dx = current.X - _dragStartPoint.X;
        var dy = current.Y - _dragStartPoint.Y;

        if (_isDraggingMove)
        {
            _cropX = _startCropX + dx;
            _cropY = _startCropY + dy;
            UpdateVisuals();
        }
        else if (_activeHandleTag is not null)
        {
            switch (_activeHandleTag)
            {
                case "SE":
                {
                    var newW = Math.Max(80 * TargetAspectRatio, _startCropW + dx);
                    var newH = newW / TargetAspectRatio;
                    if (_startCropX + newW <= _imgX + _imgW && _startCropY + newH <= _imgY + _imgH)
                    {
                        _cropW = newW;
                        _cropH = newH;
                    }
                    break;
                }
                case "NW":
                {
                    var newW = Math.Max(80 * TargetAspectRatio, _startCropW - dx);
                    var newH = newW / TargetAspectRatio;
                    var newX = _startCropX + _startCropW - newW;
                    var newY = _startCropY + _startCropH - newH;
                    if (newX >= _imgX && newY >= _imgY)
                    {
                        _cropX = newX;
                        _cropY = newY;
                        _cropW = newW;
                        _cropH = newH;
                    }
                    break;
                }
                case "NE":
                {
                    var newW = Math.Max(80 * TargetAspectRatio, _startCropW + dx);
                    var newH = newW / TargetAspectRatio;
                    var newY = _startCropY + _startCropH - newH;
                    if (_startCropX + newW <= _imgX + _imgW && newY >= _imgY)
                    {
                        _cropY = newY;
                        _cropW = newW;
                        _cropH = newH;
                    }
                    break;
                }
                case "SW":
                {
                    var newW = Math.Max(80 * TargetAspectRatio, _startCropW - dx);
                    var newH = newW / TargetAspectRatio;
                    var newX = _startCropX + _startCropW - newW;
                    if (newX >= _imgX && _startCropY + newH <= _imgY + _imgH)
                    {
                        _cropX = newX;
                        _cropW = newW;
                        _cropH = newH;
                    }
                    break;
                }
            }
            UpdateVisuals();
        }
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDraggingMove = false;
        _activeHandleTag = null;
        CropCanvas.ReleaseMouseCapture();
    }

    private void OnCanvasMouseLeave(object sender, MouseEventArgs e)
    {
        _isDraggingMove = false;
        _activeHandleTag = null;
        CropCanvas.ReleaseMouseCapture();
    }

    // =========================================================================
    //  确定裁切与保存
    // =========================================================================

    private void OnConfirmCrop(object sender, RoutedEventArgs e)
    {
        try
        {
            var scaleX = (double)_sourceBitmap.PixelWidth / _imgW;
            var scaleY = (double)_sourceBitmap.PixelHeight / _imgH;

            var pixelX = Math.Max(0, (int)Math.Round((_cropX - _imgX) * scaleX));
            var pixelY = Math.Max(0, (int)Math.Round((_cropY - _imgY) * scaleY));
            var pixelW = Math.Min(_sourceBitmap.PixelWidth - pixelX, (int)Math.Round(_cropW * scaleX));
            var pixelH = Math.Min(_sourceBitmap.PixelHeight - pixelY, (int)Math.Round(_cropH * scaleY));

            if (pixelW <= 0 || pixelH <= 0) return;

            var cropped = new CroppedBitmap(_sourceBitmap, new Int32Rect(pixelX, pixelY, pixelW, pixelH));

            var saveDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Locus");
            Directory.CreateDirectory(saveDir);

            // 清理旧壁纸缓存文件
            try
            {
                foreach (var old in Directory.GetFiles(saveDir, "wallpaper_*.png"))
                {
                    try { File.Delete(old); } catch { }
                }
            }
            catch { }

            var savePath = Path.Combine(saveDir, $"wallpaper_{DateTime.UtcNow.Ticks}.png");

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(cropped));
            using (var stream = File.Create(savePath))
            {
                encoder.Save(stream);
            }

            CroppedImagePath = savePath;
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "裁切保存失败：" + ex.Message, "Locus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
