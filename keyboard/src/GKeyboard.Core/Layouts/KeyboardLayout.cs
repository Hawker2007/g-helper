namespace GKeyboard.Layouts;

/// <summary>A key painted in the visual grid. Multiple LED ids means one key cap with several LEDs.</summary>
public sealed record VisualKey(
    string Name,
    string Legend,
    float Left,
    float Top,
    float Width,
    float Height,
    IReadOnlyList<int> LedIndices,
    ushort WireCode)
{
    public bool IsBindable => WireCode != 0;
}

/// <summary>A model's per-key LED matrix: grid slots plus the LED id for every slot.</summary>
public sealed record KeyboardLayout(
    string Name,
    IReadOnlyList<KeyDef[]> Rows,
    byte[] LedIds)
{
    /// <summary>Number of individually addressable LEDs in this layout.</summary>
    public int LedCount => Rows.Sum(r => r.Length);

    /// <summary>Grid slots grouped into physical key caps, in LED-index order. Adjacent slots with
    /// the same legend and no gap are merged into one cap (e.g. the three/five space bar LEDs).</summary>
    public IReadOnlyList<VisualKey> BuildVisualKeys(int multiLayout)
    {
        var positioned = new List<VisualKey>();
        int led = 0;
        float top = 0;

        foreach (var row in Rows)
        {
            float x = 0;
            VisualKey? previous = null;
            foreach (var def in row)
            {
                x += def.Gap;
                string legend = KeyCatalog.Legend(def.Name, multiLayout);

                if (previous is not null && def.Gap == 0 && legend == previous.Legend)
                {
                    previous = previous with
                    {
                        Width = x + def.Width - previous.Left,
                        LedIndices = previous.LedIndices.Append(led).ToArray(),
                    };
                    positioned[^1] = previous;
                }
                else
                {
                    previous = new VisualKey(def.Name, legend, x, top, def.Width, def.Height,
                        new[] { led }, KeyCatalog.TryCode(def.Name));
                    positioned.Add(previous);
                }

                x += def.Width;
                led++;
            }
            top += 1;
        }

        return positioned;
    }
}
