using System.Text.Json.Serialization;

namespace PrinterWifiTray;

internal sealed class DiagnosticSnapshot
{
    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = "";

    [JsonPropertyName("intendedMode")]
    public string IntendedMode { get; set; } = "internet";

    [JsonPropertyName("currentSsid")]
    public string? CurrentSsid { get; set; }

    [JsonPropertyName("interfaces")]
    public string Interfaces { get; set; } = "";

    [JsonPropertyName("networks")]
    public string Networks { get; set; } = "";

    [JsonPropertyName("bandSelection")]
    public string BandSelection { get; set; } = "";

    [JsonPropertyName("pingTarget")]
    public string PingTarget { get; set; } = "";

    [JsonPropertyName("pingOk")]
    public bool PingOk { get; set; }

    [JsonPropertyName("pingOutput")]
    public string PingOutput { get; set; } = "";

    [JsonPropertyName("netshConnectOutput")]
    public string NetshConnectOutput { get; set; } = "";

    [JsonPropertyName("errorHint")]
    public string? ErrorHint { get; set; }
}

internal enum NetworkMode
{
    Internet,
    Printer,
    Other,
    Disconnected,
}

internal sealed class SwitchResult
{
    public bool Ok { get; init; }
    public NetworkMode Mode { get; init; }
    public string? Ssid { get; init; }
    public string Message { get; init; } = "";
    public DiagnosticSnapshot Snapshot { get; init; } = new();
}