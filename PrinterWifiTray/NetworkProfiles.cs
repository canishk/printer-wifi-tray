namespace PrinterWifiTray;

/// <summary>Loaded from config.json — see config.example.json.</summary>
internal static class NetworkProfiles
{
    internal static AppConfig Config { get; } = AppConfig.Load();

    public static string InternetProfile => Config.Internet.Profile;
    public static string InternetSsid => Config.Internet.Ssid;
    public static string PrinterProfile => Config.Printer.Profile;
    public static string PrinterSsid => Config.Printer.Ssid;
    public static string PrinterIp => Config.Printer.Ip;
    public static string InternetPingHost => Config.InternetPingHost;
    public static string DiagnoseBaseUrl => Config.DiagnoseBaseUrl;
    public static string RepoRoot => Config.RepoRoot;
    public const string SingleInstanceMutexName = @"Global\PrinterWifiTray_SingleInstance";
}