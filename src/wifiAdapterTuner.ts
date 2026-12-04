import { execFile } from "node:child_process";
import { promisify } from "node:util";
import type { AppConfig } from "./loadConfig.js";

const execFileAsync = promisify(execFile);

type PropertySetting = { displayName: string; displayValue: string };

const defaultInternet: PropertySetting[] = [
  { displayName: "Band Selection", displayValue: "3. 5G Only" },
  { displayName: "Preferred Band", displayValue: "3. Prefer 5GHz band" },
  { displayName: "Transmit Power Level", displayValue: "1. Highest" },
  { displayName: "Power Saving", displayValue: "Disabled" },
  { displayName: "802.11ax/ac/n/abg", displayValue: "1. 802.11ax" },
  { displayName: "5GHz channel bandwidth", displayValue: "1. Auto" },
  { displayName: "U-APSD Support", displayValue: "Disabled" },
];

const defaultPrinter: PropertySetting[] = [
  { displayName: "Band Selection", displayValue: "1. All Band" },
  { displayName: "Preferred Band", displayValue: "1. No Preference" },
];

function escapePs(v: string): string {
  return v.replace(/'/g, "''");
}

function buildScript(adapterName: string, settings: PropertySetting[]): string {
  const entries = settings
    .map(
      (s) =>
        `  @{ Name = '${escapePs(s.displayName)}'; Value = '${escapePs(s.displayValue)}' }`,
    )
    .join(",\n");
  return `
$ErrorActionPreference = 'Continue'
$adapter = '${escapePs(adapterName)}'
$log = @()
foreach ($entry in @(
${entries}
)) {
  try {
    $prop = Get-NetAdapterAdvancedProperty -Name $adapter -DisplayName $entry.Name -ErrorAction Stop
    $target = $entry.Value
    if ($prop.ValidDisplayValues -and ($prop.ValidDisplayValues -notcontains $target)) {
      $needle = $target -replace '^[0-9]+\\.\\s*',''
      $fuzzy = $prop.ValidDisplayValues | Where-Object { $_ -like ('*' + $needle + '*') } | Select-Object -First 1
      if ($fuzzy) { $target = $fuzzy }
    }
    Set-NetAdapterAdvancedProperty -Name $adapter -DisplayName $entry.Name -DisplayValue $target -ErrorAction Stop
    $log += "OK: $($entry.Name) = $target"
  } catch {
    $log += "FAILED: $($entry.Name) — $($_.Exception.Message)"
  }
}
$log -join [Environment]::NewLine
`.trim();
}

async function runPs(script: string): Promise<string> {
  const encoded = Buffer.from(script, "utf16le").toString("base64");
  try {
    const { stdout, stderr } = await execFileAsync(
      "powershell",
      ["-NoProfile", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded],
      { windowsHide: true, maxBuffer: 4 * 1024 * 1024 },
    );
    return `${stdout}\n${stderr}`.trim();
  } catch (err: unknown) {
    const e = err as { stdout?: string; stderr?: string; message?: string };
    return `${e.stdout ?? ""}\n${e.stderr ?? e.message ?? String(err)}`.trim();
  }
}

export async function applyInternetPerformance(
  cfg: AppConfig,
): Promise<string> {
  const wa = cfg.wifiAdapter;
  const settings =
    wa?.onInternet && wa.onInternet.length > 0 ? wa.onInternet : defaultInternet;
  return applyTuning(wa?.interfaceName ?? "Wi-Fi", settings, wa?.elevateIfDenied ?? true);
}

export async function applyPrinterPerformance(
  cfg: AppConfig,
): Promise<string> {
  const wa = cfg.wifiAdapter;
  const settings =
    wa?.onPrinter && wa.onPrinter.length > 0 ? wa.onPrinter : defaultPrinter;
  return applyTuning(wa?.interfaceName ?? "Wi-Fi", settings, wa?.elevateIfDenied ?? true);
}

async function applyTuning(
  adapterName: string,
  settings: PropertySetting[],
  _elevateIfDenied: boolean,
): Promise<string> {
  const script = buildScript(adapterName, settings);
  return runPs(script);
}

export async function getConnectedBand(): Promise<string | null> {
  const { stdout } = await execFileAsync("netsh", ["wlan", "show", "interfaces"], {
    windowsHide: true,
  });
  const match = stdout.match(/^\s*Band\s*:\s*(.+)\s*$/m);
  return match?.[1]?.trim() ?? null;
}