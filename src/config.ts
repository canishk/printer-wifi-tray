import { loadConfig, type AppConfig } from "./loadConfig.js";

const cfg = loadConfig();
export const appConfig: AppConfig = cfg;

export const INTERNET_PROFILE = cfg.internet.profile;
export const INTERNET_SSID = cfg.internet.ssid;
export const PRINTER_PROFILE = cfg.printer.profile;
export const PRINTER_SSID = cfg.printer.ssid;
export const PRINTER_IP = cfg.printer.ip;
export const INTERNET_PING_HOST = cfg.internetPingHost;

export const DIAGNOSE_HOST = cfg.diagnose.host;
export const DIAGNOSE_PORT = cfg.diagnose.port;
export const DIAGNOSE_BASE = `http://${DIAGNOSE_HOST}:${DIAGNOSE_PORT}`;

export const REPO_ROOT = cfg.repoRoot;