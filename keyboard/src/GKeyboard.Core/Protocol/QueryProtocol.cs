namespace GKeyboard.Protocol;

/// <summary>Queries and maintenance commands: 12 xx reads, 50 55 lighting save, 51 00 profile switch.</summary>
public static class QueryProtocol
{
    public const byte QueryCommand = 0x12;
    public const byte ProfileQuerySubCommand = 0x00;
    public const byte PowerQuerySubCommand = 0x01;
    public const byte MultiLayoutQuerySubCommand = 0x12;

    public const byte SaveCommand = 0x50;
    public const byte SaveSubCommand = 0x55;

    public const byte SetProfileCommand = 0x51;
    public const byte SetProfileSubCommand = 0x00;

    public static byte[] BuildProbe(KeyboardModel model) => new[] { model.ReportId, QueryCommand, ProfileQuerySubCommand };

    public static byte[] BuildReadProfile(KeyboardModel model) => BuildProbe(model);

    public static byte[] BuildReadBattery(KeyboardModel model) => new[] { model.ReportId, QueryCommand, PowerQuerySubCommand };

    public static byte[] BuildReadMultiLayout(KeyboardModel model) => new[] { model.ReportId, QueryCommand, MultiLayoutQuerySubCommand };

    public static byte[] BuildSaveLighting(KeyboardModel model) => new[] { model.ReportId, SaveCommand, SaveSubCommand };

    public static byte[] BuildSetProfile(KeyboardModel model, int profile) =>
        new[] { model.ReportId, SetProfileCommand, SetProfileSubCommand, (byte)0x00, (byte)0x00, (byte)profile };
}
