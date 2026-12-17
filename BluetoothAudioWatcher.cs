using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace SpotIsland;

public sealed record AudioDevice(string Id, string Name, bool IsSpeaker);

/// Avisa quando um fone ou caixa de som Bluetooth pareado conecta, e lê a bateria quando o Windows informa.
public sealed class BluetoothAudioWatcher
{
    private const string IsConnectedKey = "System.Devices.Aep.IsConnected";
    private const string ContainerKey = "System.Devices.Aep.ContainerId";
    // DEVPKEY_Bluetooth_Battery: nível de bateria que o Windows mostra em Configurações › Bluetooth.
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    private readonly Dictionary<string, bool> _connected = new();
    private DeviceWatcher? _watcher;
    private bool _ready;

    public event Action<AudioDevice>? Connected;
    public event Action<string, int>? BatteryRead;

    public void Start()
    {
        try
        {
            _watcher = DeviceInformation.CreateWatcher(
                BluetoothDevice.GetDeviceSelectorFromPairingState(true),
                new[] { IsConnectedKey, ContainerKey },
                DeviceInformationKind.AssociationEndpoint);

            _watcher.Added += (sender, d) =>
            {
                bool now = IsConnected(d.Properties);
                bool was;
                lock (_connected) { was = _connected.TryGetValue(d.Id, out var w) && w; _connected[d.Id] = now; }
                if (_ready && now && !was) _ = OnConnectedAsync(d.Id);
            };
            _watcher.Updated += (sender, u) =>
            {
                if (!u.Properties.TryGetValue(IsConnectedKey, out var v) || v is not bool now) return;
                bool was;
                lock (_connected) { was = _connected.TryGetValue(u.Id, out var w) && w; _connected[u.Id] = now; }
                if (_ready && now && !was) _ = OnConnectedAsync(u.Id);
            };
            _watcher.Removed += (_, u) => { lock (_connected) _connected.Remove(u.Id); };
            // Os que já estavam conectados quando o app abriu não disparam o cartão.
            _watcher.EnumerationCompleted += (_, _) => _ready = true;
            _watcher.Start();
        }
        catch { /* Sem Bluetooth no PC: a função só fica desligada. */ }
    }

    private static bool IsConnected(IReadOnlyDictionary<string, object> props) =>
        props.TryGetValue(IsConnectedKey, out var v) && v is bool b && b;

    private async Task OnConnectedAsync(string id)
    {
        try
        {
            using var device = await BluetoothDevice.FromIdAsync(id);
            if (device == null || device.ClassOfDevice.MajorClass != BluetoothMajorClass.AudioVideo) return;

            bool speaker = device.ClassOfDevice.MinorClass == BluetoothMinorClass.AudioVideoLoudspeaker;
            Connected?.Invoke(new AudioDevice(id, device.Name, speaker));

            var info = await DeviceInformation.CreateFromIdAsync(id, new[] { ContainerKey }, DeviceInformationKind.AssociationEndpoint);
            if (!info.Properties.TryGetValue(ContainerKey, out var c) || c is not Guid container) return;

            // A bateria costuma aparecer alguns segundos depois de conectar.
            for (int i = 0; i < 10; i++)
            {
                var level = await ReadBatteryAsync(container);
                if (level != null) { BatteryRead?.Invoke(id, level.Value); return; }
                await Task.Delay(600);
            }
        }
        catch { }
    }

    private static async Task<int?> ReadBatteryAsync(Guid container)
    {
        var aqs = $"System.Devices.ContainerId:=\"{{{container}}}\"";
        var nodes = await DeviceInformation.FindAllAsync(aqs, new[] { BatteryKey }, DeviceInformationKind.Device);
        foreach (var n in nodes)
            if (n.Properties.TryGetValue(BatteryKey, out var v) && v != null)
                return Math.Clamp(Convert.ToInt32(v), 0, 100);
        return null;
    }
}
