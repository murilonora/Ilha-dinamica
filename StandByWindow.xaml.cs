using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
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
    private DateTime _weatherAt = DateTime.MinValue;
    private IntPtr _displayWatch;
    private bool _displayOff, _locked;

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

            // Não anima com o monitor apagado nem com o PC bloqueado.
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                _displayWatch = NativeHelpers.WatchDisplayState(hwnd);
                HwndSource.FromHwnd(hwnd)?.AddHook(PowerHook);
            };
            SystemEvents.SessionSwitch += OnSessionSwitch;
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
            Backdrop.Animate = !reduced;
            var fadeIn = new DoubleAnimation(1, TimeSpan.FromMilliseconds(reduced ? 150 : 700)) { EasingFunction = new CubicEase() };
            BeginAnimation(OpacityProperty, fadeIn);
            if (!_demo) Activate();
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            Backdrop.SetWeather(null, true);
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            if (_displayWatch != IntPtr.Zero) NativeHelpers.UnregisterPowerSettingNotification(_displayWatch);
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
            if (DateTime.Now - _weatherAt > TimeSpan.FromMinutes(20)) _ = LoadWeatherAsync();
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

    private async System.Threading.Tasks.Task LoadWeatherAsync()
    {
        _weatherAt = DateTime.Now;
        var w = await WeatherService.GetAsync();
        if (w == null) { WeatherRow.Visibility = Visibility.Collapsed; Backdrop.SetWeather(null, true); return; }
        if (Settings.WeatherAnimated || _demo) ShowBackdrop(w.Kind, w.IsDay, w.Intensity); else Backdrop.SetWeather(null, true);
        WeatherIcon.Data = WeatherGlyph(w.Kind, w.IsDay);
        WeatherTemp.Text = $"{Math.Round(w.Temperature):0}°";
        WeatherText.Text = w.Description;
        WeatherRange.Text = $"máx. {Math.Round(w.Max):0}°  mín. {Math.Round(w.Min):0}°";
        if (WeatherRow.Visibility != Visibility.Visible)
        {
            WeatherRow.Opacity = 0;
            WeatherRow.Visibility = Visibility.Visible;
            WeatherRow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(500)));
        }
    }

    private IntPtr PowerHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeHelpers.WM_POWERBROADCAST && NativeHelpers.DisplayOff(wParam, lParam) is bool off)
        {
            _displayOff = off;
            Backdrop.Paused = _displayOff || _locked;
        }
        return IntPtr.Zero;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect)
            _locked = true;
        else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            _locked = false;
        else return;
        Dispatcher.BeginInvoke(() => Backdrop.Paused = _displayOff || _locked);
    }

    private void ShowBackdrop(WeatherKind kind, bool day, double intensity)
    {
        Backdrop.SetWeather(kind, day, intensity);
        if (Backdrop.Opacity < 1)
            Backdrop.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(1200)) { EasingFunction = new CubicEase() });
    }

    /// Só para o teste automático: mostra um clima e congela a animação num instante.
    internal void DemoWeather(WeatherKind kind, bool day, string description, double seconds, double intensity = 1)
    {
        WeatherIcon.Data = WeatherGlyph(kind, day);
        WeatherText.Text = description;
        WeatherRow.Visibility = Visibility.Visible;
        WeatherRow.BeginAnimation(OpacityProperty, null);
        WeatherRow.Opacity = 1;
        Backdrop.BeginAnimation(OpacityProperty, null);
        Backdrop.Opacity = 1;
        Backdrop.SetWeather(kind, day, intensity);
        Backdrop.DemoFrame(seconds);
    }

    // Ícones em traço, grade 24×24.
    private const string Cloud = "M7,18 H17 A4,4 0 0 0 17.5,10 A5.5,5.5 0 0 0 7,9.5 A4.3,4.3 0 0 0 7,18 Z";
    private const string HighCloud = "M7,14 H17 A4,4 0 0 0 17.5,6 A5.5,5.5 0 0 0 7,5.5 A4.3,4.3 0 0 0 7,14 Z";

    private static Geometry WeatherGlyph(WeatherKind kind, bool day) => Geometry.Parse(kind switch
    {
        WeatherKind.Clear when day =>
            "M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12 Z M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 " +
            "M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9",
        WeatherKind.Clear => "M20,14.5 A8,8 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z",
        WeatherKind.PartlyCloudy =>
            "M9,2.5 V4 M3,8.5 H4.5 M4.8,4.3 L5.8,5.3 M13.2,4.3 L12.2,5.3 M5.8,11 A3.5,3.5 0 0 1 12.4,7.2 " +
            "M8,20 H17.5 A3.5,3.5 0 0 0 17.8,13 A5,5 0 0 0 8.3,12.4 A3.8,3.8 0 0 0 8,20 Z",
        WeatherKind.Fog => "M4,8 H20 M4,12 H20 M6,16 H18 M8,20 H16",
        WeatherKind.Drizzle => HighCloud + " M9.5,17.5 L9,19 M14.5,17.5 L14,19",
        WeatherKind.Rain => HighCloud + " M8.5,17 L7.5,20 M12.5,17 L11.5,20 M16.5,17 L15.5,20",
        WeatherKind.Snow => HighCloud + " M8.5,18 L8.5,18.01 M12,20 L12,20.01 M15.5,18 L15.5,18.01",
        WeatherKind.Storm => HighCloud + " M12.5,15 L10.5,18.5 H13.5 L11.5,22",
        _ => Cloud,
    });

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
