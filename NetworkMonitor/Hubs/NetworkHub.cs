using Microsoft.AspNetCore.SignalR;
using NetworkMonitor.Models;
using NetworkMonitor.Services;

namespace NetworkMonitor.Hubs;

/// <summary>
/// SignalR hub that bridges the backend TCP engine to browser clients.
/// Supports both server→client push and client→server commands.
/// </summary>
public class NetworkHub : Hub
{
    private readonly NetworkDataService _dataService;
    private readonly ILogger<NetworkHub> _logger;

    public NetworkHub(NetworkDataService dataService, ILogger<NetworkHub> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        _logger.LogInformation("Browser client connected: {ConnectionId}", Context.ConnectionId);

        // Send current state snapshot on connect
        await Clients.Caller.SendAsync("InitialState", new
        {
            devices = _dataService.Devices.Values.ToList(),
            packets = _dataService.GetRecentPackets(50).ToList(),
            stats   = _dataService.GetCurrentStats(),
            trafficHistory = _dataService.GetTrafficHistory(),
            packetRateHistory = _dataService.GetPacketRateHistory()
        });

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        _logger.LogInformation("Browser client disconnected: {ConnectionId}", Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    // ── Client → Server commands ────────────────────────────────────────────

    /// <summary>Request latest stats snapshot.</summary>
    public async Task RequestStats()
    {
        await Clients.Caller.SendAsync("StatsUpdated", _dataService.GetCurrentStats());
    }

    /// <summary>Request history data for chart rendering.</summary>
    public async Task RequestHistory()
    {
        await Clients.Caller.SendAsync("HistoryUpdated", new
        {
            trafficHistory    = _dataService.GetTrafficHistory(),
            packetRateHistory = _dataService.GetPacketRateHistory()
        });
    }

    /// <summary>Request packets for a specific device.</summary>
    public async Task GetDevicePackets(string deviceId)
    {
        var packets = _dataService.GetPacketsByDevice(deviceId, 100).ToList();
        await Clients.Caller.SendAsync("DevicePackets", new { deviceId, packets });
    }

    /// <summary>Disconnect a simulated device from the dashboard.</summary>
    public async Task DisconnectDevice(string deviceId)
    {
        _dataService.DisconnectDevice(deviceId);
        if (_dataService.TryGetDevice(deviceId, out var device) && device is not null)
        {
            await Clients.All.SendAsync("DeviceUpdated", device);
            _logger.LogInformation("Device {DeviceId} manually disconnected via dashboard", deviceId);
        }
    }

    /// <summary>Broadcast a custom command to all listeners (demo only).</summary>
    public async Task BroadcastCommand(string command, string targetDeviceId)
    {
        _logger.LogInformation("Command '{Command}' → Device {Target}", command, targetDeviceId);
        await Clients.All.SendAsync("CommandIssued", new
        {
            command,
            targetDeviceId,
            issuedAt = DateTime.UtcNow
        });
    }
}
