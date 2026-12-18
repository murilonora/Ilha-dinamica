using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SpotIsland;

/// Fundo animado do relógio de mesa conforme o clima: sol, estrelas, nuvens, neblina,
/// garoa, chuva, temporal com raios e neve. Desenhado num espaço virtual de 960×540
/// que é esticado para cobrir a tela toda. Tudo bem discreto, atrás da hora.
/// Roda a 30 quadros por segundo, para quando a tela apaga e esmaece ao trocar de clima.
public sealed class WeatherBackdrop : FrameworkElement
{
    private const double VW = 960, VH = 540;
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(1000.0 / 30);
    private const double FadeSeconds = 2.5;

    private readonly record struct Scene(WeatherKind Kind, bool Day, double Intensity);

    private Scene? _scene;
    private Scene? _previous;
    private double _changedAt = double.NegativeInfinity;
    private readonly DateTime _start = DateTime.Now;
    private TimeSpan _lastFrame;
    private bool _running;
    private bool _paused;
    private double? _fixedTime;

    // Partículas fixas (posição inicial, velocidade, fase).
    private readonly (double x, double y, double size, double phase)[] _stars;
    private readonly (double x, double y, double speed)[] _drops;
    private readonly (double x, double y, double size, double phase)[] _flakes;

    // Raios: horários sorteados (5 a 12 s de intervalo), sempre os mesmos para o mesmo tempo.
    private readonly List<double> _strikes = new() { 0.3 };
    private readonly Random _strikeRng = new(11);

