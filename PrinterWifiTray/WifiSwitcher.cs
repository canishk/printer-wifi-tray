using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace PrinterWifiTray;

internal static class WifiSwitcher
{
    private static readonly Regex SsidLine =
        new(@"^\s*SSID\s*:\s*(.+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static NetworkMode DetectMode(string? ssid)
    {
        if (string.IsNullOrWhiteSpace(ssid)) return NetworkMode.Disconnected;
        if (ssid == NetworkProfiles.InternetSsid) return NetworkMode.Internet;
        if (ssid == NetworkProfiles.PrinterSsid) return NetworkMode.Printer;
        return NetworkMode.Other;
    }

    public static async Task<string?> GetCurrentSsidAsync(CancellationToken ct = default)
    {
        var result = await RunProcessAsync("netsh", "wlan show interfaces", ct);
        var match = SsidLine.Match(result.Output);
        if (!match.Success) return null;
        var value = match.Groups[1].Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    public static Task<SwitchResult> ConnectInternetAsync(CancellationToken ct = default) =>
        ConnectModeAsync("internet", NetworkProfiles.InternetProfile, NetworkProfiles.InternetSsid,
            NetworkProfiles.InternetPingHost, ct);

    public static Task<SwitchResult> ConnectPrinterAsync(CancellationToken ct = default) =>
        ConnectModeAsync("printer", NetworkProfiles.PrinterProfile, NetworkProfiles.PrinterSsid,
            NetworkProfiles.PrinterIp, ct);

    public static async Task<SwitchResult> ToggleAsync(CancellationToken ct = default)
    {
        var ssid = await GetCurrentSsidAsync(ct);
        return DetectMode(ssid) == NetworkMode.Printer
            ? await ConnectInternetAsync(ct)
            : await ConnectPrinterAsync(ct);
    }

    public static async Task<DiagnosticSnapshot> CollectSnapshotAsync(
        string intendedMode,
        string netshConnectOutput = "",
        string? errorHint = null,
        CancellationToken ct = default)
    {
        var pingTarget = intendedMode == "printer"
            ? NetworkProfiles.PrinterIp
            : NetworkProfiles.InternetPingHost;

        var ssidTask = GetCurrentSsidAsync(ct);
        var interfacesTask = RunProcessAsync("netsh", "wlan show interfaces", ct);
        var networksTask = RunProcessAsync("netsh", "wlan show networks mode=bssid", ct);
        var bandTask = GetBandSelectionAsync(ct);
        var pingTask = PingHostAsync(pingTarget, ct);

        await Task.WhenAll(ssidTask, interfacesTask, networksTask, bandTask, pingTask);

        var ping = await pingTask;
        return new DiagnosticSnapshot
        {
            Timestamp = DateTime.UtcNow.ToString("o"),
            IntendedMode = intendedMode,
            CurrentSsid = await ssidTask,
            Interfaces = (await interfacesTask).Output.Trim(),
            Networks = (await networksTask).Output.Trim(),
            BandSelection = await bandTask,
            PingTarget = pingTarget,
            PingOk = ping.Ok,
            PingOutput = ping.Output,
            NetshConnectOutput = netshConnectOutput,
            ErrorHint = errorHint,
        };
    }

    private static async Task<SwitchResult> ConnectModeAsync(
        string mode,
        string profile,
        string ssid,
        string pingTarget,
        CancellationToken ct)
    {
        var tuneLog = mode == "internet"
            ? await WifiAdapterTuner.ApplyInternetPerformanceAsync(ct)
            : await WifiAdapterTuner.ApplyPrinterPerformanceAsync(ct);

        var connect = await RunProcessAsync(
            "netsh", $"wlan connect name=\"{profile}\" ssid=\"{ssid}\"", ct);
        var connectOut = $"{connect.Output.Trim()}{Environment.NewLine}[adapter-tune]{Environment.NewLine}{tuneLog}".Trim();

        if (mode == "printer")
        {
            var scan = await RunProcessAsync("netsh", "wlan show networks", ct);
            if (!scan.Output.Contains(NetworkProfiles.PrinterSsid, StringComparison.Ordinal))
            {
                const string hint =
                    "Printer Direct SSID is not broadcasting. On the DCP-T510W: Menu > Network > Wi-Fi Direct > Manual > On. Also confirm Wi-Fi Band Selection is All Band (not 5G Only).";
                var snapshot = await CollectSnapshotAsync(mode, connectOut, hint, ct);
                return new SwitchResult
                {
                    Ok = false,
                    Mode = DetectMode(snapshot.CurrentSsid),
                    Ssid = snapshot.CurrentSsid,
                    Message = hint,
                    Snapshot = snapshot,
                };
            }
        }

        var associated = await WaitForSsidAsync(ssid, TimeSpan.FromSeconds(15), ct);
        var ping = await PingHostAsync(pingTarget, ct);
        var snapshotAfter = await CollectSnapshotAsync(
            mode,
            connectOut,
            ping.Ok ? null : $"Connected SSID={associated ?? "none"} but ping {pingTarget} failed.",
            ct);

        var ok = associated == ssid && ping.Ok;
        string message;
        if (ok && mode == "printer")
        {
            message = $"Connected to printer ({ssid}). Internet is unavailable until you switch back.";
        }
        else if (ok && mode == "internet")
        {
            var band = await WifiAdapterTuner.GetConnectedBandAsync(ct);
            var bandNote = band is not null && band.Contains("5", StringComparison.Ordinal)
                ? $"Linked on {band} with performance-oriented adapter settings."
                : band is not null
                    ? $"Connected, but radio band is {band} (expected 5 GHz for best speed). Check router 5 GHz SSID/profile in config.json."
                    : "Connected with performance-oriented adapter settings applied.";
            message = $"Connected to internet ({ssid}). {bandNote}";
        }
        else
        {
            message = snapshotAfter.ErrorHint ?? $"Failed to reach {pingTarget} on {ssid}.";
        }

        return new SwitchResult
        {
            Ok = ok,
            Mode = DetectMode(associated),
            Ssid = associated,
            Message = message,
            Snapshot = snapshotAfter,
        };
    }

    private static async Task<string?> WaitForSsidAsync(
        string expected,
        TimeSpan timeout,
        CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var ssid = await GetCurrentSsidAsync(ct);
            if (ssid == expected) return ssid;
            await Task.Delay(1000, ct);
        }

        return await GetCurrentSsidAsync(ct);
    }

    private static async Task<(bool Ok, string Output)> PingHostAsync(string host, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var buffer = new byte[32];
            var replies = await Task.WhenAll(
                ping.SendPingAsync(host, 1000, buffer),
                ping.SendPingAsync(host, 1000, buffer));
            var ok = replies.Any(r => r.Status == IPStatus.Success);
            var lines = replies.Select((r, i) =>
                $"Reply {i + 1}: status={r.Status}, rtt={r.RoundtripTime}ms");
            return (ok, string.Join(Environment.NewLine, lines));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static async Task<string> GetBandSelectionAsync(CancellationToken ct)
    {
        var script =
            "Get-NetAdapterAdvancedProperty -Name 'Wi-Fi' -DisplayName 'Band Selection' | Select-Object -ExpandProperty DisplayValue";
        var result = await RunProcessAsync("powershell", $"-NoProfile -Command \"{script}\"", ct);
        if (result.ExitCode != 0)
            return $"unavailable: {result.Output}".Trim();
        return result.Output.Trim();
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
}