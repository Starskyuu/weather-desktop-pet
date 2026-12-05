using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class WeatherArt
{
    private const int Grid = 64;
    private const int Pixel = 4;
    private const int OriginX = 22;
    private const int OriginY = 10;
    private const int SunFrameCount = 180;
    private const int BoltTop = 29;
    private const int BoltTip = 59;
    private readonly Sprite[] sprites = new Sprite[WeatherStyles.Names.Length];
    private readonly Sprite[] sunnyFrames = new Sprite[SunFrameCount];
    private readonly Sprite[] partlyCloudyFrames = new Sprite[SunFrameCount];
    private Sprite boltSprite;
    private Drawing boltHighlight;

    private static readonly Brush RainLight = Ink(0xFF9BEAFA);
    private static readonly Brush RainShade = Ink(0xFF559DD9);
    private static readonly Brush FogLight = Ink(0xFFCEDFE6);
    private static readonly Brush FogShade = Ink(0xFF88A8BD);
    private static readonly Brush Starlight = Ink(0xFFC8DBFF);
    private static readonly Brush Sunlight = Ink(0xFFFFD989);
    private static readonly Brush White = Ink(0xFFF9FCFF);

    private sealed class Sprite
    {
        public uint[] Cells;
        public Drawing Drawing;
    }

    private sealed class Colors
    {
        public readonly uint Outline, Shade, Base, Light, Glint;

        public Colors(uint outline, uint shade, uint baseColor, uint light, uint glint)
        {
            Outline = outline; Shade = shade; Base = baseColor; Light = light; Glint = glint;
        }
    }

    private static readonly Colors SunColors = new Colors(0xFF9F5532, 0xFFEB863C, 0xFFFFBA4E, 0xFFFFDD74, 0xFFFFF3B4);
    private static readonly Colors MoonColors = new Colors(0xFF495B93, 0xFF8CA6DE, 0xFFBBD2FD, 0xFFDEE8FF, 0xFFF6F6FF);
    private static readonly Colors WhiteCloud = new Colors(0xFF4C6892, 0xFF88A7CD, 0xFFB6CFEC, 0xFFDAEBFC, 0xFFFAFDFF);
    private static readonly Colors GrayCloud = new Colors(0xFF465579, 0xFF778AA9, 0xFF9CAEC8, 0xFFBACAE0, 0xFFDFE9F4);
    private static readonly Colors RainCloud = new Colors(0xFF294B77, 0xFF4A74A3, 0xFF688FBD, 0xFF8FB0D3, 0xFFB5D0EC);
    private static readonly Colors StormCloud = new Colors(0xFF31274F, 0xFF50416B, 0xFF6E5A89, 0xFF907DB0, 0xFFB2A1CA);
    private static readonly Colors MistCloud = new Colors(0xFF526A84, 0xFF8EA8BC, 0xFFA9C4D2, 0xFFC3D7E2, 0xFFE3EFF2);
    private static readonly Colors BoltColors = new Colors(0xFF7B4F6E, 0xFFFF9D61, 0xFFFFC956, 0xFFFFE57E, 0xFFFFF6C2);
    private static readonly Colors BoltHighlightColors = new Colors(0xFF7B4F6E, 0xFFFFD98E, 0xFFFFF2B1, 0xFFFFF9D7, 0xFFFFFFFA);

    public void Draw(DrawingContext context, WeatherStyle style, double time, double particleTime, double angle, double pulse)
    {
        switch (style)
        {
            case WeatherStyle.Rain:
            case WeatherStyle.Storm:
                DrawRain(context, particleTime, style == WeatherStyle.Storm);
                break;
            case WeatherStyle.Fog:
                DrawMist(context, particleTime);
                break;
            case WeatherStyle.Sun:
            case WeatherStyle.PartlyCloudy:
            case WeatherStyle.Moon:
            case WeatherStyle.CloudyNight:
                DrawGlints(context, style, time);
                break;
            case WeatherStyle.Cloud:
                DrawBreeze(context, particleTime);
                break;
        }

        if (pulse > .02)
        {
            context.PushOpacity(pulse);
            for (int i = 0; i < 7; i++)
            {
                double direction = .42 + i * 2 * Math.PI / 7;
                double distance = 91 + 39 * (1 - pulse);
                Cross(context, Snap(150 + Math.Cos(direction) * distance), Snap(133 + Math.Sin(direction) * distance), i % 2 + 3, White);
            }
            context.Pop();
        }

        context.PushTransform(new TranslateTransform(0, BodyOffset(time)));
        context.DrawDrawing(GetSprite(style, angle).Drawing);
        if (style == WeatherStyle.Storm)
            DrawStormBolt(context, pulse);
        context.Pop();
    }

    public bool HitsBody(Point point, WeatherStyle style, double time, double angle, double pulse)
    {
        double x = (point.X - OriginX) / Pixel;
        double y = (point.Y - OriginY - BodyOffset(time)) / Pixel;
        if (x < 0 || y < 0 || x >= Grid || y >= Grid)
            return false;

        int index = (int)y * Grid + (int)x;
        return GetSprite(style, angle).Cells[index] != 0
            || (style == WeatherStyle.Storm && y < BoltRevealRow(pulse) && GetBolt().Cells[index] != 0);
    }

    private static double BodyOffset(double time)
    {
        return Snap(4 * Math.Sin(time * 1.4));
    }

    private Sprite GetSprite(WeatherStyle style, double angle)
    {
        Sprite[] cache = sprites;
        int index = (int)style;
        double radians = 0;
        if (style == WeatherStyle.Sun || style == WeatherStyle.PartlyCloudy)
        {
            cache = style == WeatherStyle.Sun ? sunnyFrames : partlyCloudyFrames;
            int frame = (int)Math.Round(angle * SunFrameCount / 360);
            index = (frame % SunFrameCount + SunFrameCount) % SunFrameCount;
            radians = index * (2 * Math.PI / SunFrameCount);
        }

        Sprite sprite = cache[index];
        if (sprite != null)
            return sprite;

        var cells = new uint[Grid * Grid];
        switch (style)
        {
            case WeatherStyle.Sun:
                Sun(cells, 32, 31, 1, radians);
                break;
            case WeatherStyle.PartlyCloudy:
                Sun(cells, 23, 24, .73, radians);
                Cloud(cells, 35, 36, .92, WhiteCloud);
                break;
            case WeatherStyle.Cloud:
                Cloud(cells, 37, 25, .70, WhiteCloud);
                Cloud(cells, 29, 32, 1.02, GrayCloud);
                break;
            case WeatherStyle.Rain:
                Cloud(cells, 32, 24, 1, RainCloud);
                break;
            case WeatherStyle.Storm:
                Cloud(cells, 32, 23, 1.04, StormCloud);
                break;
            case WeatherStyle.Fog:
                Cloud(cells, 33, 24, .92, MistCloud);
                break;
            case WeatherStyle.Moon:
                Moon(cells, 33, 30, 1);
                break;
            case WeatherStyle.CloudyNight:
                Moon(cells, 25, 23, .78);
                Cloud(cells, 35, 36, .87, RainCloud);
                break;
        }

        sprite = new Sprite { Cells = cells, Drawing = DrawCells(cells) };
        cache[index] = sprite;
        return sprite;
    }

    private static Drawing DrawCells(uint[] cells)
    {
        uint[] palette = cells.Where(color => color != 0).Distinct().ToArray();
        return SnowflakeArt.DrawPixels(cells, palette, Grid, Pixel, OriginX, OriginY);
    }

    private static void Sun(uint[] cells, double cx, double cy, double scale, double radians)
    {
        double cosine = Math.Cos(radians);
        double sine = Math.Sin(radians);
        Layer(cells, (x, y) =>
        {
            double dx = (x - cx) / scale;
            double dy = (y - cy) / scale;
            return SunRay(dx * cosine + dy * sine, -dx * sine + dy * cosine);
        }, SunColors, cx, cy, scale * 27, radians);
        Layer(cells, (x, y) => Ellipse(x - cx, y - cy, 15.6 * scale, 15.6 * scale), SunColors, cx, cy, scale * 15, radians);
    }

    private static bool SunRay(double x, double y)
    {
        double major = Math.Max(Math.Abs(x), Math.Abs(y));
        double minor = Math.Min(Math.Abs(x), Math.Abs(y));
        bool axisRay = major >= 19 && major <= 26 && minor <= (27 - major) * .32;
        bool diagonal = (major + minor) * .7071 >= 19 && (major + minor) * .7071 <= 25.5 && major - minor < 2.5;
        return axisRay || diagonal;
    }

    private static void Moon(uint[] cells, double cx, double cy, double scale)
    {
        Layer(cells, (x, y) =>
        {
            double dx = (x - cx) / scale;
            double dy = (y - cy) / scale;
            return Ellipse(dx, dy, 21, 21) && !Ellipse(dx - 8, dy + 8.5, 18.5, 18.5);
        }, MoonColors, cx, cy, scale * 22);
    }

    private static void Cloud(uint[] cells, double cx, double cy, double scale, Colors colors)
    {
        Layer(cells, (x, y) =>
        {
            double dx = (x - cx) / scale;
            double dy = (y - cy) / scale;
            return Ellipse(dx + 21, dy - 5, 8, 8) || Ellipse(dx + 13, dy, 10, 11)
                || Ellipse(dx - 4, dy + 7, 12, 13) || Ellipse(dx - 18, dy + 1, 10, 10)
                || Ellipse(dx - 23, dy - 5, 7, 8) || (dx > -21 && dx < 24 && dy > 3 && dy <= 12);
        }, colors, cx, cy, scale * 17);
    }

    private static bool Ellipse(double x, double y, double rx, double ry)
    {
        return (x / rx) * (x / rx) + (y / ry) * (y / ry) <= 1;
    }

    private static readonly Point[] Bolt = { new Point(31, BoltTop), new Point(45, BoltTop), new Point(37, 40),
        new Point(46, 40), new Point(31, BoltTip), new Point(34, 46), new Point(25, 46) };

    private static uint[] MakeBolt(Colors colors)
    {
        var cells = new uint[Grid * Grid];
        Layer(cells, (x, y) => InPolygon(x, y, Bolt), colors, 32, 40, 13);
        return cells;
    }

    private Sprite GetBolt()
    {
        if (boltSprite == null)
        {
            uint[] cells = MakeBolt(BoltColors);
            boltSprite = new Sprite { Cells = cells, Drawing = DrawCells(cells) };
        }
        return boltSprite;
    }

    private static int BoltRevealRow(double pulse)
    {
        return pulse <= .02 ? Grid : BoltTop - 1 + (int)Math.Round((1 - pulse) * (BoltTip - BoltTop + 9));
    }

    private void DrawStormBolt(DrawingContext context, double pulse)
    {
        if (pulse <= .02)
        {
            context.DrawDrawing(GetBolt().Drawing);
            return;
        }

        int front = BoltRevealRow(pulse);
        context.PushClip(new RectangleGeometry(new Rect(OriginX, OriginY, Grid * Pixel, front * Pixel)));
        context.DrawDrawing(GetBolt().Drawing);
        if (boltHighlight == null)
            boltHighlight = DrawCells(MakeBolt(BoltHighlightColors));

        DrawBoltBand(context, front - 10, 6, .4);
        DrawBoltBand(context, front - 4, 4, 1);
        context.Pop();
    }

    private void DrawBoltBand(DrawingContext context, int row, int height, double opacity)
    {
        context.PushClip(new RectangleGeometry(new Rect(OriginX, OriginY + row * Pixel, Grid * Pixel, height * Pixel)));
        context.PushOpacity(opacity);
        context.DrawDrawing(boltHighlight);
        context.Pop();
        context.Pop();
    }

    private static bool InPolygon(double x, double y, Point[] polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Point a = polygon[i];
            Point b = polygon[j];
            if ((a.Y > y) != (b.Y > y) && x < a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y))
                inside = !inside;
        }
        return inside;
    }

    private static void Layer(uint[] cells, Func<double, double, bool> shape, Colors colors, double cx, double cy, double radius,
        double lightingRotation = 0)
    {
        var fill = new bool[cells.Length];
        double cosine = Math.Cos(lightingRotation);
        double sine = Math.Sin(lightingRotation);
        double lightX = .35 * cosine - sine;
        double lightY = .35 * sine + cosine;
        for (int y = 0; y < Grid; y++)
            for (int x = 0; x < Grid; x++)
                fill[y * Grid + x] = shape(x + .5, y + .5);

        for (int y = 1; y < Grid - 1; y++)
        {
            for (int x = 1; x < Grid - 1; x++)
            {
                int index = y * Grid + x;
                bool north = fill[index - Grid];
                bool south = fill[index + Grid];
                bool west = fill[index - 1];
                bool east = fill[index + 1];
                if (!fill[index])
                {
                    if (north || south || west || east)
                        cells[index] = colors.Outline;
                    continue;
                }

                double lighting = ((x - cx) * lightX + (y - cy) * lightY) / radius;
                uint ink = lighting < -.48 ? colors.Light : lighting > .48 ? colors.Shade : colors.Base;
                if ((!north || !west) && lighting < .17)
                    ink = colors.Glint;
                else if (!south || !east)
                    ink = colors.Shade;
                cells[index] = ink;
            }
        }
    }

    private static void DrawRain(DrawingContext context, double time, bool storm)
    {
        int count = storm ? 24 : 18;
        for (int i = 0; i < count; i++)
        {
            double cycle = (i * 37.0 + time * (storm ? 151 + i % 5 * 11 : 103 + i % 5 * 9)) % 154;
            double y = Snap(159 + cycle);
            double x = Snap(65 + i * 53 % 173 - cycle * .27);
            double opacity = Math.Min(1, Math.Min((cycle + 3) / 16, (154 - cycle) / 22));
            context.PushOpacity(opacity * .8);
            context.DrawRectangle(RainShade, null, new Rect(x, y, 4, storm ? 12 : 8));
            context.DrawRectangle(RainLight, null, new Rect(x - 4, y + 7, 4, 7));
            context.Pop();
        }
    }

    private static void DrawMist(DrawingContext context, double time)
    {
        for (int i = 0; i < 5; i++)
        {
            double drift = Snap(19 * Math.Sin(time * .9 + i * .75));
            double x = 49 + i % 2 * 24 + drift;
            double y = 168 + i * 22;
            double width = 87 + (i * 37 % 61);
            context.PushOpacity(.83 - i * .105);
            context.DrawRectangle(FogShade, null, new Rect(x + 8, y + 8, width + 21, 4));
            context.DrawRectangle(FogLight, null, new Rect(x, y, width, 8));
            context.DrawRectangle(FogLight, null, new Rect(x + width + 15, y, 20, 4));
            context.Pop();
        }
    }

    private static void DrawBreeze(DrawingContext context, double time)
    {
        for (int i = 0; i < 5; i++)
        {
            double phase = (i * 37.0 + time * 18) % 149;
            context.PushOpacity(.4 * Math.Sin(Math.PI * phase / 149));
            context.DrawRectangle(FogLight, null, new Rect(Snap(44 + phase), 209 + (i * 31 % 77), 32 - i * 4, 4));
            context.Pop();
        }
    }

    private static void DrawGlints(DrawingContext context, WeatherStyle style, double time)
    {
        bool night = style == WeatherStyle.Moon || style == WeatherStyle.CloudyNight;
        int count = night ? 13 : 9;
        for (int i = 0; i < count; i++)
        {
            double x = Snap(40 + i * 83 % 226);
            double y = Snap(23 + i * 71 % 262);
            double alpha = .30 + .48 * (.5 + .5 * Math.Sin(time * (1.1 + i % 3 * .35) + i * 2.9));
            context.PushOpacity(alpha);
            if (i % 3 == 0)
                Cross(context, x, y, i % 2 + 3, night ? Starlight : Sunlight);
            else
                context.DrawRectangle(night ? Starlight : Sunlight, null, new Rect(x, y, 3, 3));
            context.Pop();
        }
    }

    private static void Cross(DrawingContext context, double x, double y, int size, Brush brush)
    {
        context.DrawRectangle(brush, null, new Rect(x - size, y, size * 3, size));
        context.DrawRectangle(brush, null, new Rect(x, y - size, size, size * 3));
    }

    private static double Snap(double value) { return Math.Round(value / Pixel) * Pixel; }

    private static Brush Ink(uint color)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color));
        brush.Freeze();
        return brush;
    }

    public static void SaveGallery(string path)
    {
        const int cardWidth = 304;
        const int cardHeight = 306;
        const int gap = 12;
        const int width = cardWidth * 3 + gap * 4;
        const int height = cardHeight * 3 + gap * 4;
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        var art = new WeatherArt();
        var snow = new SnowflakeArt();
        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Ink(0xFF0D1728), null, new Rect(0, 0, width, height));
            for (int i = 0; i < WeatherStyles.Names.Length; i++)
            {
                var style = (WeatherStyle)i;
                double x = gap + (i % 3) * (cardWidth + gap);
                double y = gap + (i / 3) * (cardHeight + gap);
                context.DrawRectangle(Ink(0xFF192C43), null, new Rect(x, y, cardWidth, cardHeight));
                context.PushClip(new RectangleGeometry(new Rect(x, y, cardWidth, cardHeight - 34)));
                context.PushTransform(new TranslateTransform(x + 26, y));
                context.PushTransform(new ScaleTransform(.84, .84));
                if (style == WeatherStyle.Snow)
                    snow.Draw(context, 1.4, -9, 0, true);
                else
                    art.Draw(context, style, 1.0, 1.0, 16, 0);
                context.Pop();
                context.Pop();
                context.Pop();

                var label = new FormattedText(WeatherStyles.Name(style), CultureInfo.GetCultureInfo("zh-CN"),
                    FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 18, White, 1.0);
                context.DrawText(label, new Point(x + (cardWidth - label.Width) / 2, y + cardHeight - 34));
            }
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var file = new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(bitmap));
        using (Stream output = File.Create(path))
            file.Save(output);
    }
}
