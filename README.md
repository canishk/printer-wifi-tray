# Printer / Internet Tray Switcher

Windows taskbar app that switches between your **home Wi‑Fi** and a **Brother (or other) Wi‑Fi Direct** printer network. When a switch fails, it can ask a local **Cursor diagnose API** to investigate and suggest a fix.

Two tray front-ends share the same behavior:

| App | Location |
|-----|----------|
| **Recommended** | .NET 8 WinForms — `PrinterWifiTray/` |
| Alternate | Node + `systray2` — `npm run dev` |

## Configuration

1. Copy the example config:

   ```powershell
   copy config.example.json config.json
   ```

2. Edit `config.json` with your Windows Wi‑Fi **profile names** and SSIDs (Settings → Network → Wi‑Fi → your network → properties; or `netsh wlan show profiles`).

   ```json
   {
     "internet": {
       "profile": "YourHomeWiFiProfileName",
       "ssid": "YourHomeWiFi"
     },
     "printer": {
       "profile": "DIRECT-YourPrinterProfileName",
       "ssid": "DIRECT-YourPrinter",
       "ip": "192.168.118.1"
     },
     "internetPingHost": "8.8.8.8",
     "diagnose": { "host": "127.0.0.1", "port": 8787 },
     "repoRoot": ""
   }
   ```

   `config.json` is **gitignored** — it never goes to GitHub.

   Optional: point to a custom path with `PRINTER_WIFI_CONFIG`.

3. **Cursor diagnosis** (optional): copy `.env.example` → `.env` and set `CURSOR_API_KEY` from [Cursor Integrations](https://cursor.com/dashboard/integrations). `.env` is gitignored.

## .NET tray

**Requirements:** .NET 8 SDK on Windows.

```powershell
dotnet publish PrinterWifiTray -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Run `PrinterWifiTray\bin\Release\net8.0-windows\win-x64\publish\PrinterWifiTray.exe` with `config.json` in the same folder (or repo root when developing).

- **Left-click** tray icon: toggle networks  
- **Right-click**: Connect Internet / Connect Printer / Diagnose with Cursor / Exit  

## Node tray + diagnose API

```powershell
npm install
npm run dev
```

Diagnose API only (port from `config.json`):

```powershell
npm run diagnose-api
```

Endpoints: `GET /health`, `POST /diagnose` with `{ "error", "snapshot" }`.

## Troubleshooting

- Printer Direct is usually **2.4 GHz** — set Wi‑Fi adapter **Band Selection** to **All Band**, not 5G only.
- If the Direct SSID does not appear: on the printer, Menu → Network → Wi‑Fi Direct → Manual → On.
- While on Wi‑Fi Direct, normal internet is unavailable until you switch back.

## Optional startup

Add a shortcut to `PrinterWifiTray.exe` in  
`%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup`.

## License

MIT — see [LICENSE](LICENSE).