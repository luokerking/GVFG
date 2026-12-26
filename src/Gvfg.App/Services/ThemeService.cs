using System.Windows;

namespace Gvfg.App.Services;

/// <summary>
/// Swaps the theme color dictionary at Application.Resources level. It must be a top-level
/// merged dictionary (not nested inside Controls.xaml): only then does WPF invalidate every
/// DynamicResource in existing visual trees, including templates and triggers.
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

        var mergedDictionaries = application.Resources.MergedDictionaries;
        int existingIndex = -1;
        for (int index = 0; index < mergedDictionaries.Count; index++)
        {
            string? source = mergedDictionaries[index].Source?.OriginalString;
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
            // Remove + insert (rather than index replacement) so WPF raises the
            // collection notifications that invalidate DynamicResource lookups.
            mergedDictionaries.RemoveAt(existingIndex);
            mergedDictionaries.Insert(existingIndex, colors);
        }
        else
        {
            mergedDictionaries.Insert(0, colors);
        }
    }
}
