using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal sealed class SnowflakeArt
{
    public const int Width = 300;
    public const int Height = 332;
    private const int PixelSize = 4;
    private const int SpriteSize = 63;
    private const int SpriteCenter = SpriteSize / 2;
    private const int CenterX = 150;
    private const int CenterY = 138;
    private const int SpriteLeft = CenterX - SpriteSize * PixelSize / 2;
    private const int SpriteTop = CenterY - SpriteSize * PixelSize / 2;
    private const double FullTurn = Math.PI * 2;

    private const uint Shadow = 0x8A182D49;
    private const uint Rim = 0xFF335981;
    private const uint DeepIce = 0xFF69ABD6;
    private const uint BlueIce = 0xFF9DDDF5;
    private const uint PaleIce = 0xFFC4F1FB;
    private const uint Frost = 0xFFF0FDFF;
    private static readonly uint[] Palette = { Shadow, Rim, DeepIce, BlueIce, PaleIce, Frost };

    private static readonly Brush ParticleLight = Solid(212, 248, 255);
    private static readonly Brush ParticleBlue = Solid(126, 191, 229);
    private static readonly Brush ParticleShadow = Solid(55, 105, 146);
    private static readonly Brush ClickLight = Solid(240, 253, 255);
    private static readonly Rect SpriteBounds = new Rect(SpriteLeft, SpriteTop, SpriteSize * PixelSize, SpriteSize * PixelSize);

    private readonly Sprite[] frames = new Sprite[360];
    private readonly Particle[] particles = new Particle[25];

    private sealed class Sprite
    {
        public Drawing Drawing;
        public bool[] HitMask;
    }

    private struct Particle
    {
        public double X, Y, Speed, Drift, Phase, Opacity;
        public int Size;
        public bool Sparkle;
    }

    public SnowflakeArt()
    {
        var random = new Random(4170);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i] = new Particle
            {
                X = 33 + random.NextDouble() * 234,
                Y = (i + .5) * 308 / particles.Length,
                Size = random.Next(2, 5),
                Speed = 14 + random.NextDouble() * 14,
                Drift = 6 + random.NextDouble() * 13,
                Phase = random.NextDouble() * FullTurn,
                Opacity = .50 + random.NextDouble() * .40,
                Sparkle = i % 3 == 0
            };
        }
    }

    public void Draw(DrawingContext context, double time, double angle, double pulse, bool showParticles)
    {
        if (showParticles)
            DrawParticles(context, time);

        if (pulse > .02)
            DrawClickSparkles(context, pulse);

        context.DrawDrawing(Frame(angle).Drawing);
    }

    public bool HitsBody(Point point, double angle)
    {
        if (point.X < SpriteLeft || point.Y < SpriteTop || point.X >= SpriteBounds.Right || point.Y >= SpriteBounds.Bottom)
            return false;

        int x = (int)((point.X - SpriteLeft) / PixelSize);
        int y = (int)((point.Y - SpriteTop) / PixelSize);
        return Frame(angle).HitMask[y * SpriteSize + x];
    }

    private Sprite Frame(double angle)
    {
        int index = ((int)Math.Round(angle) % frames.Length + frames.Length) % frames.Length;
        if (frames[index] == null)
            frames[index] = MakeSprite(index);
        return frames[index];
    }

    private static Sprite MakeSprite(double angle)
    {
        var directions = new Vector[6];
        for (int arm = 0; arm < directions.Length; arm++)
        {
            double radians = angle * Math.PI / 180 + arm * FullTurn / directions.Length;
            directions[arm] = new Vector(Math.Sin(radians), -Math.Cos(radians));
        }

        var interior = new bool[SpriteSize * SpriteSize];
        var colors = new uint[interior.Length];
        for (int y = 2; y < SpriteSize - 2; y++)
        {
            for (int x = 2; x < SpriteSize - 2; x++)
            {
                int index = y * SpriteSize + x;
                var sample = new Vector(x - SpriteCenter, y - SpriteCenter);
                double bestAlong = double.NegativeInfinity;
                double bestAcross = 0;
                int bestArm = 0;
                for (int arm = 0; arm < directions.Length; arm++)
                {
                    Vector direction = directions[arm];
                    double along = sample * direction;
                    double across = Vector.CrossProduct(direction, sample);
                    if (along > bestAlong)
                    {
                        bestAlong = along;
                        bestAcross = across;
                        bestArm = arm;
                    }

                    if (along >= 0 && InArm(along, Math.Abs(across)))
                        interior[index] = true;
                }

                if (bestAlong <= 5.9)
                {
                    interior[index] = true;
                    colors[index] = bestArm == 0 || bestArm == 5 ? PaleIce : bestArm <= 2 ? BlueIce : DeepIce;
                }
                else if (interior[index])
                {
                    colors[index] = bestAcross < -.6 ? PaleIce : bestAcross > 1.0 ? BlueIce : Frost;
                }
            }
        }

        var hitMask = new bool[colors.Length];
        for (int y = 1; y < SpriteSize - 1; y++)
        {
            for (int x = 1; x < SpriteSize - 1; x++)
            {
                int index = y * SpriteSize + x;
                bool north = interior[index - SpriteSize];
                bool south = interior[index + SpriteSize];
                bool west = interior[index - 1];
                bool east = interior[index + 1];

                if (interior[index])
                {
                    hitMask[index] = true;
                    if (!north || !west)
                        colors[index] = Frost;
                    else if (!south || !east)
                        colors[index] = DeepIce;
                }
                else if (north || south || west || east)
                {
                    hitMask[index] = true;
                    colors[index] = Rim;
                }
                else if (interior[index - SpriteSize - 1])
                {
                    colors[index] = Shadow;
                }
            }
        }

        return new Sprite { Drawing = DrawPixels(colors, Palette, SpriteSize, PixelSize, SpriteLeft, SpriteTop), HitMask = hitMask };
    }

    internal static Drawing DrawPixels(uint[] colors, uint[] palette, int size, int pixelSize, int originX, int originY)
    {
        var drawing = new DrawingGroup();
        using (DrawingContext context = drawing.Open())
        {
            foreach (uint color in palette)
            {
                var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
                using (StreamGeometryContext path = shape.Open())
                {
                    for (int y = 0; y < size; y++)
                    {
                        int row = y * size;
                        int x = 0;
                        while (x < size)
                        {
                            if (colors[row + x] != color)
                            {
                                x++;
                                continue;
                            }

                            int start = x++;
                            while (x < size && colors[row + x] == color)
                                x++;

                            int left = originX + start * pixelSize;
                            int right = originX + x * pixelSize;
                            int top = originY + y * pixelSize;
                            int bottom = top + pixelSize;
                            path.BeginFigure(new Point(left, top), true, true);
                            path.LineTo(new Point(right, top), true, false);
                            path.LineTo(new Point(right, bottom), true, false);
                            path.LineTo(new Point(left, bottom), true, false);
                        }
                    }
                }

                var brush = new SolidColorBrush(Color.FromArgb((byte)(color >> 24), (byte)(color >> 16), (byte)(color >> 8), (byte)color));
                context.DrawGeometry(brush, null, shape);
            }
        }

        drawing.Freeze();
        return drawing;
    }

    private static bool InArm(double along, double across)
    {
        bool stem = along <= 26.7 && across <= 2.1;
        bool tip = across <= 3.4 - Math.Abs(along - 25.25) * .89;
        return stem || tip
            || InBranch(across, along, 10.4, 6.5, 16.8, 1.46)
            || InBranch(across, along, 17.8, 5.2, 22.8, 1.21);
    }

    private static bool InBranch(double x, double y, double start, double endX, double endY, double radius)
    {
        double dy = endY - start;
        double proportion = (x * endX + (y - start) * dy) / (endX * endX + dy * dy);
        proportion = Math.Max(0, Math.Min(1, proportion));
        double offsetX = x - endX * proportion;
        double offsetY = y - start - dy * proportion;
        return offsetX * offsetX + offsetY * offsetY <= radius * radius;
    }

    private void DrawParticles(DrawingContext context, double time)
    {
        foreach (Particle particle in particles)
        {
            int size = particle.Size;
            double y = 10 + (particle.Y + time * particle.Speed) % 312;
            double x = particle.X + particle.Drift * Math.Sin(time * .65 + particle.Phase);
            double fade = Math.Min(1, Math.Min((y - 10) / 20, (322 - y) / 23));
            x = Snap(x, size);
            y = Snap(y, size);

            context.PushOpacity(fade * particle.Opacity);
            context.DrawRectangle(ParticleShadow, null, new Rect(x + size, y + size, size, size));
            if (particle.Sparkle)
                DrawCross(context, x, y, size, ParticleBlue);
            context.DrawRectangle(ParticleLight, null, new Rect(x, y, size, size));
            context.Pop();
        }
    }

    private static void DrawClickSparkles(DrawingContext context, double pulse)
    {
        context.PushOpacity(Math.Min(1, pulse * 1.7));
        for (int i = 0; i < 8; i++)
        {
            double direction = .27 + i * FullTurn / 8;
            double radius = 111 + (1 - pulse) * 26 + i % 2 * 4;
            int size = i % 2 == 0 ? 4 : 2;
            double x = Snap(CenterX + Math.Cos(direction) * radius, size);
            double y = Snap(CenterY + Math.Sin(direction) * radius, size);
            DrawCross(context, x, y, size, ClickLight);
        }
        context.Pop();
    }

    private static void DrawCross(DrawingContext context, double x, double y, int size, Brush brush)
    {
        context.DrawRectangle(brush, null, new Rect(x - size, y, size * 3, size));
        context.DrawRectangle(brush, null, new Rect(x, y - size, size, size * 3));
    }

    private static double Snap(double coordinate, int grid)
    {
        return Math.Round(coordinate / grid) * grid;
    }

    private static Brush Solid(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    public static void SavePreview(string path, bool icon)
    {
        int width = icon ? 256 : 600;
        int height = icon ? 256 : 646;
        var visual = new DrawingVisual();
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        using (DrawingContext context = visual.RenderOpen())
        {
            if (icon)
            {
                context.PushTransform(new TranslateTransform(2 - SpriteLeft, 2 - SpriteTop));
            }
            else
            {
                var backdrop = new RadialGradientBrush(Color.FromRgb(28, 67, 94), Color.FromRgb(10, 26, 47))
                { Center = new Point(.49, .36), GradientOrigin = new Point(.49, .36), RadiusX = .69, RadiusY = .66 };
                context.DrawRectangle(backdrop, null, new Rect(0, 0, width, height));
                context.PushTransform(new ScaleTransform(2, 2));
            }

            new SnowflakeArt().Draw(context, 1.4, -9, 0, !icon);
            context.Pop();
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create(path))
            encoder.Save(output);
    }
}
