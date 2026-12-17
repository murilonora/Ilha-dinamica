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
    private static readonly TimeSpan StandByAfter = TimeSpan.FromMinutes(5);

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
            if (NativeHelpers.IdleTime() >= StandByAfter && !NativeHelpers.IsForegroundFullscreen()) ShowStandBy();
        };
        _idleTimer.Start();

        var autostart = new WinForms.ToolStripMenuItem("Iniciar com o Windows")
        {
            CheckOnClick = true,
            Checked = IsAutostartEnabled()
        };
        autostart.CheckedChanged += (_, _) => SetAutostart(autostart.Checked);

        var slim = Toggle("Notch fino quando fechado", Settings.SlimWhenClosed, v => Settings.SlimWhenClosed = v);
        var onlySpotify = Toggle("Mostrar só o Spotify", Settings.OnlySpotify, v => Settings.OnlySpotify = v);
        var hideIdle = Toggle("Esconder quando nada estiver tocando", Settings.HideWhenIdle, v => Settings.HideWhenIdle = v);
        var standBy = Toggle("Relógio de mesa após 5 min parado", Settings.StandByEnabled, v => Settings.StandByEnabled = v);
        var deviceCard = Toggle("Avisar quando um fone Bluetooth conectar", Settings.DeviceCardEnabled, v => Settings.DeviceCardEnabled = v);

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(slim);
        menu.Items.Add(onlySpotify);
        menu.Items.Add(hideIdle);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(standBy);
        menu.Items.Add("Mostrar relógio agora", null, (_, _) => ShowStandBy());
        menu.Items.Add("Cidade do clima…", null, (_, _) => new CityDialog().Show());
        menu.Items.Add(deviceCard);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(autostart);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => Shutdown());

        Icon icon;
        try { icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application; }
        catch { icon = SystemIcons.Application; }

        _tray = new WinForms.NotifyIcon
        {
            Icon = icon,
            Text = "SpotIsland",
            Visible = true,
            ContextMenuStrip = menu
        };
    }

    private void ShowStandBy()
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

    private static WinForms.ToolStripMenuItem Toggle(string text, bool value, Action<bool> set)
    {
        var item = new WinForms.ToolStripMenuItem(text) { CheckOnClick = true, Checked = value };
        item.CheckedChanged += (_, _) => set(item.Checked);
        return item;
    }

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
