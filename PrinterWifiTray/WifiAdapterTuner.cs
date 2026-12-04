using System.Diagnostics;
using System.Text;

namespace PrinterWifiTray;

internal static class WifiAdapterTuner
{
    internal sealed class PropertySetting
    {
        public string DisplayName { get; set; } = "";
        public string DisplayValue { get; set; } = "";
    }

    internal static async Task<string> ApplyInternetPerformanceAsync(CancellationToken ct = default)
    {
        var cfg = NetworkProfiles.Config.WifiAdapter;
        var settings = cfg.OnInternet.Count > 0 ? cfg.OnInternet : DefaultInternetSettings();
        return await ApplyAsync(cfg.InterfaceName, settings, cfg.ElevateIfDenied, ct);
    }

    internal static async Task<string> ApplyPrinterPerformanceAsync(CancellationToken ct = default)
    {
        var cfg = NetworkProfiles.Config.WifiAdapter;
        var settings = cfg.OnPrinter.Count > 0 ? cfg.OnPrinter : DefaultPrinterSettings();
        return await ApplyAsync(cfg.InterfaceName, settings, cfg.ElevateIfDenied, ct);
    }

    private static List<PropertySetting> DefaultInternetSettings() =>
    [
        new() { DisplayName = "Band Selection", DisplayValue = "3. 5G Only" },
        new() { DisplayName = "Preferred Band", DisplayValue = "3. Prefer 5GHz band" },
        new() { DisplayName = "Transmit Power Level", DisplayValue = "1. Highest" },
        new() { DisplayName = "Power Saving", DisplayValue = "Disabled" },
        new() { DisplayName = "802.11ax/ac/n/abg", DisplayValue = "1. 802.11ax" },
        new() { DisplayName = "5GHz channel bandwidth", DisplayValue = "1. Auto" },
        new() { DisplayName = "U-APSD Support", DisplayValue = "Disabled" },
    ];

    private static List<PropertySetting> DefaultPrinterSettings() =>
    [
        new() { DisplayName = "Band Selection", DisplayValue = "1. All Band" },
        new() { DisplayName = "Preferred Band", DisplayValue = "1. No Preference" },
    ];

    private static async Task<string> ApplyAsync(
        string adapterName,
        IReadOnlyList<PropertySetting> settings,
        bool elevateIfDenied,
        CancellationToken ct)
    {
        var script = BuildScript(adapterName, settings);
        var direct = await RunPowerShellAsync(script, ct);
        if (direct.ExitCode == 0 && !direct.Output.Contains("FAILED:", StringComparison.Ordinal))
            return direct.Output.Trim();

        if (!elevateIfDenied)
            return $"Tuning partial (no elevation): {direct.Output}".Trim();

        var tempScript = Path.Combine(Path.GetTempPath(), $"printer-wifi-tune-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(tempScript, script, ct);
        try
        {
            var elevated = RunElevatedPowerShell(tempScript);
            return string.IsNullOrWhiteSpace(elevated)
                ? direct.Output.Trim()
                : elevated.Trim();
        }
        finally
        {
            try { File.Delete(tempScript); } catch { /* ignore */ }
        }
    }

    private static string BuildScript(string adapterName, IReadOnlyList<PropertySetting> settings)
    {
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine($"$adapter = '{EscapePs(adapterName)}'");
        sb.AppendLine("$log = @()");
        sb.AppendLine("foreach ($entry in @(");
        foreach (var s in settings)
        {
            sb.AppendLine($"  @{{ Name = '{EscapePs(s.DisplayName)}'; Value = '{EscapePs(s.DisplayValue)}' }},");
        }
        sb.AppendLine(")) {");
        sb.AppendLine("  try {");
        sb.AppendLine("    $prop = Get-NetAdapterAdvancedProperty -Name $adapter -DisplayName $entry.Name -ErrorAction Stop");
        sb.AppendLine("    $target = $entry.Value");
        sb.AppendLine("    if ($prop.ValidDisplayValues -and ($prop.ValidDisplayValues -notcontains $target)) {");
        sb.AppendLine("      $fuzzy = $prop.ValidDisplayValues | Where-Object { $_ -like ('*' + ($target -replace '^[0-9]+\\.\\s*','') + '*') } | Select-Object -First 1");
        sb.AppendLine("      if ($fuzzy) { $target = $fuzzy }");
        sb.AppendLine("    }");
        sb.AppendLine("    Set-NetAdapterAdvancedProperty -Name $adapter -DisplayName $entry.Name -DisplayValue $target -ErrorAction Stop");
        sb.AppendLine("    $log += \"OK: $($entry.Name) = $target\"");
        sb.AppendLine("  } catch {");
        sb.AppendLine("    $log += \"FAILED: $($entry.Name) — $($_.Exception.Message)\"");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine("$log -join [Environment]::NewLine");
        return sb.ToString();
    }

    private static string EscapePs(string value) => value.Replace("'", "''");

    private static string RunElevatedPowerShell(string scriptPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        using var process = Process.Start(psi);
        if (process is null) return "Elevation declined or failed.";
        process.WaitForExit();
        return process.ExitCode == 0 ? "" : "Elevated tuning exited with errors.";
    }

    private static async Task<(int ExitCode, string Output)> RunPowerShellAsync(
        string script,
        CancellationToken ct)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        var result = await RunProcessAsync(
            "powershell",
            $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            ct);
        return result;
    }

    private static async Task<(int ExitCode, string Output)> RunProcessAsync(
        string fileName,
        string arguments,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.Start();
        var stdout = await process.StandardOutput.ReadToEndAsync(ct);
        var stderr = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        var combined = string.Join(Environment.NewLine, new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return (process.ExitCode, combined);
    }

    internal static async Task<string?> GetConnectedBandAsync(CancellationToken ct = default)
    {
        var result = await RunProcessAsync("netsh", "wlan show interfaces", ct);
        var match = System.Text.RegularExpressions.Regex.Match(
            result.Output,
            @"^\s*Band\s*:\s*(.+)\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }
}