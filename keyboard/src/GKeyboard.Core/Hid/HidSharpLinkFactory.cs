using GKeyboard.Logging;
using HidSharp;

namespace GKeyboard.Hid;

/// <summary>HidSharpCore implementation of the transport. Windows-only.</summary>
public sealed class HidSharpLinkFactory : IHidLinkFactory, IHidDeviceCatalog
{
    private readonly ILog _log;

    public HidSharpLinkFactory(ILog? log = null)
    {
        _log = log ?? NullLog.Instance;
    }

    public IHidLink Open(string devicePath, int timeoutMs)
    {
        HidDevice device;
        try
        {
            device = DeviceList.Local.GetHidDevices().FirstOrDefault(d => d.DevicePath == devicePath)
                     ?? throw new IOException("HID device not found.");
        }
        catch (Exception e)
        {
            throw new IOException("HID device was not found on your machine: " + e.Message, e);
        }

        var config = new OpenConfiguration();
        config.SetOption(OpenOption.Interruptible, true);
        config.SetOption(OpenOption.Exclusive, false);
        config.SetOption(OpenOption.Priority, 10);

        var stream = device.Open(config);
        stream.ReadTimeout = timeoutMs;
        stream.WriteTimeout = timeoutMs;
        _log.Write($"Opened {devicePath}");
        return new HidSharpLink(stream, device.GetMaxInputReportLength(), _log);
    }

    public IReadOnlyList<HidInterfaceInfo> Interfaces(ushort vendorId)
    {
        var list = new List<HidInterfaceInfo>();
        try
        {
            foreach (var device in DeviceList.Local.GetHidDevices(vendorId))
            {
                try
                {
                    list.Add(new HidInterfaceInfo(
                        device.DevicePath,
                        (ushort)device.VendorID,
                        (ushort)device.ProductID,
                        device.GetMaxInputReportLength(),
                        device.GetMaxOutputReportLength()));
                }
                catch
                {
                    // a collection that cannot describe itself is not usable anyway
                }
            }
        }
        catch (Exception e)
        {
            _log.Write("HID enumeration failed: " + e.Message);
        }
        return list;
    }

    /// <summary>The OMNI discovery collection returns a list of paired PIDs, 4-byte slots from offset 5.</summary>
    public IReadOnlyList<ushort> ReadOmniPairingProductIds(string discoveryDevicePath)
    {
        var pids = new List<ushort>();
        try
        {
            using var link = Open(discoveryDevicePath, 2000);
            var request = new byte[64];
            request[0] = 0x01;
            request[1] = 0xA0;
            link.DiscardPending(1);
            link.Write(request);

            var response = new byte[64];
            int read = link.Read(response);
            if (read < 8) return pids;

            for (int offset = 5; offset + 3 < response.Length; offset += 4)
            {
                int pid = response[offset] | (response[offset + 1] << 8);
                if (pid == 0) break;
                pids.Add((ushort)pid);
            }
        }
        catch (Exception e)
        {
            _log.Write("OMNI pairing read failed: " + e.Message);
        }
        return pids;
    }

    private sealed class HidSharpLink : IHidLink
    {
        private readonly HidStream _stream;
        private readonly int _inputReportLength;
        private readonly ILog _log;

        public HidSharpLink(HidStream stream, int inputReportLength, ILog log)
        {
            _stream = stream;
            _inputReportLength = Math.Max(2, inputReportLength);
            _log = log;
        }

        public void Write(byte[] data)
        {
            _stream.Write(data);
            _stream.Flush();
        }

        public int Read(byte[] buffer) => _stream.Read(buffer);

        public void DiscardPending(int timeoutMs)
        {
            int saved = _stream.ReadTimeout;
            _stream.ReadTimeout = timeoutMs;
            try
            {
                byte[] buffer = new byte[_inputReportLength];
                while (true)
                {
                    try { _stream.Read(buffer); }
                    catch { break; }
                }
            }
            finally
            {
                _stream.ReadTimeout = saved;
            }
        }

        public void Dispose()
        {
            try { _stream.Dispose(); }
            catch (Exception e) { _log.Write("HID dispose failed: " + e.Message); }
        }
    }
}
