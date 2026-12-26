namespace Gvfg.Core.Audio;

/// <summary>A named, curated voice that can be applied with one click or one hotkey.</summary>
public sealed record VoicePreset(
    string Id,
    string Name,
    string Tagline,
    string Glyph,
    string AccentHex,
    VoiceParameters Parameters)
{
    public bool IsDry => Parameters.IsTransparent;
}
