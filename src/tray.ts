import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { INTERNET_SSID } from "./config.js";
import { requestDiagnosis } from "./client.js";
import { showMessage } from "./notify.js";
import {
  collectSnapshot,
  connectInternet,
  connectPrinter,
  detectMode,
  getCurrentSsid,
  toggle,
  type SwitchResult,
} from "./wifi.js";

type SysTrayCtor = {
  new (options: {
    menu: {
      icon: string;
      title?: string;
      tooltip?: string;
      items: Array<Record<string, unknown>>;
    };
    debug?: boolean;
    copyDir?: boolean;
  }): {
    ready(): Promise<void>;
    onClick(handler: (action: { item: { click?: () => void } }) => void): void;
    sendAction(action: { type: string; item?: Record<string, unknown> }): void;
    kill(exit?: boolean): void;
  };
  separator: Record<string, unknown>;
};

const require = createRequire(import.meta.url);
const systrayExport = require("systray2") as SysTrayCtor | { default: SysTrayCtor };
const SysTray =
  typeof systrayExport === "function"
    ? systrayExport
    : systrayExport.default;

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");

function iconPath(): string {
  const ico = path.join(root, "assets", "tray.ico");
  if (!fs.existsSync(ico)) {
    throw new Error(`Missing tray icon at ${ico}`);
  }
  return ico;
}

function statusTitle(ssid: string | null): string {
  const mode = detectMode(ssid);
  if (mode === "internet") return `Status: Internet (${INTERNET_SSID})`;
  if (mode === "printer") return "Status: Printer (Wi-Fi Direct)";
  if (mode === "disconnected") return "Status: Disconnected";
  return `Status: Other (${ssid})`;
}

export async function startTray(): Promise<InstanceType<SysTrayCtor>> {
  let busy = false;
  let lastFailure: SwitchResult | null = null;

  const itemStatus = {
    title: "Status: …",
    tooltip: "Current network",
    checked: false,
    enabled: false,
  };
  const itemInternet = {
    title: "Connect Internet",
    tooltip: `Switch to ${INTERNET_SSID}`,
    checked: false,
    enabled: true,
    click: () => void runSwitch(() => connectInternet()),
  };
  const itemPrinter = {
    title: "Connect Printer",
    tooltip: "Switch to Brother Wi-Fi Direct",
    checked: false,
    enabled: true,
    click: () => void runSwitch(() => connectPrinter()),
  };
  const itemToggle = {
    title: "Toggle Internet ↔ Printer",
    tooltip: "Flip between networks",
    checked: false,
    enabled: true,
    click: () => void runSwitch(() => toggle()),
  };
  const itemDiagnose = {
    title: "Diagnose last error with Cursor",
    tooltip: "POST diagnostics to local Cursor diagnose API",
    checked: false,
    enabled: true,
    click: () => void runDiagnose(),
  };
  const itemExit = {
    title: "Exit",
    tooltip: "Quit tray app",
    checked: false,
    enabled: true,
    click: () => {
      systray.kill(false);
      process.exit(0);
    },
  };

  const systray = new SysTray({
    menu: {
      icon: iconPath(),
      title: "Printer Wi-Fi",
      tooltip: "Printer / Internet switcher",
      items: [
        itemStatus,
        SysTray.separator,
        itemToggle,
        itemInternet,
        itemPrinter,
        SysTray.separator,
        itemDiagnose,
        SysTray.separator,
        itemExit,
      ],
    },
    debug: false,
    copyDir: true,
  });

  async function refreshStatus(): Promise<void> {
    const ssid = await getCurrentSsid();
    itemStatus.title = statusTitle(ssid);
    systray.sendAction({ type: "update-item", item: itemStatus });
  }

  async function runSwitch(action: () => Promise<SwitchResult>): Promise<void> {
    if (busy) return;
    busy = true;
    itemStatus.title = "Status: Switching…";
    systray.sendAction({ type: "update-item", item: itemStatus });
    try {
      const result = await action();
      if (!result.ok) {
        lastFailure = result;
        await showMessage("Printer Wi-Fi — failed", result.message);
        const diagnosis = await requestDiagnosis(result.message, result.snapshot);
        if (diagnosis.ok) {
          await showMessage("Cursor diagnosis", diagnosis.diagnosis);
        } else {
          await showMessage(
            "Cursor diagnosis unavailable",
            diagnosis.error ??
              "Could not reach diagnose API. Ensure CURSOR_API_KEY is set.",
          );
        }
      } else {
        lastFailure = null;
        await showMessage("Printer Wi-Fi", result.message);
      }
      await refreshStatus();
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      const snapshot = await collectSnapshot("internet", "", message);
      lastFailure = {
        ok: false,
        mode: "other",
        ssid: null,
        message,
        snapshot,
      };
      await showMessage("Printer Wi-Fi — error", message);
      const diagnosis = await requestDiagnosis(message, snapshot);
      await showMessage(
        diagnosis.ok ? "Cursor diagnosis" : "Cursor diagnosis unavailable",
        diagnosis.ok
          ? diagnosis.diagnosis
          : (diagnosis.error ?? "Diagnose API failed"),
      );
      await refreshStatus();
    } finally {
      busy = false;
    }
  }

  async function runDiagnose(): Promise<void> {
    if (busy) return;
    busy = true;
    try {
      const failure = lastFailure;
      const error =
        failure?.message ??
        "Manual diagnose requested — no prior switch failure recorded.";
      const snapshot =
        failure?.snapshot ??
        (await collectSnapshot(
          detectMode(await getCurrentSsid()) === "printer"
            ? "printer"
            : "internet",
          "",
          "manual",
        ));
      await showMessage(
        "Printer Wi-Fi",
        "Asking Cursor to investigate… This may take a minute.",
      );
      const diagnosis = await requestDiagnosis(error, snapshot);
      await showMessage(
        diagnosis.ok ? "Cursor diagnosis" : "Cursor diagnosis unavailable",
        diagnosis.ok
          ? diagnosis.diagnosis
          : (diagnosis.error ?? "Diagnose API failed"),
      );
    } finally {
      busy = false;
    }
  }

  systray.onClick((action) => {
    const item = action.item as { click?: () => void };
    item.click?.();
  });

  await systray.ready();
  await refreshStatus();
  setInterval(() => {
    void refreshStatus();
  }, 15_000);

  return systray;
}
