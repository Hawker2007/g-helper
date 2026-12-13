namespace GKeyboard.Protocol;

public sealed record BatteryReading(int Percent, bool Charging, PowerOffSetting? PowerOff);

public sealed record ProfileReading(int Profile, LightingMode? Mode);

/// <summary>
/// Response validation for the 12 xx queries. A wireless keyboard behind a sleeping OMNI receiver
/// answers FF-AA instead of data (standby); the first good reply afterwards is the wake edge.
/// </summary>
public static class ReplyParser
{
    public const byte StandbyByte1 = 0xFF;
    public const byte StandbyByte2 = 0xAA;
    public const byte NotAcknowledged = 0xFA;

    public static bool IsStandby(byte[]? response) =>
        response is { Length: > 2 } && response[1] == StandbyByte1 && response[2] == StandbyByte2;

    public static bool IsReply(byte[]? response, byte subCommand) =>
        response is { Length: > 2 } && response[1] == QueryProtocol.QueryCommand && response[2] == subCommand;

    /// <summary>A real control interface answers the version/profile query with data; a decoy
    /// collection stays silent or NAKs (0xFA).</summary>
    public static bool IsValidProbeResponse(byte[]? response) =>
        IsReply(response, QueryProtocol.ProfileQuerySubCommand) && response![5] != NotAcknowledged;

    public static BatteryReading? ParseBattery(byte[]? response)
    {
        if (!IsReply(response, QueryProtocol.PowerQuerySubCommand)) return null;

        var raw = response!;
        PowerOffSetting? powerOff = raw[7] <= 4 || raw[7] == (byte)PowerOffSetting.Never
            ? (PowerOffSetting)raw[7]
            : null;

        return new BatteryReading(raw[6], raw[9] == 1, powerOff);
    }

    public static ProfileReading? ParseProfile(byte[]? response, KeyboardModel model)
    {
        if (!IsReply(response, QueryProtocol.ProfileQuerySubCommand)) return null;

        var raw = response!;
        int reported = raw[11];
        if (reported < 1 || reported > model.ProfileCount) return null;

        int profile = reported == model.ProfileCount ? 0 : reported;

        // [10] is the effect being rendered; F1 means the host is driving the LEDs (Direct)
        LightingMode? mode = raw[10] == 0xF1
            ? LightingMode.Direct
            : Enum.IsDefined(typeof(LightingMode), raw[10]) ? (LightingMode)raw[10] : null;

        return new ProfileReading(profile, mode);
    }

    public static int? ParseMultiLayout(byte[]? response)
    {
        if (!IsReply(response, QueryProtocol.MultiLayoutQuerySubCommand)) return null;
        return response![6];
    }
}
