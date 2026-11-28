using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace P4SyncManager
{
    public class P4EnvInfo
    {
        public string P4ExePath { get; set; }
        public string P4Port { get; set; }
        public string P4User { get; set; }
        public string P4ClientCli { get; set; }
    }

    public class SyncExecutionResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public int FilesUpdated { get; set; }
        public int ExitCode { get; set; }
        public double ElapsedSeconds { get; set; }
        public string Summary { get; set; }
    }

    public static class P4Helper
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        public static string FindP4Exe()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\Perforce\p4.exe",
                @"C:\Program Files (x86)\Perforce\p4.exe"
            };

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), "p4.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }

            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }

            return "p4.exe";
        }

        public static P4EnvInfo GetP4Environment(string fallbackPort = null)
        {
            var info = new P4EnvInfo
            {
                P4ExePath = FindP4Exe(),
                P4Port = "",
                P4User = "",
                P4ClientCli = ""
            };

            string output;
            int exitCode = RunSimpleCommand(info.P4ExePath, "set", 8000, out output);
            if (exitCode == 0 && !string.IsNullOrEmpty(output))
            {
                foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string line = rawLine.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                    string val = line.Substring(eq + 1).Trim();
                    int paren = val.IndexOf(" (", StringComparison.Ordinal);
                    if (paren >= 0) val = val.Substring(0, paren).Trim();

                    if (key == "P4PORT") info.P4Port = val;
                    else if (key == "P4USER") info.P4User = val;
                    else if (key == "P4CLIENT") info.P4ClientCli = val;
                }
            }

            // Fallback to P4V ApplicationSettings.xml for P4PORT / P4USER if p4 set is empty
            if (string.IsNullOrEmpty(info.P4Port) || string.IsNullOrEmpty(info.P4User))
            {
                string xmlPort, xmlUser, xmlWs;
                if (TryReadP4VLastConnection(out xmlPort, out xmlUser, out xmlWs))
                {
                    if (string.IsNullOrEmpty(info.P4Port) && !string.IsNullOrEmpty(xmlPort))
                        info.P4Port = xmlPort;
                    if (string.IsNullOrEmpty(info.P4User) && !string.IsNullOrEmpty(xmlUser))
                        info.P4User = xmlUser;
                }
            }

            if (string.IsNullOrEmpty(info.P4Port) && !string.IsNullOrEmpty(fallbackPort))
            {
                info.P4Port = fallbackPort;
            }

            return info;
        }

        public static List<WorkspaceInfo> ListAllServerWorkspaces(string p4Exe, string p4Port, string p4User, out string error)
        {
            error = null;
            var list = new List<WorkspaceInfo>();
            var args = new StringBuilder();
            if (!string.IsNullOrEmpty(p4Port) && InputValidator.IsSafeIdentifier(p4Port))
                args.AppendFormat("-p \"{0}\" ", p4Port);
            if (!string.IsNullOrEmpty(p4User) && InputValidator.IsSafeIdentifier(p4User))
                args.AppendFormat("-u \"{0}\" ", p4User);
            args.Append("-ztag clients");

            string output;
            int exitCode = RunSimpleCommand(p4Exe, args.ToString(), 15000, out output);
            if (exitCode != 0)
            {
                error = string.IsNullOrWhiteSpace(output) ? "p4 clients failed (exit " + exitCode + ")" : output.Trim();
                return list;
            }

            WorkspaceInfo current = null;
            foreach (string rawLine in output.Replace("\r\n", "\n").Split('\n'))
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    if (current != null && !string.IsNullOrEmpty(current.Name))
                    {
                        list.Add(current);
                        current = null;
                    }
                    continue;
                }

                if (!line.StartsWith("... ")) continue;
                string body = line.Substring(4);
                int sp = body.IndexOf(' ');
                if (sp <= 0) continue;
                string field = body.Substring(0, sp).Trim();
                string val = body.Substring(sp + 1).Trim();

                if (field == "client")
                {
                    if (current != null && !string.IsNullOrEmpty(current.Name))
                        list.Add(current);
                    current = new WorkspaceInfo { Name = val };
                }
                else if (current != null)
                {
                    if (field == "Owner") current.Owner = val;
                    else if (field == "Host") current.Host = val;
                    else if (field == "Root") current.Root = val;
                    else if (field == "Stream") current.Stream = val;
                    else if (field == "Access")
                    {
                        long ts;
                        if (long.TryParse(val, out ts))
                        {
                            current.AccessEpoch = ts;
                            current.AccessTimeText = FormatEpoch(ts);
                        }
                    }
                    else if (field == "Update")
                    {
                        long ts;
                        if (long.TryParse(val, out ts)) current.UpdateEpoch = ts;
                    }
                }
            }

            if (current != null && !string.IsNullOrEmpty(current.Name))
                list.Add(current);

            return list;
        }

        public static List<WorkspaceInfo> FilterWorkspacesForHost(List<WorkspaceInfo> all, string hostname, string p4User)
        {
            if (all == null) return new List<WorkspaceInfo>();
            var matched = all.Where(w =>
                !string.IsNullOrEmpty(w.Host) &&
                string.Equals(w.Host, hostname, StringComparison.OrdinalIgnoreCase)
            ).ToList();

            // Also include hostless workspaces owned by current user
            if (!string.IsNullOrEmpty(p4User))
            {
                var hostless = all.Where(w =>
                    string.IsNullOrEmpty(w.Host) &&
                    string.Equals(w.Owner, p4User, StringComparison.OrdinalIgnoreCase)
                );
                foreach (var w in hostless)
                {
                    if (!matched.Any(m => string.Equals(m.Name, w.Name, StringComparison.OrdinalIgnoreCase)))
                        matched.Add(w);
                }
            }

            return matched.OrderByDescending(w => w.AccessEpoch).ThenBy(w => w.Name).ToList();
        }

        /// <summary>
        /// 4-tier live detection of which Perforce workspace is currently selected on this PC:
        /// 1) Live visible P4V window title
        /// 2) P4V XML config (~/.p4qt/ApplicationSettings.xml & WorkspaceSettings.xml)
        /// 3) P4CLIENT from `p4 set`
        /// 4) Most recently accessed workspace for this Host
        /// </summary>
        public static void DetectSelectedWorkspace(
            List<WorkspaceInfo> hostWorkspaces,
            string p4ClientCli,
            out string selectedName,
            out string selectionSource)
        {
            selectedName = "";
            selectionSource = "None";

            if (hostWorkspaces == null || hostWorkspaces.Count == 0)
                return;

            var validNames = new HashSet<string>(
                hostWorkspaces.Select(w => w.Name),
                StringComparer.OrdinalIgnoreCase
            );

            // Tier 1: Live P4V window title (e.g. "MyWorkspace, user, host:1666 - P4V")
            string liveTitleWs = TryDetectFromLiveP4VWindow(validNames);
            if (!string.IsNullOrEmpty(liveTitleWs))
            {
                MarkSelection(hostWorkspaces, liveTitleWs, "P4V Live", out selectedName, out selectionSource);
                return;
            }

            // Tier 2: P4V .p4qt XML config
            string p4qtWs = TryDetectFromP4QtFiles(validNames);
            if (!string.IsNullOrEmpty(p4qtWs))
            {
                MarkSelection(hostWorkspaces, p4qtWs, "P4V Config", out selectedName, out selectionSource);
                return;
            }

            // Tier 3: P4CLIENT CLI setting
            if (!string.IsNullOrEmpty(p4ClientCli) && validNames.Contains(p4ClientCli))
            {
                MarkSelection(hostWorkspaces, p4ClientCli, "P4CLIENT", out selectedName, out selectionSource);
                return;
            }

            // Tier 4: Most recently accessed workspace for this PC
            var latest = hostWorkspaces.OrderByDescending(w => w.AccessEpoch).FirstOrDefault();
            if (latest != null)
            {
                MarkSelection(hostWorkspaces, latest.Name, "Last Active", out selectedName, out selectionSource);
            }
        }

        private static void MarkSelection(
            List<WorkspaceInfo> list,
            string name,
            string source,
            out string selectedName,
            out string selectionSource)
        {
            selectedName = name;
            selectionSource = source;
            foreach (var ws in list)
            {
                if (string.Equals(ws.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    ws.IsSelected = true;
                    ws.SelectionSource = source;
                    selectedName = ws.Name; // exact casing
                }
                else
                {
                    ws.IsSelected = false;
                    ws.SelectionSource = "";
                }
            }
        }

        private static string TryDetectFromLiveP4VWindow(HashSet<string> validNames)
        {
            try
            {
                var p4vProcs = Process.GetProcessesByName("p4v");
                if (p4vProcs == null || p4vProcs.Length == 0) return null;
                var pidSet = new HashSet<uint>(p4vProcs.Select(p => (uint)p.Id));
                string found = null;

                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (!pidSet.Contains(pid)) return true;

                    var sb = new StringBuilder(512);
                    GetWindowText(hWnd, sb, 512);
                    string title = sb.ToString().Trim();
                    if (string.IsNullOrEmpty(title)) return true;

                    // P4V titles look like: "MyWorkspace, user, host:1666 - P4V" or "P4V - MyWorkspace ..."
                    string[] tokens = Regex.Split(title, @"[\s,\-|/\\()\[\]]+");
                    foreach (string tok in tokens)
                    {
                        if (!string.IsNullOrEmpty(tok) && validNames.Contains(tok))
                        {
                            found = tok;
                            if (IsWindowVisible(hWnd)) return false; // stop immediately on visible window match
                        }
                    }
                    return true;
                }, IntPtr.Zero);

                return found;
            }
            catch
            {
                return null;
            }
        }

        private static string TryDetectFromP4QtFiles(HashSet<string> validNames)
        {
            try
            {
                string p4qtDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".p4qt"
                );
                if (!Directory.Exists(p4qtDir)) return null;

                // 2a. Check ApplicationSettings.xml -> OpenWorkspaces, then RecentConnections
                string appSettings = Path.Combine(p4qtDir, "ApplicationSettings.xml");
                if (File.Exists(appSettings))
                {
                    var doc = new XmlDocument();
                    doc.Load(appSettings);

                    var openNodes = doc.SelectNodes("//StringList[@varName='OpenWorkspaces']/String");
                    if (openNodes != null)
                    {
                        foreach (XmlNode n in openNodes)
                        {
                            string candidate = ExtractWorkspaceFromConnectionEntry(n.InnerText);
                            if (!string.IsNullOrEmpty(candidate) && validNames.Contains(candidate))
                                return candidate;
                        }
                    }

                    var recentNodes = doc.SelectNodes("//StringList[@varName='RecentConnections']/String");
                    if (recentNodes != null)
                    {
                        foreach (XmlNode n in recentNodes)
                        {
                            string candidate = ExtractWorkspaceFromConnectionEntry(n.InnerText);
                            if (!string.IsNullOrEmpty(candidate) && validNames.Contains(candidate))
                                return candidate;
                        }
                    }
                }

                // 2b. Check newest *Clients\WorkspaceSettings.xml -> RecentlyUsedWorkspaces
                var clientDirs = Directory.GetDirectories(p4qtDir, "*Clients")
                    .Select(d => Path.Combine(d, "WorkspaceSettings.xml"))
                    .Where(File.Exists)
                    .OrderByDescending(f => File.GetLastWriteTimeUtc(f));

                foreach (string wsFile in clientDirs)
                {
                    try
                    {
                        var doc = new XmlDocument();
                        doc.Load(wsFile);
                        var wsNodes = doc.SelectNodes("//StringList[@varName='RecentlyUsedWorkspaces']/String");
                        if (wsNodes != null)
                        {
                            foreach (XmlNode n in wsNodes)
                            {
                                string v = (n.InnerText ?? "").Trim();
                                if (!string.IsNullOrEmpty(v) && validNames.Contains(v))
                                    return v;
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        private static string ExtractWorkspaceFromConnectionEntry(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string[] parts = text.Split(',');
            if (parts.Length >= 3) return parts[2].Trim();
            if (parts.Length == 1) return parts[0].Trim();
            return null;
        }

        private static bool TryReadP4VLastConnection(out string port, out string user, out string ws)
        {
            port = "";
            user = "";
            ws = "";
            try
            {
                string appSettings = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".p4qt",
                    "ApplicationSettings.xml"
                );
                if (!File.Exists(appSettings)) return false;

                var doc = new XmlDocument();
                doc.Load(appSettings);

                var recent = doc.SelectSingleNode("//StringList[@varName='RecentConnections']/String");
                if (recent != null && !string.IsNullOrWhiteSpace(recent.InnerText))
                {
                    string[] parts = recent.InnerText.Split(',');
                    if (parts.Length >= 1) port = parts[0].Trim();
                    if (parts.Length >= 2) user = parts[1].Trim();
                    if (parts.Length >= 3) ws = parts[2].Trim();
                    return true;
                }

                var lastConn = doc.SelectSingleNode("//String[@varName='LastConnection']");
                if (lastConn != null && !string.IsNullOrWhiteSpace(lastConn.InnerText))
                {
                    string[] parts = lastConn.InnerText.Split(',');
                    if (parts.Length >= 1) port = parts[0].Trim();
                    if (parts.Length >= 2) user = parts[1].Trim();
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool SetP4ClientCli(string p4Exe, string workspaceName, out string message)
        {
            message = "";
            if (!InputValidator.IsSafeIdentifier(workspaceName))
            {
                message = "Invalid workspace name.";
                return false;
            }

            string output;
            int code = RunSimpleCommand(p4Exe, "set P4CLIENT=" + workspaceName, 8000, out output);
            message = string.IsNullOrWhiteSpace(output) ? ("P4CLIENT set to " + workspaceName) : output.Trim();
            return code == 0;
        }

        public static SyncExecutionResult RunSync(
            string p4Exe,
            string p4Port,
            string p4User,
            string workspaceName,
            bool previewOnly,
            bool forceSync,
            Action<string, string> onLogLine,
            Action<Process> onProcessStarted,
            Func<bool> isCancelled)
        {
            var sw = Stopwatch.StartNew();
            var result = new SyncExecutionResult();

            if (!InputValidator.IsSafeIdentifier(workspaceName))
            {
                result.Success = false;
                result.Summary = "Invalid workspace name: " + workspaceName;
                return result;
            }

            var args = new StringBuilder();
            if (!string.IsNullOrEmpty(p4Port) && InputValidator.IsSafeIdentifier(p4Port))
                args.AppendFormat("-p \"{0}\" ", p4Port);
            if (!string.IsNullOrEmpty(p4User) && InputValidator.IsSafeIdentifier(p4User))
                args.AppendFormat("-u \"{0}\" ", p4User);
            args.AppendFormat("-c \"{0}\" sync", workspaceName);
            if (previewOnly) args.Append(" -n");
            else if (forceSync) args.Append(" -f");

            string cmdPreview = "p4 " + args.ToString();
            if (onLogLine != null) onLogLine("info", "$ " + cmdPreview);

            int filesCount = 0;
            bool upToDate = false;
            string lastErrorLine = "";

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = p4Exe,
                    Arguments = args.ToString(),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var proc = new Process { StartInfo = psi })
                {
                    proc.OutputDataReceived += (s, e) =>
                    {
                        if (string.IsNullOrEmpty(e.Data)) return;
                        string line = e.Data.Trim();
                        if (line.Contains(" - updating ") || line.Contains(" - added as ") ||
                            line.Contains(" - deleted as ") || line.Contains(" - refreshing "))
                        {
                            filesCount++;
                        }
                        if (onLogLine != null) onLogLine("info", line);
                    };

                    proc.ErrorDataReceived += (s, e) =>
                    {
                        if (string.IsNullOrEmpty(e.Data)) return;
                        string line = e.Data.Trim();
                        if (line.IndexOf("up-to-date", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            upToDate = true;
                            if (onLogLine != null) onLogLine("success", line);
                        }
                        else if (line.IndexOf("no such file", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (onLogLine != null) onLogLine("warn", line);
                        }
                        else
                        {
                            lastErrorLine = line;
                            if (onLogLine != null) onLogLine("error", line);
                        }
                    };

                    proc.Start();
                    if (onProcessStarted != null) onProcessStarted(proc);
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    proc.WaitForExit();

                    sw.Stop();
                    result.ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1);
                    result.ExitCode = proc.ExitCode;
                    result.FilesUpdated = filesCount;

                    if (isCancelled != null && isCancelled())
                    {
                        result.Cancelled = true;
                        result.Success = false;
                        result.Summary = string.Format("Cancelled after {0}s ({1} files processed)", result.ElapsedSeconds, filesCount);
                    }
                    else if (proc.ExitCode == 0)
                    {
                        result.Success = true;
                        if (previewOnly)
                        {
                            result.Summary = upToDate || filesCount == 0
                                ? string.Format("Preview: Up to date ({0}s)", result.ElapsedSeconds)
                                : string.Format("Preview: {0} file(s) ready to update ({1}s)", filesCount, result.ElapsedSeconds);
                        }
                        else
                        {
                            result.Summary = upToDate || filesCount == 0
                                ? string.Format("Already up to date ({0}s)", result.ElapsedSeconds)
                                : string.Format("Synced {0} file(s) in {1}s", filesCount, result.ElapsedSeconds);
                        }
                    }
                    else
                    {
                        result.Success = false;
                        result.Summary = string.IsNullOrEmpty(lastErrorLine)
                            ? string.Format("Sync failed (exit {0})", proc.ExitCode)
                            : lastErrorLine;
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1);
                result.Success = false;
                result.Summary = "Error running p4: " + ex.Message;
                if (onLogLine != null) onLogLine("error", result.Summary);
            }

            return result;
        }

        public static int RunSimpleCommand(string exe, string arguments, int timeoutMs, out string combinedOutput)
        {
            combinedOutput = "";
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using (var proc = Process.Start(psi))
                {
                    if (proc == null) return -1;
                    var outSb = new StringBuilder();
                    var errSb = new StringBuilder();
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) outSb.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        combinedOutput = "Timed out running: " + exe + " " + arguments;
                        return -2;
                    }
                    proc.WaitForExit(); // flush async output events

                    string stdout = outSb.ToString();
                    string stderr = errSb.ToString();
                    combinedOutput = string.IsNullOrEmpty(stderr) ? stdout : (stdout + "\n" + stderr).Trim();
                    return proc.ExitCode;
                }
            }
            catch (Exception ex)
            {
                combinedOutput = ex.Message;
                return -1;
            }
        }

        public static string FormatEpoch(long unixSeconds)
        {
            if (unixSeconds <= 0) return "";
            try
            {
                var dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSeconds).ToLocalTime();
                return dt.ToString("yyyy-MM-dd HH:mm:ss");
            }
            catch
            {
                return "";
            }
        }

        public static ClientStatusPayload CollectLocalStatus(string fallbackP4Port, bool isLocalServer)
        {
            string hostname = Environment.MachineName;
            var env = GetP4Environment(fallbackP4Port);
            var payload = new ClientStatusPayload
            {
                Hostname = hostname,
                LocalIp = NetUtil.GetPrimaryLocalIp(env.P4Port),
                OsUser = Environment.UserName,
                P4Port = env.P4Port,
                P4User = env.P4User,
                P4ClientCli = env.P4ClientCli,
                P4ExePath = env.P4ExePath,
                IsLocalServer = isLocalServer,
                AgentVersion = AppConstants.AppVersion
            };

            string err;
            var all = ListAllServerWorkspaces(env.P4ExePath, env.P4Port, env.P4User, out err);
            if (!string.IsNullOrEmpty(err))
            {
                payload.ErrorMessage = err;
            }

            var mine = FilterWorkspacesForHost(all, hostname, env.P4User);
            string selName, selSource;
            DetectSelectedWorkspace(mine, env.P4ClientCli, out selName, out selSource);

            payload.Workspaces = mine;
            payload.WorkspaceCount = mine.Count;
            payload.SelectedWorkspace = selName;
            payload.SelectionSource = selSource;
            return payload;
        }
    }
}
