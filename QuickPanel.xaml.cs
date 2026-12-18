using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SpotIsland;

/// Painel rápido que sobe do ícone da bandeja: a música tocando e blocos de liga/desliga.
public partial class QuickPanel : Window
{
    private const string PlayIcon = "M8,5 L19,12 L8,19 Z";
    private const string PauseIcon = "M7,5 H10 V19 H7 Z M14,5 H17 V19 H14 Z";

    private readonly MainWindow _notch;
    private readonly bool _demo;
    private bool _closing;

    public QuickPanel(MainWindow notch, bool demo = false)
    {
        _notch = notch;
        _demo = demo;
        InitializeComponent();
        Load();
        ShowSong();
        _notch.NowPlayingChanged += ShowSong;
        Settings.Changed += OnSettingsChanged;
        Closed += (_, _) => { _notch.NowPlayingChanged -= ShowSong; Settings.Changed -= OnSettingsChanged; };

        Loaded += (_, _) =>
        {
            PlaceNearTray();
            bool reduced = !SystemParameters.ClientAreaAnimation && !MainWindow.ForceFullMotion;
            var dur = TimeSpan.FromMilliseconds(reduced ? 1 : 180);
            Root.Opacity = 0;
            Slide.Y = reduced ? 0 : 14;
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(1, dur));
            Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            if (!_demo) Activate();
        };
        if (!demo)
        {
            Deactivated += (_, _) => FadeOut();
            PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) FadeOut(); };
        }
    }

    private void OnSettingsChanged() => Dispatcher.BeginInvoke(Load);

    /// Lê as preferências e acerta os blocos.
    private void Load()
    {
        Set(SlimTile, SlimSub, Settings.SlimWhenClosed);
        Set(SpotifyTile, SpotifySub, Settings.OnlySpotify);
        Set(DeviceTile, DeviceSub, Settings.DeviceCardEnabled);
        Set(HideTile, HideSub, Settings.HideWhenIdle);
        ClockTile.IsChecked = Settings.StandByEnabled;
        ClockSub.Text = Settings.StandByEnabled ? $"Após {Settings.StandByMinutes} min" : "Desligado";
        WeatherTile.IsChecked = Settings.WeatherAnimated;
        WeatherSub.Text = Settings.WeatherAnimated ? (Settings.WeatherCity?.Split(',')[0] ?? "Cidade automática") : "Desligado";
    }

    private static void Set(System.Windows.Controls.Primitives.ToggleButton tile, System.Windows.Controls.TextBlock sub, bool on)
    {
        tile.IsChecked = on;
        sub.Text = on ? "Ligado" : "Desligado";
    }

    private void ShowSong()
    {
        var s = _notch.CurrentSnapshot;
        if (s == null)
        {
            SongTitle.Text = "Nada tocando";
            SongArtist.Text = "Abra o Spotify e dê o play";
            Art.Source = null;
            Controls.Visibility = Visibility.Collapsed;
            return;
        }
        SongTitle.Text = s.Title;
        SongArtist.Text = s.IsSpotify ? $"{s.Artist} · Spotify" : s.Artist;
        Art.Source = _notch.CurrentArt;
        Controls.Visibility = Visibility.Visible;
        PlayGlyph.Data = Geometry.Parse(s.IsPlaying ? PauseIcon : PlayIcon);
    }

    /// Fica acima da bandeja, no canto da barra de tarefas.
    private void PlaceNearTray()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth;
        Top = area.Top > 0 ? area.Top : area.Bottom - ActualHeight; // barra de tarefas em cima ou embaixo
    }

    private void FadeOut()
    {
        if (_closing) return;
        _closing = true;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        fade.Completed += (_, _) => Close();
        Root.BeginAnimation(OpacityProperty, fade);
    }

    private void Slim_Click(object sender, RoutedEventArgs e) => Settings.SlimWhenClosed = SlimTile.IsChecked == true;
    private void Spotify_Click(object sender, RoutedEventArgs e) => Settings.OnlySpotify = SpotifyTile.IsChecked == true;
    private void Clock_Click(object sender, RoutedEventArgs e) => Settings.StandByEnabled = ClockTile.IsChecked == true;
    private void Weather_Click(object sender, RoutedEventArgs e) => Settings.WeatherAnimated = WeatherTile.IsChecked == true;
    private void Device_Click(object sender, RoutedEventArgs e) => Settings.DeviceCardEnabled = DeviceTile.IsChecked == true;
    private void Hide_Click(object sender, RoutedEventArgs e) => Settings.HideWhenIdle = HideTile.IsChecked == true;

    private void ShowClock_Click(object sender, RoutedEventArgs e)
    {
        ShowClockTile.IsChecked = false;
        FadeOut();
        App.Instance?.ShowStandBy();
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        FadeOut();
        App.Instance?.OpenSettings();
    }

    private void Quit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_notch.CurrentSnapshot is { } s) PlayGlyph.Data = Geometry.Parse(s.IsPlaying ? PlayIcon : PauseIcon);
        await _notch.TogglePlayPauseAsync();
    }

    private async void Next_Click(object sender, RoutedEventArgs e) => await _notch.NextAsync();
    private async void Prev_Click(object sender, RoutedEventArgs e) => await _notch.PreviousAsync();
}
