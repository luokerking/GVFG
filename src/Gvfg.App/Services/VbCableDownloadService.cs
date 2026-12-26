using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Gvfg.App.Services;

public sealed record VbCableDownloadResult(string ZipPath, string ExtractDirectory, string SetupPath);

/// <summary>
/// Fetches the free official standard VB-CABLE package inside GVFG. This deliberately avoids
/// handing the URL to the default browser (Edge can fail when its existing process is elevated).
/// </summary>
public static class VbCableDownloadService
{
    public const string OfficialZipUrl = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";

    private static readonly HttpClient Client = CreateClient();

    public static async Task<VbCableDownloadResult> DownloadAndExtractAsync(
        string downloadRoot,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(downloadRoot);
        string zipPath = Path.Combine(downloadRoot, "VBCABLE_Driver_Pack46.zip");
        string extractDirectory = Path.Combine(downloadRoot, "VBCABLE_Driver_Pack46");
        string partialPath = zipPath + ".part";

        using (HttpResponseMessage response = await Client.GetAsync(
                   OfficialZipUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using FileStream output = File.Create(partialPath);
            await input.CopyToAsync(output, cancellationToken);
        }

        File.Move(partialPath, zipPath, overwrite: true);
        return ExtractPackage(zipPath, downloadRoot);
    }

    public static VbCableDownloadResult ExtractPackage(string zipPath, string downloadRoot)
    {
        string extractDirectory = Path.Combine(downloadRoot, "VBCABLE_Driver_Pack46");
        if (Directory.Exists(extractDirectory))
        {
            Directory.Delete(extractDirectory, recursive: true);
        }

        ZipFile.ExtractToDirectory(zipPath, extractDirectory);
        string setupPath = Path.Combine(extractDirectory, "VBCABLE_Setup_x64.exe");
        if (!File.Exists(setupPath))
        {
            throw new InvalidDataException("官方压缩包中没有找到 VBCABLE_Setup_x64.exe。");
        }

        return new VbCableDownloadResult(zipPath, extractDirectory, setupPath);
    }

    private static HttpClient CreateClient()
    {
        HttpClient client = new() { Timeout = TimeSpan.FromSeconds(90) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GVFG");
        return client;
    }
}
