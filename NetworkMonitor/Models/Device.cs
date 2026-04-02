namespace NetworkMonitor.Models;

public enum DeviceType
{
    Sensor,
    Controller,
    Gateway,
    EdgeNode,
    Simulator
}

public enum DeviceStatus
{
    Online,
    Offline,
    Warning,
    Error
}

public class Device
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8].ToUpper();
    public string Name { get; set; } = "";
    public DeviceType Type { get; set; }
    public DeviceStatus Status { get; set; } = DeviceStatus.Offline;
    public string IpAddress { get; set; } = "";
    public int Port { get; set; }
    public DateTime ConnectedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeen { get; set; } = DateTime.UtcNow;
    public long TotalPacketsSent { get; set; }
    public long TotalBytesTransferred { get; set; }
    public double DataRateBytesPerSec { get; set; }
    public int ErrorCount { get; set; }
    public string FirmwareVersion { get; set; } = "1.0.0";
    public Dictionary<string, string> Metadata { get; set; } = new();

    public string StatusBadge => Status switch
    {
        DeviceStatus.Online => "badge bg-success",
        DeviceStatus.Offline => "badge bg-secondary",
        DeviceStatus.Warning => "badge bg-warning text-dark",
        DeviceStatus.Error => "badge bg-danger",
        _ => "badge bg-secondary"
    };

    public string TypeIcon => Type switch
    {
        DeviceType.Sensor => "🌡️",
        DeviceType.Controller => "🎛️",
        DeviceType.Gateway => "🔀",
        DeviceType.EdgeNode => "⚡",
        DeviceType.Simulator => "🤖",
        _ => "📦"
    };

    public TimeSpan Uptime => Status == DeviceStatus.Online
        ? DateTime.UtcNow - ConnectedAt
        : TimeSpan.Zero;
}
