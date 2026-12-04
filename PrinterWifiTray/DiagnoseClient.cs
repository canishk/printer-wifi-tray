using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace PrinterWifiTray;

internal static class DiagnoseClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static async Task<bool> HealthAsync(CancellationToken ct = default)
    {
        try
        {
            var res = await Http.GetAsync($"{NetworkProfiles.DiagnoseBaseUrl}/health", ct);
            return res.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<(bool Ok, string Text, string? Error)> DiagnoseAsync(
        string error,
        DiagnosticSnapshot snapshot,
        CancellationToken ct = default)
    {
        try
        {
            var res = await Http.PostAsJsonAsync(
                $"{NetworkProfiles.DiagnoseBaseUrl}/diagnose",
                new DiagnoseRequest { Error = error, Snapshot = snapshot },
                ct);
            var body = await res.Content.ReadFromJsonAsync<DiagnoseResponse>(cancellationToken: ct);
            if (body is null)
                return (false, "", "Empty response from diagnose API.");
            if (body.Ok && !string.IsNullOrWhiteSpace(body.Diagnosis))
                return (true, body.Diagnosis, null);
            return (false, "", body.Error ?? "Diagnose API returned failure.");
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }

    private sealed class DiagnoseRequest
    {
        [JsonPropertyName("error")]
        public string Error { get; set; } = "";

        [JsonPropertyName("snapshot")]
        public DiagnosticSnapshot Snapshot { get; set; } = new();
    }

    private sealed class DiagnoseResponse
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("diagnosis")]
        public string Diagnosis { get; set; } = "";

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}