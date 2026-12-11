using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskLoaf
{
    public sealed class OverlayLayout : IEquatable<OverlayLayout>
    {
        public readonly double Scale;
        public readonly double CanvasWidth;
        public readonly double CanvasHeight;
        public readonly double AnchorX;
        public readonly double AnchorYFromTop;
        public readonly DoubleRange HorizontalRange;
        private readonly double _groundY;
        private readonly double _dpiScale;

        public OverlayLayout(SpriteLibrary library, double height, Rect surfaceBounds, double dpiScale, double groundOffset)
        {
            Scale = height / library.ReferenceHeight;
            CanvasWidth = library.CanvasWidth * Scale;
            CanvasHeight = library.CanvasHeight * Scale;
            AnchorX = library.AnchorX * Scale;
            AnchorYFromTop = library.AnchorY * Scale;
            _dpiScale = dpiScale > 0 ? dpiScale : 1.0;

            _groundY = surfaceBounds.Bottom - groundOffset;

            double left = surfaceBounds.Left + AnchorX;
            double right = surfaceBounds.Right - (CanvasWidth - AnchorX);
            if (left <= right)
            {
                HorizontalRange = new DoubleRange(left, right);
            }
            else
            {
                double midX = surfaceBounds.Left + surfaceBounds.Width / 2.0;
                HorizontalRange = new DoubleRange(midX, midX);
            }
        }

        public Rect FrameAt(double x)
        {
            return new Rect(
                Snap(x - AnchorX),
                Snap(_groundY - AnchorYFromTop),
                Snap(CanvasWidth),
                Snap(CanvasHeight)
            );
        }

        private double Snap(double value)
        {
            return Math.Round(value * _dpiScale) / _dpiScale;
        }

        public bool Equals(OverlayLayout other)
        {
            if (other == null) return false;
            return Scale == other.Scale &&
                   CanvasWidth == other.CanvasWidth &&
                   CanvasHeight == other.CanvasHeight &&
                   AnchorX == other.AnchorX &&
                   AnchorYFromTop == other.AnchorYFromTop &&
                   HorizontalRange.Min == other.HorizontalRange.Min &&
                   HorizontalRange.Max == other.HorizontalRange.Max &&
                   _groundY == other._groundY &&
                   _dpiScale == other._dpiScale;
        }
    }

    public sealed class PetOverlay : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_FRAMECHANGED = 0x0020;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private readonly Image _spriteImage;
        private readonly Border _bubbleBorder;
        private readonly TextBlock _bubbleText;
        private readonly DispatcherTimer _bubbleTimer;
        private string _lastClip;
        private int _lastFrame = -1;
        private bool _clickThrough = true;
        private bool _isDragging = false;
        private bool _movedDuringDrag = false;
        private Point _dragStartScreen;
        private double _dragStartLeft;

        public event Action PetClicked;
        public event Action<double> PetDraggedX;
        public event Action PetRightClicked;

        public PetOverlay()
        {
            Title = "DeskLoaf Overlay";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;

            Grid root = new Grid();

            _spriteImage = new Image();
            _spriteImage.Stretch = Stretch.Fill;
            RenderOptions.SetBitmapScalingMode(_spriteImage, BitmapScalingMode.NearestNeighbor);
            root.Children.Add(_spriteImage);

            _bubbleText = new TextBlock();
            _bubbleText.FontFamily = new FontFamily("Segoe UI");
            _bubbleText.FontSize = 11;
            _bubbleText.FontWeight = FontWeights.SemiBold;
            _bubbleText.Foreground = new SolidColorBrush(Color.FromRgb(45, 42, 50));
            _bubbleText.TextWrapping = TextWrapping.Wrap;
            _bubbleText.MaxWidth = 140;
            _bubbleText.TextAlignment = TextAlignment.Center;

            _bubbleBorder = new Border();
            _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(242, 255, 253, 245));
            _bubbleBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(45, 42, 50));
            _bubbleBorder.BorderThickness = new Thickness(1.5);
            _bubbleBorder.CornerRadius = new CornerRadius(6);
            _bubbleBorder.Padding = new Thickness(6, 3, 6, 3);
            _bubbleBorder.HorizontalAlignment = HorizontalAlignment.Center;
            _bubbleBorder.VerticalAlignment = VerticalAlignment.Top;
            _bubbleBorder.Margin = new Thickness(0, 2, 0, 0);
            _bubbleBorder.Visibility = Visibility.Collapsed;
            _bubbleBorder.Child = _bubbleText;
            root.Children.Add(_bubbleBorder);

            Content = root;

            _bubbleTimer = new DispatcherTimer();
            _bubbleTimer.Tick += delegate
            {
                _bubbleTimer.Stop();
                _bubbleBorder.Visibility = Visibility.Collapsed;
            };

            MouseLeftButtonDown += OnMouseLeftDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseLeftUp;
            MouseRightButtonUp += OnMouseRightUp;
        }

        public void ShowBubble(string text, double seconds)
        {
            _bubbleText.Text = text;
            _bubbleBorder.Visibility = Visibility.Visible;
            _bubbleTimer.Stop();
            _bubbleTimer.Interval = TimeSpan.FromSeconds(Math.Max(1.0, seconds));
            _bubbleTimer.Start();
        }

        public bool ClickThrough
        {
            get { return _clickThrough; }
            set
            {
                _clickThrough = value;
                ApplyWindowStyle();
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindowStyle();
        }

        private void ApplyWindowStyle()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            if (_clickThrough) exStyle |= WS_EX_TRANSPARENT;
            else exStyle &= ~WS_EX_TRANSPARENT;
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }

        private void OnMouseLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (_clickThrough) return;
            _isDragging = true;
            _movedDuringDrag = false;
            _dragStartScreen = PointToScreen(e.GetPosition(this));
            _dragStartLeft = Left;
            CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            Point currentScreen = PointToScreen(e.GetPosition(this));
            double dxPixels = currentScreen.X - _dragStartScreen.X;
            double dyPixels = currentScreen.Y - _dragStartScreen.Y;
            if (Math.Abs(dxPixels) > 4 || Math.Abs(dyPixels) > 4) _movedDuringDrag = true;
            if (_movedDuringDrag && PetDraggedX != null)
            {
                double dpi = CurrentDpiScale;
                PetDraggedX(_dragStartLeft + dxPixels / dpi);
            }
        }

        private void OnMouseLeftUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            ReleaseMouseCapture();
            if (!_movedDuringDrag && PetClicked != null) PetClicked();
            e.Handled = true;
        }

        private void OnMouseRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_clickThrough) return;
            if (PetRightClicked != null) PetRightClicked();
            e.Handled = true;
        }

        public double CurrentDpiScale
        {
            get
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                {
                    return source.CompositionTarget.TransformToDevice.M11;
                }
                return 1.0;
            }
        }

        public void Present(PetPlayer player, OverlayLayout layout)
        {
            Rect target = layout.FrameAt(player.X);
            if (Left != target.Left) Left = target.Left;
            if (Top != target.Top) Top = target.Top;
            if (Width != target.Width) Width = target.Width;
            if (Height != target.Height) Height = target.Height;

            int index = player.FrameIndex;
            if (_lastClip != player.ClipId || _lastFrame != index)
            {
                _spriteImage.Source = player.Image;
                _lastClip = player.ClipId;
                _lastFrame = index;
            }
        }
    }
}
