import { Agent, CursorAgentError } from "@cursor/sdk";
import path from "node:path";
import { fileURLToPath } from "node:url";
import type { DiagnosticSnapshot } from "./wifi.js";

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");

export interface DiagnoseRequest {
  error: string;
  snapshot: DiagnosticSnapshot;
}

export interface DiagnoseResponse {
  ok: boolean;
  diagnosis: string;
  agentStatus?: string;
  error?: string;
}

function buildPrompt(req: DiagnoseRequest): string {
  return [
    "You are diagnosing a Brother DCP-T510W Wi-Fi Direct switching failure on this Windows PC.",
    "Investigate using shell tools if needed (netsh wlan, ping, Get-NetAdapterAdvancedProperty).",
    "Do NOT change Wi-Fi settings or Band Selection unless clearly broken (e.g. still 5G Only).",
    "Do NOT invent fixes; base conclusions on evidence from the snapshot and live checks.",
    "",
    "Return a concise answer for a non-expert tray dialog:",
    "1) Root cause (1-2 sentences)",
    "2) Exact fix steps (numbered, short)",
    "3) Confidence: Certain / Likely / Guessing",
    "",
    `User-facing error: ${req.error}`,
    "",
    "Diagnostics snapshot JSON:",
    "```json",
    JSON.stringify(req.snapshot, null, 2),
    "```",
  ].join("\n");
}

export async function diagnoseWithCursor(
  req: DiagnoseRequest,
): Promise<DiagnoseResponse> {
  const apiKey = process.env.CURSOR_API_KEY?.trim();
  if (!apiKey) {
    return {
      ok: false,
      diagnosis: "",
      error:
        "CURSOR_API_KEY is not set. Create a key at https://cursor.com/dashboard/integrations and set it before starting the tray app.",
    };
  }

  try {
    const result = await Agent.prompt(buildPrompt(req), {
      apiKey,
      model: { id: "composer-2.5" },
      local: { cwd: repoRoot },
    });

    if (result.status === "error") {
      return {
        ok: false,
        diagnosis: "",
        agentStatus: result.status,
        error: `Cursor agent run failed (id=${result.id}). Check the Cursor dashboard or retry.`,
      };
    }

    const text = (result.result ?? "").trim();
    if (!text) {
      return {
        ok: false,
        diagnosis: "",
        agentStatus: result.status,
        error: "Cursor returned an empty diagnosis.",
      };
    }

    return {
      ok: true,
      diagnosis: text,
      agentStatus: result.status,
    };
  } catch (err) {
    if (err instanceof CursorAgentError) {
      return {
        ok: false,
        diagnosis: "",
        error: `Cursor agent startup failed: ${err.message} (retryable=${err.isRetryable})`,
      };
    }
    return {
      ok: false,
      diagnosis: "",
      error: err instanceof Error ? err.message : String(err),
    };
  }
}
