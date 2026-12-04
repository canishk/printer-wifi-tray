import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

export interface AdapterPropertySetting {
  displayName: string;
  displayValue: string;
}

export interface AppConfig {
  internet: { profile: string; ssid: string };
  printer: { profile: string; ssid: string; ip: string };
  internetPingHost: string;
  diagnose: { host: string; port: number };
  repoRoot: string;
  wifiAdapter?: {
    interfaceName?: string;
    elevateIfDenied?: boolean;
    onInternet?: AdapterPropertySetting[];
    onPrinter?: AdapterPropertySetting[];
  };
}

const defaults: AppConfig = {
  internet: { profile: "YourHomeWiFiProfileName", ssid: "YourHomeWiFi" },
  printer: {
    profile: "DIRECT-YourPrinterProfileName",
    ssid: "DIRECT-YourPrinter",
    ip: "192.168.118.1",
  },
  internetPingHost: "8.8.8.8",
  diagnose: { host: "127.0.0.1", port: 8787 },
  repoRoot: "",
};

function findConfigPath(): string | null {
  const fromEnv = process.env.PRINTER_WIFI_CONFIG?.trim();
  if (fromEnv && fs.existsSync(fromEnv)) return path.resolve(fromEnv);

  const moduleDir = path.dirname(fileURLToPath(import.meta.url));
  const candidates = [
    path.resolve(moduleDir, "..", "config.json"),
    path.resolve(process.cwd(), "config.json"),
  ];
  for (const p of candidates) {
    if (fs.existsSync(p)) return p;
  }
  return null;
}

export function loadConfig(): AppConfig {
  const configPath = findConfigPath();
  if (!configPath) {
    throw new Error(
      "config.json not found. Copy config.example.json to config.json and set your Wi-Fi profile names.",
    );
  }

  const raw = JSON.parse(fs.readFileSync(configPath, "utf8")) as Partial<AppConfig>;
  const repoRoot =
    raw.repoRoot?.trim() ||
    path.dirname(configPath);

  return {
    internet: { ...defaults.internet, ...raw.internet },
    printer: { ...defaults.printer, ...raw.printer },
    internetPingHost: raw.internetPingHost ?? defaults.internetPingHost,
    diagnose: { ...defaults.diagnose, ...raw.diagnose },
    repoRoot,
  };
}