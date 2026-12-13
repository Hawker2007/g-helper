using GKeyboard.Layouts;

namespace GKeyboard.Protocol;

/// <summary>
/// Direct per-key lighting: C0 81 count then (led, R, G, B) per key. A full 15-key packet needs
/// 65 bytes which overflows the 64-byte OMNI report, so keys are sent 14 per packet.
/// </summary>
public static class DirectLedProtocol
{
    public const byte Command = 0xC0;
    public const byte SubCommand = 0x81;
    public const int MaxKeysPerPacket = 14;

    public static bool AreAllSame(IReadOnlyList<Rgb> colors)
    {
        if (colors.Count == 0) return false;
        for (int i = 1; i < colors.Count; i++)
            if (colors[i] != colors[0]) return false;
        return true;
    }

    public static IReadOnlyList<byte[]> BuildPackets(
        KeyboardModel model,
        KeyboardLayout layout,
        IReadOnlyList<Rgb> colors,
        int brightness)
    {
        var packets = new List<byte[]>((colors.Count + MaxKeysPerPacket - 1) / MaxKeysPerPacket);

        for (int i = 0; i < colors.Count; i += MaxKeysPerPacket)
        {
            int count = Math.Min(MaxKeysPerPacket, colors.Count - i);
            byte[] packet = new byte[5 + count * 4];
            packet[0] = model.ReportId;
            packet[1] = Command;
            packet[2] = SubCommand;
            packet[3] = (byte)count;

            for (int j = 0; j < count; j++)
            {
                int gridIndex = i + j;
                Rgb dimmed = colors[gridIndex].Dim(brightness);
                packet[5 + j * 4] = LedId(layout, gridIndex);
                packet[6 + j * 4] = dimmed.R;
                packet[7 + j * 4] = dimmed.G;
                packet[8 + j * 4] = dimmed.B;
            }

            packets.Add(packet);
        }

        return packets;
    }

    /// <summary>LED id for a grid slot; slots past the map fall back to the grid index.</summary>
    public static byte LedId(KeyboardLayout layout, int gridIndex) =>
        gridIndex < layout.LedIds.Length ? layout.LedIds[gridIndex] : (byte)gridIndex;
}
