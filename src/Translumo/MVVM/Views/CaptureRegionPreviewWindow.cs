using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Translumo.Utils.IntertopStruct;
using RectangleF = System.Drawing.RectangleF;

namespace Translumo.MVVM.Views
{
    internal sealed class CaptureRegionPreviewWindow : Window
    {
        private const int ExtendedStyleIndex = -20;
        private const int TransparentStyle = 0x00000020;
        private const int ToolWindowStyle = 0x00000080;
        private const int NoActivateStyle = 0x08000000;
        private const uint NoActivatePosition = 0x0010;
        private const uint ExcludeFromCapture = 0x11;
        private static readonly IntPtr TopmostWindow = new(-1);

        private readonly RegionMask _mask = new();

        public CaptureRegionPreviewWindow()
        {
            Title = "Capture region preview";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            IsHitTestVisible = false;
            UseLayoutRounding = true;
            Width = Height = 1;
            Content = _mask;
            DpiChanged += (_, _) => _mask.InvalidateVisual();
        }

        public void ShowRegion(RectangleF region)
        {
            var selection = new RECT
            {
                Left = (int)Math.Floor(region.Left),
                Top = (int)Math.Floor(region.Top),
                Right = (int)Math.Ceiling(region.Right),
                Bottom = (int)Math.Ceiling(region.Bottom)
            };
            // A saved region can be off-screen after the display configuration changes.
            var monitor = MonitorFromRect(in selection, 0);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            {
                Close();
                return;
            }

            var bounds = info.Bounds;
            _mask.SetRegion(new Rect(selection.Left - bounds.Left, selection.Top - bounds.Top,
                selection.Right - selection.Left, selection.Bottom - selection.Top));
            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            Show();
            // Both the saved selection and monitor bounds use virtual-screen pixels.
            if (!SetWindowPos(hwnd, TopmostWindow, bounds.Left, bounds.Top,
                bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, NoActivatePosition))
            {
                Close();
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLong(hwnd, ExtendedStyleIndex);
            SetWindowLong(hwnd, ExtendedStyleIndex, style | TransparentStyle | ToolWindowStyle | NoActivateStyle);
            SetWindowDisplayAffinity(hwnd, ExcludeFromCapture);
        }

        private sealed class RegionMask : FrameworkElement
        {
            private static readonly Brush DimBrush = new SolidColorBrush(Color.FromArgb(77, 0, 0, 0));
            private static readonly Pen InnerOutline = new(Brushes.White, 1);
            private static readonly Pen OuterOutline = new(Brushes.Black, 1);
            private Rect _region = Rect.Empty;

            public void SetRegion(Rect region)
            {
                _region = region;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var bounds = new Rect(0, 0, RenderSize.Width * dpi.DpiScaleX, RenderSize.Height * dpi.DpiScaleY);
                var opening = Rect.Intersect(bounds, _region);
                if (opening.IsEmpty)
                {
                    return;
                }

                var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
                shade.Children.Add(new RectangleGeometry(bounds));
                shade.Children.Add(new RectangleGeometry(opening));

                // Draw in device pixels to leave the selected rectangle clear at any display scale.
                drawingContext.PushTransform(new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY));
                drawingContext.DrawGeometry(DimBrush, null, shade);
                var outline = _region;
                outline.Inflate(0.5, 0.5);
                drawingContext.DrawRectangle(null, InnerOutline, outline);
                outline.Inflate(1, 1);
                drawingContext.DrawRectangle(null, OuterOutline, outline);
                drawingContext.Pop();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public RECT Bounds;
            public RECT WorkArea;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(in RECT rect, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int style);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int left, int top,
            int width, int height, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    }
}
