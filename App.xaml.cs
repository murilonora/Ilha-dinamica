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

        var hideIdle = new WinForms.ToolStripMenuItem("Esconder quando nada estiver tocando")
        {
            CheckOnClick = true,
            Checked = Settings.HideWhenIdle
        };
        hideIdle.CheckedChanged += (_, _) => Settings.HideWhenIdle = hideIdle.Checked;

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add(hideIdle);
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
