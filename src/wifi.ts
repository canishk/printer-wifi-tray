import { execFile } from "node:child_process";
import { promisify } from "node:util";
import {
  appConfig,
  INTERNET_PING_HOST,
  INTERNET_PROFILE,
  INTERNET_SSID,
  PRINTER_IP,
  PRINTER_PROFILE,
  PRINTER_SSID,
} from "./config.js";
import {
  applyInternetPerformance,
  applyPrinterPerformance,
  getConnectedBand,
} from "./wifiAdapterTuner.js";

const execFileAsync = promisify(execFile);

export type NetworkMode = "internet" | "printer" | "other" | "disconnected";

export interface SwitchResult {
  ok: boolean;
  mode: NetworkMode;
  ssid: string | null;
  message: string;
  snapshot: DiagnosticSnapshot;
}

export interface DiagnosticSnapshot {
  timestamp: string;
  intendedMode: "internet" | "printer";
  currentSsid: string | null;
  interfaces: string;
  networks: string;
  bandSelection: string;
  pingTarget: string;
  pingOk: boolean;
  pingOutput: string;
  netshConnectOutput: string;
  errorHint: string | null;
}

async function run(
  command: string,
  args: string[],
  timeoutMs = 30_000,
): Promise<{ stdout: string; stderr: string; code: number }> {
  try {
    const { stdout, stderr } = await execFileAsync(command, args, {
      windowsHide: true,
      timeout: timeoutMs,
      encoding: "utf8",
      maxBuffer: 2 * 1024 * 1024,
    });
    return { stdout: stdout ?? "", stderr: stderr ?? "", code: 0 };
  } catch (err: unknown) {
    const e = err as {
      stdout?: string;
      stderr?: string;
      code?: number;
      message?: string;
    };
    return {
      stdout: e.stdout ?? "",
      stderr: e.stderr ?? e.message ?? String(err),
      code: typeof e.code === "number" ? e.code : 1,
    };
  }
}

export async function getCurrentSsid(): Promise<string | null> {
  const { stdout } = await run("netsh", ["wlan", "show", "interfaces"]);
  const match = stdout.match(/^\s*SSID\s*:\s*(.+)\s*$/m);
  if (!match) return null;
  const value = match[1].trim();
  return value.length ? value : null;
}

export function detectMode(ssid: string | null): NetworkMode {
  if (!ssid) return "disconnected";
  if (ssid === INTERNET_SSID) return "internet";
  if (ssid === PRINTER_SSID) return "printer";
  return "other";
}

async function pingHost(host: string): Promise<{ ok: boolean; output: string }> {
  const { stdout, stderr, code } = await run("ping", ["-n", "2", "-w", "1000", host]);
  const output = `${stdout}\n${stderr}`.trim();
  return { ok: code === 0 && /TTL=/i.test(output), output };
}

async function getBandSelection(): Promise<string> {
  const script = [
    "Get-NetAdapterAdvancedProperty -Name 'Wi-Fi' -DisplayName 'Band Selection' |",
    "Select-Object -ExpandProperty DisplayValue",
  ].join(" ");
  const { stdout, stderr, code } = await run("powershell", [
    "-NoProfile",
    "-Command",
    script,
  ]);
  if (code !== 0) return `unavailable: ${stderr || stdout}`.trim();
  return stdout.trim() || "unknown";
}

export async function collectSnapshot(
  intendedMode: "internet" | "printer",
  netshConnectOutput = "",
  errorHint: string | null = null,
): Promise<DiagnosticSnapshot> {
  const pingTarget = intendedMode === "printer" ? PRINTER_IP : INTERNET_PING_HOST;
  const [ssid, interfaces, networks, bandSelection, ping] = await Promise.all([
    getCurrentSsid(),
    run("netsh", ["wlan", "show", "interfaces"]),
    run("netsh", ["wlan", "show", "networks", "mode=bssid"]),
    getBandSelection(),
    pingHost(pingTarget),
  ]);

  return {
    timestamp: new Date().toISOString(),
    intendedMode,
    currentSsid: ssid,
    interfaces: interfaces.stdout.trim(),
    networks: networks.stdout.trim(),
    bandSelection,
    pingTarget,
    pingOk: ping.ok,
    pingOutput: ping.output,
    netshConnectOutput,
    errorHint,
  };
}

async function waitForSsid(
  expected: string,
  timeoutMs = 15_000,
): Promise<string | null> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const ssid = await getCurrentSsid();
    if (ssid === expected) return ssid;
    await new Promise((r) => setTimeout(r, 1000));
  }
  return getCurrentSsid();
}

export async function connectInternet(): Promise<SwitchResult> {
  return connectMode("internet", INTERNET_PROFILE, INTERNET_SSID, INTERNET_PING_HOST);
}

export async function connectPrinter(): Promise<SwitchResult> {
  return connectMode("printer", PRINTER_PROFILE, PRINTER_SSID, PRINTER_IP);
}

async function connectMode(
  mode: "internet" | "printer",
  profile: string,
  ssid: string,
  pingTarget: string,
): Promise<SwitchResult> {
  const tuneLog =
    mode === "internet"
      ? await applyInternetPerformance(appConfig)
      : await applyPrinterPerformance(appConfig);

  const connect = await run("netsh", [
    "wlan",
    "connect",
    `name=${profile}`,
    `ssid=${ssid}`,
  ]);
  const connectOut = `${connect.stdout}\n${connect.stderr}\n[adapter-tune]\n${tuneLog}`.trim();

  if (mode === "printer") {
    const scan = await run("netsh", ["wlan", "show", "networks"]);
    if (!scan.stdout.includes(PRINTER_SSID)) {
      const hint =
        "Printer Direct SSID is not broadcasting. On the DCP-T510W: Menu > Network > Wi-Fi Direct > Manual > On. Also confirm Wi-Fi Band Selection is All Band (not 5G Only).";
      const snapshot = await collectSnapshot(mode, connectOut, hint);
      return {
        ok: false,
        mode: detectMode(snapshot.currentSsid),
        ssid: snapshot.currentSsid,
        message: hint,
        snapshot,
      };
    }
  }

  const associated = await waitForSsid(ssid);
  const ping = await pingHost(pingTarget);
  const snapshot = await collectSnapshot(
    mode,
    connectOut,
    ping.ok ? null : `Connected SSID=${associated ?? "none"} but ping ${pingTarget} failed`,
  );

  const ok = associated === ssid && ping.ok;
  let message: string;
  if (ok && mode === "printer") {
    message = `Connected to printer (${ssid}). Internet is unavailable until you switch back.`;
  } else if (ok && mode === "internet") {
    const band = await getConnectedBand();
    const bandNote =
      band && band.includes("5")
        ? `Linked on ${band} with performance-oriented adapter settings.`
        : band
          ? `Connected, but radio band is ${band} (expected 5 GHz for best speed).`
          : "Connected with performance-oriented adapter settings applied.";
    message = `Connected to internet (${ssid}). ${bandNote}`;
  } else {
    message =
      snapshot.errorHint ?? `Failed to reach ${pingTarget} on ${ssid}.`;
  }

  return {
    ok,
    mode: detectMode(associated),
    ssid: associated,
    message,
    snapshot,
  };
}

export async function toggle(): Promise<SwitchResult> {
  const ssid = await getCurrentSsid();
  const mode = detectMode(ssid);
  if (mode === "printer") return connectInternet();
  return connectPrinter();
}
