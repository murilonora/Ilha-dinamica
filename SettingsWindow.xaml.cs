using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Interop;

namespace SpotIsland;

/// Janela completa de configurações, aberta por "Mais opções" no painel rápido.
public partial class SettingsWindow : Window
{
    private static readonly int[] Minutes = { 1, 2, 5, 10, 15, 30 };
    private readonly MainWindow _notch;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public SettingsWindow(MainWindow notch)
    {
        _notch = notch;
        InitializeComponent();

        foreach (int m in Minutes)
        {
            var pill = new RadioButton { Content = $"{m} min", GroupName = "minutes", Style = (Style)FindResource("Pill"), Tag = m };
            AutomationProperties.SetName(pill, $"{m} minutos");
            pill.Checked += (_, _) => { if (Settings.StandByMinutes != m) Settings.StandByMinutes = m; };
            MinutePills.Children.Add(pill);
        }

        VersionText.Text = $"SpotIsland {AppVersion}";
        Load();
        ShowSong();
        _notch.NowPlayingChanged += ShowSong;
        Settings.Changed += OnSettingsChanged;
        Closed += (_, _) => { _notch.NowPlayingChanged -= ShowSong; Settings.Changed -= OnSettingsChanged; };

        // Barra de título escura, combinando com a janela.
        SourceInitialized += (_, _) =>
        {
            int on = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        };
    }

    public static string AppVersion =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

    private void OnSettingsChanged() => Dispatcher.BeginInvoke(Load);

    private void Load()
    {
        SlimSwitch.IsChecked = Settings.SlimWhenClosed;
        SpotifySwitch.IsChecked = Settings.OnlySpotify;
        HideSwitch.IsChecked = Settings.HideWhenIdle;
        StandBySwitch.IsChecked = Settings.StandByEnabled;
        MinutesRow.IsEnabled = Settings.StandByEnabled;
        MinutesRow.Opacity = Settings.StandByEnabled ? 1 : 0.4;
        foreach (RadioButton p in MinutePills.Children) p.IsChecked = (int)p.Tag == Settings.StandByMinutes;
        WeatherSwitch.IsChecked = Settings.WeatherAnimated;
        CityText.Text = Settings.WeatherCity is string c ? c : "Automática, pela localização do PC";
        DeviceSwitch.IsChecked = Settings.DeviceCardEnabled;
        AutostartSwitch.IsChecked = App.AutostartEnabled;
    }

    private void ShowSong()
    {
        var s = _notch.CurrentSnapshot;
        NowPlaying.Text = s == null ? "Nada tocando agora"
            : $"Tocando agora: {s.Title} · {(s.IsSpotify ? "Spotify" : s.Artist)}";
    }

    private void Slim_Click(object sender, RoutedEventArgs e) => Settings.SlimWhenClosed = SlimSwitch.IsChecked == true;
    private void Spotify_Click(object sender, RoutedEventArgs e) => Settings.OnlySpotify = SpotifySwitch.IsChecked == true;
    private void Hide_Click(object sender, RoutedEventArgs e) => Settings.HideWhenIdle = HideSwitch.IsChecked == true;
    private void StandBy_Click(object sender, RoutedEventArgs e) => Settings.StandByEnabled = StandBySwitch.IsChecked == true;
    private void Weather_Click(object sender, RoutedEventArgs e) => Settings.WeatherAnimated = WeatherSwitch.IsChecked == true;
    private void Device_Click(object sender, RoutedEventArgs e) => Settings.DeviceCardEnabled = DeviceSwitch.IsChecked == true;
    private void Autostart_Click(object sender, RoutedEventArgs e) => App.AutostartEnabled = AutostartSwitch.IsChecked == true;

    private void City_Click(object sender, RoutedEventArgs e) => new CityDialog(this).ShowDialog();

    private void ShowClock_Click(object sender, RoutedEventArgs e) => App.Instance?.ShowStandBy();

    private void Releases_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/murilonora/Ilha-dinamica/releases") { UseShellExecute = true }); }
        catch { }
    }
}
