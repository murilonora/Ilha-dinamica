using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;

namespace SpotIsland;

public enum WeatherKind { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Storm }

/// Intensity: 0,6 = fraca, 1 = normal, 1,5 = forte (chuva, garoa, neve e temporal).
public sealed record Weather(double Temperature, double Max, double Min, WeatherKind Kind, bool IsDay, string Description, double Intensity = 1);

/// Clima atual pelo Open-Meteo (gratuito, sem cadastro).
/// Local: a cidade escolhida no ícone da bandeja; se não houver, a localização do Windows;
/// se ela estiver desligada, a cidade aproximada da conexão de internet.
public static class WeatherService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Weather? _cache;
    private static DateTime _cachedAt;

    public static async Task<Weather?> GetAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (_cache != null && DateTime.Now - _cachedAt < TimeSpan.FromMinutes(20)) return _cache;
            var place = await LocateAsync();
            if (place == null) return null;
            var w = await FetchAsync(place.Value.lat, place.Value.lon);
            if (w != null) { _cache = w; _cachedAt = DateTime.Now; }
            return w ?? _cache;
        }
        catch { return _cache; }
        finally { Gate.Release(); }
    }

    /// Esquece o clima guardado (por exemplo, depois de trocar de cidade).
    public static void Invalidate() => _cache = null;

    /// Só para o modo de demonstração.
    internal static (double lat, double lon)? DemoLocation { get; set; }

    private static async Task<(double lat, double lon)?> LocateAsync()
    {
        if (DemoLocation != null) return DemoLocation;
        if (Settings.WeatherLatitude is double lat && Settings.WeatherLongitude is double lon) return (lat, lon);
        try
        {
            if (await Geolocator.RequestAccessAsync() == GeolocationAccessStatus.Allowed)
            {
                var geo = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
                var pos = await geo.GetGeopositionAsync(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(6));
                return (pos.Coordinate.Point.Position.Latitude, pos.Coordinate.Point.Position.Longitude);
            }
        }
        catch { }
        // PC de mesa costuma não ter localização do Windows: usa a cidade aproximada da conexão.
        return await LocateByInternetAsync();
    }

    private static (double lat, double lon)? _ipPlace;

    /// Só para o teste automático.
    internal static Task<(double lat, double lon)?> TestInternetLocationAsync() => LocateByInternetAsync();

    /// Cidade aproximada pelo endereço da conexão de internet (sem cadastro). Guardada até o app fechar.
    private static async Task<(double lat, double lon)?> LocateByInternetAsync()
    {
        if (_ipPlace != null) return _ipPlace;
        string[][] sources =
        {
            new[] { "https://ipwho.is/?fields=success,latitude,longitude", "latitude", "longitude" },
            new[] { "https://ipapi.co/json/", "latitude", "longitude" },
        };
        foreach (var src in sources)
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(src[0]));
                var root = doc.RootElement;
                if (root.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False) continue;
                if (root.TryGetProperty(src[1], out var la) && la.ValueKind == JsonValueKind.Number &&
                    root.TryGetProperty(src[2], out var lo) && lo.ValueKind == JsonValueKind.Number)
                {
                    _ipPlace = (la.GetDouble(), lo.GetDouble());
                    return _ipPlace;
                }
            }
            catch { }
        }
        return null;
    }

    /// Procura uma cidade pelo nome. Devolve o nome oficial e as coordenadas, ou null.
    public static async Task<(string name, double lat, double lon)?> FindCityAsync(string query)
    {
        try
        {
            var url = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=pt&name=" + Uri.EscapeDataString(query.Trim());
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0) return null;
            var r = results[0];
            string name = r.GetProperty("name").GetString() ?? query;
            if (r.TryGetProperty("admin1", out var state) && state.GetString() is string s && s != name) name += ", " + s;
            return (name, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        }
        catch { return null; }
    }

    private static async Task<Weather?> FetchAsync(double lat, double lon)
    {
        var c = CultureInfo.InvariantCulture;
        var url = string.Format(c,
            "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}" +
            "&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min" +
            "&forecast_days=1&timezone=auto", lat, lon);
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var cur = doc.RootElement.GetProperty("current");
        var daily = doc.RootElement.GetProperty("daily");
        int code = cur.GetProperty("weather_code").GetInt32();
        bool day = cur.GetProperty("is_day").GetInt32() == 1;
        var (kind, text) = Describe(code, day);
        return new Weather(
            cur.GetProperty("temperature_2m").GetDouble(),
            daily.GetProperty("temperature_2m_max")[0].GetDouble(),
            daily.GetProperty("temperature_2m_min")[0].GetDouble(),
            kind, day, text, IntensityOf(code));
    }

    /// Quão forte é a chuva, a garoa, a neve ou o temporal, pelo código WMO.
    public static double IntensityOf(int code) => code switch
    {
        51 or 56 or 61 or 66 or 71 or 80 or 85 => 0.6,
        55 or 57 or 65 or 67 or 75 or 82 or 86 or 96 or 99 => 1.5,
        _ => 1,
    };

    /// Códigos WMO usados pelo Open-Meteo.
    public static (WeatherKind, string) Describe(int code, bool day) => code switch
    {
        0 => (WeatherKind.Clear, day ? "Ensolarado" : "Céu limpo"),
        1 => (WeatherKind.Clear, "Poucas nuvens"),
        2 => (WeatherKind.PartlyCloudy, "Parcialmente nublado"),
        3 => (WeatherKind.Cloudy, "Nublado"),
        45 or 48 => (WeatherKind.Fog, "Neblina"),
        >= 51 and <= 57 => (WeatherKind.Drizzle, "Garoa"),
        61 or 80 => (WeatherKind.Rain, "Chuva fraca"),
        65 or 82 => (WeatherKind.Rain, "Chuva forte"),
        >= 61 and <= 67 or 81 => (WeatherKind.Rain, "Chuva"),
        >= 71 and <= 77 or 85 or 86 => (WeatherKind.Snow, "Neve"),
        >= 95 => (WeatherKind.Storm, "Tempestade"),
        _ => (WeatherKind.Cloudy, "Nublado"),
    };
}
