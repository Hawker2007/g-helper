using GKeyboard.Hid;
using GKeyboard.Logging;

namespace GKeyboard.Detection;

public sealed record DetectedKeyboard(KeyboardModel Model, string DevicePath);

/// <summary>
/// Finds supported keyboards in the HID device list. Uses interface paths/VID/PID only (no
/// report-descriptor parsing) so it stays cheap enough to run periodically.
/// </summary>
public sealed class KeyboardDetector
{
    private readonly IHidDeviceCatalog _catalog;
    private readonly ILog _log;

    public KeyboardDetector(IHidDeviceCatalog catalog, ILog? log = null)
    {
        _catalog = catalog;
        _log = log ?? NullLog.Instance;
    }

    public IReadOnlyList<DetectedKeyboard> FindAll()
    {
        var interfaces = _catalog.Interfaces(0x0B05);
        var found = new List<DetectedKeyboard>();

        foreach (var model in KeyboardModels.Direct)
        {
            var match = interfaces.FirstOrDefault(i => Matches(i, model));
            if (match is not null && found.All(f => f.DevicePath != match.DevicePath))
                found.Add(new DetectedKeyboard(model, match.DevicePath));
        }

        // OMNI: the dongle exposes the keyboard on mi_02&col02, but which model is paired has to be
        // read from the mi_02&col01 discovery collection
        foreach (var discovery in interfaces.Where(i =>
                     i.ProductId == KeyboardModels.OmniReceiverProductId &&
                     i.DevicePath.Contains("mi_02&col01", StringComparison.OrdinalIgnoreCase)))
        {
            IReadOnlyList<ushort> pairing;
            try
            {
                pairing = _catalog.ReadOmniPairingProductIds(discovery.DevicePath);
            }
            catch (Exception e)
            {
                // dongle asleep or gone: direct devices are still reported
                _log.Write("OMNI pairing read failed: " + e.Message);
                continue;
            }

            foreach (ushort pid in pairing)
            {
                var model = KeyboardModels.FromOmniPairProductId(pid);
                if (model is null) continue;

                string instance = OmniInstance(discovery.DevicePath);
                var keyboardInterface = interfaces.FirstOrDefault(i =>
                    Matches(i, model) && OmniInstance(i.DevicePath) == instance);

                if (keyboardInterface is null)
                {
                    _log.Write($"OMNI: paired {pid:X4} ({model.DisplayName}) has no col02 interface yet");
                    continue;
                }

                _log.Write($"OMNI: paired {pid:X4} -> {model.DisplayName}");
                found.Add(new DetectedKeyboard(model, keyboardInterface.DevicePath));
                break;
            }
        }

        return found;
    }

    public DetectedKeyboard? FindFirst() => FindAll().FirstOrDefault();

    public bool IsPresent(DetectedKeyboard detected)
    {
        var interfaces = _catalog.Interfaces(detected.Model.VendorId);
        return interfaces.Any(i => Matches(i, detected.Model));
    }

    private static bool Matches(HidInterfaceInfo info, KeyboardModel model) =>
        info.VendorId == model.VendorId &&
        info.ProductId == model.ProductId &&
        (model.PathFragment is null || info.DevicePath.Contains(model.PathFragment, StringComparison.OrdinalIgnoreCase));

    /// <summary>Dongle instance prefix shared by all collections of one OMNI receiver.</summary>
    public static string OmniInstance(string devicePath)
    {
        var parts = devicePath.Split('#');
        if (parts.Length < 3) return devicePath;
        int cut = parts[2].LastIndexOf('&');
        return cut > 0 ? parts[2][..cut] : parts[2];
    }
}
