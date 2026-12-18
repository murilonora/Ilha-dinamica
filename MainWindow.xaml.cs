using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SpotIsland;

public partial class MainWindow : Window
{
    private enum NotchState { Hidden, Idle, Slim, Closed, Peek, Device, Open }

    // Largura das "orelhas" (curvas invertidas) de cada lado do notch.
    private const double Ear = 10;

    // Tamanhos totais (incluindo as orelhas) de cada estado.
    private static Size SizeFor(NotchState s) => s switch
    {
        NotchState.Hidden => new Size(160, 0),
        NotchState.Idle => Settings.SlimWhenClosed ? new Size(180, 6) : new Size(220, 28),
        NotchState.Slim => new Size(220, 6),
        NotchState.Closed => new Size(260, 32),
        NotchState.Peek => new Size(360, 72),
        NotchState.Device => new Size(360, 72),
        _ => new Size(420, 172),
    };

    private static readonly Geometry PlayGeometry = Geometry.Parse("M7,4 L20,12 L7,20 Z");
    private static readonly Geometry PauseGeometry = Geometry.Parse("M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z");
    private static readonly Color SpotifyGreen = Color.FromRgb(0x1E, 0xD7, 0x60);

    private readonly MediaService _media = new();
    private readonly BluetoothAudioWatcher _bluetooth = new();
    private readonly DispatcherTimer _deviceTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private string? _deviceId;
    private bool _showingDevice, _standBy;
    private Color _accentTarget = Color.FromRgb(0x1E, 0xD7, 0x60);
    private ImageSource? _art;

    /// O que está tocando agora, a capa e a cor de destaque (usados pelo relógio de mesa).
    public MediaSnapshot? CurrentSnapshot => _snap;
    public ImageSource? CurrentArt => _hasArt ? _art : null;
    public Color CurrentAccent => _accentTarget;
    public event Action? NowPlayingChanged;

    /// Controles da música para o painel rápido.
    public System.Threading.Tasks.Task TogglePlayPauseAsync() => _media.TogglePlayPauseAsync();
    public System.Threading.Tasks.Task NextAsync() => _media.NextAsync();
    public System.Threading.Tasks.Task PreviousAsync() => _media.PreviousAsync();
    private readonly SolidColorBrush _accent = new(SpotifyGreen);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _leaveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _peekTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _hoverIntent = new() { Interval = TimeSpan.FromMilliseconds(140) };
    private readonly DispatcherTimer _volumeTimer = new() { Interval = TimeSpan.FromSeconds(1.4) };
    private bool _showingVolume;
    private readonly List<ScaleTransform> _bars = new();
    private readonly Random _rng = new();

    private MediaSnapshot? _snap;
    private string? _trackKey;
    private bool _hasArt, _hover, _peeking, _barsPlaying, _fullscreen;
    private NotchState _state = NotchState.Hidden;
    private int _tickCount;

    private readonly bool _demo;

