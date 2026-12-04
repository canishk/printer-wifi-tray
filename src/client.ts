import { DIAGNOSE_BASE } from "./config.js";
import type { DiagnosticSnapshot } from "./wifi.js";

export async function requestDiagnosis(
  error: string,
  snapshot: DiagnosticSnapshot,
): Promise<{ ok: boolean; diagnosis: string; error?: string }> {
  const res = await fetch(`${DIAGNOSE_BASE}/diagnose`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ error, snapshot }),
  });
  const data = (await res.json()) as {
    ok: boolean;
    diagnosis: string;
    error?: string;
  };
  return data;
}

export async function healthCheck(): Promise<boolean> {
  try {
    const res = await fetch(`${DIAGNOSE_BASE}/health`);
    return res.ok;
  } catch {
    return false;
  }
}
