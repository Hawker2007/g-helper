namespace GKeyboard.Protocol;

/// <summary>
/// Key remapping: 51 20 src 00 dstLo dstHi for a single target, or a 51 18 / 53 record sequence
/// for key combos (the FF terminator record also binds the key to its macro slot).
/// </summary>
public static class KeyBindingProtocol
{
    public const byte Command = 0x51;
    public const byte SetBindingSubCommand = 0x20;
    public const byte ComboStartSubCommand = 0x18;
    public const byte ComboRecordsCommand = 0x53;
    public const int RecordsPerPacket = 4;

    public static byte[] BuildSetBinding(KeyboardModel model, ushort sourceCode, ushort actionCode)
    {
        return new[]
        {
            model.ReportId,
            Command,
            SetBindingSubCommand,
            (byte)sourceCode,
            (byte)0x00,
            (byte)(actionCode & 0xFF),
            (byte)((actionCode >> 8) & 0xFF),
        };
    }

    public static byte[] BuildComboStart(KeyboardModel model, ushort sourceCode)
    {
        return new[]
        {
            model.ReportId,
            Command,
            ComboStartSubCommand,
            (byte)0x02,
            (byte)0x00,
            (byte)sourceCode,
        };
    }

    /// <summary>Press records, then release records in reverse order, then the FF terminator.</summary>
    public static IReadOnlyList<byte[]> BuildComboPackets(KeyboardModel model, ushort sourceCode, IReadOnlyList<ushort> keys)
    {
        if (keys.Count == 0) return Array.Empty<byte[]>();

        var records = new List<byte[]>();
        foreach (ushort key in keys) records.Add(new byte[] { (byte)key, 2, 0, 0 });
        for (int i = keys.Count - 1; i >= 0; i--) records.Add(new byte[] { (byte)keys[i], 1, 0, 0 });
        records.Add(new byte[] { 0xFF, 0, 0, 0 });

        var packets = new List<byte[]>();
        for (int sent = 0; sent < records.Count; sent += RecordsPerPacket)
        {
            int count = Math.Min(RecordsPerPacket, records.Count - sent);
            byte[] packet = new byte[5 + count * 4];
            packet[0] = model.ReportId;
            packet[1] = ComboRecordsCommand;
            packet[2] = (byte)sourceCode;
            packet[3] = (byte)count;
            packet[4] = sent > 0 ? (byte)1 : (byte)0;
            for (int i = 0; i < count; i++) records[sent + i].CopyTo(packet, 5 + i * 4);
            packets.Add(packet);
        }
        return packets;
    }
}
