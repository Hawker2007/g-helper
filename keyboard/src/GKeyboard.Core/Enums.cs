namespace GKeyboard;

/// <summary>On-device Aura effects. Values are the wire bytes sent in the 51 2C packet.</summary>
public enum LightingMode : byte
{
    Static = 0,
    Breathing = 1,
    ColorCycle = 2,
    Reactive = 3,
    Wave = 4,
    Ripple = 5,
    StarryNight = 6,
    Quicksand = 7,
    Current = 8,
    RainDrop = 9,
    Direct = 15,
}

public enum AnimationSpeed : byte
{
    Slow = 0,
    Normal = 1,
    Fast = 2,
}

/// <summary>Idle sleep timeout values accepted by 51 38.</summary>
public enum PowerOffSetting : byte
{
    Minutes1 = 0,
    Minutes2 = 1,
    Minutes3 = 2,
    Minutes5 = 3,
    Minutes10 = 4,
    Never = 0xFF,
}
