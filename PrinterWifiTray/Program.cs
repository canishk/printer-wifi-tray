namespace PrinterWifiTray;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, NetworkProfiles.SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Printer Wi-Fi Tray is already running. Check the notification area.",
                "Printer Wi-Fi Tray",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        try
        {
            _ = NetworkProfiles.Config;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Printer Wi-Fi Tray — configuration",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}