import http from "node:http";
import { DIAGNOSE_HOST, DIAGNOSE_PORT } from "./config.js";
import { diagnoseWithCursor, type DiagnoseRequest } from "./diagnose.js";

function readJson(req: http.IncomingMessage): Promise<unknown> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    req.on("data", (c) => chunks.push(Buffer.isBuffer(c) ? c : Buffer.from(c)));
    req.on("end", () => {
      try {
        const raw = Buffer.concat(chunks).toString("utf8");
        resolve(raw ? JSON.parse(raw) : {});
      } catch (err) {
        reject(err);
      }
    });
    req.on("error", reject);
  });
}

function sendJson(
  res: http.ServerResponse,
  status: number,
  body: unknown,
): void {
  const payload = JSON.stringify(body);
  res.writeHead(status, {
    "Content-Type": "application/json; charset=utf-8",
    "Content-Length": Buffer.byteLength(payload),
  });
  res.end(payload);
}

export function startDiagnoseServer(): http.Server {
  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url ?? "/", `http://${DIAGNOSE_HOST}:${DIAGNOSE_PORT}`);

    if (req.method === "GET" && url.pathname === "/health") {
      sendJson(res, 200, {
        ok: true,
        hasApiKey: Boolean(process.env.CURSOR_API_KEY?.trim()),
      });
      return;
    }

    if (req.method === "POST" && url.pathname === "/diagnose") {
      try {
        const body = (await readJson(req)) as DiagnoseRequest;
        if (!body?.error || !body?.snapshot) {
          sendJson(res, 400, {
            ok: false,
            diagnosis: "",
            error: "Body must include error and snapshot.",
          });
          return;
        }
        const result = await diagnoseWithCursor(body);
        sendJson(res, result.ok ? 200 : 502, result);
      } catch (err) {
        sendJson(res, 500, {
          ok: false,
          diagnosis: "",
          error: err instanceof Error ? err.message : String(err),
        });
      }
      return;
    }

    sendJson(res, 404, { ok: false, error: "Not found" });
  });

  server.listen(DIAGNOSE_PORT, DIAGNOSE_HOST, () => {
    console.log(
      `[diagnose-api] listening on http://${DIAGNOSE_HOST}:${DIAGNOSE_PORT}`,
    );
  });

  return server;
}
