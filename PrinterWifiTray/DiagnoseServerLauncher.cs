using System.Diagnostics;

namespace PrinterWifiTray;

/// <summary>
/// Starts the Node diagnose API from this repo when it is not already listening.
/// </summary>
internal static class DiagnoseServerLauncher
{
    public static async Task EnsureRunningAsync(CancellationToken ct = default)
    {
        if (await DiagnoseClient.HealthAsync(ct))
            return;

        var repoRoot = NetworkProfiles.RepoRoot;
        if (!Directory.Exists(repoRoot))
            repoRoot = FindRepoRoot();
        var tsxCli = Path.Combine(repoRoot, "node_modules", "tsx", "dist", "cli.mjs");
        var serverEntry = Path.Combine(repoRoot, "src", "server-standalone.ts");

        if (!File.Exists(tsxCli) || !File.Exists(serverEntry))
            return;

        var psi = new ProcessStartInfo
        {
            FileName = "node",
            Arguments = $"\"{tsxCli}\" \"{serverEntry}\"",
            WorkingDirectory = repoRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value)
                psi.Environment[key] = value;
        }

        Process.Start(psi);
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(500, ct);
            if (await DiagnoseClient.HealthAsync(ct))
                return;
        }
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 6; i++)
        {
            var parent = Directory.GetParent(dir)?.FullName;
            if (parent is null) break;
            if (File.Exists(Path.Combine(parent, "package.json"))
                && Directory.Exists(Path.Combine(parent, "src")))
                return parent;
            dir = parent;
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
    }
}