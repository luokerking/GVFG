using System.Windows.Media;

namespace Gvfg.App.Infrastructure;

public static class BrushFactory
{
    public static SolidColorBrush FromHex(string hex, byte? alphaOverride = null)
    {
        Color color = (Color)ColorConverter.ConvertFromString(hex);
        if (alphaOverride is not null)
        {
            color.A = alphaOverride.Value;
        }

        SolidColorBrush brush = new(color);
        brush.Freeze();
        return brush;
    }
}
