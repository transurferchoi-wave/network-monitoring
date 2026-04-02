namespace NetworkMonitor.Models;

public class NetworkStats
{
    public int ActiveDevices { get; set; }
    public int TotalDevices { get; set; }
    public long TotalPackets { get; set; }
    public double PacketsPerSecond { get; set; }
    public double DataRateKbps { get; set; }
    public long TotalBytesTransferred { get; set; }
    public int ErrorCount { get; set; }
    public double ErrorRate { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
}

public class TimeSeriesPoint
{
    public DateTime Timestamp { get; set; }
    public double Value { get; set; }
    public string Label { get; set; } = "";
}

public class TelemetryData
{
    public string DeviceId { get; set; } = "";
    public double Temperature { get; set; }
    public double Humidity { get; set; }
    public double Pressure { get; set; }
    public double CpuUsage { get; set; }
    public double MemoryUsage { get; set; }
    public double NetworkUsage { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class ChartDataset
{
    public string Label { get; set; } = "";
    public List<double> Data { get; set; } = new();
    public string BorderColor { get; set; } = "#00ff88";
    public string BackgroundColor { get; set; } = "rgba(0,255,136,0.1)";
    public bool Fill { get; set; } = true;
    public int Tension { get; set; } = 4; // 0.4 * 10 for JSON serialization
}
