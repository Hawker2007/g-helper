namespace GKeyboard.Protocol;

/// <summary>
/// Aura lighting packets for the Scope II family:
/// 51 2C mode 00 speed brightness colourmode direction 02 [colours...] in a 19-byte payload.
/// </summary>
public static class AuraProtocol
{
    public const byte Command = 0x51;
    public const byte AuraSubCommand = 0x2C;

    /// <summary>Single 51 2C packet. Wave/ripple only carry speed/brightness (random colours on device).</summary>
    public static byte[] BuildAuraPacket(
        KeyboardModel model,
        LightingMode mode,
        Rgb color1,
        Rgb color2,
        Rgb color3,
        AnimationSpeed speed,
        int brightness)
    {
        byte[] packet = new byte[19];
        packet[0] = model.ReportId;
        packet[1] = Command;
        packet[2] = AuraSubCommand;
        packet[3] = (byte)mode;
        packet[5] = LightingCapabilities.SpeedByte(speed);
        packet[6] = (byte)Math.Clamp(brightness, 0, 100);
        packet[9] = 0x02;

        // wave/ripple take a 4-byte-per-colour list (sent as chunks) instead of triplets
        if (mode == LightingMode.Wave || mode == LightingMode.Ripple)
        {
            packet[7] = 1;
            return packet;
        }

        // [7] colour mode: 1 random, 16 dual-colour (alternates colour2 with colour1)
        if (color1.IsBlack) packet[7] = 1;
        else if (LightingCapabilities.SupportsColor2Setting(mode) && !color2.IsBlack) packet[7] = 16;

        packet[10] = color1.R;
        packet[11] = color1.G;
        packet[12] = color1.B;
        packet[13] = color2.R;
        packet[14] = color2.G;
        packet[15] = color2.B;

        // background colour for particle effects
        if (LightingCapabilities.SupportsColor3Setting(mode))
        {
            packet[16] = color3.R;
            packet[17] = color3.G;
            packet[18] = color3.B;
        }

        return packet;
    }

    /// <summary>Wave/ripple (02/01/00) and quicksand (01/00) chunk sequence. Only the first chunk
    /// carries speed/brightness and requests random colours.</summary>
    public static IReadOnlyList<byte[]> BuildChunkedPackets(
        KeyboardModel model,
        LightingMode mode,
        AnimationSpeed speed,
        int brightness)
    {
        byte first = LightingCapabilities.ChunkStartTag(mode);
        var packets = new List<byte[]>(first + 1);

        for (byte tag = first; ; tag--)
        {
            byte[] packet = new byte[16];
            packet[0] = model.ReportId;
            packet[1] = Command;
            packet[2] = AuraSubCommand;
            packet[3] = (byte)mode;
            packet[4] = tag;
            if (tag == first)
            {
                packet[5] = LightingCapabilities.SpeedByte(speed);
                packet[6] = (byte)Math.Clamp(brightness, 0, 100);
                packet[7] = 1;
                packet[9] = 0x02;
            }
            packets.Add(packet);
            if (tag == 0) return packets;
        }
    }

    /// <summary>All packets needed to apply an effect, in order (1 for normal effects, 2-3 for chunked ones).</summary>
    public static IReadOnlyList<byte[]> BuildLightingPackets(
        KeyboardModel model,
        LightingMode mode,
        Rgb color1,
        Rgb color2,
        Rgb color3,
        AnimationSpeed speed,
        int brightness)
    {
        if (LightingCapabilities.NeedsChunkedEffect(model, mode))
            return BuildChunkedPackets(model, mode, speed, brightness);

        return new[] { BuildAuraPacket(model, mode, color1, color2, color3, speed, brightness) };
    }
}
