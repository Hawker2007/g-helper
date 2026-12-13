namespace GKeyboard.Layouts;

/// <summary>One key slot in a model's LED grid. Multiple adjacent entries with the same name
/// and no gap are LEDs under one physical key (e.g. the space bar).</summary>
public readonly record struct KeyDef(string Name, float Width = 1f, float Gap = 0f, float Height = 1f);
