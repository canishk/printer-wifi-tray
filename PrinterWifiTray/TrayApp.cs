namespace PrinterWifiTray;

internal sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _diagnoseItem;
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private SwitchResult? _lastFailure;
    private bool _busy;
    private TrayStatus _status = TrayStatus.Internet;

    public TrayApp()
    {
        _statusItem = new ToolStripMenuItem("Status: …") { Enabled = false };
        var toggleItem = new ToolStripMenuItem("Toggle Internet ↔ Printer", null, async (_, _) => await RunSwitchAsync(WifiSwitcher.ToggleAsync));
        var internetItem = new ToolStripMenuItem("Connect Internet", null, async (_, _) => await RunSwitchAsync(WifiSwitcher.ConnectInternetAsync));
        var printerItem = new ToolStripMenuItem("Connect Printer", null, async (_, _) => await RunSwitchAsync(WifiSwitcher.ConnectPrinterAsync));
        _diagnoseItem = new ToolStripMenuItem("Diagnose with Cursor", null, async (_, _) => await RunDiagnoseAsync());
        var exitItem = new ToolStripMenuItem("Exit", null, (_, _) => Application.Exit());

        var menu = new ContextMenuStrip();
        menu.Items.AddRange([
            _statusItem,
            new ToolStripSeparator(),
            toggleItem,
            internetItem,
            printerItem,
            new ToolStripSeparator(),
            _diagnoseItem,
            new ToolStripSeparator(),
            exitItem,
        ]);

        _tray = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "Printer / Internet",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.MouseClick += OnTrayMouseClick;

        _refreshTimer = new System.Windows.Forms.Timer { Interval = 15_000 };
        _refreshTimer.Tick += async (_, _) => await RefreshStatusAsync();
        _refreshTimer.Start();

        _ = RefreshStatusAsync();
    }

    private void OnTrayMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            _ = RunSwitchAsync(WifiSwitcher.ToggleAsync);
    }

    private async Task RefreshStatusAsync()
    {
        try
        {
            var ssid = await WifiSwitcher.GetCurrentSsidAsync();
            var mode = WifiSwitcher.DetectMode(ssid);
            _status = mode switch
            {
                NetworkMode.Internet => TrayStatus.Internet,
                NetworkMode.Printer => TrayStatus.Printer,
                NetworkMode.Disconnected => TrayStatus.Error,
                _ => TrayStatus.Other,
            };
            _statusItem.Text = mode switch
            {
                NetworkMode.Internet => $"Status: Internet ({NetworkProfiles.InternetSsid})",
                NetworkMode.Printer => "Status: Printer (Wi-Fi Direct)",
                NetworkMode.Disconnected => "Status: Disconnected",
                _ => $"Status: Other ({ssid})",
            };
            _tray.Icon = IconForStatus(_status);
            _tray.Text = _statusItem.Text;
        }
        catch
        {
            _tray.Text = "Printer / Internet (status unknown)";
        }
    }

    private async Task RunSwitchAsync(Func<CancellationToken, Task<SwitchResult>> action)
    {
        if (_busy) return;
        _busy = true;
        SetTrayStatus(TrayStatus.Switching, "Switching network…");
        try
        {
            var result = await action(CancellationToken.None);
            if (!result.Ok)
            {
                _lastFailure = result;
                SetTrayStatus(TrayStatus.Error, result.Message);
                ShowBalloon("Switch failed", result.Message, ToolTipIcon.Warning);
                await ShowDiagnosisAsync(result.Message, result.Snapshot);
            }
            else
            {
                _lastFailure = null;
                SetTrayStatus(
                    result.Mode == NetworkMode.Printer ? TrayStatus.Printer : TrayStatus.Internet,
                    result.Message);
                ShowBalloon("Network updated", result.Message, ToolTipIcon.Info);
            }

            await RefreshStatusAsync();
        }
        catch (Exception ex)
        {
            var snapshot = await WifiSwitcher.CollectSnapshotAsync("internet", "", ex.Message);
            _lastFailure = new SwitchResult
            {
                Ok = false,
                Mode = NetworkMode.Other,
                Message = ex.Message,
                Snapshot = snapshot,
            };
            SetTrayStatus(TrayStatus.Error, ex.Message);
            ShowBalloon("Error", ex.Message, ToolTipIcon.Error);
            await ShowDiagnosisAsync(ex.Message, snapshot);
            await RefreshStatusAsync();
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RunDiagnoseAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var error = _lastFailure?.Message
                ?? "Manual diagnose — no prior switch failure recorded.";
            var snapshot = _lastFailure?.Snapshot
                ?? await WifiSwitcher.CollectSnapshotAsync(
                    WifiSwitcher.DetectMode(await WifiSwitcher.GetCurrentSsidAsync()) == NetworkMode.Printer
                        ? "printer"
                        : "internet",
                    "",
                    "manual");
            ShowBalloon("Cursor", "Investigating… this may take a minute.", ToolTipIcon.Info);
            await ShowDiagnosisAsync(error, snapshot);
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task ShowDiagnosisAsync(string error, DiagnosticSnapshot snapshot)
    {
        await DiagnoseServerLauncher.EnsureRunningAsync();
        var (ok, text, diagError) = await DiagnoseClient.DiagnoseAsync(error, snapshot);
        if (ok)
            MessageBox.Show(text, "Cursor diagnosis", MessageBoxButtons.OK, MessageBoxIcon.Information);
        else
            MessageBox.Show(
                diagError ?? "Diagnose API unavailable. Set CURSOR_API_KEY and run npm install in printer-fix.",
                "Cursor diagnosis unavailable",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
    }

    private void SetTrayStatus(TrayStatus status, string tooltip)
    {
        _status = status;
        _tray.Icon = IconForStatus(status);
        _tray.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    private void ShowBalloon(string title, string text, ToolTipIcon icon)
    {
        _tray.BalloonTipTitle = title;
        _tray.BalloonTipText = text.Length > 255 ? text[..255] : text;
        _tray.BalloonTipIcon = icon;
        _tray.ShowBalloonTip(4000);
    }

    private static Icon LoadTrayIcon()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "tray.ico");
        if (File.Exists(local))
            return new Icon(local);
        return SystemIcons.Application;
    }

    private static Icon IconForStatus(TrayStatus status) => status switch
    {
        TrayStatus.Internet => TintIcon(LoadTrayIcon(), Color.FromArgb(20, 90, 160)),
        TrayStatus.Printer => TintIcon(LoadTrayIcon(), Color.FromArgb(30, 140, 70)),
        TrayStatus.Switching => TintIcon(LoadTrayIcon(), Color.FromArgb(200, 140, 20)),
        TrayStatus.Error => TintIcon(LoadTrayIcon(), Color.FromArgb(190, 50, 50)),
        _ => LoadTrayIcon(),
    };

    private static Icon TintIcon(Icon baseIcon, Color tint)
    {
        using var bmp = new Bitmap(baseIcon.Width, baseIcon.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(tint);
            g.DrawIcon(baseIcon, new Rectangle(0, 0, bmp.Width, bmp.Height));
        }

        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void ExitThreadCore()
    {
        _refreshTimer.Stop();
        _refreshTimer.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }

    private enum TrayStatus
    {
        Internet,
        Printer,
        Switching,
        Error,
        Other,
    }
}