using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace P4SyncManager
{
    public class ClientConfig
    {
        public string ServerHost { get; set; }
        public int ServerPort { get; set; }
        public bool AutoDiscover { get; set; }
        public string P4PortOverride { get; set; }

        public ClientConfig()
        {
            ServerHost = AppConstants.AutoServerHost;
            ServerPort = AppConstants.DefaultAgentPort;
            AutoDiscover = true;
            P4PortOverride = "";
        }
    }

    internal static class TrayIconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateStatusIcon(Color bgColor, Color dotColor, string label)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Rounded dark slate badge
                using (var bgBrush = new SolidBrush(bgColor))
                using (var path = CreateRoundRect(1, 1, 29, 29, 7))
                {
                    g.FillPath(bgBrush, path);
                    using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
                        g.DrawPath(pen, path);
                }

                // "P4" crisp text
                using (var font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point))
                using (var textBrush = new SolidBrush(Color.White))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(label, font, textBrush, new RectangleF(0, 1, 30, 28), sf);
                }

                // Bottom-right status dot
                using (var dotBorder = new SolidBrush(Color.FromArgb(20, 24, 34)))
                    g.FillEllipse(dotBorder, 19, 19, 12, 12);
                using (var dotBrush = new SolidBrush(dotColor))
                    g.FillEllipse(dotBrush, 21, 21, 8, 8);

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    Icon clone = (Icon)Icon.FromHandle(hIcon).Clone();
                    return clone;
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath CreateRoundRect(int x, int y, int w, int h, int r)
        {
            var path = new GraphicsPath();
            int d = r * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class StartupHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string GetInstallDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "P4SyncClient"
            );
        }

        public static string GetInstalledExePath()
        {
            return Path.Combine(GetInstallDir(), "P4SyncClient.exe");
        }

        public static string GetConfigPath()
        {
            return Path.Combine(GetInstallDir(), "client_config.json");
        }

        public static bool IsRunningFromInstallDir()
        {
            try
            {
                string current = Path.GetFullPath(Application.ExecutablePath);
                string target = Path.GetFullPath(GetInstalledExePath());
                return string.Equals(current, target, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppConstants.StartupRegistryName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetStartupEnabled(bool enabled, string exePath = null)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;
                if (enabled)
                {
                    string target = string.IsNullOrEmpty(exePath) ? GetInstalledExePath() : exePath;
                    key.SetValue(AppConstants.StartupRegistryName, "\"" + target + "\" --tray");
                }
                else
                {
                    if (key.GetValue(AppConstants.StartupRegistryName) != null)
                        key.DeleteValue(AppConstants.StartupRegistryName, false);
                }
            }
        }

        public static ClientConfig LoadConfig(string customPath = null)
        {
            string path = string.IsNullOrEmpty(customPath) ? GetConfigPath() : customPath;
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    var cfg = JsonUtil.Deserialize<ClientConfig>(json);
                    if (cfg != null)
                    {
                        if (string.IsNullOrWhiteSpace(cfg.ServerHost)) cfg.ServerHost = AppConstants.AutoServerHost;
                        if (cfg.ServerPort <= 0) cfg.ServerPort = AppConstants.DefaultAgentPort;
                        return cfg;
                    }
                }
            }
            catch { }

            // Also check side-by-side config next to current exe (e.g. bundled installer)
            try
            {
                string localCfg = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "client_config.json");
                if (File.Exists(localCfg))
                {
                    var cfg = JsonUtil.Deserialize<ClientConfig>(File.ReadAllText(localCfg, Encoding.UTF8));
                    if (cfg != null)
                    {
                        if (string.IsNullOrWhiteSpace(cfg.ServerHost)) cfg.ServerHost = AppConstants.AutoServerHost;
                        if (cfg.ServerPort <= 0) cfg.ServerPort = AppConstants.DefaultAgentPort;
                        return cfg;
                    }
                }
            }
            catch { }

            return new ClientConfig();
        }

        public static void SaveConfig(ClientConfig cfg, string customPath = null)
        {
            string path = string.IsNullOrEmpty(customPath) ? GetConfigPath() : customPath;
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonUtil.Serialize(cfg), Encoding.UTF8);
        }

        public static void StopOtherClientInstances()
        {
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcessesByName("P4SyncClient"))
                {
                    if (p.Id == myPid) continue;
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }
            }
            catch { }
        }

        public static bool InstallAndLaunch(ClientConfig cfg, bool enableStartup, out string error)
        {
            error = null;
            try
            {
                string dir = GetInstallDir();
                string targetExe = GetInstalledExePath();
                Directory.CreateDirectory(dir);

                StopOtherClientInstances();
                Thread.Sleep(250);

                string currentExe = Path.GetFullPath(Application.ExecutablePath);
                if (!string.Equals(currentExe, Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(currentExe, targetExe, true);
                }

                SaveConfig(cfg);
                SetStartupEnabled(enableStartup, targetExe);

                var psi = new ProcessStartInfo
                {
                    FileName = targetExe,
                    Arguments = "--tray --just-installed",
                    WorkingDirectory = dir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void Uninstall(bool deleteFiles)
        {
            try { SetStartupEnabled(false); } catch { }
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\P4SyncClient", false);
            }
            catch { }
            StopOtherClientInstances();

            if (deleteFiles)
            {
                try
                {
                    string dir = GetInstallDir();
                    string cmd = string.Format("/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"{0}\"", dir);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = cmd,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                catch { }
            }
        }
    }

    internal class InstallDialogForm : Form
    {
        private TextBox txtServer;
        private TextBox txtPort;
        private CheckBox chkStartup;
        public ClientConfig ResultConfig { get; private set; }
        public bool EnableStartup { get; private set; }

        public InstallDialogForm(ClientConfig defaults)
        {
            Text = "Install P4 Sync Client";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 250);
            BackColor = Color.FromArgb(22, 27, 38);
            ForeColor = Color.FromArgb(235, 240, 248);
            Font = new Font("Segoe UI", 9.5f);

            var lblTitle = new Label
            {
                Text = "P4 Sync Background Client",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(20, 16),
                AutoSize = true
            };

            var lblSub = new Label
            {
                Text = "Installs silently to run hidden in the Windows System Tray\n(icon only) and starts automatically with Windows.",
                ForeColor = Color.FromArgb(160, 175, 198),
                Location = new Point(20, 46),
                Size = new Size(380, 38)
            };

            string initialHost = defaults.ServerHost;
            int initialPort = defaults.ServerPort;
            if (string.IsNullOrWhiteSpace(initialHost) || string.Equals(initialHost, AppConstants.AutoServerHost, StringComparison.OrdinalIgnoreCase))
            {
                string foundIp;
                int foundPort;
                if (NetUtil.DiscoverLanServer(700, out foundIp, out foundPort))
                {
                    initialHost = foundIp;
                    initialPort = foundPort;
                }
                else
                {
                    initialHost = AppConstants.AutoServerHost;
                }
            }

            var lblServer = new Label { Text = "Server IP / Host:", Location = new Point(20, 100), AutoSize = true };
            txtServer = new TextBox
            {
                Text = initialHost,
                Location = new Point(145, 96),
                Width = 178,
                BackColor = Color.FromArgb(34, 41, 56),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            var btnScan = new Button
            {
                Text = "Scan LAN",
                Location = new Point(328, 95),
                Size = new Size(67, 24),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            btnScan.FlatAppearance.BorderSize = 0;
            btnScan.Click += (s, e) =>
            {
                btnScan.Enabled = false;
                btnScan.Text = "...";
                Application.DoEvents();
                string foundIp;
                int foundPort;
                if (NetUtil.DiscoverLanServer(1200, out foundIp, out foundPort))
                {
                    txtServer.Text = foundIp;
                    txtPort.Text = foundPort.ToString();
                }
                else
                {
                    MessageBox.Show("No P4 Sync Server responded on LAN right now.\nYou can enter the Server IP manually or leave 'auto' to auto-connect once the Server starts.", "LAN Scan", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                btnScan.Text = "Scan LAN";
                btnScan.Enabled = true;
            };

            var lblPort = new Label { Text = "Server Port:", Location = new Point(20, 134), AutoSize = true };
            txtPort = new TextBox
            {
                Text = initialPort.ToString(),
                Location = new Point(145, 130),
                Width = 90,
                BackColor = Color.FromArgb(34, 41, 56),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            chkStartup = new CheckBox
            {
                Text = "Start automatically on Windows Startup (hidden in tray)",
                Checked = true,
                Location = new Point(20, 168),
                AutoSize = true,
                ForeColor = Color.FromArgb(215, 225, 240)
            };

            var btnInstall = new Button
            {
                Text = "Install && Hide to Tray",
                Location = new Point(160, 202),
                Size = new Size(155, 32),
                BackColor = Color.FromArgb(16, 163, 107),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += (s, e) =>
            {
                int port;
                if (!int.TryParse(txtPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    MessageBox.Show("Please enter a valid port number.", "Invalid Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string host = txtServer.Text.Trim();
                if (string.IsNullOrEmpty(host))
                {
                    MessageBox.Show("Please enter the Server IP address.", "Missing Server IP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                ResultConfig = new ClientConfig
                {
                    ServerHost = host,
                    ServerPort = port,
                    AutoDiscover = true
                };
                EnableStartup = chkStartup.Checked;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(323, 202),
                Size = new Size(72, 32),
                BackColor = Color.FromArgb(52, 60, 78),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };
            btnCancel.FlatAppearance.BorderSize = 0;

            Controls.AddRange(new Control[] { lblTitle, lblSub, lblServer, txtServer, btnScan, lblPort, txtPort, chkStartup, btnInstall, btnCancel });
            AcceptButton = btnInstall;
            CancelButton = btnCancel;
        }
    }

    internal class StatusLogForm : Form
    {
        private Label lblConn;
        private Label lblWorkspace;
        private TextBox txtLog;
        private Button btnSync;
        private Button btnRefresh;
        private Button btnHide;

        public event Action OnRequestSync;
        public event Action OnRequestRefresh;

        public StatusLogForm()
        {
            Text = "P4 Sync Client — Status & Log";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(640, 400);
            MinimumSize = new Size(500, 320);
            BackColor = Color.FromArgb(18, 22, 31);
            ForeColor = Color.FromArgb(230, 236, 245);
            Font = new Font("Segoe UI", 9.5f);

            var topPanel = new Panel { Dock = DockStyle.Top, Height = 86, Padding = new Padding(14, 10, 14, 8), BackColor = Color.FromArgb(25, 31, 44) };

            lblConn = new Label { Text = "Connection: Starting...", Location = new Point(14, 10), AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.White };
            lblWorkspace = new Label { Text = "Selected Workspace: Detecting...", Location = new Point(14, 34), AutoSize = true, ForeColor = Color.FromArgb(155, 175, 205) };

            btnSync = MakeButton("Get Latest Now", Color.FromArgb(16, 163, 107), new Point(14, 56), 125);
            btnSync.Click += (s, e) => { if (OnRequestSync != null) OnRequestSync(); };

            btnRefresh = MakeButton("Refresh", Color.FromArgb(55, 70, 96), new Point(147, 56), 86);
            btnRefresh.Click += (s, e) => { if (OnRequestRefresh != null) OnRequestRefresh(); };

            btnHide = MakeButton("Hide to Tray", Color.FromArgb(55, 62, 78), new Point(241, 56), 102);
            btnHide.Click += (s, e) => Hide();

            topPanel.Controls.AddRange(new Control[] { lblConn, lblWorkspace, btnSync, btnRefresh, btnHide });

            txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(12, 15, 22),
                ForeColor = Color.FromArgb(205, 220, 238),
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9f)
            };

            Controls.Add(txtLog);
            Controls.Add(topPanel);

            // Closing hides back to tray instead of killing the background client
            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }

        private Button MakeButton(string text, Color bg, Point loc, int width)
        {
            var b = new Button
            {
                Text = text,
                Location = loc,
                Size = new Size(width, 24),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        public void UpdateSummary(bool connected, string serverInfo, ClientStatusPayload status)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => UpdateSummary(connected, serverInfo, status))); } catch { }
                return;
            }
            lblConn.Text = connected
                ? string.Format("Connected to Server {0}  |  State: {1}", serverInfo, (status.SyncState ?? "idle").ToUpperInvariant())
                : string.Format("Disconnected (retrying {0})  |  State: {1}", serverInfo, (status.SyncState ?? "idle").ToUpperInvariant());
            lblConn.ForeColor = connected ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 191, 36);

            string wsLabel = string.IsNullOrEmpty(status.SelectedWorkspace)
                ? "None detected"
                : string.Format("{0} ({1})", status.SelectedWorkspace, status.SelectionSource);
            lblWorkspace.Text = string.Format("PC: {0}  |  Workspaces: {1}  |  Selected: {2}", status.Hostname, status.WorkspaceCount, wsLabel);
        }

        public void AppendLog(string line)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => AppendLog(line))); } catch { }
                return;
            }
            if (txtLog.TextLength > 60000)
            {
                txtLog.Text = txtLog.Text.Substring(txtLog.TextLength - 30000);
            }
            txtLog.AppendText(line + Environment.NewLine);
        }
    }

    internal class ClientTrayContext : ApplicationContext
    {
        private readonly ClientConfig _config;
        private readonly bool _noInstallMode;
        private readonly NotifyIcon _tray;
        private readonly StatusLogForm _statusForm;
        private readonly ToolStripMenuItem _miHeader;
        private readonly ToolStripMenuItem _miWorkspace;
        private readonly ToolStripMenuItem _miSyncNow;
        private readonly ToolStripMenuItem _miStartup;

        private readonly object _connLock = new object();
        private readonly object _syncLock = new object();
        private readonly List<string> _recentLogs = new List<string>();

        private TcpClient _tcp;
        private NetworkStream _netStream;
        private volatile bool _running = true;
        private volatile bool _connected = false;
        private volatile bool _cancelRequested = false;
        private volatile bool _isSyncing = false;
        private Process _activeP4Proc;

        private ClientStatusPayload _status = new ClientStatusPayload();
        private Icon _currentIcon;
        private string _currentIconState = "";
        private Thread _workerThread;
        private Thread _heartbeatThread;

        public ClientTrayContext(ClientConfig config, bool noInstallMode, bool showInstalledBalloon)
        {
            _config = config;
            _noInstallMode = noInstallMode;

            _statusForm = new StatusLogForm();
            // Create hidden Win32 handle so background threads can marshal tray updates cleanly to the UI thread
            IntPtr hiddenHandle = _statusForm.Handle;
            _statusForm.OnRequestSync += () => TriggerSyncAsync("__SELECTED__", false, false, false, null, null, null);
            _statusForm.OnRequestRefresh += () => ThreadPool.QueueUserWorkItem(_ => RefreshAndPushStatus());

            var menu = new ContextMenuStrip();
            _miHeader = new ToolStripMenuItem("P4 Sync Client — Connecting...") { Enabled = false };
            _miWorkspace = new ToolStripMenuItem("Workspaces: Detecting...") { Enabled = false };
            _miSyncNow = new ToolStripMenuItem("Get Latest Now", null, (s, e) => TriggerSyncAsync("__SELECTED__", false, false, false, null, null, null));
            var miPreview = new ToolStripMenuItem("Preview Changes (-n)", null, (s, e) => TriggerSyncAsync("__SELECTED__", true, false, false, null, null, null));
            var miRefresh = new ToolStripMenuItem("Refresh Workspaces", null, (s, e) => ThreadPool.QueueUserWorkItem(_ => RefreshAndPushStatus()));
            var miShow = new ToolStripMenuItem("Show Status && Log", null, (s, e) => ShowStatusWindow());
            var miSettings = new ToolStripMenuItem("Server Settings...", null, (s, e) => ChangeServerSettings());
            _miStartup = new ToolStripMenuItem("Start with Windows", null, (s, e) => ToggleStartup())
            {
                Checked = StartupHelper.IsStartupEnabled()
            };
            var miUninstall = new ToolStripMenuItem("Uninstall Client", null, (s, e) => UninstallAndExit());
            var miExit = new ToolStripMenuItem("Exit", null, (s, e) => ExitAgent());

            menu.Items.Add(_miHeader);
            menu.Items.Add(_miWorkspace);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_miSyncNow);
            menu.Items.Add(miPreview);
            menu.Items.Add(miRefresh);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miShow);
            menu.Items.Add(miSettings);
            menu.Items.Add(_miStartup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miUninstall);
            menu.Items.Add(miExit);

            _tray = new NotifyIcon
            {
                Visible = true,
                ContextMenuStrip = menu,
                Text = "P4 Sync Client — Starting..."
            };
            _tray.DoubleClick += (s, e) => ShowStatusWindow();

            UpdateTrayVisuals();

            if (showInstalledBalloon)
            {
                _tray.ShowBalloonTip(
                    3500,
                    "P4 Sync Client Installed",
                    "Running hidden in the system tray and enabled on Windows startup.",
                    ToolTipIcon.Info
                );
            }

            _workerThread = new Thread(ConnectionLoop) { IsBackground = true, Name = "ClientConnLoop" };
            _workerThread.Start();

            _heartbeatThread = new Thread(HeartbeatLoop) { IsBackground = true, Name = "ClientHeartbeatLoop" };
            _heartbeatThread.Start();
        }

        private void LogLocal(string level, string text, string requestId = null)
        {
            string ts = DateTime.Now.ToString("HH:mm:ss");
            string line = string.Format("[{0}] [{1}] {2}", ts, (level ?? "info").ToUpperInvariant(), text);
            lock (_recentLogs)
            {
                _recentLogs.Add(line);
                if (_recentLogs.Count > 400) _recentLogs.RemoveAt(0);
            }
            _statusForm.AppendLog(line);

            var stream = _netStream;
            if (_connected && stream != null)
            {
                NetUtil.SendLine(stream, _connLock, new WireMessage
                {
                    Type = "log",
                    RequestId = requestId,
                    Level = level ?? "info",
                    Text = text,
                    Timestamp = ts
                });
            }
        }

        private void ShowStatusWindow()
        {
            if (!_statusForm.Visible) _statusForm.Show();
            if (_statusForm.WindowState == FormWindowState.Minimized)
                _statusForm.WindowState = FormWindowState.Normal;
            _statusForm.BringToFront();
            _statusForm.Activate();
        }

        private void ChangeServerSettings()
        {
            using (var dlg = new InstallDialogForm(_config))
            {
                dlg.Text = "P4 Sync Client — Server Settings";
                if (dlg.ShowDialog() == DialogResult.OK && dlg.ResultConfig != null)
                {
                    _config.ServerHost = dlg.ResultConfig.ServerHost;
                    _config.ServerPort = dlg.ResultConfig.ServerPort;
                    if (!_noInstallMode) StartupHelper.SaveConfig(_config);
                    LogLocal("info", string.Format("Updated server target to {0}:{1}", _config.ServerHost, _config.ServerPort));
                    ForceReconnect();
                }
            }
        }

        private void ToggleStartup()
        {
            bool next = !_miStartup.Checked;
            try
            {
                StartupHelper.SetStartupEnabled(next, Application.ExecutablePath);
                _miStartup.Checked = next;
                _status.StartupEnabled = next;
                LogLocal("info", next ? "Enabled Windows Startup." : "Disabled Windows Startup.");
                PushHeartbeat();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update startup setting: " + ex.Message, "P4 Sync Client", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UninstallAndExit()
        {
            var res = MessageBox.Show(
                "Remove P4 Sync Client from Windows Startup and stop the background agent?",
                "Uninstall P4 Sync Client",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;

            _running = false;
            ForceReconnect();
            _tray.Visible = false;
            StartupHelper.Uninstall(true);
            ExitThread();
        }

        private void ExitAgent()
        {
            _running = false;
            CancelActiveSync();
            ForceReconnect();
            _tray.Visible = false;
            _tray.Dispose();
            ExitThread();
        }

        private void ForceReconnect()
        {
            try { if (_tcp != null) _tcp.Close(); } catch { }
        }

        private void UpdateTrayVisuals()
        {
            if (_statusForm.IsHandleCreated && _statusForm.InvokeRequired)
            {
                try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); } catch { }
                return;
            }

            string stateKey;
            Color bg, dot;
            if (_isSyncing)
            {
                stateKey = "syncing";
                bg = Color.FromArgb(24, 90, 190);
                dot = Color.FromArgb(56, 189, 248);
            }
            else if (_connected && _status.SyncState == "error")
            {
                stateKey = "error";
                bg = Color.FromArgb(30, 41, 59);
                dot = Color.FromArgb(248, 113, 113);
            }
            else if (_connected)
            {
                stateKey = "online";
                bg = Color.FromArgb(22, 34, 52);
                dot = Color.FromArgb(52, 211, 153);
            }
            else
            {
                stateKey = "offline";
                bg = Color.FromArgb(45, 50, 62);
                dot = Color.FromArgb(251, 191, 36);
            }

            if (stateKey != _currentIconState)
            {
                _currentIconState = stateKey;
                var newIcon = TrayIconFactory.CreateStatusIcon(bg, dot, "P4");
                var oldIcon = _currentIcon;
                _tray.Icon = newIcon;
                _currentIcon = newIcon;
                if (oldIcon != null) { try { oldIcon.Dispose(); } catch { } }
            }

            string serverAddr = _config.ServerHost + ":" + _config.ServerPort;
            _miHeader.Text = _connected
                ? "P4 Sync Client — Connected (" + _config.ServerHost + ")"
                : "P4 Sync Client — Connecting (" + _config.ServerHost + ")...";

            string sel = string.IsNullOrEmpty(_status.SelectedWorkspace) ? "None" : _status.SelectedWorkspace;
            _miWorkspace.Text = string.Format("Selected: {0} ({1} ws)", sel, _status.WorkspaceCount);
            _miSyncNow.Text = string.IsNullOrEmpty(_status.SelectedWorkspace)
                ? "Get Latest Now"
                : "Get Latest Now (" + _status.SelectedWorkspace + ")";

            string tip = string.Format("P4 Sync | {0} | {1} ({2} ws)",
                _isSyncing ? "Syncing" : (_connected ? "Online" : "Offline"),
                sel,
                _status.WorkspaceCount);
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;

            _statusForm.UpdateSummary(_connected, serverAddr, _status);
        }

        private void RefreshStatusObject()
        {
            bool isAutoHost = string.IsNullOrWhiteSpace(_config.ServerHost) ||
                              string.Equals(_config.ServerHost, AppConstants.AutoServerHost, StringComparison.OrdinalIgnoreCase);
            string fallbackPort = !string.IsNullOrEmpty(_config.P4PortOverride)
                ? _config.P4PortOverride
                : (isAutoHost ? "" : (_config.ServerHost + ":1666"));

            var fresh = P4Helper.CollectLocalStatus(fallbackPort, false);
            fresh.SyncState = _isSyncing ? (_status.SyncState ?? "syncing") : (_status.SyncState ?? "idle");
            fresh.ActiveWorkspace = _status.ActiveWorkspace;
            fresh.LastSyncSummary = _status.LastSyncSummary;
            fresh.LastSyncTime = _status.LastSyncTime;
            fresh.LastFilesUpdated = _status.LastFilesUpdated;
            fresh.StartupEnabled = StartupHelper.IsStartupEnabled();
            _status = fresh;

            try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); }
            catch { UpdateTrayVisuals(); }
        }

        private void RefreshAndPushStatus()
        {
            RefreshStatusObject();
            PushHeartbeat();
        }

        private void PushHeartbeat()
        {
            var stream = _netStream;
            if (!_connected || stream == null) return;
            NetUtil.SendLine(stream, _connLock, new WireMessage
            {
                Type = "heartbeat",
                Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                Status = _status
            });
        }

        private void HeartbeatLoop()
        {
            RefreshStatusObject();
            while (_running)
            {
                for (int i = 0; i < 80 && _running; i++) Thread.Sleep(100);
                if (!_running) break;
                try
                {
                    RefreshStatusObject();
                    if (_connected) PushHeartbeat();
                }
                catch { }
            }
        }

        private void TryAutoDiscoverServer()
        {
            if (!_config.AutoDiscover) return;
            string discoveredIp;
            int discoveredPort;
            if (NetUtil.DiscoverLanServer(1500, out discoveredIp, out discoveredPort))
            {
                _config.ServerHost = discoveredIp;
                _config.ServerPort = discoveredPort;
                if (!_noInstallMode) StartupHelper.SaveConfig(_config);
                LogLocal("info", string.Format("Auto-discovered server at {0}:{1}", discoveredIp, discoveredPort));
            }
        }

        private void ConnectionLoop()
        {
            int consecutiveFailures = 0;
            while (_running)
            {
                try
                {
                    bool needsDiscovery = string.IsNullOrWhiteSpace(_config.ServerHost) ||
                                          string.Equals(_config.ServerHost, AppConstants.AutoServerHost, StringComparison.OrdinalIgnoreCase);
                    if (needsDiscovery || (consecutiveFailures >= 2 && _config.AutoDiscover))
                    {
                        TryAutoDiscoverServer();
                    }

                    if (string.IsNullOrWhiteSpace(_config.ServerHost) ||
                        string.Equals(_config.ServerHost, AppConstants.AutoServerHost, StringComparison.OrdinalIgnoreCase))
                    {
                        for (int i = 0; i < 30 && _running; i++) Thread.Sleep(100);
                        continue;
                    }

                    using (var tcp = new TcpClient())
                    {
                        var ar = tcp.BeginConnect(_config.ServerHost, _config.ServerPort, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(4000))
                        {
                            tcp.Close();
                            throw new SocketException((int)SocketError.TimedOut);
                        }
                        tcp.EndConnect(ar);
                        tcp.NoDelay = true;

                        _tcp = tcp;
                        _netStream = tcp.GetStream();
                        _connected = true;
                        consecutiveFailures = 0;

                        RefreshStatusObject();
                        NetUtil.SendLine(_netStream, _connLock, new WireMessage
                        {
                            Type = "hello",
                            Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                            Status = _status
                        });
                        LogLocal("success", string.Format("Connected to Server {0}:{1} (PC: {2}, WS: {3})",
                            _config.ServerHost, _config.ServerPort, _status.Hostname, _status.SelectedWorkspace));

                        try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); } catch { }

                        using (var reader = new StreamReader(_netStream, Encoding.UTF8, false, 8192, true))
                        {
                            string line;
                            while (_running && (line = reader.ReadLine()) != null)
                            {
                                if (string.IsNullOrWhiteSpace(line)) continue;
                                HandleServerMessage(line);
                            }
                        }
                    }
                }
                catch
                {
                    consecutiveFailures++;
                }
                finally
                {
                    bool wasConnected = _connected;
                    _connected = false;
                    _netStream = null;
                    _tcp = null;
                    if (wasConnected)
                    {
                        LogLocal("warn", "Disconnected from server. Retrying in background...");
                    }
                    try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); } catch { }
                }

                for (int i = 0; i < 40 && _running; i++) Thread.Sleep(100);
            }
        }

        private void HandleServerMessage(string jsonLine)
        {
            WireMessage msg;
            try
            {
                msg = JsonUtil.Deserialize<WireMessage>(jsonLine);
                if (msg == null || msg.Type != "command") return;
            }
            catch
            {
                return;
            }

            string cmd = (msg.Command ?? "").ToLowerInvariant();
            switch (cmd)
            {
                case "refresh":
                    ThreadPool.QueueUserWorkItem(_ => RefreshAndPushStatus());
                    break;

                case "sync":
                    TriggerSyncAsync(msg.Workspace, false, false, false, msg.P4Port, msg.P4User, msg.RequestId);
                    break;

                case "preview":
                    TriggerSyncAsync(msg.Workspace, true, false, false, msg.P4Port, msg.P4User, msg.RequestId);
                    break;

                case "force_sync":
                    TriggerSyncAsync(msg.Workspace, false, true, false, msg.P4Port, msg.P4User, msg.RequestId);
                    break;

                case "sync_all":
                    TriggerSyncAsync("__ALL__", false, false, true, msg.P4Port, msg.P4User, msg.RequestId);
                    break;

                case "cancel":
                    CancelActiveSync();
                    break;

                case "set_client":
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string outMsg;
                        bool ok = P4Helper.SetP4ClientCli(_status.P4ExePath ?? P4Helper.FindP4Exe(), msg.Workspace, out outMsg);
                        LogLocal(ok ? "success" : "error", outMsg, msg.RequestId);
                        RefreshAndPushStatus();
                    });
                    break;
            }
        }

        private void CancelActiveSync()
        {
            _cancelRequested = true;
            var p = _activeP4Proc;
            if (p != null)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        LogLocal("warn", "Sync cancelled by operator.");
                    }
                }
                catch { }
            }
        }

        private void TriggerSyncAsync(
            string requestedWorkspace,
            bool previewOnly,
            bool forceSync,
            bool allWorkspaces,
            string serverP4Port,
            string serverP4User,
            string requestId)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (_syncLock)
                {
                    if (_isSyncing)
                    {
                        LogLocal("warn", "A sync is already running on this PC.", requestId);
                        return;
                    }
                    _isSyncing = true;
                    _cancelRequested = false;
                }

                try
                {
                    RefreshStatusObject();
                    var targets = new List<WorkspaceInfo>();

                    if (allWorkspaces || string.Equals(requestedWorkspace, "__ALL__", StringComparison.OrdinalIgnoreCase))
                    {
                        targets.AddRange(_status.Workspaces);
                    }
                    else
                    {
                        string wsName = requestedWorkspace;
                        if (string.IsNullOrWhiteSpace(wsName) || string.Equals(wsName, "__SELECTED__", StringComparison.OrdinalIgnoreCase))
                            wsName = _status.SelectedWorkspace;

                        var found = _status.Workspaces.FirstOrDefault(w =>
                            string.Equals(w.Name, wsName, StringComparison.OrdinalIgnoreCase));
                        if (found != null)
                        {
                            targets.Add(found);
                        }
                        else if (!string.IsNullOrWhiteSpace(wsName) && InputValidator.IsSafeIdentifier(wsName))
                        {
                            targets.Add(new WorkspaceInfo { Name = wsName, Owner = serverP4User ?? _status.P4User });
                        }
                    }

                    if (targets.Count == 0)
                    {
                        string errMsg = "No workspace found on " + _status.Hostname;
                        _status.SyncState = "error";
                        _status.LastSyncSummary = errMsg;
                        _status.LastSyncTime = DateTime.Now.ToString("HH:mm:ss");
                        LogLocal("error", errMsg, requestId);
                        SendSyncResult(requestId, false, 0, 0, errMsg);
                        return;
                    }

                    string p4Exe = string.IsNullOrEmpty(_status.P4ExePath) ? P4Helper.FindP4Exe() : _status.P4ExePath;
                    string p4Port = !string.IsNullOrEmpty(serverP4Port) ? serverP4Port : _status.P4Port;
                    int totalFiles = 0;
                    double totalSec = 0;
                    bool allOk = true;
                    var summaries = new List<string>();

                    foreach (var ws in targets)
                    {
                        if (_cancelRequested) break;

                        _status.SyncState = previewOnly ? "previewing" : "syncing";
                        _status.ActiveWorkspace = ws.Name;
                        try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); } catch { }
                        PushHeartbeat();

                        string userToUse = !string.IsNullOrEmpty(ws.Owner) ? ws.Owner : (!string.IsNullOrEmpty(serverP4User) ? serverP4User : _status.P4User);
                        LogLocal("info", string.Format("Starting {0} on workspace '{1}' (Root: {2})...",
                            previewOnly ? "Preview (-n)" : (forceSync ? "Force Sync (-f)" : "Get Latest"),
                            ws.Name,
                            ws.Root ?? ""), requestId);

                        var res = P4Helper.RunSync(
                            p4Exe,
                            p4Port,
                            userToUse,
                            ws.Name,
                            previewOnly,
                            forceSync,
                            (lvl, txt) => LogLocal(lvl, txt, requestId),
                            proc => _activeP4Proc = proc,
                            () => _cancelRequested
                        );
                        _activeP4Proc = null;

                        totalFiles += res.FilesUpdated;
                        totalSec += res.ElapsedSeconds;
                        if (!res.Success) allOk = false;
                        summaries.Add(ws.Name + ": " + res.Summary);
                    }

                    string finalSummary = string.Join(" | ", summaries);
                    _status.SyncState = _cancelRequested ? "cancelled" : (allOk ? "done" : "error");
                    _status.ActiveWorkspace = "";
                    _status.LastSyncSummary = finalSummary;
                    _status.LastSyncTime = DateTime.Now.ToString("HH:mm:ss");
                    _status.LastFilesUpdated = totalFiles;

                    LogLocal(allOk ? "success" : "error", "Completed: " + finalSummary, requestId);
                    SendSyncResult(requestId, allOk && !_cancelRequested, totalFiles, Math.Round(totalSec, 1), finalSummary);
                }
                finally
                {
                    _activeP4Proc = null;
                    _isSyncing = false;
                    RefreshStatusObject();
                    PushHeartbeat();
                    try { _statusForm.BeginInvoke(new Action(UpdateTrayVisuals)); } catch { }
                }
            });
        }

        private void SendSyncResult(string requestId, bool success, int filesUpdated, double elapsedSec, string summary)
        {
            var stream = _netStream;
            if (!_connected || stream == null) return;
            NetUtil.SendLine(stream, _connLock, new WireMessage
            {
                Type = "sync_result",
                RequestId = requestId,
                Success = success,
                FilesUpdated = filesUpdated,
                ElapsedSeconds = elapsedSec,
                Text = summary,
                Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                Status = _status
            });
        }
    }

    internal static class ClientProgram
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool flagInstall = false;
            bool flagUninstall = false;
            bool flagTray = false;
            bool flagSilent = false;
            bool flagNoInstall = false;
            bool flagJustInstalled = false;
            string argServer = null;
            int argPort = 0;
            string instanceId = "";

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--install") flagInstall = true;
                else if (a == "--uninstall") flagUninstall = true;
                else if (a == "--tray") flagTray = true;
                else if (a == "--silent") flagSilent = true;
                else if (a == "--no-install") flagNoInstall = true;
                else if (a == "--just-installed") flagJustInstalled = true;
                else if (a == "--server" && i + 1 < args.Length) argServer = args[++i];
                else if (a == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out argPort);
                else if (a == "--instance-id" && i + 1 < args.Length) instanceId = args[++i];
            }

            if (flagUninstall)
            {
                StartupHelper.Uninstall(true);
                if (!flagSilent)
                    MessageBox.Show("P4 Sync Client has been uninstalled and removed from Windows Startup.", "P4 Sync Client", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var cfg = StartupHelper.LoadConfig();
            if (!string.IsNullOrWhiteSpace(argServer)) cfg.ServerHost = argServer.Trim();
            if (argPort > 0) cfg.ServerPort = argPort;

            if (flagInstall)
            {
                string err;
                bool ok = StartupHelper.InstallAndLaunch(cfg, true, out err);
                if (!ok && !flagSilent)
                    MessageBox.Show("Installation failed: " + err, "P4 Sync Client", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // First-run installer prompt when launched outside %LOCALAPPDATA%\P4SyncClient without --tray or --no-install
            if (!flagTray && !flagNoInstall && !StartupHelper.IsRunningFromInstallDir())
            {
                using (var dlg = new InstallDialogForm(cfg))
                {
                    if (dlg.ShowDialog() == DialogResult.OK && dlg.ResultConfig != null)
                    {
                        string err;
                        if (!StartupHelper.InstallAndLaunch(dlg.ResultConfig, dlg.EnableStartup, out err))
                        {
                            MessageBox.Show("Installation failed: " + err, "P4 Sync Client", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                }
                return;
            }

            // Single-instance check for background tray mode
            string mutexName = string.IsNullOrEmpty(instanceId)
                ? "Local\\P4SyncClient_SingleInstance_V1"
                : "Local\\P4SyncClient_" + instanceId;

            bool createdNew;
            using (var mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    return; // Already running silently in tray
                }

                Application.Run(new ClientTrayContext(cfg, flagNoInstall, flagJustInstalled));
            }
        }
    }
}
