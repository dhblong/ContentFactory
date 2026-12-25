using System.ComponentModel;
using System.Diagnostics;
using Google.Apis.Auth.OAuth2;

namespace ContentFactory.GoogleServices.Infrastructure;

/// <summary>
/// Loopback receiver that opens the fully built Google authorization URL in the user's default browser.
/// The library hands <see cref="OpenBrowser"/> the final URL string; returning false makes it fail fast
/// instead of waiting forever for a redirect that can never arrive.
/// </summary>
public sealed class BrowserCodeReceiver(Func<string, bool>? launcher = null) : LocalServerCodeReceiver
{
    private readonly Func<string, bool> _launcher = launcher ?? LaunchDefaultBrowser;

    protected override bool OpenBrowser(string url) => _launcher(url);

    private static bool LaunchDefaultBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        // ShellExecute resolves the user's default https handler; url.dll is the fallback for
        // machines where the shell association is broken but the protocol handler still works.
        return TryStart(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true })
            || TryStart(new ProcessStartInfo("rundll32.exe", $"url.dll,FileProtocolHandler {uri.AbsoluteUri}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
    }

    private static bool TryStart(ProcessStartInfo info)
    {
        try
        {
            using var process = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }
}
