namespace GKeyboard.Protocol;

/// <summary>Energy settings written with 51 37 (low-battery alert %) and 51 38 (idle sleep timeout).</summary>
public static class EnergyProtocol
{
    public const byte Command = 0x51;
    public const byte LowBatterySubCommand = 0x37;
    public const byte PowerOffSubCommand = 0x38;

    public static byte[] BuildLowBatteryWarning(KeyboardModel model, int percent) =>
        new[] { model.ReportId, Command, LowBatterySubCommand, (byte)0x00, (byte)0x00, (byte)Math.Clamp(percent, 0, 100) };

    public static byte[] BuildPowerOff(KeyboardModel model, PowerOffSetting setting) =>
        new[] { model.ReportId, Command, PowerOffSubCommand, (byte)0x00, (byte)0x00, (byte)setting };
}
