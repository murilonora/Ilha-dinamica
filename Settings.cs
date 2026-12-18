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

    /// Relógio de mesa quando o PC fica parado (padrão: sim).
    public static bool StandByEnabled { get => Get("StandByEnabled", true); set => Set("StandByEnabled", value); }

    /// Depois de quantos minutos parado o relógio de mesa aparece (padrão: 5).
    public static int StandByMinutes
    {
        get => Read("StandByMinutes") is int v && v is >= 1 and <= 60 ? v : 5;
        set { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("StandByMinutes", value, RegistryValueKind.DWord); Changed?.Invoke(); }
    }

    /// Fundo do relógio animado conforme o clima (padrão: sim).
    public static bool WeatherAnimated { get => Get("WeatherAnimated", true); set => Set("WeatherAnimated", value); }

    /// A tela de boas-vindas já foi mostrada?
    public static bool WelcomeShown { get => Get("WelcomeShown", false); set => Set("WelcomeShown", value); }

    /// Cartão no notch quando um fone ou caixa de som Bluetooth conecta (padrão: sim).
    public static bool DeviceCardEnabled { get => Get("DeviceCardEnabled", true); set => Set("DeviceCardEnabled", value); }

    /// Cidade do clima escolhida pela pessoa (vazia = usar a localização do Windows).
    public static string? WeatherCity => Read("WeatherCity") as string;
    public static double? WeatherLatitude => double.TryParse(Read("WeatherLat") as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
    public static double? WeatherLongitude => double.TryParse(Read("WeatherLon") as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    public static void SetWeatherCity(string? name, double lat = 0, double lon = 0)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key))
        {
            if (name == null) { k.DeleteValue("WeatherCity", false); k.DeleteValue("WeatherLat", false); k.DeleteValue("WeatherLon", false); }
            else
            {
                k.SetValue("WeatherCity", name);
                k.SetValue("WeatherLat", lat.ToString(System.Globalization.CultureInfo.InvariantCulture));
                k.SetValue("WeatherLon", lon.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
        Changed?.Invoke();
    }

    private static object? Read(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(name);
    }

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
