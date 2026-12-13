using GKeyboard;
using GKeyboard.Hid;
using GKeyboard.Layouts;
using GKeyboard.Logging;
using GKeyboard.Protocol;
using GKeyboard.Settings;
using Xunit;

namespace GKeyboard.Core.Tests;

public class KeyboardControllerTests
{
    private static KeyboardController Create(
        KeyboardModel model,
        FakeFactory factory,
        MemoryKeyboardSettingsStore store,
        string path = TestDevice.WiredPath,
        ISleeper? sleeper = null) =>
        new(model, path, factory, store, NullLog.Instance, sleeper ?? new NoSleep(), factory);

    [Fact]
    public void ConnectReadsDeviceStateWithoutRestoringStaticLighting()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);

        Assert.True(mock.Controller.Connect());

        var status = mock.Controller.GetStatus();
        Assert.True(status.Connected);
        Assert.True(status.Ready);
        Assert.False(status.Standby);
        Assert.Equal(1, status.Profile);
        Assert.Equal(17, status.MultiLayout);
        Assert.False(status.IsoLayout);
        Assert.Equal(106, mock.Controller.LedCount);

        // no stored lighting means the device keeps its own effect
        Assert.DoesNotContain(mock.Factory.Link.Writes, p => p[1] == 0x51 && p[2] == 0x2C);
    }

    [Fact]
    public void WirelessConnectReadsBattery()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);
        mock.Factory.Link.BatteryPercent = 74;
        mock.Factory.Link.PowerOffValue = (byte)PowerOffSetting.Minutes10;

        Assert.True(mock.Controller.Connect());

        var status = mock.Controller.GetStatus();
        Assert.Equal(74, status.BatteryPercent);
        Assert.False(status.Charging);
        Assert.Equal(PowerOffSetting.Minutes10, status.PowerOff);
    }

    [Fact]
    public void IsoLayoutIsSelectedFromTheFactoryLayoutId()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);
        mock.Factory.Link.MultiLayoutId = 3;

        Assert.True(mock.Controller.Connect());
        Assert.True(mock.Controller.IsIso);
        Assert.Equal("StrixScopeII96ISO", mock.Controller.Layout.Name);
        Assert.Equal(102, mock.Controller.LedCount);
    }

    [Fact]
    public void OmniConnectRetriesAndKeepsWorkingKeyboard()
    {
        var factory = new FakeFactory();
        var sleeper = new NoSleep();
        var store = new MemoryKeyboardSettingsStore();
        var controller = Create(KeyboardModels.StrixScopeII96WirelessOmni, factory, store, TestDevice.OmniKeyboardPath, sleeper);

        Assert.True(controller.Connect());
        Assert.True(controller.GetStatus().Ready);
        Assert.Empty(sleeper.Calls); // probe answered first time
    }

    [Fact]
    public void OmniAsleepIsSkippedInsteadOfShowingPhantomKeyboard()
    {
        var factory = new FakeFactory();
        factory.Link.ForceStandby = true;
        var sleeper = new NoSleep();
        var controller = Create(KeyboardModels.StrixScopeII96WirelessOmni, factory, store: new MemoryKeyboardSettingsStore(),
            path: TestDevice.OmniKeyboardPath, sleeper: sleeper);

        Assert.False(controller.Connect());
        Assert.False(controller.GetStatus().Connected);

        // 12 probe attempts plus 4 readiness (battery) attempts
        Assert.Equal(16, sleeper.Calls.Count);
        Assert.All(sleeper.Calls, ms => Assert.Equal(250, ms));
        Assert.True(factory.Link.Disposed);
    }

    [Fact]
    public void ApplyLightingSendsAuraPacketAndSavesWhenAsked()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        var state = new LightingState(LightingMode.Static, new Rgb(10, 20, 30), Rgb.Black, Rgb.Black,
            AnimationSpeed.Fast, 80, Array.Empty<Rgb>());

        Assert.True(mock.Controller.ApplyLighting(state, save: true));

        var aura = mock.Factory.Link.Writes[0];
        Assert.Equal(0x51, aura[1]);
        Assert.Equal(0x2C, aura[2]);
        Assert.Equal(80, aura[6]);
        Assert.Equal(new byte[] { 10, 20, 30 }, aura[10..13]);
        Assert.Contains(mock.Factory.Link.Writes, p => p[1] == 0x50 && p[2] == 0x55);

        var stored = mock.Controller.GetLighting();
        Assert.Equal(LightingMode.Static, stored.Mode);
        Assert.Equal(new Rgb(10, 20, 30), stored.Color1);
        Assert.Equal(80, stored.Brightness);
        Assert.Equal(106, stored.KeyColors.Count);
    }

    [Fact]
    public void WaveOnChunkedModelSendsChunkSequence()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        var state = new LightingState(LightingMode.Wave, Rgb.Red, Rgb.Black, Rgb.Black,
            AnimationSpeed.Normal, 60, Array.Empty<Rgb>());

        Assert.True(mock.Controller.ApplyLighting(state, save: false));

        Assert.Equal(3, mock.Factory.Link.Writes.Count);
        Assert.Equal(new byte[] { 0x02, 0x01, 0x00 }, mock.Factory.Link.Writes.Select(p => p[4]).ToArray());
        Assert.All(mock.Factory.Link.Writes, p => Assert.Equal(KeyboardModels.StrixScopeII.PacketSize, p.Length));
    }

    [Fact]
    public void DirectLightingChunksIntoFourteenKeyPackets()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        var colors = Enumerable.Range(0, 106).Select(i => new Rgb((byte)(i + 1), (byte)i, 0)).ToArray();
        Assert.True(mock.Controller.SetLedColors(colors));

        var packets = mock.Factory.Link.Writes.Where(p => p[1] == 0xC0).ToArray();
        Assert.Equal(8, packets.Length);
        Assert.All(packets.Take(7), p => Assert.Equal(14, p[3]));
        Assert.Equal(8, packets[^1][3]);

        var stored = mock.Controller.GetKeyColors();
        Assert.Equal(106, stored.Count);
        Assert.Equal(colors[0], stored[0]);
        Assert.Equal(colors[105], stored[105]);
    }

    [Fact]
    public void SingleColorFallsBackToStaticEffect()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        Assert.True(mock.Controller.SetLedColors(Enumerable.Repeat(Rgb.White, 106).ToArray()));

        var packet = Assert.Single(mock.Factory.Link.Writes);
        Assert.Equal(0x51, packet[1]);
        Assert.Equal(0x2C, packet[2]);
        Assert.Equal(0, packet[7]); // static single colour uses the plain colour mode
        Assert.Equal(new byte[] { 255, 255, 255 }, packet[10..13]);
    }

    [Fact]
    public void StoredDirectLightingReplaysOnConnect()
    {
        var store = new MemoryKeyboardSettingsStore();
        var settings = new KeyboardSettingsService(store);
        var colors = Enumerable.Range(0, 106).Select(i => new Rgb((byte)i, (byte)(255 - i), 7)).ToArray();
        settings.StoreLighting(KeyboardModels.StrixScopeII.Id, 0,
            new LightingState(LightingMode.Direct, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 90, colors));

        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath, store);
        mock.Factory.Link.ProfileByte = 6; // device reports internal profile 0 as 6

        Assert.True(mock.Controller.Connect());
        Assert.Equal(0, mock.Controller.GetStatus().Profile);

        var direct = mock.Factory.Link.Writes.Where(p => p[1] == 0xC0 && p[2] == 0x81).ToArray();
        Assert.Equal(8, direct.Length);
        Assert.Equal(90 * colors[0].G / 100, direct[0][7]);
    }

    [Fact]
    public void SaveLightingWhenNotConnectedFails()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        Assert.False(mock.Controller.SaveLighting());
        Assert.False(mock.Controller.ApplyLighting(
            new LightingState(LightingMode.Static, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100, Array.Empty<Rgb>()), true));
        Assert.False(mock.Controller.SetProfile(2));
        Assert.False(mock.Controller.SetKeyBinding(0x1F, 0xB7));
        Assert.False(mock.Controller.SetEnergySettings(20, PowerOffSetting.Minutes5));
        Assert.False(mock.Controller.ReadBattery());
    }

    [Fact]
    public void ProfileSwitchUsesVendorCommandAndPersists()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        Assert.True(mock.Controller.SetProfile(3));
        PacketAssert.StartsWith(mock.Factory.Link.Writes[0], 0x00, 0x51, 0x00, 0x00, 0x00, 0x03);
        Assert.Equal(3, mock.Controller.GetStatus().Profile);
        Assert.Equal(3, mock.Controller.Settings.GetActiveProfile(KeyboardModels.StrixScopeII.Id));

        Assert.False(mock.Controller.SetProfile(7));
    }

    [Fact]
    public void ReadProfileRaisesProfileChangedOnHardwareSwitch()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();

        int raised = 0;
        mock.Controller.ProfileChanged += (_, _) => raised++;

        mock.Factory.Link.ProfileByte = 4;
        Assert.True(mock.Controller.ReadProfile());
        Assert.Equal(4, mock.Controller.GetStatus().Profile);
        Assert.Equal(1, raised);

        Assert.True(mock.Controller.ReadProfile());
        Assert.Equal(1, raised);
    }

    [Fact]
    public void HostDrivenEffectIsReportedAsDirect()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Factory.Link.DeviceEffect = 0xF1;

        mock.Controller.Connect();
        Assert.Equal(LightingMode.Direct, mock.Controller.GetStatus().DeviceMode);
    }

    [Fact]
    public void BatteryStandbyThenWakeTriggersReplayEdge()
    {
        var store = new MemoryKeyboardSettingsStore();
        var settings = new KeyboardSettingsService(store);
        var colors = Enumerable.Range(0, 106).Select(i => new Rgb((byte)i, 1, 2)).ToArray();
        settings.StoreLighting(KeyboardModels.StrixScopeII96Wireless.Id, 0,
            new LightingState(LightingMode.Direct, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100, colors));

        var factory = new FakeFactory();
        factory.Link.ProfileByte = 6;
        factory.Link.ForceStandby = true;

        var controller = Create(KeyboardModels.StrixScopeII96Wireless, factory, store, TestDevice.WirelessPath);

        Assert.False(controller.Connect());
        Assert.False(controller.GetStatus().Ready);
        Assert.True(controller.GetStatus().Standby);
        Assert.True(controller.IsAsleep);

        int ready = 0;
        controller.ReadyChanged += (_, _) => ready++;

        factory.Link.ForceStandby = false;
        factory.Link.BatteryPercent = 66;
        factory.Link.Writes.Clear();
        controller.Refresh();

        var status = controller.GetStatus();
        Assert.True(status.Ready);
        Assert.False(status.Standby);
        Assert.Equal(66, status.BatteryPercent);
        Assert.False(controller.IsAsleep);

        // both the ready transition and the wake replay edge fire
        Assert.Equal(2, ready);
        Assert.Contains(factory.Link.Writes, p => p[1] == 0xC0 && p[2] == 0x81);
    }

    [Fact]
    public void WakeReplayRetriesWhenTheChannelIsStillComingUp()
    {
        var store = new MemoryKeyboardSettingsStore();
        var settings = new KeyboardSettingsService(store);
        var colors = Enumerable.Range(0, 106).Select(i => new Rgb((byte)i, 1, 2)).ToArray();
        settings.StoreLighting(KeyboardModels.StrixScopeII96Wireless.Id, 0,
            new LightingState(LightingMode.Direct, Rgb.Red, Rgb.Black, Rgb.Black, AnimationSpeed.Normal, 100, colors));

        var factory = new FakeFactory();
        factory.Link.ProfileByte = 6;
        factory.Link.ForceStandby = true;
        var sleeper = new NoSleep();
        var controller = Create(KeyboardModels.StrixScopeII96Wireless, factory, store, TestDevice.WirelessPath, sleeper);

        Assert.False(controller.Connect());

        factory.Link.ForceStandby = false;
        factory.Link.FailDirectWriteCount = 1; // first replay write times out, the retry must go through
        factory.Link.Writes.Clear();
        controller.Refresh();

        Assert.Contains(1000, sleeper.Calls);
        Assert.Contains(factory.Link.Writes, p => p[1] == 0xC0 && p[2] == 0x81);
    }

    [Fact]
    public void SilentlyUnreachableChannelIsFlaggedForReopen()
    {
        var factory = new FakeFactory();
        var controller = Create(KeyboardModels.StrixScopeII96Wireless, factory,
            new MemoryKeyboardSettingsStore(), TestDevice.WirelessPath);

        factory.Link.FailReads = true;
        Assert.False(controller.Connect());
        Assert.True(controller.GetStatus().Connected); // the handle is open, it just never answers
        Assert.False(controller.NeedsReopen);          // a fresh handle gets a few polls first

        controller.Refresh();
        controller.Refresh();
        Assert.False(controller.NeedsReopen);

        controller.Refresh();
        Assert.True(controller.NeedsReopen);

        controller.Disconnect();
        Assert.False(controller.NeedsReopen);
    }

    [Fact]
    public void ChargerSwitchRaisesReadyEdgeWithoutReplayingStatic()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);
        mock.Factory.Link.Charging = 0;

        Assert.True(mock.Controller.Connect());

        int ready = 0;
        mock.Controller.ReadyChanged += (_, _) => ready++;

        mock.Factory.Link.Charging = 1;
        mock.Controller.Refresh();
        Assert.Equal(1, ready);

        mock.Controller.Refresh();
        Assert.Equal(1, ready); // no new edge while charging stays on
    }

    [Fact]
    public void KeyBindingIsSentAndPersisted()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        Assert.True(mock.Controller.SetKeyBinding(0x1F, 0xB7));
        PacketAssert.StartsWith(mock.Factory.Link.Writes[0], 0x00, 0x51, 0x20, 0x1F, 0x00, 0xB7, 0x00);
        Assert.Equal((ushort)0xB7, mock.Controller.GetKeyBinding(0x1F));
        Assert.Equal((ushort)0xB7, mock.Controller.GetBindings()[0x1F]);
    }

    [Fact]
    public void KeyComboIsSentAndPersisted()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        ushort[] keys = { KeyCatalog.Keys["Ctrl"], KeyCatalog.Keys["C"] };
        Assert.True(mock.Controller.SetKeyCombo(0x1F, 0xC101, keys));

        Assert.Equal(0x18, mock.Factory.Link.Writes[0][2]);
        PacketAssert.StartsWith(mock.Factory.Link.Writes[0], 0x00, 0x51, 0x18, 0x02, 0x00, 0x1F);
        Assert.Equal(0x53, mock.Factory.Link.Writes[1][1]);
        Assert.Equal((ushort)0xC101, mock.Controller.GetKeyBinding(0x1F));
    }

    [Fact]
    public void ResetAllBindingsRemapsEveryStoredKey()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();

        mock.Controller.SetKeyBinding(0x1F, 0xB7);
        mock.Controller.SetKeyBinding(0x20, 0xC101);
        mock.Factory.Link.Writes.Clear();

        Assert.True(mock.Controller.ResetAllBindings());

        var bindings = mock.Factory.Link.Writes.Where(p => p[1] == 0x51 && p[2] == 0x20).ToArray();
        Assert.Equal(2, bindings.Length);
        Assert.All(bindings, p => Assert.Equal(p[3], p[5]));
        Assert.Empty(mock.Controller.GetBindings());
        Assert.Contains(mock.Factory.Link.Writes, p => p[1] == 0x50 && p[2] == 0x55);
    }

    [Fact]
    public void EnergySettingsAreSentAndPersisted()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        Assert.True(mock.Controller.SetEnergySettings(25, PowerOffSetting.Minutes10));

        Assert.Equal(2, mock.Factory.Link.Writes.Count);
        PacketAssert.StartsWith(mock.Factory.Link.Writes[0], 0x00, 0x51, 0x37, 0x00, 0x00, 25);
        PacketAssert.StartsWith(mock.Factory.Link.Writes[1], 0x00, 0x51, 0x38, 0x00, 0x00, 0x04);

        var energy = mock.Controller.Settings.GetEnergy(KeyboardModels.StrixScopeII96Wireless.Id);
        Assert.Equal(25, energy.LowBatteryWarning);
        Assert.Equal((int)PowerOffSetting.Minutes10, energy.PowerOff);
        Assert.Equal(PowerOffSetting.Minutes10, mock.Controller.GetStatus().PowerOff);
    }

    [Fact]
    public void LowBatteryAlertPersistsWhenTheFirmwareDoesNotAckTheWrite()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);
        mock.Controller.Connect();
        mock.Factory.Link.Writes.Clear();

        // the Scope II 96 answers 51 38 but stays silent for 51 37; the level is not queryable either
        mock.Factory.Link.SilentRequests.Add((EnergyProtocol.Command, EnergyProtocol.LowBatterySubCommand));

        mock.Controller.SetEnergySettings(30, PowerOffSetting.Minutes3);

        Assert.Contains(mock.Factory.Link.Writes,
            p => p[1] == EnergyProtocol.Command && p[2] == EnergyProtocol.LowBatterySubCommand && p[5] == 30);

        var energy = mock.Controller.Settings.GetEnergy(KeyboardModels.StrixScopeII96Wireless.Id);
        Assert.Equal(30, energy.LowBatteryWarning);
        Assert.Equal((int)PowerOffSetting.Minutes3, energy.PowerOff);
    }

    [Fact]
    public void PowerOffIsUnknownUntilTheDeviceReportsIt()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII96Wireless, TestDevice.WirelessPath);

        Assert.False(mock.Controller.PowerOffKnown);

        mock.Factory.Link.PowerOffValue = (byte)PowerOffSetting.Minutes5;
        Assert.True(mock.Controller.Connect());

        Assert.True(mock.Controller.PowerOffKnown);
        Assert.Equal(PowerOffSetting.Minutes5, mock.Controller.GetStatus().PowerOff);
    }

    [Fact]
    public void LaunchCommandsPersist()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        Assert.Equal("", mock.Controller.GetLaunchCommand(1));
        mock.Controller.SetLaunchCommand(1, "notepad.exe");
        Assert.Equal("notepad.exe", mock.Controller.GetLaunchCommand(1));
    }

    [Fact]
    public void DisposeClosesTheLink()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Controller.Dispose();

        Assert.True(mock.Factory.Link.Disposed);
        Assert.False(mock.Controller.GetStatus().Connected);
        Assert.False(mock.Controller.ApplyLighting(LightingState.CreateDefault(106), true));
    }

    [Fact]
    public void ReconnectAfterDisconnectWorks()
    {
        var mock = TestDevice.Create(KeyboardModels.StrixScopeII, TestDevice.WiredPath);
        mock.Controller.Connect();
        mock.Controller.Disconnect();
        Assert.True(mock.Controller.Reconnect());
        Assert.True(mock.Controller.GetStatus().Ready);
    }
}
