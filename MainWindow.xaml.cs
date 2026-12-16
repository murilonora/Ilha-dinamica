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
    private enum NotchState { Hidden, Idle, Closed, Peek, Open }

    // Largura das "orelhas" (curvas invertidas) de cada lado do notch.
    private const double Ear = 10;

    // Tamanhos totais (incluindo as orelhas) de cada estado.
    private static readonly Dictionary<NotchState, Size> Sizes = new()
    {
        [NotchState.Hidden] = new Size(160, 0),
        [NotchState.Idle] = new Size(220, 28),
        [NotchState.Closed] = new Size(260, 32),
        [NotchState.Peek] = new Size(360, 64),
        [NotchState.Open] = new Size(420, 172),
    };

    private static readonly Geometry PlayGeometry = Geometry.Parse("M7,4 L20,12 L7,20 Z");
    private static readonly Geometry PauseGeometry = Geometry.Parse("M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z");
    private static readonly Color SpotifyGreen = Color.FromRgb(0x1E, 0xD7, 0x60);

    private readonly MediaService _media = new();
    private readonly SolidColorBrush _accent = new(SpotifyGreen);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _leaveTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _peekTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly List<ScaleTransform> _bars = new();
    private readonly Random _rng = new();

    private MediaSnapshot? _snap;
    private string? _trackKey;
    private bool _hasArt, _hover, _peeking, _barsPlaying, _fullscreen;
    private NotchState _state = NotchState.Hidden;
    private int _tickCount;

    public MainWindow()
    {
        InitializeComponent();
        Resources["Accent"] = _accent;

        BuildBars(CompactBars, 14, 3);
        BuildBars(PeekBars, 16, 3);
        BuildBars(ExpandedBars, 18, 3.5);

        Island.Width = Sizes[NotchState.Hidden].Width;
        Island.Height = 0;

        _leaveTimer.Tick += (_, _) => { _leaveTimer.Stop(); _hover = false; UpdateState(); };
        _peekTimer.Tick += (_, _) => { _peekTimer.Stop(); _peeking = false; UpdateState(); };
        _tick.Tick += (_, _) => OnTick();
        Settings.Changed += () => Dispatcher.Invoke(UpdateState);

        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        PositionWindow();
        SystemParameters.StaticPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.WorkArea)) PositionWindow();
        };
        MakeToolWindow();

        _media.Changed += snap => Dispatcher.InvokeAsync(() => Apply(snap));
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
        if (snap == null) { SetBarsPlaying(false); UpdateState(); return; }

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
                CompactArt.Source = PeekArt.Source = ExpandedArt.Source = art;
                AnimateAccent(ColorExtractor.Accent(art) ?? SpotifyGreen);
                Pop(CompactArtFrame);
            }
        }

        PlayIcon.Data = snap.IsPlaying ? PauseGeometry : PlayGeometry;
        SetBarsPlaying(snap.IsPlaying);
        UpdateProgress();
        UpdateState();
    }

    private void OnTick()
    {
        _tickCount++;
        // O Spotify nem sempre avisa mudanças na linha do tempo; reconsulta a cada ~1s.
        if (_tickCount % 4 == 0) _ = _media.RefreshAsync();
        if (_tickCount % 2 == 0)
        {
            bool fs = IsForegroundFullscreen();
            if (fs != _fullscreen) { _fullscreen = fs; UpdateState(); }
        }
        if (_state == NotchState.Open) UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (_snap == null) return;
        var pos = _snap.CurrentPosition;
        var dur = _snap.Duration;
        double frac = dur.TotalSeconds > 0 ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1) : 0;
        TrackFill.Width = Track.ActualWidth * frac;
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
        if (_fullscreen) return NotchState.Hidden;
        if (_snap == null) return Settings.HideWhenIdle ? NotchState.Hidden : NotchState.Idle;
        if (_hover) return NotchState.Open;
        if (_peeking) return NotchState.Peek;
        return NotchState.Closed;
    }

    private void UpdateState()
    {
        var next = ComputeState();
        if (next == _state) return;
        var prev = _state;
        _state = next;

        var size = Sizes[next];
        bool growing = size.Height > Sizes[prev].Height;

        // Mola ao abrir (com leve "quique"), desaceleração suave ao fechar.
        IEasingFunction ease = growing
            ? new ElasticEase { Oscillations = 1, Springiness = 7, EasingMode = EasingMode.EaseOut }
            : new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(growing ? 620 : 380);

        Island.BeginAnimation(WidthProperty, new DoubleAnimation(size.Width, dur) { EasingFunction = ease });
        Island.BeginAnimation(HeightProperty, new DoubleAnimation(size.Height, dur) { EasingFunction = ease });
        Island.IsHitTestVisible = next != NotchState.Hidden;

        if (next == NotchState.Open) UpdateProgress();

        ShowContent(Compact, next == NotchState.Closed);
        ShowContent(Peek, next == NotchState.Peek);
        ShowContent(Expanded, next == NotchState.Open);
    }

    /// Conteúdo aparece depois que o notch já cresceu; some rápido antes de encolher.
    private void ShowContent(FrameworkElement el, bool show)
    {
        if (show)
        {
            el.Visibility = Visibility.Visible;
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(240))
            { BeginTime = TimeSpan.FromMilliseconds(160), EasingFunction = new QuadraticEase() });
        }
        else if (el.Opacity > 0 || el.Visibility == Visibility.Visible)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
            fade.Completed += (_, _) =>
            {
                bool stillHidden =
                    (el == Compact && _state != NotchState.Closed) ||
                    (el == Peek && _state != NotchState.Peek) ||
                    (el == Expanded && _state != NotchState.Open);
                if (stillHidden && el != Compact) el.Visibility = Visibility.Collapsed;
            };
            el.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void Island_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Shape.Data = BuildNotch(Island.ActualWidth, Island.ActualHeight);
    }

    /// Reto em cima, cantos de baixo arredondados e curvas invertidas onde encosta no topo da tela.
    private static Geometry? BuildNotch(double w, double h)
    {
        if (h < 0.5 || w < 2 * Ear + 2) return null;
        double r = Math.Min(Math.Min(h * 0.4, 22), (w - 2 * Ear) / 2);
        double ear = Math.Min(Ear, h);
        var c = CultureInfo.InvariantCulture;
        string d = string.Format(c,
            "M0,0 L{0},0 A{2},{2} 0 0 0 {1},{2} L{1},{3} A{4},{4} 0 0 1 {5},{6} L{7},{6} A{4},{4} 0 0 1 {8},{3} L{8},{2} A{2},{2} 0 0 0 0,0 Z",
            w, w - ear, ear, h - r, r, w - ear - r, h, ear + r, ear);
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
            if (playing)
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
        _hover = true;
        UpdateState();
    }

    private void Island_MouseLeave(object sender, MouseEventArgs e) => _leaveTimer.Start();

    private void Track_MouseEnter(object sender, MouseEventArgs e) { TrackBg.Height = TrackFill.Height = 6; }
    private void Track_MouseLeave(object sender, MouseEventArgs e) { TrackBg.Height = TrackFill.Height = 4; }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_snap != null) PlayIcon.Data = _snap.IsPlaying ? PlayGeometry : PauseGeometry; // resposta imediata
        await _media.TogglePlayPauseAsync();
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
        try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); } catch { }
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

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int value);

    /// Esconde o notch quando um jogo/vídeo em tela cheia está em foco no monitor principal.
    private bool IsForegroundFullscreen()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == GetShellWindow() || fg == new WindowInteropHelper(this).Handle) return false;
        var sb = new StringBuilder(64);
        GetClassName(fg, sb, sb.Capacity);
        var cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        if (MonitorFromWindow(fg, 1) != MonitorFromPoint(new POINT(), 1)) return false;
        if (!GetWindowRect(fg, out var r)) return false;
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
        return r.Left <= 0 && r.Top <= 0 && r.Right >= sw && r.Bottom >= sh;
    }

    /// Esconde do Alt+Tab e impede que clicar no notch roube o foco da janela atual.
    private void MakeToolWindow()
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}
