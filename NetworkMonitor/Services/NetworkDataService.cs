using NetworkMonitor.Models;
using System.Collections.Concurrent;

namespace NetworkMonitor.Services;

/// <summary>
/// Thread-safe in-memory store for all network data.
/// Acts as the single source of truth for devices, packets, and stats.
/// </summary>
public class NetworkDataService
{
    private readonly ConcurrentDictionary<string, Device> _devices = new();
    private readonly ConcurrentQueue<NetworkPacket> _packets = new();
    private readonly List<TimeSeriesPoint> _trafficHistory = new();
    private readonly List<TimeSeriesPoint> _packetRateHistory = new();
    private readonly object _historyLock = new();

    private long _totalPackets = 0;
    private long _totalBytes = 0;
    private long _errorCount = 0;
    private DateTime _lastStatsUpdate = DateTime.UtcNow;
    private long _packetsInLastWindow = 0;
    private long _bytesInLastWindow = 0;

    public const int MaxPacketHistory = 500;
    public const int MaxHistoryPoints = 60;

    // ── Device management ──────────────────────────────────────────────────
    public IReadOnlyDictionary<string, Device> Devices => _devices;

    public void AddOrUpdateDevice(Device device)
    {
        _devices[device.Id] = device;
    }

    public bool TryGetDevice(string id, out Device? device)
        => _devices.TryGetValue(id, out device);

    public void RemoveDevice(string id)
    {
        if (_devices.TryRemove(id, out var device))
            device.Status = DeviceStatus.Offline;
    }

    public void DisconnectDevice(string id)
    {
        if (_devices.TryGetValue(id, out var device))
        {
            device.Status = DeviceStatus.Offline;
            device.LastSeen = DateTime.UtcNow;
        }
    }

    // ── Packet management ──────────────────────────────────────────────────
    public IEnumerable<NetworkPacket> GetRecentPackets(int count = 100)
        => _packets.TakeLast(count);

    public IEnumerable<NetworkPacket> GetPacketsByDevice(string deviceId, int count = 100)
        => _packets.Where(p => p.DeviceId == deviceId).TakeLast(count);

    public void RecordPacket(NetworkPacket packet)
    {
        _packets.Enqueue(packet);
        Interlocked.Increment(ref _totalPackets);
        Interlocked.Add(ref _totalBytes, packet.SizeBytes);
        Interlocked.Increment(ref _packetsInLastWindow);
        Interlocked.Add(ref _bytesInLastWindow, packet.SizeBytes);

        if (!packet.IsValid)
            Interlocked.Increment(ref _errorCount);

        // Keep queue bounded
        while (_packets.Count > MaxPacketHistory)
            _packets.TryDequeue(out _);

        // Update device stats
        if (_devices.TryGetValue(packet.DeviceId, out var device))
        {
            device.TotalPacketsSent++;
            device.TotalBytesTransferred += packet.SizeBytes;
            device.LastSeen = DateTime.UtcNow;
        }
    }

    // ── Statistics ─────────────────────────────────────────────────────────
    public NetworkStats GetCurrentStats()
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastStatsUpdate).TotalSeconds;
        var pps = elapsed > 0 ? _packetsInLastWindow / elapsed : 0;
        var bps = elapsed > 0 ? _bytesInLastWindow / elapsed : 0;

        if (elapsed >= 1.0)
        {
            // Snapshot time-series point
            lock (_historyLock)
            {
                _trafficHistory.Add(new TimeSeriesPoint { Timestamp = now, Value = bps / 1024.0 });
                _packetRateHistory.Add(new TimeSeriesPoint { Timestamp = now, Value = pps });

                if (_trafficHistory.Count > MaxHistoryPoints) _trafficHistory.RemoveAt(0);
                if (_packetRateHistory.Count > MaxHistoryPoints) _packetRateHistory.RemoveAt(0);
            }

            Interlocked.Exchange(ref _packetsInLastWindow, 0);
            Interlocked.Exchange(ref _bytesInLastWindow, 0);
            _lastStatsUpdate = now;
        }

        var activeDevices = _devices.Values.Count(d => d.Status == DeviceStatus.Online);

        return new NetworkStats
        {
            ActiveDevices = activeDevices,
            TotalDevices = _devices.Count,
            TotalPackets = Interlocked.Read(ref _totalPackets),
            PacketsPerSecond = Math.Round(pps, 1),
            DataRateKbps = Math.Round(bps / 1024.0, 2),
            TotalBytesTransferred = Interlocked.Read(ref _totalBytes),
            ErrorCount = (int)Interlocked.Read(ref _errorCount),
            ErrorRate = _totalPackets > 0
                ? Math.Round(_errorCount * 100.0 / _totalPackets, 2)
                : 0,
            LastUpdated = now
        };
    }

    public List<TimeSeriesPoint> GetTrafficHistory()
    {
        lock (_historyLock) return _trafficHistory.ToList();
    }

    public List<TimeSeriesPoint> GetPacketRateHistory()
    {
        lock (_historyLock) return _packetRateHistory.ToList();
    }
}
