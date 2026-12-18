using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SpotIsland;

public static class NativeHelpers
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

    [DllImport("user32.dll")] private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, int flags);
    [DllImport("user32.dll")] public static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    /// Avisos de "monitor ligou/apagou" (GUID_CONSOLE_DISPLAY_STATE).
    public static readonly Guid DisplayStateGuid = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    public const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;

    public static IntPtr WatchDisplayState(IntPtr hwnd)
    {
        var g = DisplayStateGuid;
        return RegisterPowerSettingNotification(hwnd, ref g, 0);
    }

    /// Lê a mensagem WM_POWERBROADCAST: true = monitor apagado, false = ligado, null = outro aviso.
    public static bool? DisplayOff(IntPtr wParam, IntPtr lParam)
    {
        if (wParam.ToInt64() != PBT_POWERSETTINGCHANGE || lParam == IntPtr.Zero) return null;
        var guid = Marshal.PtrToStructure<Guid>(lParam);
        if (guid != DisplayStateGuid) return null;
        int state = Marshal.ReadInt32(lParam, 20); // Guid (16) + DataLength (4) → Data
        return state == 0;
    }

    /// Há quanto tempo ninguém mexe no mouse ou no teclado.
    public static TimeSpan IdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
    }

    /// Um jogo ou vídeo em tela cheia está em foco no monitor principal?
    public static bool IsForegroundFullscreen(params IntPtr[] ignore)
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == GetShellWindow() || Array.IndexOf(ignore, fg) >= 0) return false;
        var sb = new StringBuilder(64);
        GetClassName(fg, sb, sb.Capacity);
        if (sb.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        if (MonitorFromWindow(fg, 1) != MonitorFromPoint(new POINT(), 1)) return false;
        if (!GetWindowRect(fg, out var r)) return false;
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
        return r.Left <= 0 && r.Top <= 0 && r.Right >= sw && r.Bottom >= sh;
    }
}
