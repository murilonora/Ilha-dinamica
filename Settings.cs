using System;
using Microsoft.Win32;

namespace SpotIsland;

/// Preferências simples guardadas em HKCU\Software\SpotIsland.
public static class Settings
{
    private const string Key = @"Software\SpotIsland";
    public static event Action? Changed;

    /// Some quando nada está tocando (padrão: não).
    public static bool HideWhenIdle { get => Get("HideWhenIdle", false); set => Set("HideWhenIdle", value); }

    /// Fechado, o notch vira uma faixa fina para não cobrir as abas das janelas maximizadas (padrão: sim).
    public static bool SlimWhenClosed { get => SlimOverride ?? Get("SlimWhenClosed", true); set => Set("SlimWhenClosed", value); }

    /// Usado só pelo modo de demonstração (--snapshot).
    public static bool? SlimOverride { get; set; }

    /// Mostra só o Spotify; desligado, também mostra outros players (padrão: não).
    public static bool OnlySpotify { get => Get("OnlySpotify", false); set => Set("OnlySpotify", value); }

    /// Relógio de mesa depois de 5 minutos sem mexer no PC (padrão: sim).
    public static bool StandByEnabled { get => Get("StandByEnabled", true); set => Set("StandByEnabled", value); }

    /// Cartão no notch quando um fone ou caixa de som Bluetooth conecta (padrão: sim).
    public static bool DeviceCardEnabled { get => Get("DeviceCardEnabled", true); set => Set("DeviceCardEnabled", value); }

    private static bool Get(string name, bool fallback)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(name) is int v ? v == 1 : fallback;
    }

    private static void Set(string name, bool value)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, value ? 1 : 0, RegistryValueKind.DWord);
        Changed?.Invoke();
    }
}
