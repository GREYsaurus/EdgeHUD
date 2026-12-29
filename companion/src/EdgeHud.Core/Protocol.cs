using System.Buffers.Binary;
using System.Text;

namespace EdgeHud.Core;

/// <summary>The strip format. See docs/protocol.md; the addon's Protocol.lua is the other half.</summary>
public static class Protocol
{
    public const int Columns = 132, Rows = 3, CellPixels = 3;
    public const int StripWidth = Columns * CellPixels, StripHeight = Rows * CellPixels;
    public const int MarginLeft = 24;

    public const int ReferenceCells = 8;
    public const int FrameBytes = (Columns * Rows - ReferenceCells) * 3 / 8;
    public const int HeaderBytes = 7, CrcBytes = 2;
    public const int MaxPayload = FrameBytes - HeaderBytes - CrcBytes;
    public const int MaxPages = 32, MaxTextBytes = 48;

    public const byte Version = 1;
    public const byte CharacterMessage = 1;

    /// <summary>Black, white, red, green, blue, cyan, magenta, yellow. Bit 2 is red, bit 0 is blue.</summary>
    public static ReadOnlySpan<byte> References => [0b000, 0b111, 0b100, 0b010, 0b001, 0b011, 0b101, 0b110];

    /// <summary>CRC-16/CCITT-FALSE.</summary>
    public static ushort Crc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
        }
        return crc;
    }

    public static byte[] EncodeFrame(Frame frame)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Payload.Length, MaxPayload);
        var bytes = new byte[FrameBytes];
        bytes[0] = Version;
        bytes[1] = frame.Sequence;
        bytes[2] = frame.Type;
        bytes[3] = frame.MessageId;
        bytes[4] = frame.Page;
        bytes[5] = frame.PageCount;
        bytes[6] = (byte)frame.Payload.Length;
        frame.Payload.CopyTo(bytes, HeaderBytes);
        var end = HeaderBytes + frame.Payload.Length;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(end), Crc16(bytes.AsSpan(0, end)));
        return bytes;
    }

    public static Reject DecodeFrame(ReadOnlySpan<byte> bytes, out Frame? frame)
    {
        frame = null;
        if (bytes.Length < FrameBytes) return Reject.BadLength;
        if (bytes[0] != Version) return Reject.WrongVersion;
        int length = bytes[6];
        if (length > MaxPayload) return Reject.BadLength;
        var end = HeaderBytes + length;
        if (BinaryPrimitives.ReadUInt16BigEndian(bytes[end..]) != Crc16(bytes[..end])) return Reject.BadChecksum;
        if (bytes[5] is 0 or > MaxPages || bytes[4] >= bytes[5]) return Reject.BadLength;
        frame = new Frame(bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes.Slice(HeaderBytes, length).ToArray());
        return Reject.None;
    }

    /// <summary>Splits a payload into frames, one per page.</summary>
    public static IReadOnlyList<Frame> Paginate(byte[] payload, byte type, byte messageId, byte firstSequence)
    {
        var pages = Math.Max(1, (payload.Length + MaxPayload - 1) / MaxPayload);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pages, MaxPages);
        return [.. payload.Length == 0
            ? [new Frame(firstSequence, type, messageId, 0, 1, [])]
            : payload.Chunk(MaxPayload).Select((chunk, i) =>
                new Frame((byte)(firstSequence + i), type, messageId, (byte)i, (byte)pages, chunk))];
    }

    public static byte[] EncodeCharacter(CharacterSnapshot s)
    {
        var output = new List<byte>();
        void Text(byte id, string? value)
        {
            if (value is null) return;
            var bytes = Encoding.UTF8.GetBytes(value);
            var n = Math.Min(bytes.Length, MaxTextBytes);
            while (n > 0 && n < bytes.Length && (bytes[n] & 0xC0) == 0x80) n--;
            output.Add(id);
            output.Add((byte)n);
            output.AddRange(bytes.AsSpan(0, n));
        }
        void U8(byte id, int? value)
        {
            if (value is { } v) output.AddRange([id, 1, (byte)v]);
        }
        void U32(byte id, long? value)
        {
            if (value is { } v) output.AddRange([id, 4, (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
        }

        Text(1, s.Name);
        Text(2, s.Realm);
        Text(3, s.Class);
        U8(4, s.Level);
        U32(5, s.Xp);
        U32(6, s.XpMax);
        U32(7, s.Rested);
        Text(8, s.Zone);
        Text(9, s.Subzone);
        U8(10, s.LevelCap);
        return [.. output];
    }

    /// <summary>Null when the field list itself is malformed.</summary>
    public static CharacterSnapshot? DecodeCharacter(ReadOnlySpan<byte> payload)
    {
        var s = new CharacterSnapshot();
        while (payload.Length > 0)
        {
            if (payload.Length < 2 || payload.Length < 2 + payload[1]) return null;
            var value = payload.Slice(2, payload[1]);
            switch (payload[0])
            {
                case 1: s = s with { Name = Encoding.UTF8.GetString(value) }; break;
                case 2: s = s with { Realm = Encoding.UTF8.GetString(value) }; break;
                case 3: s = s with { Class = Encoding.UTF8.GetString(value) }; break;
                case 4 when value.Length == 1: s = s with { Level = value[0] }; break;
                case 5 when value.Length == 4: s = s with { Xp = BinaryPrimitives.ReadUInt32BigEndian(value) }; break;
                case 6 when value.Length == 4: s = s with { XpMax = BinaryPrimitives.ReadUInt32BigEndian(value) }; break;
                case 7 when value.Length == 4: s = s with { Rested = BinaryPrimitives.ReadUInt32BigEndian(value) }; break;
                case 8: s = s with { Zone = Encoding.UTF8.GetString(value) }; break;
                case 9: s = s with { Subzone = Encoding.UTF8.GetString(value) }; break;
                case 10 when value.Length == 1: s = s with { LevelCap = value[0] }; break;
            }
            payload = payload[(2 + payload[1])..];
        }
        return s;
    }
}

public sealed record Frame(byte Sequence, byte Type, byte MessageId, byte Page, byte PageCount, byte[] Payload);

/// <summary>What the addon sent. Null means the game did not let it read that value.</summary>
public sealed record CharacterSnapshot
{
    public string? Name { get; init; }
    public string? Realm { get; init; }
    public string? Class { get; init; }
    public int? Level { get; init; }
    public long? Xp { get; init; }
    public long? XpMax { get; init; }
    public long? Rested { get; init; }
    public string? Zone { get; init; }
    public string? Subzone { get; init; }
    public int? LevelCap { get; init; }
}

public enum Reject { None, NoStrip, WrongVersion, BadLength, BadChecksum, BadPayload }
