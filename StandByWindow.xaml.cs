using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SpotIsland;

/// Relógio de mesa em tela cheia (estilo StandBy). Some com qualquer movimento do mouse ou tecla.
public partial class StandByWindow : Window
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly MainWindow _notch;
    private readonly bool _demo;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Random _rng = new();
    private Point? _firstMouse;
    private TimeSpan _lastIdle;
    private DateTime _shownAt;
    private int _lastMinute = -1;
    private bool _closing;

    public StandByWindow(MainWindow notch, bool demo = false)
    {
        _notch = notch;
        _demo = demo;
        InitializeComponent();

        if (!demo)
        {
            // Cobre o monitor principal inteiro, inclusive a barra de tarefas.
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            PreviewMouseMove += OnMouseMove;
            PreviewMouseDown += (_, _) => Dismiss();
            PreviewKeyDown += (_, _) => Dismiss();
        }

        // Respiro de 7% em cada lado, em qualquer tamanho de tela.
        SizeChanged += (_, e) => Scaler.Margin = new Thickness(e.NewSize.Width * 0.07, 0, e.NewSize.Width * 0.07, 0);
        _notch.NowPlayingChanged += Refresh;
        _clock.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            _shownAt = DateTime.Now;
            _lastIdle = NativeHelpers.IdleTime();
            Refresh();
            Tick();
            _clock.Start();
            bool reduced = !SystemParameters.ClientAreaAnimation && !MainWindow.ForceFullMotion;
            var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(reduced ? 150 : 700)) { EasingFunction = new CubicEase() };
            BeginAnimation(OpacityProperty, fadeIn);
            if (!_demo) Activate();
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            _notch.NowPlayingChanged -= Refresh;
        };
    }

    /// Atualiza a cor e o cartão da música conforme o que está tocando.
    private void Refresh()
    {
        var snap = _notch.CurrentSnapshot;
        bool music = snap != null;
        MusicCard.Visibility = music ? Visibility.Visible : Visibility.Collapsed;

        Color top, bottom, date;
        if (music)
        {
            TitleText.Text = snap!.Title;
            ArtistText.Text = snap.Artist;
            ArtImage.Source = _notch.CurrentArt;
            var accent = _notch.CurrentAccent;
            top = Lighten(accent, 0.35);
            bottom = accent;
            date = accent;
        }
        else
        {
            top = Colors.White;
            bottom = Color.FromRgb(0xCF, 0xCF, 0xCF);
            date = Color.FromRgb(0x9A, 0x9A, 0x9A);
        }

        var dur = TimeSpan.FromMilliseconds(800);
        ClockTop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(top, dur));
        ClockBottom.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(bottom, dur));
        DateBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(date, dur));
        TrackBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(bottom, dur));
        UpdateProgress();
    }

    private void Tick()
    {
        var now = DateTime.Now;
        if (now.Minute != _lastMinute)
        {
            bool first = _lastMinute < 0;
            _lastMinute = now.Minute;
            ClockText.Text = now.ToString("HH:mm", PtBr);
            var day = now.ToString("dddd", PtBr).Replace("-feira", "");
            DateText.Text = char.ToUpper(day[0], PtBr) + day[1..] + ", " + now.ToString("d 'de' MMMM", PtBr);
            if (!first) MoveSlightly();
        }
        UpdateProgress();

        // Qualquer tecla ou mouse em qualquer lugar (mesmo sem foco nesta janela) fecha o relógio.
        if (!_demo)
        {
            var idle = NativeHelpers.IdleTime();
            if (idle < _lastIdle && DateTime.Now - _shownAt > TimeSpan.FromSeconds(1.5)) Dismiss();
            _lastIdle = idle;
        }
    }

    private void UpdateProgress()
    {
        var snap = _notch.CurrentSnapshot;
        if (snap == null || snap.Duration.TotalSeconds <= 0) { TrackFill.Width = 0; return; }
        double frac = Math.Clamp(snap.CurrentPosition.TotalSeconds / snap.Duration.TotalSeconds, 0, 1);
        TrackFill.Width = Track.ActualWidth * frac;
    }

    /// A cada minuto, desloca tudo alguns pixels para não marcar a tela.
    private void MoveSlightly()
    {
        var dur = TimeSpan.FromSeconds(3);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        Drift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_rng.Next(-18, 19), dur) { EasingFunction = ease });
        Drift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_rng.Next(-12, 13), dur) { EasingFunction = ease });
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_firstMouse == null) { _firstMouse = p; return; }
        if ((p - _firstMouse.Value).Length > 8) Dismiss();
    }

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * amount),
        (byte)(c.G + (255 - c.G) * amount),
        (byte)(c.B + (255 - c.B) * amount));
}
