namespace GKeyboard.Hid;

public sealed record HidInterfaceInfo(
    string DevicePath,
    ushort VendorId,
    ushort ProductId,
    int MaxInputReportLength,
    int MaxOutputReportLength);

public interface IHidLink : IDisposable
{
    void Write(byte[] data);
    int Read(byte[] buffer);

    /// <summary>Drops stale input reports so a write/read exchange starts clean.</summary>
    void DiscardPending(int timeoutMs);
}

public interface IHidLinkFactory
{
    IHidLink Open(string devicePath, int timeoutMs);
}

/// <summary>Enumerates HID interfaces and reads the OMNI receiver's paired-device list.</summary>
public interface IHidDeviceCatalog
{
    IReadOnlyList<HidInterfaceInfo> Interfaces(ushort vendorId);

    /// <summary>PIDs of paired devices reported by an OMNI discovery collection (mi_02&amp;col01).</summary>
    IReadOnlyList<ushort> ReadOmniPairingProductIds(string discoveryDevicePath);
}
