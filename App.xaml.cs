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
        MainWindow = window;
        window.Show();

        var autostart = new WinForms.ToolStripMenuItem("Iniciar com o Windows")
        {
            CheckOnClick = true,
            Checked = IsAutostartEnabled()
        };
        autostart.CheckedChanged += (_, _) => SetAutostart(autostart.Checked);

        var slim = Toggle("Notch fino quando fechado", Settings.SlimWhenClosed, v => Settings.SlimWhenClosed = v);
        var onlySpotify = Toggle("Mostrar só o Spotify", Settings.OnlySpotify, v => Settings.OnlySpotify = v);
        var hideIdle = Toggle("Esconder quando nada estiver tocando", Settings.HideWhenIdle, v => Settings.HideWhenIdle = v);

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(slim);
        menu.Items.Add(onlySpotify);
        menu.Items.Add(hideIdle);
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
