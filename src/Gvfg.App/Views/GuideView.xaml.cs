using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Gvfg.App.Views;

public partial class GuideView : UserControl
{
    public GuideView()
    {
        InitializeComponent();
    }

    private void OpenVbCableSite_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("https://vb-audio.com/Cable/");

    private void OpenSoundSettings_Click(object sender, RoutedEventArgs e) =>
        OpenExternal("ms-settings:sound");

    private static void OpenExternal(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                "无法打开链接：\n" + uri + "\n\n" + exception.Message,
                "GVFG",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }
}
