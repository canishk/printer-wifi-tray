import { startDiagnoseServer } from "./server.js";

if (!process.env.CURSOR_API_KEY?.trim()) {
  console.error("Set CURSOR_API_KEY before starting the diagnose API.");
  process.exit(1);
}

startDiagnoseServer();
