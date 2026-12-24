using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopSpider.Platform
{
    /// <summary>
    /// Borderless, per-pixel transparent, non-activating tool window used for every visual
    /// element (spider, webs, prey). Positioned in physical pixels; rendering callback draws
    /// in physical pixels relative to the window's top-left corner.
    /// </summary>
    public sealed class OverlayWindow : Window
    {
        private readonly RenderSurface _surface;
        private bool _clickThrough;
        private int _x = int.MinValue, _y, _w, _h;
        public IntPtr Hwnd { get; private set; }
        public Action<DrawingContext> Renderer { get; set; }
        public int PxX => _x;
        public int PxY => _y;
        public int PxW => _w;
        public int PxH => _h;

        public OverlayWindow(bool clickThrough, bool topmost)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Focusable = false;
            Topmost = topmost;
            Width = 1; Height = 1; Left = -20000; Top = -20000;
            WindowStartupLocation = WindowStartupLocation.Manual;
            _clickThrough = clickThrough;
            _surface = new RenderSurface(this);
            Content = _surface;
            SourceInitialized += (s, e) =>
            {
                Hwnd = new WindowInteropHelper(this).Handle;
                Native.AddExStyle(Hwnd, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED, true);
                Native.AddExStyle(Hwnd, Native.WS_EX_APPWINDOW, false);
                Native.AddExStyle(Hwnd, Native.WS_EX_TRANSPARENT, _clickThrough);
            };
            DpiChanged += (s, e) =>
            {
                int x = _x, y = _y, w = _w, h = _h;
                _x = int.MinValue; _w = -1; _h = -1;
                if (w > 0 && h > 0) SetBounds(x, y, w, h);
                _surface.InvalidateVisual();
            };
        }

        public bool ClickThrough
        {
            get => _clickThrough;
            set
            {
                if (_clickThrough == value) return;
                _clickThrough = value;
                if (Hwnd != IntPtr.Zero) Native.AddExStyle(Hwnd, Native.WS_EX_TRANSPARENT, value);
            }
        }

        public void SetBounds(int x, int y, int w, int h)
        {
            if (w < 1) w = 1; if (h < 1) h = 1;
            if (x == _x && y == _y && w == _w && h == _h) return;
            bool sizeChanged = w != _w || h != _h;
            _x = x; _y = y; _w = w; _h = h;
            if (Hwnd == IntPtr.Zero) return;
            if (sizeChanged)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                Width = w / Math.Max(0.25, dpi.DpiScaleX);
                Height = h / Math.Max(0.25, dpi.DpiScaleY);
            }
            Native.SetWindowPos(Hwnd, IntPtr.Zero, x, y, w, h,
                Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
            if (sizeChanged) _surface.InvalidateVisual();
        }

        public void ApplyTopmost(bool topmost)
        {
            if (Topmost != topmost) Topmost = topmost;
            if (Hwnd != IntPtr.Zero)
                Native.SetWindowPos(Hwnd, topmost ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void Redraw() => _surface.InvalidateVisual();

        private sealed class RenderSurface : FrameworkElement
        {
            private readonly OverlayWindow _owner;
            public RenderSurface(OverlayWindow owner) { _owner = owner; }

            protected override void OnRender(DrawingContext dc)
            {
                var r = _owner.Renderer;
                if (r == null) return;
                var dpi = VisualTreeHelper.GetDpi(this);
                dc.PushTransform(new ScaleTransform(1.0 / dpi.DpiScaleX, 1.0 / dpi.DpiScaleY));
                r(dc);
                dc.Pop();
            }
        }
    }
}
