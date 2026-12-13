namespace GKeyboard.Layouts;

/// <summary>
/// Keyboard key names to the vendor wire codes used for remapping, plus binding targets and
/// the per-production-layout legends shown on the visual grid.
/// </summary>
public static class KeyCatalog
{
    /// <summary>Single source of truth: key name -> wire code.</summary>
    public static readonly IReadOnlyDictionary<string, ushort> Keys = new Dictionary<string, ushort>
    {
        ["A"] = 0x1F, ["B"] = 0x32, ["C"] = 0x30, ["D"] = 0x21, ["E"] = 0x13, ["F"] = 0x22,
        ["G"] = 0x23, ["H"] = 0x24, ["I"] = 0x18, ["J"] = 0x25, ["K"] = 0x26, ["L"] = 0x27,
        ["M"] = 0x34, ["N"] = 0x33, ["O"] = 0x19, ["P"] = 0x1A, ["Q"] = 0x11, ["R"] = 0x14,
        ["S"] = 0x20, ["T"] = 0x15, ["U"] = 0x17, ["V"] = 0x31, ["W"] = 0x12, ["X"] = 0x2F,
        ["Y"] = 0x16, ["Z"] = 0x2E, ["1"] = 0x02, ["2"] = 0x03, ["3"] = 0x04, ["4"] = 0x05,
        ["5"] = 0x06, ["6"] = 0x07, ["7"] = 0x08, ["8"] = 0x09, ["9"] = 0x0A, ["0"] = 0x0B,
        ["Enter"] = 0x2B, ["Esc"] = 0x6E, ["Bksp"] = 0x0F, ["Tab"] = 0x10, ["Space"] = 0x3D, ["-"] = 0x0C,
        ["="] = 0x0D, ["["] = 0x1B, ["]"] = 0x1C, ["\\"] = 0x1D, [";"] = 0x28, ["'"] = 0x29,
        ["`"] = 0x01, [","] = 0x35, ["."] = 0x36, ["/"] = 0x37, ["#"] = 0x2A, ["<"] = 0x2D,
        ["Caps"] = 0x1E, ["F1"] = 0x70, ["F2"] = 0x71, ["F3"] = 0x72, ["F4"] = 0x73, ["F5"] = 0x74,
        ["F6"] = 0x75, ["F7"] = 0x76, ["F8"] = 0x77, ["F9"] = 0x78, ["F10"] = 0x79, ["F11"] = 0x7A,
        ["F12"] = 0x7B, ["PrtSc"] = 0x7C, ["ScrLk"] = 0x7D, ["Pause"] = 0x7E, ["Ins"] = 0x4B, ["Home"] = 0x50,
        ["Pg Up"] = 0x55, ["Del"] = 0x4C, ["End"] = 0x51, ["Pg Dn"] = 0x56, ["→"] = 0x59, ["←"] = 0x4F,
        ["↓"] = 0x54, ["↑"] = 0x53, ["Num"] = 0x5A, ["Num /"] = 0x5F, ["Num *"] = 0x64, ["Num -"] = 0x69,
        ["Num +"] = 0x6A, ["Num Enter"] = 0x6C, ["Num 1"] = 0x5D, ["Num 2"] = 0x62, ["Num 3"] = 0x67, ["Num 4"] = 0x5C,
        ["Num 5"] = 0x61, ["Num 6"] = 0x66, ["Num 7"] = 0x5B, ["Num 8"] = 0x60, ["Num 9"] = 0x65, ["Num 0"] = 0x63,
        ["Num ."] = 0x68, ["Ctrl"] = 0x3A, ["Shift"] = 0x2C, ["Alt"] = 0x3C, ["Win"] = 0x3B, ["Menu"] = 0x41,
        ["Right Ctrl"] = 0x40, ["Right Shift"] = 0x39, ["Right Alt"] = 0x3E, ["Right Win"] = 0x80,
    };

    public static readonly IReadOnlyDictionary<string, ushort> MediaKeys = new Dictionary<string, ushort>
    {
        ["M1"] = 0xB7, ["M2"] = 0xB6, ["M3"] = 0xB5, ["M4"] = 0xB4,
    };

    public static readonly IReadOnlyDictionary<string, ushort> MultimediaTargets = new Dictionary<string, ushort>
    {
        ["Play/Pause"] = 0xB7, ["Stop"] = 0xB6, ["Next Track"] = 0xB5, ["Previous Track"] = 0xB4,
        ["Mute"] = 0xB8, ["Volume Up"] = 0xBB, ["Volume Down"] = 0xBC,
    };

    public static readonly IReadOnlyDictionary<string, ushort> MouseTargets = new Dictionary<string, ushort>
    {
        ["Mouse Left"] = 0x01F0, ["Mouse Right"] = 0x01F1, ["Mouse Middle"] = 0x01F2,
        ["Scroll Up"] = 0x01E8, ["Scroll Down"] = 0x01E9,
    };

    public static string ShortLabel(string name)
    {
        if (name.StartsWith("Num ")) return name["Num ".Length..];
        if (name.StartsWith("Right ")) return name["Right ".Length..];
        return name;
    }

    public static readonly ushort LaunchCode = 0xC200;
    public const int LaunchSlots = 4;

    /// <summary>Config-only combo ids (never sent to the device).</summary>
    public sealed record ComboDef(ushort Code, string Name, ushort[] Keys);

