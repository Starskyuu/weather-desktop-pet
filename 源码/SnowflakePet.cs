using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--preview")
        {
            SnowflakeArt.SavePreview(args[1], false);
            return 0;
        }

        if (args.Length == 2 && args[0] == "--icon")
        {
            SnowflakeArt.SavePreview(args[1], true);
            return 0;
        }

        if (args.Length == 2 && args[0] == "--gallery")
        {
            WeatherArt.SaveGallery(args[1]);
            return 0;
        }

        bool first;
        using (var instance = new Mutex(true, "Local\\SnowflakeDesktopPet", out first))
        {
            if (first)
                return new Application().Run(new PetWindow());
        }

        return 0;
    }
}

internal sealed partial class PetWindow : Window
{
    private const int DefaultSizePercent = 50;
    private readonly PetSurface surface = new PetSurface();
    private NativePoint pressPosition;
    private NativeRect pressWindow;
    private bool pressed;
    private bool dragging;

    public PetWindow()
    {
        Title = "天气桌宠";
        Width = SnowflakeArt.Width * DefaultSizePercent / 100.0;
        Height = SnowflakeArt.Height * DefaultSizePercent / 100.0;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        UseLayoutRounding = true;

        Rect workArea = SystemParameters.WorkArea;
        Left = Math.Max(workArea.Left, workArea.Right - Width - 24);
        Top = Math.Max(workArea.Top, workArea.Bottom - Height - 18);
        surface.Width = SnowflakeArt.Width;
        surface.Height = SnowflakeArt.Height;
        Content = new Viewbox { Child = surface };

        surface.ContextMenu = new ContextMenu();
        InitializeWeatherMenu(surface.ContextMenu);
        surface.ContextMenu.Items.Add(CreateSizeMenu());
        var keepOnTop = new MenuItem { Header = "始终置顶", IsCheckable = true, IsChecked = true };
        keepOnTop.Click += (sender, args) => Topmost = keepOnTop.IsChecked;
        var close = new MenuItem { Header = "退出桌宠" };
        close.Click += (sender, args) => Close();
        surface.ContextMenu.Items.Add(keepOnTop);
        surface.ContextMenu.Items.Add(new Separator());
        surface.ContextMenu.Items.Add(close);

        surface.MouseLeftButtonDown += OnPress;
        surface.MouseMove += OnPointerMove;
        surface.MouseLeftButtonUp += OnRelease;
        surface.LostMouseCapture += (sender, args) =>
        {
            pressed = false;
            dragging = false;
            surface.Cursor = Cursors.Hand;
        };
    }

    private IntPtr Handle { get { return new System.Windows.Interop.WindowInteropHelper(this).Handle; } }

    private MenuItem CreateSizeMenu()
    {
        var menu = new MenuItem { Header = "大小" };
        foreach (int percent in new[] { 50, 75, 100, 125, 150 })
        {
            var option = new MenuItem { Header = percent + "%", IsCheckable = true, IsChecked = percent == DefaultSizePercent };
            option.Click += (sender, args) =>
            {
                ResizePet(percent);
                foreach (MenuItem item in menu.Items)
                    item.IsChecked = item == option;
            };
            menu.Items.Add(option);
        }

        return menu;
    }

    private void ResizePet(int percent)
    {
        double width = SnowflakeArt.Width * percent / 100.0;
        double height = SnowflakeArt.Height * percent / 100.0;
        double dx = (Width - width) / 2;
        double dy = (Height - height) / 2;

        // Keep the snowflake centered during resize unless that would move it outside the current screen.
        var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        const uint nearestMonitor = 2;
        IntPtr monitorHandle = MonitorFromWindow(Handle, nearestMonitor);
        NativeRect window;
        var source = PresentationSource.FromVisual(this);
        if (source != null && source.CompositionTarget != null && GetWindowRect(Handle, out window) && GetMonitorInfo(monitorHandle, ref monitor))
        {
            Matrix dpi = source.CompositionTarget.TransformToDevice;
            double x = KeepInBounds(window.Left + dx * dpi.M11, width * dpi.M11, monitor.Work.Left, monitor.Work.Right);
            double y = KeepInBounds(window.Top + dy * dpi.M22, height * dpi.M22, monitor.Work.Top, monitor.Work.Bottom);
            dx = (x - window.Left) / dpi.M11;
            dy = (y - window.Top) / dpi.M22;
        }

        Left += dx;
        Top += dy;
        Width = width;
        Height = height;
    }

