import { startDiagnoseServer } from "./server.js";
import { startTray } from "./tray.js";

async function main(): Promise<void> {
  if (!process.env.CURSOR_API_KEY?.trim()) {
    console.warn(
      "[warn] CURSOR_API_KEY is not set. Switching still works; Cursor diagnosis will fail until you set it.",
    );
  }

  startDiagnoseServer();
  await startTray();
  console.log("[tray] Printer Wi-Fi tray is running. Right-click the tray icon.");
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
