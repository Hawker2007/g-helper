using GKeyboard;
using GKeyboard.Hid;
using GKeyboard.Logging;
using GKeyboard.Protocol;
using GKeyboard.Settings;
using Xunit;

namespace GKeyboard.Core.Tests;

/// <summary>In-memory keyboard. Answers query packets with plausible data and acks everything else.</summary>
public sealed class FakeLink : IHidLink
{
    public List<byte[]> Writes { get; } = new();
    public Queue<byte[]> ScriptedResponses { get; } = new();
    public bool Disposed { get; private set; }
    public bool FailWrites { get; set; }
    public bool FailReads { get; set; }
    public int FailDirectWriteCount { get; set; }
    public bool ForceStandby { get; set; }

    /// <summary>Command/sub-command pairs the firmware does not answer (e.g. 51 37 on Scope II 96).</summary>
    public HashSet<(byte Command, byte SubCommand)> SilentRequests { get; } = new();

    public byte ProfileByte { get; set; } = 1;
    public byte DeviceEffect { get; set; } = 0;
    public byte BatteryPercent { get; set; } = 80;
    public byte Charging { get; set; } = 0;
    public byte PowerOffValue { get; set; } = 0xFF;
    public byte MultiLayoutId { get; set; } = 17;

    public void Write(byte[] data)
    {
        if (FailWrites) throw new IOException("write failed");

        // per-key packets (C0) can be failed a few times to simulate the vendor channel still
        // coming up right after a wake
        if (FailDirectWriteCount > 0 && data.Length > 1 && data[1] == 0xC0)
        {
            FailDirectWriteCount--;
            throw new IOException("per-key write failed");
        }

        Writes.Add(data);
    }

    public int Read(byte[] buffer)
    {
        if (FailReads) throw new IOException("read failed");

        byte[]? request = Writes.LastOrDefault();
        if (request is not null && request.Length > 2 && SilentRequests.Contains((request[1], request[2])))
            return 0;

        byte[] response = ScriptedResponses.Count > 0
            ? ScriptedResponses.Dequeue()
            : RespondTo(request);

        Array.Copy(response, buffer, Math.Min(response.Length, buffer.Length));
        return buffer.Length;
    }

    private byte[] RespondTo(byte[]? request)
    {
        if (ForceStandby) return new byte[] { 0x00, 0xFF, 0xAA };

        byte[] response = new byte[65];
        if (request is null) return response;

        response[0] = request[0];
        response[1] = request[1];
        response[2] = request[2];

        if (request[1] == QueryProtocol.QueryCommand && request[2] == QueryProtocol.PowerQuerySubCommand)
        {
            response[6] = BatteryPercent;
            response[7] = PowerOffValue;
            response[9] = Charging;
        }
        else if (request[1] == QueryProtocol.QueryCommand && request[2] == QueryProtocol.ProfileQuerySubCommand)
        {
            response[5] = 0x55;
            response[10] = DeviceEffect;
            response[11] = ProfileByte;
        }
        else if (request[1] == QueryProtocol.QueryCommand && request[2] == QueryProtocol.MultiLayoutQuerySubCommand)
        {
            response[6] = MultiLayoutId;
        }
        else if (request[1] == QueryProtocol.SaveCommand)
        {
            response[1] = QueryProtocol.SaveCommand;
            response[2] = QueryProtocol.SaveSubCommand;
        }

        return response;
    }

    public void DiscardPending(int timeoutMs) { }

    public void Dispose() => Disposed = true;
}

public sealed class FakeFactory : IHidLinkFactory, IHidDeviceCatalog
{
    public FakeLink Link { get; } = new();
    public List<HidInterfaceInfo> Devices { get; } = new();
    public List<ushort> OmniPairing { get; } = new();
    public bool OmniPairingThrows { get; set; }

    public IHidLink Open(string devicePath, int timeoutMs) => Link;

    public IReadOnlyList<HidInterfaceInfo> Interfaces(ushort vendorId) =>
        Devices.Where(d => d.VendorId == vendorId).ToArray();

    public IReadOnlyList<ushort> ReadOmniPairingProductIds(string discoveryDevicePath)
    {
        if (OmniPairingThrows) throw new IOException("dongle asleep");
        return OmniPairing.ToArray();
    }
}

public sealed class NoSleep : ISleeper
{
    public List<int> Calls { get; } = new();
    public void Sleep(int milliseconds) => Calls.Add(milliseconds);
}

public static class TestDevice
{
    public const string WiredPath = @"\\?\hid#vid_0b05&pid_1ab3#1&2f0e7a1c&0&0000#{mi_01}";
    public const string WirelessPath = @"\\?\hid#vid_0b05&pid_1aae#1&2f0e7a1c&0&0000#{mi_01}";
    public const string OmniDiscoveryPath = @"\\?\hid#vid_0b05&pid_1ace&mi_02&col01#9&1a2b3c4d&0&0000#";
    public const string OmniKeyboardPath = @"\\?\hid#vid_0b05&pid_1ace&mi_02&col02#9&1a2b3c4d&0&0000#";

    public static MockKeyboard Create(KeyboardModel model, string path, MemoryKeyboardSettingsStore? store = null)
    {
        var factory = new FakeFactory();
        store ??= new GKeyboard.Settings.MemoryKeyboardSettingsStore();
        var controller = new KeyboardController(model, path, factory, store, NullLog.Instance, new NoSleep(), factory);
        return new MockKeyboard(controller, factory, store);
    }
}

public sealed record MockKeyboard(KeyboardController Controller, FakeFactory Factory, GKeyboard.Settings.MemoryKeyboardSettingsStore Store);

public static class PacketAssert
{
    /// <summary>Controller packets are padded to the model report size before they hit the link.</summary>
    public static void StartsWith(byte[] actual, params byte[] expected) =>
        Assert.Equal(expected, actual.Take(expected.Length).ToArray());
}
