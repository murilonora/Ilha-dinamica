using System;
using System.Windows;
using System.Windows.Media;

namespace SpotIsland;

/// Fundo animado do relógio de mesa conforme o clima: sol, estrelas, nuvens, neblina,
/// garoa, chuva, temporal com raios e neve. Desenhado num espaço virtual de 960×540
/// que é esticado para cobrir a tela toda. Tudo bem discreto, atrás da hora.
public sealed class WeatherBackdrop : FrameworkElement
{
    private const double VW = 960, VH = 540;

    private WeatherKind? _kind;
    private bool _day = true;
    private DateTime _start = DateTime.Now;
    private bool _running;
    private double? _fixedTime;

    // Partículas fixas (posição inicial, velocidade, fase).
    private readonly (double x, double y, double size, double phase)[] _stars;
    private readonly (double x, double y, double speed)[] _drops;
    private readonly (double x, double y, double size, double phase)[] _flakes;

    private static readonly Geometry CloudShape = MakeCloud();
    private static readonly Brush SunGlow = Glow(Color.FromRgb(255, 190, 90));
    private static readonly Brush MoonGlow = Glow(Color.FromRgb(150, 170, 255));
    private static readonly Brush FogBrush = Glow(Color.FromRgb(200, 205, 215));
    private static readonly Brush RayBrush = Frozen(new SolidColorBrush(Color.FromArgb(13, 255, 210, 130)));
    private static readonly Brush StarBrush = Frozen(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
    private static readonly Brush FlakeBrush = Frozen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)));
    private static readonly Brush CloudBrush = Frozen(new SolidColorBrush(Color.FromRgb(200, 210, 230)));
    private static readonly Brush FlashBrush = Frozen(new SolidColorBrush(Color.FromRgb(200, 210, 255)));
    private static readonly Pen BoltPen = FrozenPen(Color.FromRgb(230, 235, 255), 3.5);
    private static readonly Pen ShootingPen = FrozenPen(Color.FromArgb(150, 255, 255, 255), 2);

    public WeatherBackdrop()
    {
        IsHitTestVisible = false;
        var r = new Random(7);
        _stars = new (double, double, double, double)[110];
        for (int i = 0; i < _stars.Length; i++) _stars[i] = (r.NextDouble() * VW, r.NextDouble() * VH * 0.85, r.NextDouble() * 2.2 + 0.7, r.NextDouble() * 6.28);
        _drops = new (double, double, double)[260];
        for (int i = 0; i < _drops.Length; i++) _drops[i] = (r.NextDouble() * VW, r.NextDouble() * VH, r.NextDouble() * 0.5 + 0.75);
        _flakes = new (double, double, double, double)[120];
        for (int i = 0; i < _flakes.Length; i++) _flakes[i] = (r.NextDouble() * VW, r.NextDouble() * VH, r.NextDouble() * 3 + 2, r.NextDouble() * 6.28);

        Loaded += (_, _) => UpdateRunning();
        Unloaded += (_, _) => Stop();
    }

    /// Troca o clima mostrado. null deixa o fundo preto.
    public void SetWeather(WeatherKind? kind, bool isDay)
    {
        _kind = kind;
        _day = isDay;
        UpdateRunning();
        InvalidateVisual();
    }

    /// Com animação desligada, mostra um quadro parado.
    public bool Animate { get; set; } = true;

    /// Só para o teste automático: desenha o quadro de um instante fixo.
    internal void DemoFrame(double seconds)
    {
        _fixedTime = seconds;
        Stop();
        InvalidateVisual();
    }

    private void UpdateRunning()
    {
        if (_kind != null && Animate && _fixedTime == null && IsLoaded) Start(); else Stop();
    }

    private void Start()
    {
        if (_running) return;
        _running = true;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        if (_kind is not WeatherKind kind || ActualWidth <= 0 || ActualHeight <= 0) return;
        double t = _fixedTime ?? (Animate ? (DateTime.Now - _start).TotalSeconds : 2.0);

        // Cobre a tela toda mantendo a proporção (pode cortar as bordas).
        double s = Math.Max(ActualWidth / VW, ActualHeight / VH);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.PushTransform(new TranslateTransform((ActualWidth - VW * s) / 2, (ActualHeight - VH * s) / 2));
        dc.PushTransform(new ScaleTransform(s, s));

        switch (kind)
        {
            case WeatherKind.Clear when _day: Sun(dc, t, 1); break;
            case WeatherKind.Clear: Night(dc, t); break;
            case WeatherKind.PartlyCloudy:
                if (_day) Sun(dc, t, 0.8); else Night(dc, t);
                Cloud(dc, Wrap(t * 22, VW + 360) - 220, 120, 2.2, 0.13);
                Cloud(dc, Wrap(t * 14 + 520, VW + 360) - 220, 70, 1.5, 0.09);
                break;
            case WeatherKind.Cloudy:
                for (int i = 0; i < 6; i++)
                    Cloud(dc, Wrap(t * (9 + i * 4) + i * 230, VW + 420) - 260, 50 + i * 40, 1.8 + (i % 3) * 0.5, 0.06 + i * 0.013);
                break;
            case WeatherKind.Fog: Fog(dc, t); break;
            case WeatherKind.Drizzle:
                Cloud(dc, 560, 30, 3.6, 0.06);
                Rain(dc, t, 110, 220, 12, 90, 0.08);
                break;
            case WeatherKind.Rain:
                Cloud(dc, 460, 10, 4.4, 0.08);
                Rain(dc, t, 260, 700, 28, 115, 0.18);
                Splashes(dc, t);
                break;
            case WeatherKind.Storm: Storm(dc, t); break;
            case WeatherKind.Snow: Snow(dc, t); break;
        }

        dc.Pop(); dc.Pop(); dc.Pop();
    }

    private static double Wrap(double v, double m) => ((v % m) + m) % m;

    private static void Sun(DrawingContext dc, double t, double strength)
    {
        double p = 0.5 + 0.5 * Math.Sin(t * 1.2);
        dc.PushOpacity((0.30 + 0.08 * p) * strength);
        dc.DrawEllipse(SunGlow, null, new Point(800, 70), 420, 420);
        dc.Pop();

        // Raios girando devagar.
        dc.PushOpacity(strength);
        dc.PushTransform(new RotateTransform(t * 8.6, 800, 70));
        var rays = new StreamGeometry();
        using (var g = rays.Open())
            for (int i = 0; i < 12; i++)
            {
                double a = i * Math.PI / 6, w = 0.055;
                g.BeginFigure(new Point(800, 70), true, true);
                g.LineTo(new Point(800 + 520 * Math.Cos(a - w), 70 + 520 * Math.Sin(a - w)), false, false);
                g.LineTo(new Point(800 + 520 * Math.Cos(a + w), 70 + 520 * Math.Sin(a + w)), false, false);
            }
        rays.Freeze();
        dc.DrawGeometry(RayBrush, null, rays);
        dc.Pop(); dc.Pop();
    }

    private void Night(DrawingContext dc, double t)
    {
        dc.PushOpacity(0.16);
        dc.DrawEllipse(MoonGlow, null, new Point(800, 90), 300, 300);
        dc.Pop();
        foreach (var (x, y, size, ph) in _stars)
        {
            double a = 0.25 + 0.75 * Math.Max(0, Math.Sin(t * 2 + ph));
            dc.PushOpacity(a * 0.8);
            dc.DrawEllipse(StarBrush, null, new Point(x, y), size, size);
            dc.Pop();
        }
        // Uma estrela cadente de vez em quando.
        double sx = Wrap(t * 260, 2600) - 300;
        if (sx > 0 && sx < VW)
            dc.DrawLine(ShootingPen, new Point(sx, 60 + sx * 0.25), new Point(sx - 100, 60 + (sx - 100) * 0.25));
    }

    private static void Cloud(DrawingContext dc, double x, double y, double scale, double opacity)
    {
        dc.PushOpacity(opacity);
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        dc.DrawGeometry(CloudBrush, null, CloudShape);
        dc.Pop(); dc.Pop();
    }

    private static void Fog(DrawingContext dc, double t)
    {
        for (int i = 0; i < 4; i++)
        {
            double y = 80 + i * 125 + Math.Sin(t * 0.4 + i) * 16, x = VW / 2 + Math.Sin(t * 0.35 + i * 1.7) * 180;
            dc.PushOpacity(0.13 + 0.03 * Math.Sin(t * 0.8 + i));
            dc.DrawEllipse(FogBrush, null, new Point(x, y), 560, 120);
            dc.Pop();
        }
    }

    private void Rain(DrawingContext dc, double t, int count, double speed, double length, byte alpha, double slant)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
            for (int i = 0; i < count && i < _drops.Length; i++)
            {
                var (x0, y0, v) = _drops[i];
                double y = Wrap(y0 + t * speed * v, VH + 80) - 40;
                double x = Wrap(x0 + y * slant, VW);
                g.BeginFigure(new Point(x, y), false, false);
                g.LineTo(new Point(x + length * slant, y + length), true, false);
            }
        geo.Freeze();
        dc.DrawGeometry(null, FrozenPen(Color.FromArgb(alpha, 170, 200, 255), 2.2), geo);
    }

    private static void Splashes(DrawingContext dc, double t)
    {
        var pen = FrozenPen(Color.FromArgb(80, 170, 200, 255), 2);
        for (int i = 0; i < 12; i++)
        {
            double ph = Wrap(t * 2.5 + i * 0.37, 1), x = (i * 83 + 40) % VW;
            dc.PushOpacity(1 - ph);
            dc.DrawEllipse(null, pen, new Point(x, VH - 12), 20 * ph, 5 * ph);
            dc.Pop();
        }
    }

    private void Storm(DrawingContext dc, double t)
    {
        Cloud(dc, 380, 10, 5.2, 0.10);
        Rain(dc, t, 260, 820, 34, 128, 0.28);

        // Clarão duplo a cada 2,6 s, com um raio diferente a cada vez.
        double cyc = Wrap(t, 2.6);
        double flash = cyc < 0.08 ? 1 : (cyc > 0.16 && cyc < 0.22 ? 0.6 : 0);
        if (flash <= 0) return;
        dc.PushOpacity(0.18 * flash);
        dc.DrawRectangle(FlashBrush, null, new Rect(0, 0, VW, VH));
        dc.Pop();

        var r = new Random((int)(t / 2.6) + 3);
        double x = 560 + r.NextDouble() * 260, y = 0;
        var bolt = new StreamGeometry();
        using (var g = bolt.Open())
        {
            g.BeginFigure(new Point(x, y), false, false);
            while (y < 330) { x += (r.NextDouble() - 0.5) * 70; y += 28 + r.NextDouble() * 28; g.LineTo(new Point(x, y), true, true); }
        }
        bolt.Freeze();
        dc.PushOpacity(flash);
        dc.DrawGeometry(null, BoltPen, bolt);
        dc.Pop();
    }

    private void Snow(DrawingContext dc, double t)
    {
        foreach (var (x0, y0, size, ph) in _flakes)
        {
            double y = Wrap(y0 + t * 30 * (size / 2), VH + 20) - 10, x = x0 + Math.Sin(t + ph) * 24;
            dc.DrawEllipse(FlakeBrush, null, new Point(x, y), size, size);
        }
    }

    private static Geometry MakeCloud()
    {
        Geometry c = new EllipseGeometry(new Point(0, 0), 52, 52);
        c = Geometry.Combine(c, new EllipseGeometry(new Point(60, -28), 64, 64), GeometryCombineMode.Union, null);
        c = Geometry.Combine(c, new EllipseGeometry(new Point(128, 0), 48, 48), GeometryCombineMode.Union, null);
        c = Geometry.Combine(c, new EllipseGeometry(new Point(64, 16), 52, 52), GeometryCombineMode.Union, null);
        c.Freeze();
        return c;
    }

    private static Brush Glow(Color c)
    {
        var b = new RadialGradientBrush(Color.FromArgb(255, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    private static Pen FrozenPen(Color c, double thickness)
    {
        var p = new Pen(new SolidColorBrush(c), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }
}
