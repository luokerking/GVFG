using System.Windows;

namespace Gvfg.App.Services;

/// <summary>
/// Swaps the color token dictionary inside the merged Controls dictionary. All brush
/// consumers use DynamicResource, so the visible window updates without a restart.
/// </summary>
public static class ThemeService
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    public static string Current { get; private set; } = Dark;

    public static string Normalize(string? theme) =>
        string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;

    public static void Apply(string? theme)
    {
        string normalized = Normalize(theme);
        Current = normalized;

        Application? application = Application.Current;
        if (application is null)
        {
            return;
        }

        ResourceDictionary? controls = application.Resources.MergedDictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.EndsWith("Controls.xaml", StringComparison.OrdinalIgnoreCase) == true);
        if (controls is null)
        {
            return;
        }

        int existingIndex = -1;
        for (int index = 0; index < controls.MergedDictionaries.Count; index++)
        {
            string? source = controls.MergedDictionaries[index].Source?.OriginalString;
            if (source?.EndsWith("Colors.xaml", StringComparison.OrdinalIgnoreCase) == true ||
                source?.EndsWith("ColorsLight.xaml", StringComparison.OrdinalIgnoreCase) == true)
            {
                existingIndex = index;
                break;
            }
        }

        ResourceDictionary colors = new()
        {
            Source = new Uri(
                normalized == Light
                    ? "pack://application:,,,/GVFG;component/Themes/ColorsLight.xaml"
                    : "pack://application:,,,/GVFG;component/Themes/Colors.xaml",
                UriKind.Absolute),
        };

        if (existingIndex >= 0)
        {
            controls.MergedDictionaries[existingIndex] = colors;
        }
        else
        {
            controls.MergedDictionaries.Insert(0, colors);
        }
    }
}
