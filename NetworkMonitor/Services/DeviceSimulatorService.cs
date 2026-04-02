using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using NetworkMonitor.Hubs;
using NetworkMonitor.Models;

namespace NetworkMonitor.Services;

/// <summary>
/// Simulates multiple IoT/network devices that connect to our TCP server
/// and send realistic telemetry data using our custom binary protocol.
/// </summary>
public class DeviceSimulatorService : BackgroundService
{
    private readonly ILogger<DeviceSimulatorService> _logger;
    private readonly NetworkDataService _dataService;
    private readonly IHubContext<NetworkHub> _hubContext;
    private readonly IConfiguration _config;
    private readonly Random _rng = new();

    private readonly List<SimulatedDevice> _simulatedDevices = new();
    private int _serverPort;

    public DeviceSimulatorService(
        ILogger<DeviceSimulatorService> logger,
        NetworkDataService dataService,
        IHubContext<NetworkHub> hubContext,
        IConfiguration config)
    {
        _logger = logger;
        _dataService = dataService;
        _hubContext = hubContext;
        _config = config;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _serverPort = _config.GetValue<int>("TcpServer:Port", 9001);

        // Give TCP server time to start
        await Task.Delay(1500, stoppingToken);

        // Register simulated devices in the data store
        InitializeDevices();

        // Start each device in its own async task
        var tasks = _simulatedDevices.Select(d => RunDeviceLoopAsync(d, stoppingToken));
        await Task.WhenAll(tasks);
    }

    private void InitializeDevices()
    {
        var deviceDefs = new[]
        {
            new { Id = "DEV001", Name = "Temperature Sensor Alpha", Type = DeviceType.Sensor, Port = 9101 },
            new { Id = "DEV002", Name = "Pressure Sensor Beta",    Type = DeviceType.Sensor, Port = 9102 },
            new { Id = "DEV003", Name = "Edge Controller Gamma",   Type = DeviceType.Controller, Port = 9103 },
            new { Id = "DEV004", Name = "Gateway Node Delta",      Type = DeviceType.Gateway, Port = 9104 },
            new { Id = "DEV005", Name = "Edge Node Epsilon",       Type = DeviceType.EdgeNode, Port = 9105 },
        };

        foreach (var def in deviceDefs)
        {
            var device = new Device
            {
                Id = def.Id,
                Name = def.Name,
                Type = def.Type,
                IpAddress = "127.0.0.1",
                Port = def.Port,
                Status = DeviceStatus.Offline,
                FirmwareVersion = $"2.{_rng.Next(0, 5)}.{_rng.Next(0, 10)}"
            };
            _dataService.AddOrUpdateDevice(device);

            _simulatedDevices.Add(new SimulatedDevice
            {
                DeviceInfo = device,
                SendIntervalMs = def.Type switch
                {
                    DeviceType.Sensor     => _rng.Next(800, 1500),
                    DeviceType.Controller => _rng.Next(400, 800),
                    DeviceType.Gateway    => _rng.Next(200, 500),
                    DeviceType.EdgeNode   => _rng.Next(600, 1200),
                    _                     => 1000
                }
            });
        }

        _logger.LogInformation("Initialized {Count} simulated devices", _simulatedDevices.Count);
    }

