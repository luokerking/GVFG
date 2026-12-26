using System.Windows.Media;
using Gvfg.App.Infrastructure;
using Gvfg.Core.Audio;

namespace Gvfg.App.ViewModels;

/// <summary>Bindable presentation of a <see cref="VoicePreset"/> for chips and cards.</summary>
public sealed class PresetOption : ObservableObject
{
    private bool _isSelected;

    public PresetOption(VoicePreset preset)
    {
        Preset = preset;
        AccentBrush = BrushFactory.FromHex(preset.AccentHex);
        AccentSoftBrush = BrushFactory.FromHex(preset.AccentHex, 0x2A);
        AccentBorderBrush = BrushFactory.FromHex(preset.AccentHex, 0xA6);
    }

    public VoicePreset Preset { get; }

    public string Id => Preset.Id;

    public string Name => Preset.Name;

    public string Tagline => Preset.Tagline;

    public string Glyph => Preset.Glyph;

    public SolidColorBrush AccentBrush { get; }

    public SolidColorBrush AccentSoftBrush { get; }

    public SolidColorBrush AccentBorderBrush { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
