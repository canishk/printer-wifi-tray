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

### Finding values for `config.json`

The app runs `netsh wlan connect name="<profile>" ssid="<ssid>"`. On Windows, **profile** is the saved network name in your PC’s Wi‑Fi list; **ssid** is the broadcast name (they are often identical).

#### Home internet (`internet.profile` and `internet.ssid`)

**List saved profiles (profile names):**

```powershell
netsh wlan show profiles
```

Under **User profiles**, each line is a valid `internet.profile` value (without quotes in JSON).

**SSID you are connected to right now:**

```powershell
netsh wlan show interfaces
```

Look for `SSID` on the `Wi-Fi` interface. That string is usually the same as the profile name for networks you joined from Windows Settings.

**From Settings (GUI):**

1. **Settings → Network & internet → Wi‑Fi → Manage known networks**
2. Click your home network.
3. The **Network name** is the SSID; Windows typically stores a profile with the same name.

Use that name for both `internet.profile` and `internet.ssid` unless you know they differ (uncommon for home routers).

#### Brother Wi‑Fi Direct (`printer.profile`, `printer.ssid`, `printer.ip`)

**Turn on Wi‑Fi Direct so the network appears**

On many Brother models (e.g. DCP‑T510W):

1. **Menu → Network → Wi‑Fi Direct → Manual → On** (or enable **Group Owner: On** first, then **Manual**).
2. The LCD shows the **SSID** and **password** for a few minutes.
3. SSIDs often look like `DIRECT-xxModel_xxxxx`.

**See if Windows already saved a Direct profile:**

```powershell
netsh wlan show profiles
```

Look for a name starting with `DIRECT-`. Use that exact string for both `printer.profile` and `printer.ssid` after you have connected at least once (Windows creates the profile when you join and save the password).

**Connect once manually (if no profile yet)**

1. Join the Direct SSID from **Settings → Wi‑Fi** using the password from the printer screen.
2. Run `netsh wlan show profiles` again and copy the new `DIRECT-…` name into `config.json`.

**Printer IP (`printer.ip`)**

Brother Wi‑Fi Direct commonly uses **`192.168.118.1`** as the printer’s address on the Direct link. After you are connected to the printer SSID, verify:

```powershell
ping 192.168.118.1
```

If ping fails, check the printer’s network report or manual, or run:

```powershell
arp -a
```

while on Wi‑Fi Direct and look for a device on a `192.168.118.x` subnet. Put the address that responds to ping in `printer.ip`.

**Do not** put the Wi‑Fi password in `config.json`. The tray only uses profiles Windows already stored.

#### Other `config.json` fields

| Field | Purpose | Typical value |
|-------|---------|-----------------|
| `internetPingHost` | Check internet after switching home | `8.8.8.8` or `1.1.1.1` |
| `diagnose.host` / `diagnose.port` | Local Cursor diagnose API | `127.0.0.1` / `8787` |
| `repoRoot` | Folder containing `package.json` for auto‑starting the Node diagnose API | Leave `""` to use the folder that contains `config.json` |

#### Wi‑Fi adapter: printer Direct is usually 2.4 GHz

If the Direct SSID never appears in the list but the printer is on, check the adapter is not **5 GHz only**:

```powershell
Get-NetAdapterAdvancedProperty -Name "Wi-Fi" -DisplayName "Band Selection" | Format-Table DisplayName, DisplayValue
```

Set **Band Selection** to **All Band** (or **2.4G Only** for testing) in **Device Manager → your Wi‑Fi adapter → Properties → Advanced**, or via PowerShell (admin):

```powershell
Set-NetAdapterAdvancedProperty -Name "Wi-Fi" -DisplayName "Band Selection" -DisplayValue "1. All Band"
```

Display values vary by driver; use the list from `Get-NetAdapterAdvancedProperty` for your card.

### Maximum internet speed when switching home

When you **connect to internet**, the tray applies `wifiAdapter.onInternet` settings **before** joining Wi‑Fi. Defaults (in `config.example.json`) aim for best throughput:

| Setting | Typical purpose |
|---------|-----------------|
| **Band Selection → 5G Only** | Use 5 GHz radio (higher throughput than 2.4 GHz). |
| **Preferred Band → Prefer 5GHz** | Favor 5 GHz when scanning/connecting. |
| **Transmit Power → Highest** | Maximum TX power. |
| **Power Saving → Disabled** | Avoid adapter throttling. |
| **802.11 mode → ax** (if supported) | Wi‑Fi 6/6E speeds with a compatible router. |
| **5 GHz channel bandwidth → Auto** | Widest channel the driver/router negotiate. |
| **U-APSD → Disabled** | Often better sustained throughput on laptops. |

Use a **5 GHz SSID/profile** in `internet.*` (many routers use a separate name such as `YourNetwork_5G`). After connect, the app checks `netsh wlan show interfaces` for `Band : 5 GHz`.

When you **connect to printer**, `wifiAdapter.onPrinter` switches **Band Selection** back to **All Band** so 2.4 GHz Wi‑Fi Direct is visible.

**List your adapter’s exact option labels** (copy into `config.json`):

```powershell
Get-NetAdapterAdvancedProperty -Name "Wi-Fi" | Format-Table DisplayName, DisplayValue, ValidDisplayValues -AutoSize
```

If tuning fails with “Access is denied”, approve the **UAC** prompt (`.NET` tray, when `elevateIfDenied` is `true`) or run the tray once as Administrator.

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