    public MainWindow(bool demo = false)
    {
        _demo = demo;
        InitializeComponent();
        Resources["Accent"] = _accent;

        BuildBars(Bars, 14, 3);

        Island.Width = SizeFor(NotchState.Hidden).Width;
        Island.Height = 0;

        _leaveTimer.Tick += (_, _) => { _leaveTimer.Stop(); _hover = false; UpdateState(); };
        _peekTimer.Tick += (_, _) => { _peekTimer.Stop(); _peeking = false; UpdateState(); };
        _tick.Tick += (_, _) => OnTick();
        _hoverIntent.Tick += (_, _) =>
        {
            _hoverIntent.Stop();
            if (Island.IsMouseOver) { _hover = true; UpdateState(); }
        };
        _volumeTimer.Tick += (_, _) => { _volumeTimer.Stop(); ShowVolumeRow(false); };
        _deviceTimer.Tick += (_, _) => { _deviceTimer.Stop(); _showingDevice = false; UpdateState(); };
        _bluetooth.Connected += d => Dispatcher.InvokeAsync(() => ShowDevice(d));
        _bluetooth.BatteryRead += (id, level) => Dispatcher.InvokeAsync(() => { if (id == _deviceId) SetBattery(level); });
        Settings.Changed += () => Dispatcher.Invoke(() =>
        {
            _ = _media.PollAsync();
            UpdateState(force: true); // reaplica o tamanho mesmo que o estado não mude
        });

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionWindow();
        if (_demo) { _tick.Start(); return; }
        SystemParameters.StaticPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.WorkArea)) PositionWindow();
        };
        // Monitor trocado, resolução ou zoom de tela alterados.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.InvokeAsync(PositionWindow);
        DpiChanged += (_, _) => PositionWindow();
        MakeToolWindow();

        _media.Changed += snap => Dispatcher.InvokeAsync(() => Apply(snap));
        _bluetooth.Start();
        try { await _media.InitAsync(); }
        catch (Exception ex) { MessageBox.Show("Não consegui acessar os controles de mídia do Windows:\n" + ex.Message, "SpotIsland"); }
        UpdateState();
        _tick.Start();
    }

    private void PositionWindow()
    {
        var screen = SystemParameters.PrimaryScreenWidth;
        Left = (screen - Width) / 2;
        Top = 0;
    }

    // ------------------------------------------------------------ dados

    private void Apply(MediaSnapshot? snap)
    {
        _snap = snap;
        if (snap == null) { SetBarsPlaying(false); UpdateState(); NowPlayingChanged?.Invoke(); return; }

        string key = snap.Title + "\u0001" + snap.Artist;
        if (key != _trackKey)
        {
            bool first = _trackKey == null;
            _trackKey = key;
            _hasArt = false;
            TitleText.Text = PeekTitle.Text = snap.Title;
            ArtistText.Text = PeekArtist.Text = snap.Artist;
            if (!first) { _peeking = true; _peekTimer.Stop(); _peekTimer.Start(); }
        }

        if (!_hasArt && snap.Thumbnail != null)
        {
            var art = LoadImage(snap.Thumbnail);
            if (art != null)
            {
                _hasArt = true;
                ArtBrush.ImageSource = _art = art;
                AnimateAccent(_accentTarget = ColorExtractor.Accent(art) ?? SpotifyGreen);
                if (!ReducedMotion) Pop(Art);
            }
        }

        SetPlayIcon(snap.IsPlaying);
        Art.Cursor = snap.IsSpotify ? Cursors.Hand : null;
        Art.ToolTip = snap.IsSpotify ? "Abrir o Spotify" : null;
        SetBarsPlaying(snap.IsPlaying);
        UpdateProgress();
        UpdateState();
        NowPlayingChanged?.Invoke();
    }

    private void OnTick()
    {
        _tickCount++;
        // O Spotify nem sempre avisa mudanças na linha do tempo; reconsulta a cada ~1s.
        if (!_demo && _tickCount % 4 == 0) _ = _media.PollAsync();
        if (!_demo && _tickCount % 2 == 0)
        {
            bool fs = NativeHelpers.IsForegroundFullscreen(new WindowInteropHelper(this).Handle);
            if (fs != _fullscreen) { _fullscreen = fs; UpdateState(); }
        }
        if (_state is NotchState.Open or NotchState.Slim) UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (_snap == null) return;
        var pos = _snap.CurrentPosition;
        var dur = _snap.Duration;
        double frac = dur.TotalSeconds > 0 ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1) : 0;
        TrackFill.Width = Track.ActualWidth * frac;
        SlimLine.Width = Math.Max(0, Body.ActualWidth - 16) * frac;
        ElapsedText.Text = Format(pos);
        RemainingText.Text = "-" + Format(dur - pos);
    }

    private static string Format(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    // ------------------------------------------------------------ estados

    private NotchState ComputeState()
    {
        if (_fullscreen || _standBy) return NotchState.Hidden;
        if (_showingDevice && !_hover) return NotchState.Device;
        if (_snap == null) return Settings.HideWhenIdle ? NotchState.Hidden : NotchState.Idle;
        if (_hover) return NotchState.Open;
        if (_peeking) return NotchState.Peek;
        return Settings.SlimWhenClosed ? NotchState.Slim : NotchState.Closed;
    }

    /// Posição da capa (esquerda, topo, lado) e do equalizador (direita, topo, escala)
    /// em cada estado, em coordenadas do corpo do notch. Margens iguais em volta da capa
    /// (live-activities.md › Creating Live Activity layouts: margens concêntricas).
    private static (Thickness art, double artSize, Thickness bars, double barsScale) LayoutFor(NotchState s) => s switch
    {
        NotchState.Peek => (new Thickness(12, 12, 0, 0), 48, new Thickness(0, 29, 16, 0), 1.15),
        NotchState.Open => (new Thickness(16, 16, 0, 0), 62, new Thickness(0, 40, 16, 0), 1.3),
        _ => (new Thickness(6, 6, 0, 0), 20, new Thickness(0, 9, 10, 0), 1.0),
    };

    /// Windows: Configurações › Acessibilidade › Efeitos visuais › Efeitos de animação.
    private static bool ReducedMotion => !ForceFullMotion && !SystemParameters.ClientAreaAnimation;

    /// Só para o modo de demonstração: ignora a opção de animação do Windows.
    internal static bool ForceFullMotion { get; set; }

    internal string DemoDiagnostics() =>
        $"ClientAreaAnimation={SystemParameters.ClientAreaAnimation}; BarsPlaying={_barsPlaying}; " +
        $"Bars=[{string.Join(", ", _bars.ConvertAll(b => b.ScaleY.ToString("0.00", CultureInfo.InvariantCulture)))}]; " +
        $"Island={Island.ActualWidth:0}x{Island.ActualHeight:0}";

    private void UpdateState() => UpdateState(force: false);

    private void UpdateState(bool force)
    {
        var next = ComputeState();
        if (next == _state && !force) return;
        var prev = _state;
        _state = next;

        var size = SizeFor(next);
        bool growing = size.Height > SizeFor(prev).Height;

        // Abrir: mola curta, com pouco quique (passar o mouse é frequente; motion.md › Providing feedback).
        // Fechar: desaceleração suave. Com "Efeitos de animação" desligado, só transições curtas.
        IEasingFunction ease;
        TimeSpan dur;
        if (ReducedMotion) { ease = new CubicEase { EasingMode = EasingMode.EaseOut }; dur = TimeSpan.FromMilliseconds(160); }
        else if (growing) { ease = new ElasticEase { Oscillations = 1, Springiness = 10, EasingMode = EasingMode.EaseOut }; dur = TimeSpan.FromMilliseconds(500); }
        else { ease = new CubicEase { EasingMode = EasingMode.EaseOut }; dur = TimeSpan.FromMilliseconds(300); }

        Island.BeginAnimation(WidthProperty, new DoubleAnimation(size.Width, dur) { EasingFunction = ease });
        Island.BeginAnimation(HeightProperty, new DoubleAnimation(size.Height, dur) { EasingFunction = ease });
        Island.IsHitTestVisible = next != NotchState.Hidden;

        // Capa e equalizador não somem: andam até o novo lugar (live-activities.md › Animate layout changes).
        var (artMargin, artSize, barsMargin, barsScale) = LayoutFor(next);
        Art.BeginAnimation(MarginProperty, new ThicknessAnimation(artMargin, dur) { EasingFunction = ease });
        Art.BeginAnimation(WidthProperty, new DoubleAnimation(artSize, dur) { EasingFunction = ease });
        Art.BeginAnimation(HeightProperty, new DoubleAnimation(artSize, dur) { EasingFunction = ease });
        Bars.BeginAnimation(MarginProperty, new ThicknessAnimation(barsMargin, dur) { EasingFunction = ease });
        BarsScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(barsScale, dur) { EasingFunction = ease });
        BarsScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(barsScale, dur) { EasingFunction = ease });

        bool hasMedia = next is NotchState.Closed or NotchState.Peek or NotchState.Open;
        var fadeDur = TimeSpan.FromMilliseconds(ReducedMotion ? 120 : 200);
        Art.BeginAnimation(OpacityProperty, new DoubleAnimation(hasMedia ? 1 : 0, fadeDur));
        Bars.BeginAnimation(OpacityProperty, new DoubleAnimation(hasMedia ? 1 : 0, fadeDur));

        // Fino, a sombra borra as abas logo abaixo: some.
        Glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(size.Height < 10 ? 0 : 0.35, fadeDur));
        // Ao sair do fino a linha some na hora; ao voltar, aparece só depois que o notch encolheu.
        SlimLine.BeginAnimation(OpacityProperty, next == NotchState.Slim
            ? new DoubleAnimation(1, fadeDur) { BeginTime = dur }
            : new DoubleAnimation(0, TimeSpan.FromMilliseconds(60)));
        if (next is NotchState.Open or NotchState.Slim) UpdateProgress();
        if (next != NotchState.Open && _showingVolume) { _volumeTimer.Stop(); ShowVolumeRow(false); }

        ShowContent(Peek, next == NotchState.Peek);
        ShowContent(DeviceCard, next == NotchState.Device);
        ShowContent(Expanded, next == NotchState.Open);
    }

    /// Texto e controles aparecem depois que o notch cresceu; somem rápido antes de encolher.
    private void ShowContent(FrameworkElement el, bool show)
    {
        if (show)
        {
            el.Visibility = Visibility.Visible;
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220))
            {
                BeginTime = TimeSpan.FromMilliseconds(ReducedMotion ? 0 : 140),
                EasingFunction = new QuadraticEase()
            });
        }
        else if (el.Visibility == Visibility.Visible)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(100));
            fade.Completed += (_, _) =>
            {
                bool stillHidden = (el == Peek && _state != NotchState.Peek) || (el == Expanded && _state != NotchState.Open)
                    || (el == DeviceCard && _state != NotchState.Device);
                if (stillHidden) el.Visibility = Visibility.Collapsed;
            };
            el.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void Island_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Shape.Data = BuildNotch(Island.ActualWidth, Island.ActualHeight, closed: true);
        KeyLine.Data = BuildNotch(Island.ActualWidth, Island.ActualHeight, closed: false);
    }

    /// Reto em cima, cantos de baixo arredondados e curvas invertidas onde encosta no topo da tela.
    /// closed=false gera só o contorno lateral e inferior (sem a borda de cima, que encosta na tela).
    private static Geometry? BuildNotch(double w, double h, bool closed)
    {
        if (h < 0.5 || w < 2 * Ear + 2) return null;
        double r = Math.Min(Math.Min(h * 0.4, 22), (w - 2 * Ear) / 2);
        double ear = Math.Min(Ear, h);
        var c = CultureInfo.InvariantCulture;
        string d = string.Format(c,
            "M{0},0 A{2},{2} 0 0 0 {1},{2} L{1},{3} A{4},{4} 0 0 1 {5},{6} L{7},{6} A{4},{4} 0 0 1 {8},{3} L{8},{2} A{2},{2} 0 0 0 0,0",
            w, w - ear, ear, h - r, r, w - ear - r, h, ear + r, ear);
        d = closed ? "M0,0 L" + d.Substring(1) + " Z" : d;
        var g = Geometry.Parse(d);
        g.Freeze();
        return g;
    }

    private void AnimateAccent(Color c)
    {
        var dur = TimeSpan.FromMilliseconds(700);
        _accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, dur));
        Glow.BeginAnimation(DropShadowEffect.ColorProperty,
            new ColorAnimation(Color.FromRgb((byte)(c.R / 4), (byte)(c.G / 4), (byte)(c.B / 4)), dur));
    }

    private static void Pop(FrameworkElement el)
    {
        var st = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = st;
        var a = new DoubleAnimation(0.5, 1, TimeSpan.FromMilliseconds(550))
        { EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 5 } };
        st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }

    // ------------------------------------------------------------ equalizador

    private void BuildBars(Panel host, double height, double barWidth)
    {
        for (int i = 0; i < 4; i++)
        {
            var st = new ScaleTransform(1, 0.22);
            var bar = new Rectangle
            {
                Width = barWidth,
                Height = height,
                RadiusX = barWidth / 2,
                RadiusY = barWidth / 2,
                Margin = new Thickness(1.1, 0, 1.1, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = st
            };
            bar.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
            host.Children.Add(bar);
            _bars.Add(st);
        }
    }

    private void SetBarsPlaying(bool playing)
    {
        if (playing == _barsPlaying) return;
        _barsPlaying = playing;
        foreach (var st in _bars)
        {
            if (playing && ReducedMotion)
            {
                st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4 + _rng.NextDouble() * 0.5, TimeSpan.FromMilliseconds(150)));
            }
            else if (playing)
            {
                var anim = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
                double t = 0;
                for (int k = 0; k < 6; k++)
                {
                    t += 0.16 + _rng.NextDouble() * 0.22;
                    anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.25 + _rng.NextDouble() * 0.75,
                        KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), new SineEase()));
                }
                st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            }
            else
            {
                st.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(0.22, TimeSpan.FromMilliseconds(260)) { EasingFunction = new QuadraticEase() });
            }
        }
    }

    // ------------------------------------------------------------ eventos

    private void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _leaveTimer.Stop();
        if (_snap == null) return;
        // Fino, o notch fica no caminho das abas: espera um instante para não abrir por acidente.
        if (_state == NotchState.Slim) { _hoverIntent.Stop(); _hoverIntent.Start(); return; }
        _hover = true;
        UpdateState();
    }

    private void Island_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_state != NotchState.Open) return;
        var level = SystemVolume.Change(e.Delta > 0 ? 0.04f : -0.04f);
        if (level == null) return;
        SystemVolume.Get(out bool muted);
        UpdateVolumeRow(level.Value, muted);
        ShowVolumeRow(true);
        _volumeTimer.Stop();
        _volumeTimer.Start();
        e.Handled = true;
    }

    private void UpdateVolumeRow(float level, bool muted)
    {
        // Proporção em colunas: funciona mesmo com a linha ainda escondida (sem largura medida).
        VolumeOn.Width = new GridLength(level, GridUnitType.Star);
        VolumeOff.Width = new GridLength(1 - level, GridUnitType.Star);
        VolumeFill.Visibility = level > 0.005 ? Visibility.Visible : Visibility.Hidden;
        VolumeText.Text = muted ? "Mudo" : $"{Math.Round(level * 100)}";
        VolumeWaves.Opacity = muted || level == 0 ? 0.25 : level < 0.5 ? 0.6 : 1;
    }

    private void ShowVolumeRow(bool show)
    {
        if (show == _showingVolume) return;
        _showingVolume = show;
        var dur = TimeSpan.FromMilliseconds(140);
        var a = show ? VolumeRow : ProgressRow;
        var b = show ? ProgressRow : VolumeRow;
        a.Visibility = Visibility.Visible;
        a.BeginAnimation(OpacityProperty, new DoubleAnimation(1, dur));
        var fade = new DoubleAnimation(0, dur);
        fade.Completed += (_, _) => { if (b.Opacity == 0 && (b == VolumeRow) != _showingVolume) b.Visibility = Visibility.Collapsed; };
        b.BeginAnimation(OpacityProperty, fade);
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverIntent.Stop();
        _leaveTimer.Start();
    }

    private void Track_MouseEnter(object sender, MouseEventArgs e) { TrackBg.Height = TrackFill.Height = 6; }
    private void Track_MouseLeave(object sender, MouseEventArgs e) { TrackBg.Height = TrackFill.Height = 4; }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_snap != null) SetPlayIcon(!_snap.IsPlaying); // resposta imediata
        await _media.TogglePlayPauseAsync();
    }

    private void SetPlayIcon(bool playing)
    {
        PlayIcon.Data = playing ? PauseGeometry : PlayGeometry;
        var label = playing ? "Pausar" : "Tocar";
        PlayButton.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(PlayButton, label);
    }

    private async void Next_Click(object sender, RoutedEventArgs e) => await _media.NextAsync();
    private async void Prev_Click(object sender, RoutedEventArgs e) => await _media.PreviousAsync();

    private async void Track_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_snap == null || !_snap.CanSeek || Track.ActualWidth <= 0) return;
        double frac = Math.Clamp(e.GetPosition(Track).X / Track.ActualWidth, 0, 1);
        await _media.SeekAsync(TimeSpan.FromSeconds(_snap.Duration.TotalSeconds * frac));
    }

    private void Art_Click(object sender, MouseButtonEventArgs e)
    {
        if (_snap?.IsSpotify != true) return;
        try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); } catch { }
    }

    // ------------------------------------------------------------ fone Bluetooth

    private void ShowDevice(AudioDevice d)
    {
        if (!Settings.DeviceCardEnabled) return;
        _deviceId = d.Id;
        DeviceName.Text = d.Name;
        HeadphoneIcon.Visibility = d.IsSpeaker ? Visibility.Collapsed : Visibility.Visible;
        SpeakerIcon.Visibility = d.IsSpeaker ? Visibility.Visible : Visibility.Collapsed;
        BatteryRing.Visibility = Visibility.Collapsed;
        _showingDevice = true;
        _deviceTimer.Stop();
        _deviceTimer.Start();
        UpdateState();
    }

    private void SetBattery(int level)
    {
        BatteryText.Text = $"{level}%";
        var color = level <= 20 ? Color.FromRgb(0xFF, 0x45, 0x3A) : Color.FromRgb(0x30, 0xD1, 0x58);
        BatteryArc.Stroke = new SolidColorBrush(color);
        BatteryArc.Data = Ring(23, 23, 21, level / 100.0);
        BatteryRing.Visibility = Visibility.Visible;
        if (_showingDevice) { _deviceTimer.Stop(); _deviceTimer.Start(); } // dá tempo de ler a bateria
    }

    /// Arco de anel começando no topo, no sentido horário.
    private static Geometry Ring(double cx, double cy, double r, double frac)
    {
        frac = Math.Clamp(frac, 0, 1);
        if (frac >= 0.999) return new EllipseGeometry(new Point(cx, cy), r, r);
        double a = frac * 2 * Math.PI;
        var start = new Point(cx, cy - r);
        var end = new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true));
        var g = new PathGeometry();
        g.Figures.Add(fig);
        return g;
    }

    // ------------------------------------------------------------ relógio de mesa

    /// Some enquanto o relógio de mesa está na tela.
    public void SetStandBy(bool on)
    {
        _standBy = on;
        UpdateState();
    }

    // ------------------------------------------------------------ demonstração

    internal void DemoDevice(string name, int? battery, bool speaker = false)
    {
        ShowDevice(new AudioDevice("demo", name, speaker));
        _deviceTimer.Stop();
        if (battery != null) SetBattery(battery.Value);
        _deviceTimer.Stop();
    }

    internal void DemoApply(MediaSnapshot snap)
    {
        Apply(snap);
        _peekTimer.Stop();
        _peeking = false;
    }

    /// Coloca o notch num estado específico, sem mouse nem player de verdade.
    internal void DemoState(string state)
    {
        _hover = state is "open" or "volume";
        _peeking = state == "peek";
        _showingDevice = state == "device";
        Settings.SlimOverride = state != "closed";
        if (state == "idle") { _snap = null; SetBarsPlaying(false); }
        if (!_showingVolume || state != "volume") ShowVolumeRow(false);
        UpdateState(force: true);
        if (state == "volume")
        {
            UpdateVolumeRow(0.62f, false);
            ShowVolumeRow(true);
        }
    }

    // ------------------------------------------------------------ utilidades

    private static BitmapImage? LoadImage(byte[] bytes)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 160;
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int value);

    /// Esconde do Alt+Tab e impede que clicar no notch roube o foco da janela atual.
    private void MakeToolWindow()
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}

/// Raio proporcional ao lado da capa, para ficar concêntrico com o notch em qualquer tamanho.
public sealed class ProportionalRadiusConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => new CornerRadius((double)value * 0.24);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
