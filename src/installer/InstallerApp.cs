using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace P4SyncManager
{
    internal class InstallerClientConfig
    {
        public string ServerHost { get; set; }
        public int ServerPort { get; set; }
        public bool AutoDiscover { get; set; }
        public string P4PortOverride { get; set; }
    }

    internal static class SetupEngine
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string UninstallBasePath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

        public static string DefaultServerDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "P4SyncManager", "Server"); }
        }

        public static string DefaultClientDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "P4SyncClient"); }
        }

        public static bool IsServerInstalled()
        {
            return File.Exists(Path.Combine(DefaultServerDir, "P4SyncServer.exe"));
        }

        public static bool IsClientInstalled()
        {
            return File.Exists(Path.Combine(DefaultClientDir, "P4SyncClient.exe"));
        }

        public static void ExtractResource(string resourceName, string targetPath)
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("Embedded payload missing: " + resourceName);
                string dir = Path.GetDirectoryName(targetPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (var fs = File.Create(targetPath))
                {
                    stream.CopyTo(fs);
                }
            }
        }

        public static void StopProcessesByName(string procName)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(procName))
                {
                    try { p.Kill(); p.WaitForExit(2500); } catch { }
                }
            }
            catch { }
        }

        public static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description, string arguments = "")
        {
            string dir = Path.GetDirectoryName(shortcutPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetPath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workingDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
                if (!string.IsNullOrEmpty(arguments))
                    scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { arguments });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Marshal.ReleaseComObject(sc);
            }
            finally
            {
                Marshal.ReleaseComObject(shell);
            }
        }

        public static void RegisterUninstallEntry(string keyName, string displayName, string installDir, string uninstallCmd, string iconPath)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(UninstallBasePath + "\\" + keyName))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", displayName);
                    key.SetValue("DisplayVersion", AppConstants.AppVersion);
                    key.SetValue("Publisher", "P4 Sync Manager");
                    key.SetValue("InstallLocation", installDir);
                    key.SetValue("UninstallString", uninstallCmd);
                    key.SetValue("DisplayIcon", iconPath);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static void SetStartupKey(string valueName, string command, bool enabled)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;
                if (enabled) key.SetValue(valueName, command);
                else if (key.GetValue(valueName) != null) key.DeleteValue(valueName, false);
            }
        }

        public static bool ConfigureServerFirewall(int agentPort, int webPort)
        {
            try
            {
                string cmds = string.Format(
                    "/c " +
                    "netsh advfirewall firewall delete rule name=\"P4 Sync Server - Agent TCP\" >nul 2>&1 & " +
                    "netsh advfirewall firewall delete rule name=\"P4 Sync Server - Dashboard TCP\" >nul 2>&1 & " +
                    "netsh advfirewall firewall delete rule name=\"P4 Sync Server - Discovery UDP\" >nul 2>&1 & " +
                    "netsh advfirewall firewall add rule name=\"P4 Sync Server - Agent TCP\" dir=in action=allow protocol=TCP localport={0} profile=private,domain & " +
                    "netsh advfirewall firewall add rule name=\"P4 Sync Server - Dashboard TCP\" dir=in action=allow protocol=TCP localport={1} profile=private,domain & " +
                    "netsh advfirewall firewall add rule name=\"P4 Sync Server - Discovery UDP\" dir=in action=allow protocol=UDP localport={2} profile=private,domain",
                    agentPort, webPort, AppConstants.DefaultDiscoveryPort
                );

                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmds,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    UseShellExecute = true
                };
                var p = Process.Start(psi);
                if (p != null) p.WaitForExit(15000);
                return p != null && p.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        public static string InstallServer(
            string installDir,
            int agentPort,
            int webPort,
            string p4PortOverride,
            bool desktopShortcut,
            bool startMenuShortcut,
            bool enableStartup,
            bool openFirewall,
            bool launchAfter,
            bool registerSystem)
        {
            if (string.IsNullOrWhiteSpace(installDir)) installDir = DefaultServerDir;
            Directory.CreateDirectory(installDir);

            StopProcessesByName("P4SyncServer");
            Thread.Sleep(250);

            string serverExe = Path.Combine(installDir, "P4SyncServer.exe");
            string bundledClientExe = Path.Combine(installDir, "P4SyncClient.exe");
            ExtractResource("P4SyncServer.exe", serverExe);
            ExtractResource("P4SyncClient.exe", bundledClientExe);

            var cfg = new ServerConfig
            {
                AgentPort = agentPort,
                WebPort = webPort,
                P4PortOverride = (p4PortOverride ?? "").Trim(),
                P4UserOverride = ""
            };
            File.WriteAllText(Path.Combine(installDir, "server_config.json"), JsonUtil.Serialize(cfg), Encoding.UTF8);

            if (registerSystem)
            {
                if (desktopShortcut)
                {
                    string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "P4 Sync Server.lnk");
                    CreateShortcut(desktopLnk, serverExe, installDir, "P4 Sync Server — Multi-PC Perforce Control Panel");
                }

                if (startMenuShortcut)
                {
                    string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "P4 Sync Manager");
                    CreateShortcut(Path.Combine(smDir, "P4 Sync Server.lnk"), serverExe, installDir, "P4 Sync Server Control Panel");
                    CreateShortcut(Path.Combine(smDir, "Uninstall P4 Sync Server.lnk"), serverExe, installDir, "Uninstall P4 Sync Server", "--uninstall");
                }

                SetStartupKey(AppConstants.ServerStartupRegistryName, "\"" + serverExe + "\" --no-browser", enableStartup);

                RegisterUninstallEntry(
                    "P4SyncServer",
                    "P4 Sync Manager (Server)",
                    installDir,
                    "\"" + serverExe + "\" --uninstall",
                    serverExe
                );
            }

            bool fwOk = true;
            if (openFirewall)
            {
                fwOk = ConfigureServerFirewall(agentPort, webPort);
            }

            if (launchAfter)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = serverExe,
                    WorkingDirectory = installDir,
                    UseShellExecute = false
                });
            }

            string localIp = NetUtil.GetPrimaryLocalIp();
            string note = fwOk ? "" : "\n\nNote: Firewall setup was skipped or cancelled — click 'Allow access' when Windows Firewall prompts so LAN clients can connect.";
            return string.Format(
                "P4 Sync Server installed successfully!\n\n" +
                "Dashboard URL: http://127.0.0.1:{0}\n" +
                "LAN Client Setup Page: http://{1}:{0}/setup\n" +
                "Installed to: {2}{3}",
                webPort, localIp, installDir, note
            );
        }

        public static string InstallClient(
            string installDir,
            string serverHost,
            int serverPort,
            bool autoDiscover,
            bool enableStartup,
            bool launchAfter,
            bool registerSystem)
        {
            if (string.IsNullOrWhiteSpace(installDir)) installDir = DefaultClientDir;
            Directory.CreateDirectory(installDir);

            StopProcessesByName("P4SyncClient");
            Thread.Sleep(250);

            string clientExe = Path.Combine(installDir, "P4SyncClient.exe");
            ExtractResource("P4SyncClient.exe", clientExe);

            var cfg = new InstallerClientConfig
            {
                ServerHost = string.IsNullOrWhiteSpace(serverHost) ? AppConstants.AutoServerHost : serverHost.Trim(),
                ServerPort = serverPort > 0 ? serverPort : AppConstants.DefaultAgentPort,
                AutoDiscover = autoDiscover,
                P4PortOverride = ""
            };
            File.WriteAllText(Path.Combine(installDir, "client_config.json"), JsonUtil.Serialize(cfg), Encoding.UTF8);

            if (registerSystem)
            {
                SetStartupKey(AppConstants.StartupRegistryName, "\"" + clientExe + "\" --tray", enableStartup);
                RegisterUninstallEntry(
                    "P4SyncClient",
                    "P4 Sync Manager (Background Client)",
                    installDir,
                    "\"" + clientExe + "\" --uninstall",
                    clientExe
                );
            }

            if (launchAfter)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = clientExe,
                    Arguments = "--tray --just-installed",
                    WorkingDirectory = installDir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }

            return string.Format(
                "P4 Sync Client installed and running hidden in the background!\n\n" +
                "• Look for the small P4 icon in your Windows System Tray (bottom-right).\n" +
                "• Target Server: {0}:{1}{2}\n" +
                "• Windows Startup: {3}\n" +
                "• Installed to: {4}",
                cfg.ServerHost,
                cfg.ServerPort,
                cfg.AutoDiscover ? " (LAN auto-discovery enabled)" : "",
                enableStartup ? "Enabled" : "Disabled",
                installDir
            );
        }

        public static void UninstallServer(bool silent)
        {
            string exe = Path.Combine(DefaultServerDir, "P4SyncServer.exe");
            if (File.Exists(exe))
            {
                Process.Start(new ProcessStartInfo { FileName = exe, Arguments = silent ? "--uninstall --silent" : "--uninstall", UseShellExecute = false });
            }
            else if (!silent)
            {
                MessageBox.Show("P4 Sync Server is not currently installed.", "Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void UninstallClient(bool silent)
        {
            string exe = Path.Combine(DefaultClientDir, "P4SyncClient.exe");
            if (File.Exists(exe))
            {
                Process.Start(new ProcessStartInfo { FileName = exe, Arguments = silent ? "--uninstall --silent" : "--uninstall", UseShellExecute = false });
            }
            else if (!silent)
            {
                MessageBox.Show("P4 Sync Client is not currently installed.", "Uninstall", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    internal class RoleCard : Panel
    {
        public bool Selected { get; private set; }
        private readonly Color _accent;
        private readonly Label _lblTitle;
        private readonly Label _lblBadge;
        private readonly Label _lblDesc;

        public event EventHandler CardClicked;

        public RoleCard(string title, string badge, string description, Color accent)
        {
            _accent = accent;
            Size = new Size(252, 118);
            Cursor = Cursors.Hand;
            Padding = new Padding(14);
            DoubleBuffered = true;

            _lblBadge = new Label
            {
                Text = badge,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold),
                ForeColor = accent,
                BackColor = Color.Transparent,
                Location = new Point(14, 12),
                AutoSize = true
            };

            _lblTitle = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(12, 30),
                AutoSize = true
            };

            _lblDesc = new Label
            {
                Text = description,
                Font = new Font("Segoe UI", 8.6f),
                ForeColor = Color.FromArgb(156, 173, 198),
                BackColor = Color.Transparent,
                Location = new Point(14, 58),
                Size = new Size(224, 50)
            };

            Controls.AddRange(new Control[] { _lblBadge, _lblTitle, _lblDesc });

            EventHandler forwardClick = (s, e) => { if (CardClicked != null) CardClicked(this, EventArgs.Empty); };
            Click += forwardClick;
            _lblBadge.Click += forwardClick;
            _lblTitle.Click += forwardClick;
            _lblDesc.Click += forwardClick;
        }

        public void SetSelected(bool selected)
        {
            Selected = selected;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Selected ? Color.FromArgb(24, 35, 56) : Color.FromArgb(18, 24, 36);
            Color border = Selected ? _accent : Color.FromArgb(40, 54, 78);
            float borderW = Selected ? 2.2f : 1f;

            using (var path = RoundRect(1, 1, Width - 3, Height - 3, 10))
            using (var br = new SolidBrush(bg))
            using (var pen = new Pen(border, borderW))
            {
                e.Graphics.FillPath(br, path);
                e.Graphics.DrawPath(pen, path);
            }
        }

        private static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
        {
            var p = new GraphicsPath();
            int d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal class InstallerForm : Form
    {
        private RoleCard _cardServer;
        private RoleCard _cardClient;
        private Panel _panelServer;
        private Panel _panelClient;
        private Button _btnInstall;
        private Button _btnUninstall;

        // Server controls
        private TextBox _txtAgentPort;
        private TextBox _txtWebPort;
        private TextBox _txtP4Port;
        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkSrvStartup;
        private CheckBox _chkFirewall;
        private CheckBox _chkLaunchSrv;

        // Client controls
        private TextBox _txtCliServer;
        private TextBox _txtCliPort;
        private Button _btnScanLan;
        private Label _lblScanStatus;
        private CheckBox _chkAutoDiscover;
        private CheckBox _chkCliStartup;

        private bool _isServerMode = true;
        private bool _didInitialScan = false;

        public InstallerForm()
        {
            Text = "P4 Sync Manager Setup  v" + AppConstants.AppVersion;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(564, 520);
            BackColor = Color.FromArgb(11, 15, 23);
            ForeColor = Color.FromArgb(232, 238, 248);
            Font = new Font("Segoe UI", 9.5f);

            // Header
            var header = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Color.FromArgb(17, 23, 36) };
            var lblBadge = new Label
            {
                Text = "P4",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.FromArgb(79, 70, 229),
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(22, 16),
                Size = new Size(42, 42)
            };
            var lblTitle = new Label
            {
                Text = "P4 Sync Manager Installer",
                Font = new Font("Segoe UI", 14.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(76, 14),
                AutoSize = true
            };
            var lblSub = new Label
            {
                Text = "Choose Server (Controller) or Client (Hidden Background Tray + Startup)",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(148, 163, 184),
                Location = new Point(77, 42),
                AutoSize = true
            };
            header.Controls.AddRange(new Control[] { lblBadge, lblTitle, lblSub });
            Controls.Add(header);

            // Role Selector Cards
            var lblStep1 = new Label
            {
                Text = "1. SELECT INSTALLATION TYPE FOR THIS PC",
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(130, 148, 175),
                Location = new Point(22, 88),
                AutoSize = true
            };
            Controls.Add(lblStep1);

            _cardServer = new RoleCard(
                "SERVER  (Controller)",
                "CONTROL HUB",
                "Web control panel + tray icon. View all PCs, workspaces, P4V selection & trigger Get Latest.",
                Color.FromArgb(99, 102, 241)
            ) { Location = new Point(22, 108) };
            _cardServer.CardClicked += (s, e) => SelectMode(true);

            _cardClient = new RoleCard(
                "CLIENT  (Workstation)",
                "BACKGROUND TRAY",
                "Hidden background agent (system tray icon only) with automatic Windows Startup.",
                Color.FromArgb(16, 185, 129)
            ) { Location = new Point(290, 108) };
            _cardClient.CardClicked += (s, e) => SelectMode(false);

            Controls.Add(_cardServer);
            Controls.Add(_cardClient);

            var lblStep2 = new Label
            {
                Text = "2. CONFIGURATION OPTIONS",
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(130, 148, 175),
                Location = new Point(22, 238),
                AutoSize = true
            };
            Controls.Add(lblStep2);

            BuildServerPanel();
            BuildClientPanel();
            Controls.Add(_panelServer);
            Controls.Add(_panelClient);

            // Footer
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.FromArgb(15, 21, 33) };

            _btnUninstall = new Button
            {
                Text = "Uninstall Existing...",
                Location = new Point(22, 13),
                Size = new Size(140, 32),
                BackColor = Color.FromArgb(55, 28, 34),
                ForeColor = Color.FromArgb(248, 113, 113),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Visible = SetupEngine.IsServerInstalled() || SetupEngine.IsClientInstalled()
            };
            _btnUninstall.FlatAppearance.BorderColor = Color.FromArgb(127, 29, 29);
            _btnUninstall.Click += (s, e) => HandleUninstallClick();

            var btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(304, 13),
                Size = new Size(84, 32),
                BackColor = Color.FromArgb(35, 44, 62),
                ForeColor = Color.FromArgb(210, 220, 235),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) => Close();

            _btnInstall = new Button
            {
                Text = "Install Server",
                Location = new Point(396, 13),
                Size = new Size(146, 32),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.FromArgb(4, 24, 18),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Click += (s, e) => RunInstall();

            footer.Controls.AddRange(new Control[] { _btnUninstall, btnCancel, _btnInstall });
            Controls.Add(footer);

            SelectMode(true);
        }

        private void BuildServerPanel()
        {
            _panelServer = new Panel
            {
                Location = new Point(22, 258),
                Size = new Size(520, 194),
                BackColor = Color.FromArgb(17, 24, 37),
                Padding = new Padding(14)
            };

            var lblAgent = new Label { Text = "Agent Port:", Location = new Point(14, 15), AutoSize = true };
            _txtAgentPort = MakeTextBox(AppConstants.DefaultAgentPort.ToString(), new Point(98, 12), 75);

            var lblWeb = new Label { Text = "Dashboard Port:", Location = new Point(195, 15), AutoSize = true };
            _txtWebPort = MakeTextBox(AppConstants.DefaultWebPort.ToString(), new Point(305, 12), 75);

            var lblP4 = new Label { Text = "P4PORT (optional):", Location = new Point(14, 48), AutoSize = true };
            _txtP4Port = MakeTextBox("", new Point(138, 45), 364);

            var lblP4Hint = new Label
            {
                Text = "Leave blank to auto-detect from p4 set / P4V (works with any Perforce server).",
                Font = new Font("Segoe UI", 8f),
                ForeColor = Color.FromArgb(125, 145, 175),
                Location = new Point(138, 69),
                AutoSize = true
            };

            _chkDesktop = MakeCheck("Create Desktop Shortcut (\"P4 Sync Server\")", true, new Point(14, 92));
            _chkStartMenu = MakeCheck("Create Start Menu Shortcut", true, new Point(295, 92));
            _chkSrvStartup = MakeCheck("Start Server automatically on Windows Startup", true, new Point(14, 118));
            _chkFirewall = MakeCheck("Open Windows Firewall for LAN clients (Private/Domain)", true, new Point(14, 142));
            _chkLaunchSrv = MakeCheck("Launch Control Dashboard immediately after install", true, new Point(14, 166));

            _panelServer.Controls.AddRange(new Control[]
            {
                lblAgent, _txtAgentPort, lblWeb, _txtWebPort,
                lblP4, _txtP4Port, lblP4Hint,
                _chkDesktop, _chkStartMenu, _chkSrvStartup, _chkFirewall, _chkLaunchSrv
            });
        }

        private void BuildClientPanel()
        {
            _panelClient = new Panel
            {
                Location = new Point(22, 258),
                Size = new Size(520, 194),
                BackColor = Color.FromArgb(17, 24, 37),
                Visible = false
            };

            var lblSrv = new Label { Text = "Server IP / Host:", Location = new Point(14, 18), AutoSize = true };
            _txtCliServer = MakeTextBox(AppConstants.AutoServerHost, new Point(130, 15), 200);

            _btnScanLan = new Button
            {
                Text = "Scan LAN",
                Location = new Point(338, 14),
                Size = new Size(76, 25),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
            _btnScanLan.FlatAppearance.BorderSize = 0;
            _btnScanLan.Click += (s, e) => RunLanScanAsync();

            var lblPort = new Label { Text = "Port:", Location = new Point(422, 18), AutoSize = true };
            _txtCliPort = MakeTextBox(AppConstants.DefaultAgentPort.ToString(), new Point(456, 15), 50);

            _lblScanStatus = new Label
            {
                Text = "Leave 'auto' or click Scan LAN to auto-find your P4 Sync Server.",
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = Color.FromArgb(148, 163, 184),
                Location = new Point(130, 44),
                Size = new Size(376, 20)
            };

            _chkAutoDiscover = MakeCheck("Auto-discover Server on LAN if its IP ever changes", true, new Point(14, 76));
            _chkCliStartup = MakeCheck("Start automatically on Windows Startup (hidden in System Tray)", true, new Point(14, 102));

            var infoBox = new Label
            {
                Text = "Once installed, P4 Sync Client stays completely hidden with no window or console — showing only a small P4 status icon in the Windows System Tray (bottom-right).",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(160, 182, 210),
                BackColor = Color.FromArgb(12, 18, 29),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(8),
                Location = new Point(14, 132),
                Size = new Size(492, 48)
            };

            _panelClient.Controls.AddRange(new Control[]
            {
                lblSrv, _txtCliServer, _btnScanLan, lblPort, _txtCliPort,
                _lblScanStatus, _chkAutoDiscover, _chkCliStartup, infoBox
            });
        }

        private TextBox MakeTextBox(string text, Point loc, int width)
        {
            return new TextBox
            {
                Text = text,
                Location = loc,
                Width = width,
                BackColor = Color.FromArgb(11, 16, 26),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.5f)
            };
        }

        private CheckBox MakeCheck(string text, bool isChecked, Point loc)
        {
            return new CheckBox
            {
                Text = text,
                Checked = isChecked,
                Location = loc,
                AutoSize = true,
                ForeColor = Color.FromArgb(215, 226, 242),
                Font = new Font("Segoe UI", 9f)
            };
        }

        private void SelectMode(bool serverMode)
        {
            _isServerMode = serverMode;
            _cardServer.SetSelected(serverMode);
            _cardClient.SetSelected(!serverMode);
            _panelServer.Visible = serverMode;
            _panelClient.Visible = !serverMode;

            if (serverMode)
            {
                _btnInstall.Text = "Install Server";
                _btnInstall.BackColor = Color.FromArgb(99, 102, 241);
                _btnInstall.ForeColor = Color.White;
            }
            else
            {
                _btnInstall.Text = "Install Client";
                _btnInstall.BackColor = Color.FromArgb(16, 185, 129);
                _btnInstall.ForeColor = Color.FromArgb(4, 24, 18);

                if (!_didInitialScan)
                {
                    _didInitialScan = true;
                    RunLanScanAsync();
                }
            }
        }

        private void RunLanScanAsync()
        {
            _btnScanLan.Enabled = false;
            _lblScanStatus.Text = "Scanning local network for a running P4 Sync Server...";
            _lblScanStatus.ForeColor = Color.FromArgb(56, 189, 248);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string ip;
                int port;
                bool found = NetUtil.DiscoverLanServer(1200, out ip, out port);
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _btnScanLan.Enabled = true;
                        if (found)
                        {
                            _txtCliServer.Text = ip;
                            _txtCliPort.Text = port.ToString();
                            _lblScanStatus.Text = string.Format("Found P4 Sync Server on LAN: {0}:{1}", ip, port);
                            _lblScanStatus.ForeColor = Color.FromArgb(52, 211, 153);
                        }
                        else
                        {
                            _lblScanStatus.Text = "No active Server responded — type IP or leave 'auto' to connect automatically.";
                            _lblScanStatus.ForeColor = Color.FromArgb(251, 191, 36);
                        }
                    }));
                }
                catch { }
            });
        }

        private void RunInstall()
        {
            _btnInstall.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                if (_isServerMode)
                {
                    int agentPort, webPort;
                    if (!int.TryParse(_txtAgentPort.Text.Trim(), out agentPort) || agentPort < 1 || agentPort > 65535 ||
                        !int.TryParse(_txtWebPort.Text.Trim(), out webPort) || webPort < 1 || webPort > 65535)
                    {
                        MessageBox.Show("Please enter valid port numbers (1–65535).", "Invalid Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    string msg = SetupEngine.InstallServer(
                        SetupEngine.DefaultServerDir,
                        agentPort,
                        webPort,
                        _txtP4Port.Text.Trim(),
                        _chkDesktop.Checked,
                        _chkStartMenu.Checked,
                        _chkSrvStartup.Checked,
                        _chkFirewall.Checked,
                        _chkLaunchSrv.Checked,
                        true
                    );
                    MessageBox.Show(msg, "P4 Sync Server Installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                }
                else
                {
                    int cliPort;
                    if (!int.TryParse(_txtCliPort.Text.Trim(), out cliPort) || cliPort < 1 || cliPort > 65535)
                    {
                        MessageBox.Show("Please enter a valid Server Port (1–65535).", "Invalid Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    string msg = SetupEngine.InstallClient(
                        SetupEngine.DefaultClientDir,
                        _txtCliServer.Text.Trim(),
                        cliPort,
                        _chkAutoDiscover.Checked,
                        _chkCliStartup.Checked,
                        true,
                        true
                    );
                    MessageBox.Show(msg, "P4 Sync Client Installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Installation failed:\n\n" + ex.Message, "Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
                _btnInstall.Enabled = true;
            }
        }

        private void HandleUninstallClick()
        {
            bool hasSrv = SetupEngine.IsServerInstalled();
            bool hasCli = SetupEngine.IsClientInstalled();
            string what = (hasSrv && hasCli) ? "both P4 Sync Server and P4 Sync Client"
                        : (hasSrv ? "P4 Sync Server" : "P4 Sync Client");

            var res = MessageBox.Show(
                "Uninstall " + what + " from this PC?",
                "Confirm Uninstall",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;

            if (hasSrv) SetupEngine.UninstallServer(true);
            if (hasCli) SetupEngine.UninstallClient(true);
            MessageBox.Show("Uninstalled " + what + ".", "Uninstall Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _btnUninstall.Visible = false;
        }
    }

    internal static class InstallerProgram
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool installServer = false;
            bool installClient = false;
            bool uninstallServer = false;
            bool uninstallClient = false;
            bool silent = false;
            bool noLaunch = false;
            bool startup = true;
            bool desktopShortcut = true;
            bool startMenuShortcut = true;
            bool firewall = false;
            bool noRegister = false;
            string serverHost = AppConstants.AutoServerHost;
            int agentPort = AppConstants.DefaultAgentPort;
            int webPort = AppConstants.DefaultWebPort;
            string p4Port = "";
            string customDir = "";
            string extractDir = "";

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--install-server") installServer = true;
                else if (a == "--install-client") installClient = true;
                else if (a == "--uninstall-server") uninstallServer = true;
                else if (a == "--uninstall-client") uninstallClient = true;
                else if (a == "--silent") silent = true;
                else if (a == "--no-launch") noLaunch = true;
                else if (a == "--no-startup") startup = false;
                else if (a == "--startup") startup = true;
                else if (a == "--no-desktop-shortcut") desktopShortcut = false;
                else if (a == "--no-start-menu") startMenuShortcut = false;
                else if (a == "--firewall") firewall = true;
                else if (a == "--no-register") noRegister = true;
                else if (a == "--server" && i + 1 < args.Length) serverHost = args[++i];
                else if ((a == "--port" || a == "--agent-port") && i + 1 < args.Length) int.TryParse(args[++i], out agentPort);
                else if (a == "--web-port" && i + 1 < args.Length) int.TryParse(args[++i], out webPort);
                else if (a == "--p4port" && i + 1 < args.Length) p4Port = args[++i];
                else if (a == "--install-dir" && i + 1 < args.Length) customDir = args[++i];
                else if (a == "--extract-to" && i + 1 < args.Length) extractDir = args[++i];
            }

            try
            {
                if (!string.IsNullOrEmpty(extractDir))
                {
                    Directory.CreateDirectory(extractDir);
                    SetupEngine.ExtractResource("P4SyncServer.exe", Path.Combine(extractDir, "P4SyncServer.exe"));
                    SetupEngine.ExtractResource("P4SyncClient.exe", Path.Combine(extractDir, "P4SyncClient.exe"));
                    return 0;
                }

                if (uninstallServer)
                {
                    SetupEngine.UninstallServer(silent);
                    return 0;
                }

                if (uninstallClient)
                {
                    SetupEngine.UninstallClient(silent);
                    return 0;
                }

                if (installServer)
                {
                    string msg = SetupEngine.InstallServer(
                        customDir, agentPort, webPort, p4Port,
                        desktopShortcut, startMenuShortcut, startup,
                        firewall, !noLaunch, !noRegister
                    );
                    if (!silent) MessageBox.Show(msg, "P4 Sync Server Installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                if (installClient)
                {
                    string msg = SetupEngine.InstallClient(
                        customDir, serverHost, agentPort, true,
                        startup, !noLaunch, !noRegister
                    );
                    if (!silent) MessageBox.Show(msg, "P4 Sync Client Installed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                Application.Run(new InstallerForm());
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent) MessageBox.Show("Setup error:\n\n" + ex.Message, "P4 Sync Manager Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
