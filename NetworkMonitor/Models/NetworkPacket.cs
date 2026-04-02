namespace NetworkMonitor.Models;

public enum PacketType : byte
{
    Data        = 0x01,
    Command     = 0x02,
    Heartbeat   = 0x03,
    Acknowledgment = 0x04,
    Error       = 0x05,
    Telemetry   = 0x06
}

public enum TransportProtocol
{
    TCP,
    UDP,
    Custom
}

/// <summary>
/// Custom binary protocol frame:
/// [MAGIC:2B][TYPE:1B][DEVICE_ID:2B][SEQ:2B][LEN:2B][PAYLOAD:LEN bytes][CHECKSUM:1B]
/// Total header = 10 bytes
/// </summary>
public class ProtocolFrame
{
    public static readonly byte[] MagicBytes = { 0x4E, 0x4D }; // "NM" for NetworkMonitor
    public const int HeaderSize = 10;

    public byte[] Magic { get; set; } = MagicBytes;
    public PacketType Type { get; set; }
    public ushort DeviceId { get; set; }
    public ushort SequenceNumber { get; set; }
    public ushort PayloadLength { get; set; }
    public byte[] Payload { get; set; } = Array.Empty<byte>();
    public byte Checksum { get; set; }

    public bool IsValid => Magic[0] == MagicBytes[0] && Magic[1] == MagicBytes[1]
                           && Checksum == ComputeChecksum(Payload);

    public static byte ComputeChecksum(byte[] data)
    {
        byte result = 0;
        foreach (var b in data) result ^= b;
        return result;
    }

    public byte[] Serialize()
    {
        Checksum = ComputeChecksum(Payload);
        PayloadLength = (ushort)Payload.Length;

        var buffer = new byte[HeaderSize + Payload.Length];
        buffer[0] = Magic[0];
        buffer[1] = Magic[1];
        buffer[2] = (byte)Type;
        buffer[3] = (byte)(DeviceId >> 8);
        buffer[4] = (byte)(DeviceId & 0xFF);
        buffer[5] = (byte)(SequenceNumber >> 8);
        buffer[6] = (byte)(SequenceNumber & 0xFF);
        buffer[7] = (byte)(PayloadLength >> 8);
        buffer[8] = (byte)(PayloadLength & 0xFF);
        Array.Copy(Payload, 0, buffer, 9, Payload.Length);
        buffer[^1] = Checksum;
        return buffer;
    }

    public static ProtocolFrame? Deserialize(byte[] data)
    {
        if (data.Length < HeaderSize) return null;

        var frame = new ProtocolFrame
        {
            Magic = new[] { data[0], data[1] },
            Type = (PacketType)data[2],
            DeviceId = (ushort)((data[3] << 8) | data[4]),
            SequenceNumber = (ushort)((data[5] << 8) | data[6]),
            PayloadLength = (ushort)((data[7] << 8) | data[8]),
        };

        if (data.Length < HeaderSize + frame.PayloadLength) return null;

        frame.Payload = new byte[frame.PayloadLength];
        Array.Copy(data, 9, frame.Payload, 0, frame.PayloadLength);
        frame.Checksum = data[9 + frame.PayloadLength];
        return frame;
    }
}

public class NetworkPacket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string DeviceId { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string SourceIp { get; set; } = "";
    public int SourcePort { get; set; }
    public PacketType Type { get; set; }
    public TransportProtocol Protocol { get; set; }
    public int SizeBytes { get; set; }
    public string? PayloadJson { get; set; }
    public string? HexDump { get; set; }
    public bool IsValid { get; set; }
    public ushort SequenceNumber { get; set; }
    public double LatencyMs { get; set; }

    public string TypeBadge => Type switch
    {
        PacketType.Data        => "badge bg-primary",
        PacketType.Command     => "badge bg-warning text-dark",
        PacketType.Heartbeat   => "badge bg-info text-dark",
        PacketType.Acknowledgment => "badge bg-success",
        PacketType.Error       => "badge bg-danger",
        PacketType.Telemetry   => "badge bg-purple",
        _ => "badge bg-secondary"
    };

    public static string ToHexDump(byte[] data)
    {
        if (data.Length == 0) return "";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < data.Length; i++)
        {
            if (i > 0 && i % 16 == 0) sb.AppendLine();
            sb.Append($"{data[i]:X2} ");
        }
        return sb.ToString().TrimEnd();
    }
}
