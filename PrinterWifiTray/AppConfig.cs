using System.Text.Json;
using System.Text.Json.Serialization;

namespace PrinterWifiTray;

internal sealed class AppConfig
{
    [JsonPropertyName("internet")]
    public NetworkEndpoint Internet { get; set; } = new();

    [JsonPropertyName("printer")]
    public PrinterEndpoint Printer { get; set; } = new();

    [JsonPropertyName("internetPingHost")]
    public string InternetPingHost { get; set; } = "8.8.8.8";

    [JsonPropertyName("diagnose")]
    public DiagnoseEndpoint Diagnose { get; set; } = new();

    [JsonPropertyName("repoRoot")]
    public string RepoRoot { get; set; } = "";

    [JsonPropertyName("wifiAdapter")]
    public WifiAdapterTuning WifiAdapter { get; set; } = new();

    internal static AppConfig Load()
    {
        var path = ResolveConfigPath();
        if (path is null)
        {
            throw new InvalidOperationException(
                "config.json not found. Copy config.example.json to config.json next to the app or repo root and set your Wi-Fi profile names.");
        }

        var json = File.ReadAllText(path);
        var cfg = JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
        if (string.IsNullOrWhiteSpace(cfg.RepoRoot))
            cfg.RepoRoot = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory;
        return cfg;
    }

    internal string DiagnoseBaseUrl =>
        $"http://{Diagnose.Host}:{Diagnose.Port}";

    private static string? ResolveConfigPath()
    {
        var fromEnv = Environment.GetEnvironmentVariable("PRINTER_WIFI_CONFIG");
        if (!string.IsNullOrWhiteSpace(fromEnv) && File.Exists(fromEnv))
            return Path.GetFullPath(fromEnv);

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "config.json"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "config.json")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "config.json")),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    internal class NetworkEndpoint
    {
        [JsonPropertyName("profile")]
        public string Profile { get; set; } = "";

        [JsonPropertyName("ssid")]
        public string Ssid { get; set; } = "";
    }

    internal sealed class PrinterEndpoint : NetworkEndpoint
    {
        [JsonPropertyName("ip")]
        public string Ip { get; set; } = "192.168.118.1";
    }

    internal sealed class DiagnoseEndpoint
    {
        [JsonPropertyName("host")]
        public string Host { get; set; } = "127.0.0.1";

        [JsonPropertyName("port")]
        public int Port { get; set; } = 8787;
    }

    internal sealed class WifiAdapterTuning
    {
        [JsonPropertyName("interfaceName")]
        public string InterfaceName { get; set; } = "Wi-Fi";

        [JsonPropertyName("elevateIfDenied")]
        public bool ElevateIfDenied { get; set; } = true;

        [JsonPropertyName("onInternet")]
        public List<WifiAdapterTuner.PropertySetting> OnInternet { get; set; } = [];

        [JsonPropertyName("onPrinter")]
        public List<WifiAdapterTuner.PropertySetting> OnPrinter { get; set; } = [];
    }
}