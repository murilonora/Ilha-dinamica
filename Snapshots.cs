using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotIsland;

/// Modo de demonstração: `SpotIsland.exe --snapshot pasta`
/// Mostra o notch com músicas de mentira, passa por todos os estados e salva um PNG de cada um.
/// Serve para testar o visual numa máquina sem Spotify (como a do GitHub Actions).
public static class Snapshots
{
    public static async Task RunAsync(Application app, string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var log = new System.Text.StringBuilder();
            log.AppendLine($"Efeitos de animação do Windows ligados: {SystemParameters.ClientAreaAnimation}");
            MainWindow.ForceFullMotion = true;
            var byInternet = await WeatherService.TestInternetLocationAsync();
            log.AppendLine(byInternet == null ? "Local pela internet: falhou" : $"Local pela internet: {byInternet}");
            WeatherService.DemoLocation = (-23.55, -46.63); // São Paulo, clima de verdade
            var weather = await WeatherService.GetAsync();
            log.AppendLine(weather == null ? "Clima: não carregou" : $"Clima: {weather}");
            var w = new MainWindow(demo: true);
            w.Show();
            await Task.Delay(600);

            w.DemoApply(Song("Nome da Música", "Nome do Artista",
                Color.FromRgb(0xFF, 0x7A, 0x3D), Color.FromRgb(0xD6, 0x24, 0x6E), Color.FromRgb(0x5B, 0x1A, 0xA8)));

            foreach (var state in new[] { "slim", "closed", "peek", "open", "volume" })
            {
                w.DemoState(state);
                await Task.Delay(1400);
                Save(w, Path.Combine(dir, $"{state}.png"));
                log.AppendLine($"{state}: {w.DemoDiagnostics()}");
            }

            // Quadros da animação de abertura (fino → aberto).
            w.DemoState("slim");
            await Task.Delay(1200);
            // Captura em memória (rápido) e só depois grava, para não atrasar os quadros.
            var frames = new System.Collections.Generic.List<(RenderTargetBitmap bmp, double ms)>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            w.DemoState("open");
            while (sw.ElapsedMilliseconds < 800)
            {
                frames.Add((Capture(w), sw.Elapsed.TotalMilliseconds));
                await Task.Delay(15);
            }
            for (int f = 0; f < frames.Count; f++)
            {
                Write(Compose(w, frames[f].bmp), Path.Combine(dir, $"anim-{f:00}.png"));
                log.AppendLine($"anim-{f:00}: {frames[f].ms:0} ms");
            }
            for (int f = 0; f < 4; f++)
            {
                await Task.Delay(120);
                log.AppendLine($"barras +{(f + 1) * 120} ms: {w.DemoDiagnostics()}");
            }

            // Capa azul: confere se a cor de destaque continua legível sobre o preto.
            w.DemoApply(Song("Uma Música com um Nome Bem Comprido Para Testar o Corte", "Artista Azul",
                Color.FromRgb(0x10, 0x20, 0x90), Color.FromRgb(0x20, 0x30, 0xC0), Color.FromRgb(0x05, 0x08, 0x40)));
            w.DemoState("peek");
            await Task.Delay(1400);
            Save(w, Path.Combine(dir, "peek-azul.png"));
            w.DemoState("open");
            await Task.Delay(1400);
            Save(w, Path.Combine(dir, "open-azul.png"));

            // Cartão do fone Bluetooth.
            w.DemoDevice("Fone de Ouvido", 78);
            w.DemoState("device");
            await Task.Delay(1400);
            Save(w, Path.Combine(dir, "device.png"));
            w.DemoDevice("Caixa de Som da Sala", 15, speaker: true);
            w.DemoState("device");
            await Task.Delay(1400);
            Save(w, Path.Combine(dir, "device-caixa.png"));

            // Relógio de mesa com a música (capa laranja) e sem música.
            w.DemoApply(Song("Nome da Música", "Nome do Artista",
                Color.FromRgb(0xFF, 0x7A, 0x3D), Color.FromRgb(0xD6, 0x24, 0x6E), Color.FromRgb(0x5B, 0x1A, 0xA8)));
            await SaveStandBy(w, Path.Combine(dir, "relogio.png"));

            // Painel rápido, configurações, cidade e boas-vindas.
            var panel = new QuickPanel(w, demo: true);
            await SaveWindow(panel, Path.Combine(dir, "painel.png"));
            var settings = new SettingsWindow(w) { Height = 1180 };
            await SaveWindow(settings, Path.Combine(dir, "configuracoes.png"));
            await SaveWindow(new CityDialog(), Path.Combine(dir, "cidade.png"));
            await SaveWindow(new WelcomeWindow(), Path.Combine(dir, "boas-vindas.png"));
            log.AppendLine($"Versão: {SettingsWindow.AppVersion}");

            w.DemoState("idle");
            await Task.Delay(1400);
            Save(w, Path.Combine(dir, "idle.png"));
            await SaveStandBy(w, Path.Combine(dir, "relogio-sem-musica.png"));

            // Fundo animado de cada clima: quadros para montar uma animação.
            await SaveWeatherFrames(w, Path.Combine(dir, "clima"), log);

            File.WriteAllText(Path.Combine(dir, "diagnostico.txt"), log.ToString());
            File.WriteAllText(Path.Combine(dir, "ok.txt"), "ok");
            app.Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(dir, "erro.txt"), ex.ToString());
            app.Shutdown(1);
        }
    }

    private static async Task SaveStandBy(MainWindow notch, string path)
    {
        // Do tamanho da tela da máquina de teste (o Windows não deixa a janela passar da tela).
        int w = (int)SystemParameters.PrimaryScreenWidth, h = (int)SystemParameters.PrimaryScreenHeight;
        var sb = new StandByWindow(notch, demo: true) { Width = w, Height = h, Left = 0, Top = 0 };
        sb.Show();
        await Task.Delay(1600);
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(sb);
        Write(bmp, path);
        sb.Close();
    }

    private static async Task SaveWeatherFrames(MainWindow notch, string dir, System.Text.StringBuilder log)
    {
        Directory.CreateDirectory(dir);
        var kinds = new (string name, WeatherKind kind, bool day, string text, double k)[]
        {
            ("1-sol", WeatherKind.Clear, true, "Ensolarado", 1),
            ("2-noite", WeatherKind.Clear, false, "Céu limpo", 1),
            ("3-poucas-nuvens", WeatherKind.PartlyCloudy, true, "Parcialmente nublado", 1),
            ("4-nublado", WeatherKind.Cloudy, true, "Nublado", 1),
            ("5-neblina", WeatherKind.Fog, true, "Neblina", 1),
            ("6-garoa", WeatherKind.Drizzle, true, "Garoa", 1),
            ("7-chuva-fraca", WeatherKind.Rain, true, "Chuva fraca", 0.6),
            ("7-chuva-forte", WeatherKind.Rain, true, "Chuva forte", 1.5),
            ("8-temporal", WeatherKind.Storm, true, "Tempestade", 1),
            ("9-neve", WeatherKind.Snow, true, "Neve", 1),
        };
        int w = (int)SystemParameters.PrimaryScreenWidth, h = (int)SystemParameters.PrimaryScreenHeight;
        var sb = new StandByWindow(notch, demo: true) { Width = w, Height = h, Left = 0, Top = 0 };
        sb.Show();
        await Task.Delay(1600);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int frames = 0;
        foreach (var (name, kind, day, text, k) in kinds)
            for (int f = 0; f < 30; f++)
            {
                sb.DemoWeather(kind, day, text, f / 15.0, k);
                await Task.Delay(15);
                var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(sb);
                Write(new TransformedBitmap(bmp, new ScaleTransform(0.5, 0.5)), Path.Combine(dir, $"{name}-{f:000}.png"));
                frames++;
            }
        log.AppendLine($"Clima animado: {frames} quadros em {watch.Elapsed.TotalSeconds:0.0} s");
        sb.Close();
    }

    private static async Task SaveWindow(Window win, string path)
    {
        win.Show();
        await Task.Delay(900);
        win.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(win.ActualWidth * 2), (int)(win.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(win);
        Write(bmp, path);
        win.Close();
    }

    private static MediaSnapshot Song(string title, string artist, Color a, Color b, Color c) =>
        new(title, artist, Cover(a, b, c), true,
            TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(202), DateTimeOffset.Now, true, true);

    /// Gera uma "capa de álbum" em degradê, em PNG.
    private static byte[] Cover(Color a, Color b, Color c)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(a, 0), new GradientStop(b, 0.55), new GradientStop(c, 1)
            }, new Point(0, 0), new Point(1, 1));
            dc.DrawRectangle(brush, null, new Rect(0, 0, 300, 300));
        }
        var bmp = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// Desenha o notch por cima de um "papel de parede" com uma barra de abas de navegador
    /// maximizado, para ver o que ele cobre.
    private static void Save(Window w, string path) => Write(Compose(w, Capture(w)), path);

    private const double Scale = 2;

    private static RenderTargetBitmap Capture(Window w)
    {
        var bmp = new RenderTargetBitmap((int)(w.ActualWidth * Scale), (int)(w.ActualHeight * Scale),
            96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(w);
        return bmp;
    }

    /// Desenha o notch por cima de um "papel de parede" com a barra de abas de um navegador
    /// maximizado, para ver o que ele cobre.
    private static RenderTargetBitmap Compose(Window w, RenderTargetBitmap notch)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var size = new Rect(0, 0, w.ActualWidth, w.ActualHeight);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x3B, 0x6F, 0xD8), Color.FromRgb(0x0B, 0x1D, 0x45), 90), null, size);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xDF, 0xE1, 0xE5)), null, new Rect(0, 0, w.ActualWidth, 34));
            for (int t = 0; t < 4; t++)
                dc.DrawRoundedRectangle(new SolidColorBrush(t == 1 ? Colors.White : Color.FromRgb(0xEC, 0xED, 0xEF)), null,
                    new Rect(8 + t * 128, 6, 120, 28), 8, 8);
            dc.DrawImage(notch, size);
        }
        var final = new RenderTargetBitmap(notch.PixelWidth, notch.PixelHeight, 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        final.Render(dv);
        return final;
    }

    private static void Write(BitmapSource bmp, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
