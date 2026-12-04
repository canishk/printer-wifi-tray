import { execFile } from "node:child_process";
import { promisify } from "node:util";

const execFileAsync = promisify(execFile);

function escapePsSingleQuoted(text: string): string {
  return text.replace(/'/g, "''");
}

/** Show a Windows balloon-style message box (blocks until dismissed). */
export async function showMessage(
  title: string,
  message: string,
): Promise<void> {
  const script = `
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.MessageBox]::Show(
  '${escapePsSingleQuoted(message)}',
  '${escapePsSingleQuoted(title)}',
  [System.Windows.Forms.MessageBoxButtons]::OK,
  [System.Windows.Forms.MessageBoxIcon]::Information
) | Out-Null
`;
  await execFileAsync(
    "powershell",
    ["-NoProfile", "-WindowStyle", "Hidden", "-Command", script],
    { windowsHide: true },
  );
}
