using System.Diagnostics;
using System.Net.Http;

namespace WeRecapLauncher;

public static class Program
{
    private const string AppUrl = "http://localhost:5000";

    [STAThread]
    public static void Main(string[] args)
    {
        // 1. Pastikan server backend sudah aktif di latar belakang
        EnsureBackendRunning();

        // 2. Luncurkan jendela aplikasi desktop (frameless app window)
        LaunchDesktopWindow();
    }

    private static void EnsureBackendRunning()
    {
        if (IsServerResponding()) return;

        string baseDir = AppContext.BaseDirectory;
        string[] candidatePaths = new[]
        {
            Path.Combine(baseDir, "SiteAttendance.exe"),
            Path.Combine(baseDir, "SiteAttendance", "SiteAttendance.exe"),
            Path.Combine(baseDir, "..", "SiteAttendance", "bin", "Debug", "net10.0", "SiteAttendance.exe"),
            Path.Combine(baseDir, "..", "..", "..", "SiteAttendance", "bin", "Debug", "net10.0", "SiteAttendance.exe")
        };

        string? exePath = candidatePaths.FirstOrDefault(File.Exists);

        if (exePath != null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(psi);
        }
        else
        {
            // Fallback via dotnet run
            string projDir = Path.GetFullPath(Path.Combine(baseDir, "..", "SiteAttendance"));
            if (!Directory.Exists(projDir))
            {
                projDir = Path.GetFullPath(Path.Combine(baseDir, "SiteAttendance"));
            }

            if (Directory.Exists(projDir))
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = "run --no-build",
                    WorkingDirectory = projDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
            }
        }

        // Tunggu hingga server siap (maksimal 8 detik)
        for (int i = 0; i < 40; i++)
        {
            Thread.Sleep(200);
            if (IsServerResponding()) break;
        }
    }

    private static bool IsServerResponding()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(500) };
            var response = client.GetAsync(AppUrl).GetAwaiter().GetResult();
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static void LaunchDesktopWindow()
    {
        string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        string edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

        if (File.Exists(chrome))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = chrome,
                Arguments = $"--app={AppUrl} --window-size=1280,820",
                UseShellExecute = false
            });
        }
        else if (File.Exists(edge))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = edge,
                Arguments = $"--app={AppUrl} --window-size=1280,820",
                UseShellExecute = false
            });
        }
        else
        {
            Process.Start(new ProcessStartInfo(AppUrl) { UseShellExecute = true });
        }
    }
}
