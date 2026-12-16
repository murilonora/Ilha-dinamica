using System;
using Microsoft.Win32;

namespace SpotIsland;

/// Preferências simples guardadas em HKCU\Software\SpotIsland.
public static class Settings
{
    private const string Key = @"Software\SpotIsland";
    public static event Action? Changed;

    public static bool HideWhenIdle
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Key); return (k?.GetValue("HideWhenIdle") as int?) == 1; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Key); k.SetValue("HideWhenIdle", value ? 1 : 0); Changed?.Invoke(); }
    }
}
