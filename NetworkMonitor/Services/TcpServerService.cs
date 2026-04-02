using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using NetworkMonitor.Hubs;
using NetworkMonitor.Models;

namespace NetworkMonitor.Services;

/// <summary>
/// Async TCP server that handles multiple client connections concurrently.
/// Parses our custom binary protocol (ProtocolFrame) from each client.
/// </summary>
public class TcpServerService : BackgroundService
{
    private readonly ILogger<TcpServerService> _logger;
    private readonly NetworkDataService _dataService;
    private readonly IHubContext<NetworkHub> _hubContext;
    private readonly IConfiguration _config;

    private TcpListener? _listener;
    private readonly ConcurrentClientTracker _clients = new();
    private int _port;

    public int Port => _port;
    public bool IsListening { get; private set; }

    public TcpServerService(
        ILogger<TcpServerService> logger,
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
        _port = _config.GetValue<int>("TcpServer:Port", 9001);
        _listener = new TcpListener(IPAddress.Any, _port);

        try
        {
            _listener.Start();
            IsListening = true;
            _logger.LogInformation("TCP Server listening on port {Port}", _port);

            while (!stoppingToken.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(stoppingToken);
                _ = HandleClientAsync(client, stoppingToken); // Fire and forget per client
            }
        }
        catch (OperationCanceledException) { /* Normal shutdown */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "TCP Server encountered a fatal error");
        }
        finally
        {
            _listener?.Stop();
            IsListening = false;
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        var endpoint = client.Client.RemoteEndPoint as IPEndPoint;
        var clientIp = endpoint?.Address.ToString() ?? "unknown";
        var clientPort = endpoint?.Port ?? 0;
        var clientKey = $"{clientIp}:{clientPort}";

        _logger.LogInformation("Client connected: {Client}", clientKey);
        _clients.Add(clientKey);

        using var stream = client.GetStream();
        var buffer = new byte[4096];

        try
        {
            while (!ct.IsCancellationRequested && client.Connected)
            {
                // Read with a timeout
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(30));

                int bytesRead;
                try
                {
                    bytesRead = await stream.ReadAsync(buffer, cts.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // Heartbeat timeout — send ping
                    _logger.LogDebug("Client {Client} heartbeat timeout", clientKey);
                    break;
                }

                if (bytesRead == 0) break; // Client disconnected

                await ProcessFrameAsync(buffer[..bytesRead], clientIp, clientPort, stream, ct);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Error handling client {Client}", clientKey);
        }
        finally
        {
            _clients.Remove(clientKey);
            client.Dispose();
            _logger.LogInformation("Client disconnected: {Client}", clientKey);
        }
    }

    private async Task ProcessFrameAsync(byte[] rawData, string clientIp, int clientPort,
        NetworkStream stream, CancellationToken ct)
    {
        var frame = ProtocolFrame.Deserialize(rawData);
        var packet = new NetworkPacket
        {
            SourceIp = clientIp,
            SourcePort = clientPort,
            SizeBytes = rawData.Length,
            Protocol = TransportProtocol.TCP,
            HexDump = NetworkPacket.ToHexDump(rawData[..Math.Min(32, rawData.Length)])
        };

        if (frame is null || !frame.IsValid)
        {
            // Try to parse as raw JSON fallback (from simulated devices)
            packet.Type = PacketType.Data;
            packet.IsValid = false;
            packet.PayloadJson = Encoding.UTF8.GetString(rawData).TrimEnd('\0');
        }
        else
        {
            packet.Type = frame.Type;
            packet.IsValid = true;
            packet.SequenceNumber = frame.SequenceNumber;
            packet.DeviceId = frame.DeviceId.ToString("X4");
            packet.PayloadJson = frame.Payload.Length > 0
                ? Encoding.UTF8.GetString(frame.Payload)
                : null;

            // Send ACK for Data packets
            if (frame.Type == PacketType.Data || frame.Type == PacketType.Telemetry)
            {
                var ack = new ProtocolFrame
                {
                    Type = PacketType.Acknowledgment,
                    DeviceId = frame.DeviceId,
                    SequenceNumber = frame.SequenceNumber,
                    Payload = Encoding.UTF8.GetBytes($"{{\"ack\":{frame.SequenceNumber}}}")
                };
                var ackBytes = ack.Serialize();
                await stream.WriteAsync(ackBytes, ct);
            }
        }

        _dataService.RecordPacket(packet);

        // Push to all connected browser clients via SignalR
        await _hubContext.Clients.All.SendAsync("PacketReceived", packet, ct);
        await _hubContext.Clients.All.SendAsync("StatsUpdated", _dataService.GetCurrentStats(), ct);
    }

    public int GetConnectedClientCount() => _clients.Count;
}

/// <summary>Simple thread-safe client tracker.</summary>
internal class ConcurrentClientTracker
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _dict = new();

    public void Add(string key) => _dict[key] = 0;
    public void Remove(string key) => _dict.TryRemove(key, out _);
    public int Count => _dict.Count;
}
