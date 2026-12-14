namespace FfxivImeBridge;

/// <summary>
/// Marks a type that references Dalamud, FFXIVClientStructs, InteropGenerator or ImGui symbols. Host tests cannot build the
/// type: it needs the game process or Dalamud's runtime. FFIB0005 fails the build on a type that references them without the
/// mark, and the Fcitx library declares no such attribute, so it cannot reference them at all.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Enum | AttributeTargets.Delegate)]
internal sealed class GameEdgeAttribute : Attribute;