    private static readonly Brush CloudLobe = SoftLobe(Color.FromRgb(200, 210, 230));
    private static readonly Brush SunGlow = Glow(Color.FromRgb(255, 190, 90));
    private static readonly Brush MoonGlow = Glow(Color.FromRgb(150, 170, 255));
    private static readonly Brush FogBrush = Glow(Color.FromRgb(200, 205, 215));
    private static readonly Brush RayBrush = Frozen(new SolidColorBrush(Color.FromArgb(13, 255, 210, 130)));
    private static readonly Brush StarBrush = Frozen(new SolidColorBrush(Color.FromRgb(255, 255, 255)));
    private static readonly Brush FlakeBrush = Frozen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)));
    private static readonly Brush FlashBrush = Frozen(new SolidColorBrush(Color.FromRgb(200, 210, 255)));
    private static readonly Pen BoltPen = FrozenPen(Color.FromRgb(230, 235, 255), 3);
    private static readonly Pen ShootingPen = FrozenPen(Color.FromArgb(150, 255, 255, 255), 2);
    private static readonly Pen SplashPen = FrozenPen(Color.FromArgb(80, 170, 200, 255), 2);
    private static readonly Dictionary<byte, Pen> RainPens = new();

    // Nuvem = quatro "bolhas" com borda esfumada (centro x, centro y, raio).
    private static readonly (double x, double y, double r)[] Lobes = { (0, 0, 62), (60, -28, 76), (128, 0, 58), (64, 16, 62) };

    public WeatherBackdrop()
    {
        IsHitTestVisible = false;
        var r = new Random(7);
        _stars = new (double, double, double, double)[110];
        for (int i = 0; i < _stars.Length; i++) _stars[i] = (r.NextDouble() * VW, r.NextDouble() * VH * 0.85, r.NextDouble() * 2.2 + 0.7, r.NextDouble() * 6.28);
        _drops = new (double, double, double)[400];
        for (int i = 0; i < _drops.Length; i++) _drops[i] = (r.NextDouble() * VW, r.NextDouble() * VH, r.NextDouble() * 0.5 + 0.75);
        _flakes = new (double, double, double, double)[180];
        for (int i = 0; i < _flakes.Length; i++) _flakes[i] = (r.NextDouble() * VW, r.NextDouble() * VH, r.NextDouble() * 3 + 2, r.NextDouble() * 6.28);

        Loaded += (_, _) => UpdateRunning();
        Unloaded += (_, _) => Stop();
    }

    /// Com animação desligada, mostra um quadro parado.
    public bool Animate { get; set; } = true;

    /// Pausa enquanto a tela está apagada ou o PC bloqueado.
    public bool Paused
    {
        get => _paused;
        set { _paused = value; UpdateRunning(); }
    }

    /// Troca o clima mostrado, esmaecendo do anterior. null deixa o fundo preto.
    public void SetWeather(WeatherKind? kind, bool isDay, double intensity = 1)
    {
        Scene? next = kind is WeatherKind k ? new Scene(k, isDay, intensity) : null;
        if (next == _scene) return;
        _previous = _scene;
        _scene = next;
        _changedAt = Now;
        UpdateRunning();
        InvalidateVisual();
    }

    /// Só para o teste automático: desenha o quadro de um instante fixo, sem esmaecer.
    internal void DemoFrame(double seconds)
    {
        _fixedTime = seconds;
        _previous = null;
        _changedAt = double.NegativeInfinity;
        Stop();
        InvalidateVisual();
    }

    private double Now => _fixedTime ?? (DateTime.Now - _start).TotalSeconds;

    private void UpdateRunning()
    {
        if ((_scene != null || _previous != null) && Animate && !_paused && _fixedTime == null && IsLoaded) Start(); else Stop();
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

    private void OnFrame(object? sender, EventArgs e)
    {
        // 30 quadros por segundo bastam para chuva e nuvem, e gastam metade.
        var now = e is RenderingEventArgs re ? re.RenderingTime : DateTime.Now - _start;
        if (now - _lastFrame < FrameTime) return;
        _lastFrame = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double t = Animate || _fixedTime != null ? Now : 2.0;

        // Cobre a tela toda mantendo a proporção (pode cortar as bordas).
        double s = Math.Max(ActualWidth / VW, ActualHeight / VH);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.PushTransform(new TranslateTransform((ActualWidth - VW * s) / 2, (ActualHeight - VH * s) / 2));
        dc.PushTransform(new ScaleTransform(s, s));

        double fade = Animate ? Math.Clamp((Now - _changedAt) / FadeSeconds, 0, 1) : 1;
        if (fade < 1 && _previous is Scene old)
        {
            dc.PushOpacity(1 - fade);
            Draw(dc, old, t);
            dc.Pop();
        }
        else _previous = null;
        if (_scene == null && _previous == null) Stop();
        if (_scene is Scene cur)
        {
            dc.PushOpacity(fade);
            Draw(dc, cur, t);
            dc.Pop();
        }

        dc.Pop(); dc.Pop(); dc.Pop();
    }

    private void Draw(DrawingContext dc, Scene sc, double t)
    {
        double k = sc.Intensity;
        switch (sc.Kind)
        {
            case WeatherKind.Clear when sc.Day: Sun(dc, t, 1); break;
            case WeatherKind.Clear: Night(dc, t); break;
            case WeatherKind.PartlyCloudy:
                if (sc.Day) Sun(dc, t, 0.8); else Night(dc, t);
                Cloud(dc, Wrap(t * 22, VW + 380) - 230, 120, 2.0, 0.12);
                Cloud(dc, Wrap(t * 14 + 520, VW + 380) - 230, 70, 1.4, 0.08);
                break;
            case WeatherKind.Cloudy:
                for (int i = 0; i < 6; i++)
                    Cloud(dc, Wrap(t * (9 + i * 4) + i * 230, VW + 440) - 270, 50 + i * 40, 1.6 + (i % 3) * 0.45, 0.06 + i * 0.012);
                break;
            case WeatherKind.Fog: Fog(dc, t); break;
            case WeatherKind.Drizzle:
                Cloud(dc, 560, 30, 3.4, 0.06);
                Rain(dc, t, (int)(110 * k), 220, 12, 90, 0.08);
                break;
            case WeatherKind.Rain:
                Cloud(dc, 460, 10, 4.2, 0.08);
                Rain(dc, t, (int)(260 * k), 560 + 140 * k, 20 + 8 * k, (byte)Math.Min(160, 95 + 20 * k), 0.12 + 0.06 * k);
                Splashes(dc, t, (int)(12 * k));
                break;
            case WeatherKind.Storm: Storm(dc, t, k); break;
            case WeatherKind.Snow: Snow(dc, t, (int)(120 * k)); break;
        }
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

    /// Nuvem com borda esfumada: bolhas com degradê do centro para fora.
    private static void Cloud(DrawingContext dc, double x, double y, double scale, double opacity)
    {
        dc.PushOpacity(opacity * 1.25);
        foreach (var (lx, ly, r) in Lobes)
            dc.DrawEllipse(CloudLobe, null, new Point(x + lx * scale, y + ly * scale), r * scale, r * scale);
        dc.Pop();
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
        if (!RainPens.TryGetValue(alpha, out var pen))
            RainPens[alpha] = pen = FrozenPen(Color.FromArgb(alpha, 170, 200, 255), 2.2);
        dc.DrawGeometry(null, pen, geo);
    }

    private static void Splashes(DrawingContext dc, double t, int count)
    {
        for (int i = 0; i < count; i++)
        {
            double ph = Wrap(t * 2.5 + i * 0.37, 1), x = (i * 83 + 40) % VW;
            dc.PushOpacity(1 - ph);
            dc.DrawEllipse(null, SplashPen, new Point(x, VH - 12), 20 * ph, 5 * ph);
            dc.Pop();
        }
    }

    private void Storm(DrawingContext dc, double t, double k)
    {
        Cloud(dc, 380, 10, 5.0, 0.10);
        Rain(dc, t, (int)(260 * k), 700 + 120 * k, 28 + 6 * k, 128, 0.28);

        // Raio em intervalos irregulares (5 a 12 s), clarão duplo e mais fraco.
        while (_strikes[^1] < t) _strikes.Add(_strikes[^1] + 5 + _strikeRng.NextDouble() * 7);
        int idx = _strikes.FindLastIndex(s => s <= t);
        if (idx < 0) return;
        double since = t - _strikes[idx];
        double flash = since < 0.08 ? 1 : (since > 0.16 && since < 0.22 ? 0.5 : 0);
        if (flash <= 0) return;
        dc.PushOpacity(0.12 * flash);
        dc.DrawRectangle(FlashBrush, null, new Rect(0, 0, VW, VH));
        dc.Pop();

        var r = new Random(idx * 31 + 3);
        double x = 560 + r.NextDouble() * 260, y = 0;
        var bolt = new StreamGeometry();
        using (var g = bolt.Open())
        {
            g.BeginFigure(new Point(x, y), false, false);
            while (y < 330) { x += (r.NextDouble() - 0.5) * 70; y += 28 + r.NextDouble() * 28; g.LineTo(new Point(x, y), true, true); }
        }
        bolt.Freeze();
        dc.PushOpacity(0.85 * flash);
        dc.DrawGeometry(null, BoltPen, bolt);
        dc.Pop();
    }

    private void Snow(DrawingContext dc, double t, int count)
    {
        for (int i = 0; i < count && i < _flakes.Length; i++)
        {
            var (x0, y0, size, ph) = _flakes[i];
            double y = Wrap(y0 + t * 30 * (size / 2), VH + 20) - 10, x = x0 + Math.Sin(t + ph) * 24;
            dc.DrawEllipse(FlakeBrush, null, new Point(x, y), size, size);
        }
    }

    private static Brush SoftLobe(Color c)
    {
        var b = new RadialGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 0),
            new GradientStop(Color.FromArgb(200, c.R, c.G, c.B), 0.5),
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
        });
        b.Freeze();
        return b;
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
