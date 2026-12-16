using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace SpotIsland;

public sealed record MediaSnapshot(
    string Title,
    string Artist,
    byte[]? Thumbnail,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionUpdatedAt,
    bool CanSeek)
{
    public TimeSpan CurrentPosition
    {
        get
        {
            var pos = Position;
            if (IsPlaying) pos += DateTimeOffset.Now - PositionUpdatedAt;
            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
            if (Duration > TimeSpan.Zero && pos > Duration) pos = Duration;
            return pos;
        }
    }
}

/// <summary>
/// Lê o que o Spotify está tocando via Global System Media Transport Controls
/// (a mesma API que o overlay de volume do Windows usa). Não precisa de login.
/// </summary>
public sealed class MediaService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string? _lastThumbKey;
    private byte[]? _lastThumb;

    public event Action<MediaSnapshot?>? Changed;

    public async Task InitAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.SessionsChanged += (_, _) => PickSession();
        _manager.CurrentSessionChanged += (_, _) => PickSession();
        PickSession();
    }

    private void PickSession()
    {
        if (_manager == null) return;
        var spotify = _manager.GetSessions()
            .FirstOrDefault(s => s.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase));

        if (!ReferenceEquals(spotify, _session))
        {
            if (_session != null)
            {
                _session.MediaPropertiesChanged -= OnMedia;
                _session.PlaybackInfoChanged -= OnPlayback;
                _session.TimelinePropertiesChanged -= OnTimeline;
            }
            _session = spotify;
            if (_session != null)
            {
                _session.MediaPropertiesChanged += OnMedia;
                _session.PlaybackInfoChanged += OnPlayback;
                _session.TimelinePropertiesChanged += OnTimeline;
            }
        }
        _ = RefreshAsync();
    }

    private void OnMedia(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ = RefreshAsync();
    private void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ = RefreshAsync();
    private void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => _ = RefreshAsync();

    public async Task RefreshAsync()
    {
        var session = _session;
        if (session == null) { Changed?.Invoke(null); return; }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            if (props == null || string.IsNullOrWhiteSpace(props.Title)) { Changed?.Invoke(null); return; }

            string key = props.Title + "\u0001" + props.Artist;
            byte[]? thumb = key == _lastThumbKey ? _lastThumb : null;
            if (thumb == null && props.Thumbnail != null)
            {
                thumb = await ReadAllAsync(props.Thumbnail);
                if (thumb != null) { _lastThumb = thumb; _lastThumbKey = key; }
            }

            bool playing = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var duration = timeline.EndTime - timeline.StartTime;

            Changed?.Invoke(new MediaSnapshot(
                props.Title,
                props.Artist ?? "",
                thumb,
                playing,
                timeline.Position,
                duration,
                timeline.LastUpdatedTime,
                playback?.Controls?.IsPlaybackPositionEnabled ?? false));
        }
        catch
        {
            // A sessão pode sumir no meio da leitura (Spotify fechado). Ignora.
        }
    }

    private static async Task<byte[]?> ReadAllAsync(IRandomAccessStreamReference reference)
    {
        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size == 0) return null;
            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch { return null; }
    }

    public async Task TogglePlayPauseAsync() { if (_session != null) await _session.TryTogglePlayPauseAsync(); }
    public async Task NextAsync() { if (_session != null) await _session.TrySkipNextAsync(); }
    public async Task PreviousAsync() { if (_session != null) await _session.TrySkipPreviousAsync(); }

    public async Task SeekAsync(TimeSpan position)
    {
        if (_session != null) await _session.TryChangePlaybackPositionAsync(position.Ticks);
        await RefreshAsync();
    }
}
