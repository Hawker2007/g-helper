using GKeyboard;
using GKeyboard.Layouts;
using Xunit;

namespace GKeyboard.Core.Tests;

public class KeyboardLayoutTests
{
    public static IEnumerable<object[]> LayoutNames() =>
        KeyboardLayouts.All.Keys.Select(name => new object[] { name });

    [Fact]
    public void AllSixScopeIILayoutsAreRegistered()
    {
        string[] expected =
        {
            "StrixScopeII", "StrixScopeIIISO",
            "StrixScopeII96", "StrixScopeII96ISO",
            "StrixScopeII96Rx", "StrixScopeII96RxISO",
        };
        Assert.Equal(expected.OrderBy(x => x), KeyboardLayouts.All.Keys.OrderBy(x => x));
    }

    [Theory]
    [MemberData(nameof(LayoutNames))]
    public void LedIdMapMatchesGridSlotCount(string name)
    {
        var layout = KeyboardLayouts.All[name];

        // a mismatch silently paints the wrong key or drops LEDs
        Assert.Equal(layout.LedCount, layout.LedIds.Length);
        Assert.All(layout.LedIds, id => Assert.InRange(id, 0, 0xFF));

        // ISO maps from the device reuse one id for the two Enter keys, so uniqueness is only
        // expected on the Ansi variants
        if (!name.Contains("ISO"))
            Assert.Equal(layout.LedIds.Length, layout.LedIds.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(LayoutNames))]
    public void EveryGridKeyHasAWireCode(string name)
    {
        var layout = KeyboardLayouts.All[name];
        var unknown = layout.Rows.SelectMany(r => r)
            .Select(d => d.Name)
            .Where(n => KeyCatalog.TryCode(n) == 0)
            .Distinct()
            .ToArray();

        // Fn is a hardware key with no remap code; nothing else may be missing
        Assert.Equal(new[] { "Fn" }, unknown);
    }

    [Fact]
    public void VisualKeysMergeMultiLedSpaceBar()
    {
        var layout = KeyboardLayouts.All["StrixScopeII"];
        var space = layout.BuildVisualKeys(0).Single(k => k.Name == "Space");

        Assert.Equal(3, space.LedIndices.Count);
        Assert.Equal(new[] { 94, 95, 96 }, space.LedIndices);
        Assert.True(space.Width > 6f, "space should span the merged LEDs");
        Assert.Equal(KeyCatalog.Keys["Space"], space.WireCode);
    }

    [Fact]
    public void RxLayoutHasFiveLedSpaceBar()
    {
        var space = KeyboardLayouts.All["StrixScopeII96Rx"].BuildVisualKeys(0).Single(k => k.Name == "Space");
        Assert.Equal(5, space.LedIndices.Count);
        Assert.Equal(5, space.LedIndices.Distinct().Count());
    }

    [Fact]
    public void VisualKeyCountsMatchDistinctPhysicalKeys()
    {
        var keys = KeyboardLayouts.All["StrixScopeII"].BuildVisualKeys(0);
        Assert.True(keys.Count == 104, string.Join(",", keys.Select(k => k.Name)));
        Assert.Equal(106, keys.SelectMany(k => k.LedIndices).Count());
        Assert.All(keys, k => Assert.Equal(k.LedIndices.Count, k.LedIndices.Distinct().Count()));
        Assert.False(keys.Single(k => k.Name == "Fn").IsBindable);
        Assert.True(keys.Single(k => k.Name == "Esc").IsBindable);
    }

    [Fact]
    public void IsoLayoutAddsKeysAndShiftsEnter()
    {
        var ansi = KeyboardLayouts.All["StrixScopeII"];
        var iso = KeyboardLayouts.All["StrixScopeIIISO"];

        Assert.Equal(ansi.LedCount + 2, iso.LedCount);

        var isoRow = iso.Rows[3];
        Assert.Contains(isoRow, d => d.Name == "#");
        Assert.Contains(isoRow, d => d.Name == "Enter" && Math.Abs(d.Width - 1.25f) < 0.001f);
        Assert.DoesNotContain(iso.Rows[2], d => d.Name == "\\");
        Assert.Contains(iso.Rows[2], d => d.Name == "Enter" && Math.Abs(d.Width - 1.5f) < 0.001f);

        Assert.Contains(iso.Rows[4], d => d.Name == "<");
        Assert.Contains(iso.Rows[4], d => d.Name == "Shift" && Math.Abs(d.Width - 1.25f) < 0.001f);
    }

    [Fact]
    public void IsoRxLayoutKeepsRxBottomRow()
    {
        var iso = KeyboardLayouts.All["StrixScopeII96RxISO"];
        Assert.Equal(102 + 2, iso.LedCount);
        Assert.Equal(16, iso.Rows[^1].Length);
        Assert.Equal(5, iso.Rows[^1].Count(d => d.Name == "Space"));
    }

    [Fact]
    public void ResolvePicksIsoVariantFromFactoryLayoutId()
    {
        Assert.Same(KeyboardLayouts.All["StrixScopeII96"], KeyboardLayouts.Resolve(KeyboardModels.StrixScopeII96Wireless, 17));
        Assert.Same(KeyboardLayouts.All["StrixScopeII96ISO"], KeyboardLayouts.Resolve(KeyboardModels.StrixScopeII96Wireless, 3));
        Assert.Same(KeyboardLayouts.All["StrixScopeII96RxISO"], KeyboardLayouts.Resolve(KeyboardModels.StrixScopeII96RxWirelessOmni, 4));
        Assert.Same(KeyboardLayouts.All["StrixScopeII"], KeyboardLayouts.Resolve(KeyboardModels.StrixScopeII, -1));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(18)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(23)]
    [InlineData(25)]
    public void IsoLayoutIdsAreIso(int layoutId) => Assert.True(KeyCatalog.IsIsoLayout(layoutId));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(9)]
    [InlineData(17)]
    public void NonIsoLayoutIdsAreAnsi(int layoutId) => Assert.False(KeyCatalog.IsIsoLayout(layoutId));

    [Fact]
    public void RegionalLegendsReplaceCaps()
    {
        Assert.Equal("Z", KeyCatalog.Legend("Y", 3));
        Assert.Equal("Y", KeyCatalog.Legend("Z", 3));
        Assert.Equal("Alt Gr", KeyCatalog.Legend("Right Alt", 3));
        Assert.Equal("Ctrl", KeyCatalog.Legend("Right Ctrl", 17));
        Assert.Equal("5", KeyCatalog.Legend("Num 5", 3));
        Assert.Equal("Num", KeyCatalog.Legend("Num", 3));
    }

    [Fact]
    public void KeyCatalogSpecialCodes()
    {
        Assert.Equal(0xC101, KeyCatalog.Combos[0].Code);
        Assert.Equal(12, KeyCatalog.Combos.Length);
        Assert.Equal(KeyCatalog.Combos[0].Code, KeyCatalog.ComboByCode(0xC101)!.Code);
        Assert.True(KeyCatalog.IsLaunchCode(0xC200));
        Assert.True(KeyCatalog.IsLaunchCode(0xC203));
        Assert.False(KeyCatalog.IsLaunchCode(0xC204));
        Assert.Equal(0x01F0, KeyCatalog.MouseTargets["Mouse Left"]);
        Assert.Throws<KeyNotFoundException>(() => KeyCatalog.Code("Nope"));
    }
}