    public static readonly ComboDef[] Combos =
    {
        new(0xC101, "Copy", new[] { Code("Ctrl"), Code("C") }),
        new(0xC102, "Paste", new[] { Code("Ctrl"), Code("V") }),
        new(0xC103, "Cut", new[] { Code("Ctrl"), Code("X") }),
        new(0xC104, "Undo", new[] { Code("Ctrl"), Code("Z") }),
        new(0xC105, "Select All", new[] { Code("Ctrl"), Code("A") }),
        new(0xC106, "Alt + Tab", new[] { Code("Alt"), Code("Tab") }),
        new(0xC107, "Alt + F4", new[] { Code("Alt"), Code("F4") }),
        new(0xC108, "Show Desktop", new[] { Code("Win"), Code("D") }),
        new(0xC109, "Lock PC", new[] { Code("Win"), Code("L") }),
        new(0xC10A, "Task Manager", new[] { Code("Ctrl"), Code("Shift"), Code("Esc") }),
        new(0xC10B, "Screenshot", new[] { Code("Win"), Code("PrtSc") }),
        new(0xC10C, "Snipping Tool", new[] { Code("Win"), Code("Shift"), Code("S") }),
    };

    public static ushort Code(string keyName)
    {
        if (Keys.TryGetValue(keyName, out ushort code)) return code;
        if (MediaKeys.TryGetValue(keyName, out code)) return code;
        throw new KeyNotFoundException($"Unknown key name '{keyName}'.");
    }

    /// <summary>Wire code for a layout slot, or 0 when the key cannot be sent (e.g. Fn).</summary>
    public static ushort TryCode(string keyName) =>
        Keys.TryGetValue(keyName, out ushort code) ? code :
        MediaKeys.TryGetValue(keyName, out code) ? code : (ushort)0;

    public static bool IsLaunchCode(ushort code) =>
        code >= LaunchCode && code < LaunchCode + LaunchSlots;

    public static ComboDef? ComboByCode(ushort code) => Combos.FirstOrDefault(c => c.Code == code);

    /// <summary>Key legends for regional factory layouts: the key cap prints a different symbol.</summary>
    public static readonly IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> RegionalLegends =
        new Dictionary<int, IReadOnlyDictionary<string, string>>
        {
            [3] = new Dictionary<string, string> { ["Y"] = "Z", ["Z"] = "Y", ["`"] = "^", ["-"] = "ß", ["="] = "´", ["["] = "Ü", ["]"] = "+", [";"] = "Ö", ["'"] = "Ä", ["/"] = "-", ["Right Alt"] = "Alt Gr" },
            [4] = new Dictionary<string, string> { ["<"] = "\\" },
            [5] = new Dictionary<string, string> { ["Q"] = "A", ["A"] = "Q", ["W"] = "Z", ["Z"] = "W", ["M"] = ",", [";"] = "M", [","] = ";", ["."] = ":", ["/"] = "!", ["`"] = "²", ["["] = "^", ["]"] = "$", ["'"] = "ù", ["#"] = "*", ["-"] = ")" },
            [7] = new Dictionary<string, string> { ["Y"] = "Z", ["Z"] = "Y", ["`"] = "0", ["0"] = "Ö", ["-"] = "Ü", ["="] = "Ó", ["["] = "Ő", ["]"] = "Ú", [";"] = "É", ["'"] = "Á", ["#"] = "Ű", ["<"] = "Í", ["/"] = "-" },
            [8] = new Dictionary<string, string> { ["`"] = "\\", ["-"] = "'", ["="] = "ì", ["["] = "è", ["]"] = "+", [";"] = "ò", ["'"] = "à", ["#"] = "ù", ["/"] = "-" },
            [11] = new Dictionary<string, string> { ["`"] = "|", ["-"] = "+", ["="] = "\\", ["["] = "Å", ["]"] = "¨", [";"] = "ÖØ", ["'"] = "ÄÆ", ["#"] = "'", ["/"] = "-" },
            [12] = new Dictionary<string, string> { ["`"] = "\\", ["-"] = "'", ["="] = "«", ["["] = "+", ["]"] = "´", [";"] = "Ç", ["'"] = "º", ["#"] = "~", ["/"] = "-" },
            [15] = new Dictionary<string, string> { ["`"] = "º", ["-"] = "'", ["="] = "¡", ["["] = "`", ["]"] = "+", [";"] = "Ñ", ["'"] = "´", ["#"] = "Ç", ["/"] = "-" },
            [18] = new Dictionary<string, string> { ["`"] = "\"", ["-"] = "*", ["="] = "-", ["["] = "Ğ", ["]"] = "Ü", [";"] = "Ş", ["'"] = "İ", ["#"] = ",", [","] = "Ö", ["."] = "Ç", ["/"] = "." },
        };

    /// <summary>Factory layout ids that use the ISO (big Enter, extra key) physical layout.</summary>
    public static readonly int[] IsoMultiLayouts = { 3, 4, 5, 7, 8, 11, 12, 15, 18, 19, 20, 23, 25 };

    public static bool IsIsoLayout(int multiLayout) => IsoMultiLayouts.Contains(multiLayout);

    public static string Legend(string name, int multiLayout)
    {
        if (RegionalLegends.TryGetValue(multiLayout, out var region) && region.TryGetValue(name, out var legend))
            return legend;
        return ShortLabel(name);
    }
}