    private static double KeepInBounds(double position, double size, int start, int end)
    {
        return Math.Max(start, Math.Min(position, end - size));
    }

    private void OnPress(object sender, MouseButtonEventArgs args)
    {
        if (!GetWindowRect(Handle, out pressWindow))
            return;

        pressPosition = MessagePosition();
        pressed = surface.CaptureMouse();
        dragging = false;
        args.Handled = pressed;
    }

    private void OnPointerMove(object sender, MouseEventArgs args)
    {
        if (pressed)
            MoveTo(MessagePosition());
    }

    private void MoveTo(NativePoint current)
    {
        int dx = current.X - pressPosition.X;
        int dy = current.Y - pressPosition.Y;
        if (!dragging && Math.Abs(dx) < 6 && Math.Abs(dy) < 6)
            return;

        dragging = true;
        surface.Cursor = Cursors.SizeAll;
        const uint moveOnly = 0x0001 | 0x0004 | 0x0010; // Preserve size, z-order and focus.
        SetWindowPos(Handle, IntPtr.Zero, pressWindow.Left + dx, pressWindow.Top + dy, 0, 0, moveOnly);
    }

    private void OnRelease(object sender, MouseButtonEventArgs args)
    {
        if (!pressed)
            return;

        MoveTo(MessagePosition());
        if (!dragging)
            surface.Boost();

        surface.ReleaseMouseCapture();
        args.Handled = true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    private static NativePoint MessagePosition()
    {
        uint position = GetMessagePos();
        return new NativePoint { X = unchecked((short)position), Y = unchecked((short)(position >> 16)) };
    }

    [DllImport("user32.dll")]
    private static extern uint GetMessagePos();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}

internal sealed class PetSurface : FrameworkElement
{
    private const double SnowRestSpeed = 10;
    private const double SunRestSpeed = 16;
    private readonly Stopwatch clock = new Stopwatch();
    private readonly SnowflakeArt art = new SnowflakeArt();
    private readonly WeatherArt weather = new WeatherArt();
    private WeatherStyle style = WeatherStyle.Snow;
    private double elapsed;
    private double particleTime;
    private double angle = -9;
    private double speed = SnowRestSpeed;
    private double pulse;

    public PetSurface()
    {
        Cursor = Cursors.Hand;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        Loaded += (sender, args) =>
        {
            clock.Restart();
            CompositionTarget.Rendering += OnFrame;
        };
        Unloaded += (sender, args) => CompositionTarget.Rendering -= OnFrame;
    }

    public void Boost()
    {
        if (IdleRotationSpeed() > 0)
            speed = Math.Min(300, speed + 164);
        pulse = 1;
    }

    public void SetStyle(WeatherStyle value)
    {
        if (value == style)
            return;

        style = value;
        speed = IdleRotationSpeed();
        pulse = 0;
        InvalidateVisual();
    }

    private double IdleRotationSpeed()
    {
        switch (style)
        {
            case WeatherStyle.Snow: return SnowRestSpeed;
            case WeatherStyle.Sun:
            case WeatherStyle.PartlyCloudy: return SunRestSpeed;
            default: return 0;
        }
    }

    private void OnFrame(object sender, EventArgs args)
    {
        double step = Math.Min(0.05, clock.Elapsed.TotalSeconds);
        clock.Restart();
        elapsed += step;
        particleTime += step * (1 + pulse * 3.2);
        angle = (angle + speed * step) % 360;
        double restSpeed = IdleRotationSpeed();
        speed = restSpeed + (speed - restSpeed) * Math.Exp(-step / 1.35);
        pulse *= Math.Exp(-step / 0.22);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        if (style == WeatherStyle.Snow)
            art.Draw(context, elapsed, angle, pulse, true);
        else
            weather.Draw(context, style, elapsed, particleTime, angle, pulse);
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters hit)
    {
        Point point = hit.HitPoint;
        bool hitBody = style == WeatherStyle.Snow ? art.HitsBody(point, angle) : weather.HitsBody(point, style, elapsed, angle, pulse);
        return hitBody ? new PointHitTestResult(this, point) : null;
    }
}
