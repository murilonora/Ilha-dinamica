using System;
using System.Drawing;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace SpotIsland;

public partial class App : Application
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private Mutex? _mutex;
    private WinForms.NotifyIcon? _tray;
    private MainWindow? _notch;
    private StandByWindow? _standBy;
    private readonly System.Windows.Threading.DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private QuickPanel? _panel;
    private DateTime _panelClosedAt;
    private SettingsWindow? _settings;

    public static App? Instance => Current as App;

    protected override void OnStartup(StartupEventArgs e)
    {
        int i = Array.IndexOf(e.Args, "--snapshot");
        if (i >= 0)
        {
            base.OnStartup(e);
            var dir = i + 1 < e.Args.Length ? e.Args[i + 1] : "snapshots";
            _ = Snapshots.RunAsync(this, dir);
            return;
        }

        _mutex = new Mutex(true, "SpotIsland.SingleInstance", out bool isNew);
        if (!isNew) { Shutdown(); return; }

        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = _notch = window;
        window.Show();

        _idleTimer.Tick += (_, _) =>
        {
            if (_standBy != null || !Settings.StandByEnabled) return;
            if (NativeHelpers.IdleTime() >= TimeSpan.FromMinutes(Settings.StandByMinutes) && !NativeHelpers.IsForegroundFullscreen()) ShowStandBy();
        };
        _idleTimer.Start();

        // Botão direito: menu curto. Botão esquerdo: painel rápido.
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Abrir painel", null, (_, _) => OpenPanel());
        menu.Items.Add("Configurações…", null, (_, _) => OpenSettings());
        menu.Items.Add("Mostrar relógio agora", null, (_, _) => ShowStandBy());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => Shutdown());

        Icon icon;
        try
        {
            using var stream = typeof(App).Assembly.GetManifestResourceStream("SpotIsland.ico")!;
            icon = new Icon(stream, WinForms.SystemInformation.SmallIconSize);
        }
        catch { icon = SystemIcons.Application; }

        _tray = new WinForms.NotifyIcon
        {
            Icon = icon,
            Text = "SpotIsland",
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.MouseClick += (_, ev) => { if (ev.Button == WinForms.MouseButtons.Left) OpenPanel(); };

        if (!Settings.WelcomeShown)
        {
            var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            later.Tick += (_, _) => { later.Stop(); new WelcomeWindow().Show(); };
            later.Start();
        }
    }

    /// Abre (ou fecha, se já estiver aberto) o painel rápido.
    public void OpenPanel()
    {
        if (_notch == null) return;
        if (_panel != null) { _panel.Close(); return; }
        // O clique no ícone tira o foco do painel e já o fecha; não reabrir no mesmo clique.
        if (DateTime.Now - _panelClosedAt < TimeSpan.FromMilliseconds(300)) return;
        _panel = new QuickPanel(_notch);
        _panel.Closed += (_, _) => { _panel = null; _panelClosedAt = DateTime.Now; };
        _panel.Show();
    }

    /// Abre a janela completa de configurações (ou traz para frente).
    public void OpenSettings()
    {
        if (_notch == null) return;
        if (_settings != null) { _settings.Activate(); return; }
        _settings = new SettingsWindow(_notch);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
        _settings.Activate();
    }

    public void ShowStandBy()
    {
        if (_standBy != null || _notch == null) return;
        _standBy = new StandByWindow(_notch);
        _standBy.Closed += (_, _) => { _standBy = null; _notch.SetStandBy(false); };
        _notch.SetStandBy(true);
        _standBy.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    /// O app abre sozinho quando o Windows liga?
    public static bool AutostartEnabled { get => IsAutostartEnabled(); set => SetAutostart(value); }

    private static bool IsAutostartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("SpotIsland") != null;
    }

    private static void SetAutostart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue("SpotIsland", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("SpotIsland", false);
    }
}
