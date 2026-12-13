using GKeyboard;
using GKeyboard.Detection;
using GKeyboard.Hid;
using GKeyboard.Logging;
using Xunit;

namespace GKeyboard.Core.Tests;

public class KeyboardDetectorTests
{
    private static HidInterfaceInfo Device(ushort pid, string path, ushort vid = 0x0B05) =>
        new(path, vid, pid, 64, 65);

    [Fact]
    public void FindsDirectlyConnectedScopeII()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1AB3, TestDevice.WiredPath));
        factory.Devices.Add(Device(0x1AB5, @"\\?\hid#vid_0b05&pid_1ab5#1&1&0&0000#{mi_01}"));

        var found = new KeyboardDetector(factory, NullLog.Instance).FindAll();

        Assert.Equal(2, found.Count);
        Assert.Contains(found, f => f.Model.Id == "StrixScopeII");
        Assert.Contains(found, f => f.Model.Id == "StrixScopeIIRx");
        Assert.All(found, f => Assert.EndsWith("mi_01}", f.DevicePath));
    }

    [Fact]
    public void DetectsWirelessModelsOnTheirOwnReceiver()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1AAE, TestDevice.WirelessPath));

        var found = new KeyboardDetector(factory, NullLog.Instance).FindAll();
        var match = Assert.Single(found);
        Assert.Same(KeyboardModels.StrixScopeII96Wireless, match.Model);
        Assert.Equal(TestDevice.WirelessPath, match.DevicePath);
        Assert.Empty(factory.OmniPairing);
    }

    [Fact]
    public void ResolvesOmniPairedKeyboardAndUsesCol02Channel()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniKeyboardPath));
        factory.OmniPairing.Add(0x1AB0);

        var found = new KeyboardDetector(factory, NullLog.Instance).FindAll();
        var match = Assert.Single(found);
        Assert.Same(KeyboardModels.StrixScopeII96WirelessOmni, match.Model);
        Assert.Equal(TestDevice.OmniKeyboardPath, match.DevicePath);
    }

    [Fact]
    public void ResolvesRxOmniModel()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniKeyboardPath));
        factory.OmniPairing.Add(0x1B7A);

        var match = Assert.Single(new KeyboardDetector(factory, NullLog.Instance).FindAll());
        Assert.Same(KeyboardModels.StrixScopeII96RxWirelessOmni, match.Model);
    }

    [Fact]
    public void OmniWithoutKeyboardCollectionIsSkipped()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.OmniPairing.Add(0x1AB0);

        Assert.Empty(new KeyboardDetector(factory, NullLog.Instance).FindAll());
    }

    [Fact]
    public void OmniKeyboardCollectionFromAnotherDongleIsSkipped()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.Devices.Add(Device(0x1ACE, @"\\?\hid#vid_0b05&pid_1ace&mi_02&col02#7&ffffffff&0&0000#"));
        factory.OmniPairing.Add(0x1AB0);

        Assert.Empty(new KeyboardDetector(factory, NullLog.Instance).FindAll());
    }

    [Fact]
    public void OmniWithUnknownPairedPidIsIgnored()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniKeyboardPath));
        factory.OmniPairing.Add(0x1A85); // Azoth, not part of this app

        Assert.Empty(new KeyboardDetector(factory, NullLog.Instance).FindAll());
    }

    [Fact]
    public void PairingFailureDoesNotBreakDirectDetection()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniDiscoveryPath));
        factory.Devices.Add(Device(0x1ACE, TestDevice.OmniKeyboardPath));
        factory.Devices.Add(Device(0x1AB3, TestDevice.WiredPath));
        factory.OmniPairingThrows = true;

        var found = new KeyboardDetector(factory, NullLog.Instance).FindAll();
        var match = Assert.Single(found);
        Assert.Same(KeyboardModels.StrixScopeII, match.Model);
    }

    [Fact]
    public void UnrelatedVendorDevicesAreIgnored()
    {
        var factory = new FakeFactory();
        factory.Devices.Add(Device(0x1AB3, TestDevice.WiredPath, vid: 0x046D));
        factory.Devices.Add(Device(0x1AB3, @"\\?\hid#vid_0b05&pid_1ab3#1&1&0&0000#mi_00"));

        Assert.Empty(new KeyboardDetector(factory, NullLog.Instance).FindAll());
    }

    [Fact]
    public void IsPresentUsesTheInterfacePath()
    {
        var factory = new FakeFactory();
        var detector = new KeyboardDetector(factory, NullLog.Instance);
        var detected = new DetectedKeyboard(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);

        Assert.False(detector.IsPresent(detected));
        factory.Devices.Add(Device(0x1AAE, TestDevice.WirelessPath));
        Assert.True(detector.IsPresent(detected));
    }

    [Fact]
    public void OmniInstanceGroupsCollectionsOfOneDongle()
    {
        Assert.Equal(
            KeyboardDetector.OmniInstance(TestDevice.OmniDiscoveryPath),
            KeyboardDetector.OmniInstance(TestDevice.OmniKeyboardPath));
        Assert.NotEqual(
            KeyboardDetector.OmniInstance(TestDevice.OmniDiscoveryPath),
            KeyboardDetector.OmniInstance(@"\\?\hid#vid_0b05&pid_1ace&mi_02&col02#7&ffffffff&0&0000#"));
    }
}
