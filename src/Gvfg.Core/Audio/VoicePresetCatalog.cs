namespace Gvfg.Core.Audio;

/// <summary>The built-in voice presets. Presets are data: adding a voice does not require DSP changes.</summary>
public static class VoicePresetCatalog
{
    public const string OriginalId = "original";
    public const string DefaultActiveId = "minion";

    public static IReadOnlyList<VoicePreset> All { get; } =
    [
        new(
            OriginalId,
            "原声",
            "干净自然，保留真实声线",
            "原",
            "#8FA6C8",
            VoiceParameters.Dry),
        new(
            "minion",
            "小黄人",
            "调皮高音，气氛担当",
            "小",
            "#FFD15C",
            new VoiceParameters
            {
                PitchSemitones = 8f,
                LowCutHz = 160f,
                HighShelfDb = 4f,
                Drive = 0.08f,
                OutputGainDb = -1.5f,
            }),
        new(
            "sweet",
            "元气甜妹",
            "清亮软萌的元气声线",
            "甜",
            "#FF79B8",
            new VoiceParameters
            {
                PitchSemitones = 4.5f,
                LowCutHz = 90f,
                LowShelfDb = -1.5f,
                HighShelfDb = 3.5f,
                Drive = 0.04f,
                OutputGainDb = -1f,
            }),
        new(
            "uncle",
            "磁性大叔",
            "低沉磁性的成熟嗓音",
            "叔",
            "#70B7FF",
            new VoiceParameters
            {
                PitchSemitones = -4.5f,
                LowCutHz = 35f,
                LowShelfDb = 4.5f,
                HighShelfDb = -2.5f,
                Drive = 0.10f,
                OutputGainDb = -1f,
            }),
        new(
            "robot",
            "未来机器人",
            "金属质感的机械声线",
            "机",
            "#4BE7DF",
            new VoiceParameters
            {
                LowCutHz = 180f,
                HighCutHz = 3800f,
                Drive = 0.24f,
                RingHz = 55f,
                RingMix = 0.68f,
                EchoMix = 0.10f,
                EchoDelayMs = 48f,
                EchoFeedback = 0.10f,
                OutputGainDb = -2f,
            }),
        new(
            "radio",
            "午夜电台",
            "怀旧温暖的复古电波",
            "台",
            "#FFA65C",
            new VoiceParameters
            {
                LowCutHz = 200f,
                HighCutHz = 3400f,
                LowShelfDb = 1.5f,
                Drive = 0.38f,
                EchoMix = 0.08f,
                EchoDelayMs = 24f,
                EchoFeedback = 0.05f,
                OutputGainDb = -2.5f,
            }),
        new(
            "ethereal",
            "空灵回响",
            "自带空间感的高冷声线",
            "灵",
            "#B49CFF",
            new VoiceParameters
            {
                PitchSemitones = 2f,
                HighCutHz = 9000f,
                EchoMix = 0.30f,
                EchoDelayMs = 185f,
                EchoFeedback = 0.32f,
                OutputGainDb = -2f,
            }),
        new(
            "demon",
            "深渊恶魔",
            "低沉压迫的暗黑魔音",
            "魔",
            "#FF6474",
            new VoiceParameters
            {
                PitchSemitones = -7f,
                LowCutHz = 30f,
                LowShelfDb = 3.5f,
                Drive = 0.45f,
                RingHz = 27f,
                RingMix = 0.22f,
                EchoMix = 0.18f,
                EchoDelayMs = 135f,
                EchoFeedback = 0.18f,
                OutputGainDb = -2.5f,
            }),
    ];

    private static readonly Dictionary<string, VoicePreset> ById =
        All.ToDictionary(preset => preset.Id, StringComparer.OrdinalIgnoreCase);

    public static VoicePreset GetOrDefault(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id) && ById.TryGetValue(id, out VoicePreset? preset))
        {
            return preset;
        }

        return All[0];
    }

    public static bool TryGet(string? id, out VoicePreset preset)
    {
        if (!string.IsNullOrWhiteSpace(id) && ById.TryGetValue(id, out VoicePreset? found))
        {
            preset = found;
            return true;
        }

        preset = All[0];
        return false;
    }

    /// <summary>Returns the preset after the given one, wrapping around. Used by the global hotkey.</summary>
    public static VoicePreset Next(string? currentId)
    {
        int index = 0;
        for (int i = 0; i < All.Count; i++)
        {
            if (string.Equals(All[i].Id, currentId, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        return All[(index + 1) % All.Count];
    }
}