    private async Task RunDeviceLoopAsync(SimulatedDevice sim, CancellationToken ct)
    {
        // Stagger device startups
        await Task.Delay(_rng.Next(500, 3000), ct);

        ushort seq = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                sim.DeviceInfo.Status = DeviceStatus.Online;
                sim.DeviceInfo.ConnectedAt = DateTime.UtcNow;
                _dataService.AddOrUpdateDevice(sim.DeviceInfo);

                await _hubContext.Clients.All.SendAsync("DeviceUpdated", sim.DeviceInfo, ct);
                _logger.LogDebug("Device {Name} connecting...", sim.DeviceInfo.Name);

                using var tcpClient = new TcpClient();
                await tcpClient.ConnectAsync("127.0.0.1", _serverPort, ct);

                var stream = tcpClient.GetStream();
                _logger.LogInformation("Device {Name} connected to server", sim.DeviceInfo.Name);

                // Send initial handshake
                await SendFrameAsync(stream, sim, seq++, PacketType.Data,
                    new { type = "handshake", deviceId = sim.DeviceInfo.Id, name = sim.DeviceInfo.Name }, ct);

                while (!ct.IsCancellationRequested && tcpClient.Connected)
                {
                    // Randomly switch between packet types
                    var packetType = _rng.NextDouble() switch
                    {
                        < 0.05 => PacketType.Error,
                        < 0.15 => PacketType.Command,
                        < 0.25 => PacketType.Heartbeat,
                        < 0.70 => PacketType.Telemetry,
                        _      => PacketType.Data
                    };

                    var payload = BuildPayload(sim, packetType);
                    await SendFrameAsync(stream, sim, seq++, packetType, payload, ct);

                    // Update device data rate
                    sim.DeviceInfo.DataRateBytesPerSec =
                        1000.0 * 64 / sim.SendIntervalMs; // approx
                    _dataService.AddOrUpdateDevice(sim.DeviceInfo);
                    await _hubContext.Clients.All.SendAsync("DeviceUpdated", sim.DeviceInfo, ct);

                    // Occasionally simulate a warning state
                    if (_rng.NextDouble() < 0.02)
                    {
                        sim.DeviceInfo.Status = DeviceStatus.Warning;
                        await _hubContext.Clients.All.SendAsync("DeviceUpdated", sim.DeviceInfo, ct);
                        await Task.Delay(2000, ct);
                        sim.DeviceInfo.Status = DeviceStatus.Online;
                    }

                    await Task.Delay(sim.SendIntervalMs, ct);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Device {Name} connection lost, reconnecting...", sim.DeviceInfo.Name);
                sim.DeviceInfo.Status = DeviceStatus.Offline;
                _dataService.AddOrUpdateDevice(sim.DeviceInfo);
                await _hubContext.Clients.All.SendAsync("DeviceUpdated", sim.DeviceInfo, ct);

                // Wait before reconnect
                await Task.Delay(_rng.Next(2000, 5000), ct);
            }
        }

        sim.DeviceInfo.Status = DeviceStatus.Offline;
        _dataService.AddOrUpdateDevice(sim.DeviceInfo);
    }

    private object BuildPayload(SimulatedDevice sim, PacketType type) => type switch
    {
        PacketType.Telemetry => new
        {
            deviceId   = sim.DeviceInfo.Id,
            type       = "telemetry",
            temperature = Math.Round(20 + _rng.NextDouble() * 30, 2),
            humidity    = Math.Round(40 + _rng.NextDouble() * 40, 2),
            pressure    = Math.Round(980 + _rng.NextDouble() * 40, 2),
            cpuUsage    = Math.Round(_rng.NextDouble() * 100, 1),
            memoryMb    = _rng.Next(128, 512),
            timestamp   = DateTime.UtcNow
        },
        PacketType.Heartbeat => new
        {
            deviceId = sim.DeviceInfo.Id,
            type     = "heartbeat",
            uptime   = (long)(DateTime.UtcNow - sim.DeviceInfo.ConnectedAt).TotalSeconds,
            status   = "ok"
        },
        PacketType.Command => new
        {
            deviceId  = sim.DeviceInfo.Id,
            type      = "command",
            command   = new[] { "SET_THRESHOLD", "REBOOT", "GET_STATUS", "CALIBRATE" }[_rng.Next(4)],
            param     = _rng.Next(0, 100)
        },
        PacketType.Error => new
        {
            deviceId  = sim.DeviceInfo.Id,
            type      = "error",
            code      = _rng.Next(1000, 9999),
            message   = new[] { "Sensor timeout", "CRC mismatch", "Buffer overflow", "Auth failed" }[_rng.Next(4)]
        },
        _ => new
        {
            deviceId = sim.DeviceInfo.Id,
            type     = "data",
            value    = Math.Round(_rng.NextDouble() * 1000, 3),
            unit     = new[] { "mV", "mA", "°C", "hPa", "%" }[_rng.Next(5)]
        }
    };

    private static async Task SendFrameAsync(
        NetworkStream stream,
        SimulatedDevice sim,
        ushort seq,
        PacketType type,
        object payload,
        CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload);
        var payloadBytes = Encoding.UTF8.GetBytes(json);

        // Parse device ID hex to ushort
        ushort devId = ushort.TryParse(sim.DeviceInfo.Id.Replace("DEV", ""), out var v) ? v : (ushort)0;

        var frame = new ProtocolFrame
        {
            Type           = type,
            DeviceId       = devId,
            SequenceNumber = seq,
            Payload        = payloadBytes
        };

        var serialized = frame.Serialize();
        await stream.WriteAsync(serialized, ct);
        await stream.FlushAsync(ct);
    }
}

internal class SimulatedDevice
{
    public Device DeviceInfo { get; set; } = null!;
    public int SendIntervalMs { get; set; } = 1000;
}
