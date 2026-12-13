namespace GKeyboard;

/// <summary>
/// Static description of a supported keyboard. Protocol/capability differences are data here
/// instead of model subclasses: five Strix Scope II variants differ only in PID, interface,
/// report id and layout name.
/// </summary>
public sealed record KeyboardModel(
    string Id,
    string DisplayName,
    ushort VendorId,
    ushort ProductId,
    string? PathFragment,
    byte ReportId,
    bool IsWireless,
    string LayoutAnsi,
    string LayoutIso,
    bool UsesChunkedWaveEffects,
    int PacketSize,
    int UsbTimeoutMs,
    int ProfileCount,
    int? OmniPairProductId)
{
    public bool HasBattery => IsWireless;
    public bool HasAutoPowerOff => IsWireless;
    public bool HasLowBatteryWarning => IsWireless;
    public bool HasPerKeyRgb => true;
    public bool HasKeyBindings => true;
    public bool HasProfiles => ProfileCount > 0;
    public bool IsOmniReceiver => ProductId == KeyboardModels.OmniReceiverProductId;
    public int MaxBrightness => 100;
    public int LowBatteryWarningMax => 50;
    public int LowBatteryWarningStep => 10;

    public string LayoutName(bool iso) => iso ? LayoutIso : LayoutAnsi;
}

/// <summary>Registry of the supported Strix Scope II family. IDs are persisted config keys — never rename.</summary>
public static class KeyboardModels
{
    public const int OmniReceiverProductId = 0x1ACE;

    public static readonly KeyboardModel StrixScopeII = new(
        "StrixScopeII", "ROG Strix Scope II", 0x0B05, 0x1AB3, "mi_01", 0x00,
        IsWireless: false, "StrixScopeII", "StrixScopeIIISO",
        UsesChunkedWaveEffects: true, PacketSize: 65, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: null);

    public static readonly KeyboardModel StrixScopeIIRx = new(
        "StrixScopeIIRx", "ROG Strix Scope II RX", 0x0B05, 0x1AB5, "mi_01", 0x00,
        IsWireless: false, "StrixScopeII", "StrixScopeIIISO",
        UsesChunkedWaveEffects: true, PacketSize: 65, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: null);

    public static readonly KeyboardModel StrixScopeII96Wireless = new(
        "StrixScopeII96Wireless", "ROG Strix Scope II 96", 0x0B05, 0x1AAE, "mi_01", 0x00,
        IsWireless: true, "StrixScopeII96", "StrixScopeII96ISO",
        UsesChunkedWaveEffects: true, PacketSize: 65, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: null);

    public static readonly KeyboardModel StrixScopeII96RxWireless = new(
        "StrixScopeII96RxWireless", "ROG Strix Scope II 96 RX", 0x0B05, 0x1B78, "mi_01", 0x00,
        IsWireless: true, "StrixScopeII96Rx", "StrixScopeII96RxISO",
        UsesChunkedWaveEffects: true, PacketSize: 65, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: null);

    public static readonly KeyboardModel StrixScopeII96WirelessOmni = new(
        "StrixScopeII96WirelessOmni", "ROG Strix Scope II 96 (OMNI)", 0x0B05, OmniReceiverProductId,
        "mi_02&col02", 0x02, IsWireless: true, "StrixScopeII96", "StrixScopeII96ISO",
        UsesChunkedWaveEffects: true, PacketSize: 64, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: 0x1AB0);

    public static readonly KeyboardModel StrixScopeII96RxWirelessOmni = new(
        "StrixScopeII96RxWirelessOmni", "ROG Strix Scope II 96 RX (OMNI)", 0x0B05, OmniReceiverProductId,
        "mi_02&col02", 0x02, IsWireless: true, "StrixScopeII96Rx", "StrixScopeII96RxISO",
        UsesChunkedWaveEffects: true, PacketSize: 64, UsbTimeoutMs: 300, ProfileCount: 6,
        OmniPairProductId: 0x1B7A);

    /// <summary>Models that appear directly in the HID device list (no OMNI resolution).</summary>
    public static readonly KeyboardModel[] Direct =
    {
        StrixScopeII,
        StrixScopeIIRx,
        StrixScopeII96Wireless,
        StrixScopeII96RxWireless,
    };

    /// <summary>Models resolved from the OMNI receiver's paired-device list.</summary>
    public static readonly KeyboardModel[] Omni =
    {
        StrixScopeII96WirelessOmni,
        StrixScopeII96RxWirelessOmni,
    };

    public static readonly KeyboardModel[] All = Direct.Concat(Omni).ToArray();

    public static KeyboardModel? ById(string id) => All.FirstOrDefault(m => m.Id == id);

    /// <summary>Maps a PID reported in the OMNI pairing list to the exposed keyboard model.</summary>
    public static KeyboardModel? FromOmniPairProductId(int productId) =>
        Omni.FirstOrDefault(m => m.OmniPairProductId == productId);
}
