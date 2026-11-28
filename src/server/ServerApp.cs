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
    public class LogEntry
    {
        public string timestamp { get; set; }
        public string host { get; set; }
        public string level { get; set; }
        public string text { get; set; }
    }

    public class WorkspaceView
    {
        public string name { get; set; }
        public string owner { get; set; }
        public string root { get; set; }
        public string stream { get; set; }
        public string accessTimeText { get; set; }
        public bool isSelected { get; set; }
        public string selectionSource { get; set; }
    }

    public class NodeView
    {
        public string hostname { get; set; }
        public string ip { get; set; }
        public bool online { get; set; }
        public bool isLocal { get; set; }
        public string osUser { get; set; }
        public string p4User { get; set; }
        public string p4Port { get; set; }
        public string p4ClientCli { get; set; }
        public int workspaceCount { get; set; }
        public List<WorkspaceView> workspaces { get; set; }
        public string selectedWorkspace { get; set; }
        public string selectionSource { get; set; }
        public string syncState { get; set; }
        public string activeWorkspace { get; set; }
        public string lastSyncSummary { get; set; }
        public string lastSyncTime { get; set; }
        public int lastFilesUpdated { get; set; }
        public string lastSeen { get; set; }
        public bool startupEnabled { get; set; }
        public string errorMessage { get; set; }
        public List<LogEntry> logs { get; set; }
    }

    public class ActionRequest
    {
        public string action { get; set; }
        public List<string> targets { get; set; }
        public string workspace { get; set; }
    }

    public class ConfigUpdateRequest
    {
        public string p4PortOverride { get; set; }
        public string p4UserOverride { get; set; }
    }

    internal class NodeRecord
    {
        public string Hostname;
        public string Ip;
        public bool Online;
        public bool IsLocal;
        public string OsUser;
        public string P4User;
        public string P4Port;
        public string P4ClientCli;
        public List<WorkspaceInfo> Workspaces = new List<WorkspaceInfo>();
        public string SelectedWorkspace = "";
        public string SelectionSource = "";
        public string SyncState = "idle";
        public string ActiveWorkspace = "";
        public string LastSyncSummary = "";
        public string LastSyncTime = "";
        public int LastFilesUpdated = 0;
        public string LastSeen = "";
        public bool StartupEnabled = false;
        public string ErrorMessage = "";
        public List<LogEntry> Logs = new List<LogEntry>();
    }

    internal class AgentSession
    {
        public string Hostname;
        public string RemoteIp;
        public TcpClient Client;
        public NetworkStream Stream;
        public readonly object SendLock = new object();
    }

    internal class SseClient
    {
        public TcpClient Tcp;
        public NetworkStream Stream;
        public readonly object WriteLock = new object();
        public volatile bool Alive = true;
    }

    internal class SyncHubServer
    {
        private readonly ServerConfig _config;
        private readonly string _configPath;
        private readonly int _agentPort;
        private readonly int _webPort;
        private readonly string _localHost = Environment.MachineName;
        private string _localIp;
        private string _serverP4Port = "";
        private string _serverP4User = "";
        private string _serverP4Exe = "";

        private readonly object _stateLock = new object();
        private readonly Dictionary<string, NodeRecord> _nodes = new Dictionary<string, NodeRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AgentSession> _sessions = new Dictionary<string, AgentSession>(StringComparer.OrdinalIgnoreCase);
        private readonly List<LogEntry> _globalLogs = new List<LogEntry>();

        private readonly object _sseLock = new object();
        private readonly List<SseClient> _sseClients = new List<SseClient>();
        private long _lastBroadcastTicks = 0;
        private int _broadcastPending = 0;

        // Local sync execution state (for the Server PC itself)
        private readonly object _localSyncLock = new object();
        private volatile bool _localSyncing = false;
        private volatile bool _localCancel = false;
        private Process _localActiveProc;

        private TcpListener _agentListener;
        private TcpListener _webListener;
        private UdpClient _discoveryUdp;
        private volatile bool _running = true;

        public event Action OnStateChanged;

        public int AgentPort { get { return _agentPort; } }
        public int WebPort { get { return _webPort; } }
        public string LocalIp { get { return _localIp; } }

        public SyncHubServer(ServerConfig config, string configPath)
        {
            _config = config ?? new ServerConfig();
            _configPath = configPath;
            _agentPort = _config.AgentPort > 0 ? _config.AgentPort : AppConstants.DefaultAgentPort;
            _webPort = _config.WebPort > 0 ? _config.WebPort : AppConstants.DefaultWebPort;
            _localIp = NetUtil.GetPrimaryLocalIp();
        }

        public void UpdateP4Overrides(string p4PortOverride, string p4UserOverride)
        {
            string p = (p4PortOverride ?? "").Trim();
            string u = (p4UserOverride ?? "").Trim();
            if (!string.IsNullOrEmpty(p) && !InputValidator.IsSafeIdentifier(p)) return;
            if (!string.IsNullOrEmpty(u) && !InputValidator.IsSafeIdentifier(u)) return;

            _config.P4PortOverride = p;
            _config.P4UserOverride = u;
            try
            {
                if (!string.IsNullOrEmpty(_configPath))
                    File.WriteAllText(_configPath, JsonUtil.Serialize(_config), Encoding.UTF8);
            }
            catch { }

            AppendLog(_localHost, "info", string.Format("Updated Perforce settings (P4PORT={0}, P4USER={1})",
                string.IsNullOrEmpty(p) ? "Auto" : p,
                string.IsNullOrEmpty(u) ? "Auto" : u));
            ThreadPool.QueueUserWorkItem(_ => RefreshServerCatalog());
        }

        public void Start()
        {
            _agentListener = new TcpListener(IPAddress.Any, _agentPort);
            _agentListener.Start();
            new Thread(AcceptAgentsLoop) { IsBackground = true, Name = "AgentAccept" }.Start();

            _webListener = new TcpListener(IPAddress.Any, _webPort);
            _webListener.Start();
            new Thread(AcceptWebLoop) { IsBackground = true, Name = "WebAccept" }.Start();

            new Thread(DiscoveryLoop) { IsBackground = true, Name = "UdpDiscovery" }.Start();
            new Thread(CatalogRefreshLoop) { IsBackground = true, Name = "CatalogRefresh" }.Start();
            new Thread(SseKeepaliveLoop) { IsBackground = true, Name = "SseKeepalive" }.Start();

            // Run initial catalog scan asynchronously so UI & listeners are live instantly
            ThreadPool.QueueUserWorkItem(_ => RefreshServerCatalog());
        }

        public void Stop()
        {
            _running = false;
            CancelLocalSync();
            try { if (_agentListener != null) _agentListener.Stop(); } catch { }
            try { if (_webListener != null) _webListener.Stop(); } catch { }
            try { if (_discoveryUdp != null) _discoveryUdp.Close(); } catch { }

            lock (_stateLock)
            {
                foreach (var s in _sessions.Values)
                {
                    try { s.Client.Close(); } catch { }
                }
                _sessions.Clear();
            }

            lock (_sseLock)
            {
                foreach (var c in _sseClients)
                {
                    c.Alive = false;
                    try { c.Tcp.Close(); } catch { }
                }
                _sseClients.Clear();
            }
        }

        public void GetCounts(out int onlinePcs, out int totalPcs, out int totalWorkspaces, out int syncingPcs)
        {
            lock (_stateLock)
            {
                totalPcs = _nodes.Count;
                onlinePcs = _nodes.Values.Count(n => n.Online);
                totalWorkspaces = _nodes.Values.Sum(n => n.Workspaces.Count);
                syncingPcs = _nodes.Values.Count(n => n.SyncState == "syncing" || n.SyncState == "previewing");
            }
        }

        private NodeRecord GetOrCreateNodeLocked(string hostname)
        {
            NodeRecord node;
            if (!_nodes.TryGetValue(hostname, out node))
            {
                node = new NodeRecord
                {
                    Hostname = hostname,
                    IsLocal = string.Equals(hostname, _localHost, StringComparison.OrdinalIgnoreCase)
                };
                _nodes[hostname] = node;
            }
            return node;
        }

        public void AppendLog(string host, string level, string text, string ts = null)
        {
            var entry = new LogEntry
            {
                timestamp = string.IsNullOrEmpty(ts) ? DateTime.Now.ToString("HH:mm:ss") : ts,
                host = string.IsNullOrEmpty(host) ? _localHost : host,
                level = string.IsNullOrEmpty(level) ? "info" : level,
                text = text ?? ""
            };

            lock (_stateLock)
            {
                _globalLogs.Add(entry);
                if (_globalLogs.Count > 300) _globalLogs.RemoveAt(0);

                NodeRecord node;
                if (_nodes.TryGetValue(entry.host, out node))
                {
                    node.Logs.Add(entry);
                    if (node.Logs.Count > 150) node.Logs.RemoveAt(0);
                }
            }
            ScheduleBroadcast();
        }

        public void RefreshServerCatalog()
        {
            try
            {
                var env = P4Helper.GetP4Environment(_localIp + ":1666");
                _serverP4Exe = env.P4ExePath;
                _serverP4Port = !string.IsNullOrEmpty(_config.P4PortOverride) ? _config.P4PortOverride : env.P4Port;
                _serverP4User = !string.IsNullOrEmpty(_config.P4UserOverride) ? _config.P4UserOverride : env.P4User;
                _localIp = NetUtil.GetPrimaryLocalIp(_serverP4Port);

                string err;
                var allClients = P4Helper.ListAllServerWorkspaces(_serverP4Exe, _serverP4Port, _serverP4User, out err);

                // Collect live local status for this server PC using the active P4PORT/P4USER
                var localMine = P4Helper.FilterWorkspacesForHost(allClients, _localHost, _serverP4User);
                string selName, selSource;
                P4Helper.DetectSelectedWorkspace(localMine, env.P4ClientCli, out selName, out selSource);

                lock (_stateLock)
                {
                    var localNode = GetOrCreateNodeLocked(_localHost);
                    localNode.IsLocal = true;
                    localNode.Online = true;
                    localNode.Ip = _localIp;
                    localNode.OsUser = Environment.UserName;
                    localNode.P4Port = _serverP4Port;
                    localNode.P4User = _serverP4User;
                    localNode.P4ClientCli = env.P4ClientCli;
                    localNode.Workspaces = localMine;
                    localNode.SelectedWorkspace = selName;
                    localNode.SelectionSource = selSource;
                    localNode.ErrorMessage = err ?? "";
                    localNode.LastSeen = DateTime.Now.ToString("HH:mm:ss");

                    // Remove stale offline hosts that no longer exist on the active Perforce server
                    var activeHosts = new HashSet<string>(
                        allClients.Where(c => !string.IsNullOrWhiteSpace(c.Host)).Select(c => c.Host),
                        StringComparer.OrdinalIgnoreCase
                    );
                    var staleOffline = _nodes.Values
                        .Where(n => !n.IsLocal && !n.Online && !activeHosts.Contains(n.Hostname))
                        .Select(n => n.Hostname)
                        .ToList();
                    foreach (var sh in staleOffline) _nodes.Remove(sh);

                    // Group all Perforce clients by Host so offline studio PCs are visible immediately
                    var byHost = allClients
                        .Where(c => !string.IsNullOrWhiteSpace(c.Host))
                        .GroupBy(c => c.Host, StringComparer.OrdinalIgnoreCase);

                    foreach (var grp in byHost)
                    {
                        string host = grp.Key;
                        if (string.Equals(host, _localHost, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var node = GetOrCreateNodeLocked(host);
                        if (!node.Online)
                        {
                            var wsList = grp.OrderByDescending(w => w.AccessEpoch).ThenBy(w => w.Name).ToList();
                            node.Workspaces = wsList;
                            node.P4Port = _serverP4Port;
                            var latest = wsList.FirstOrDefault();
                            if (latest != null)
                            {
                                node.P4User = latest.Owner;
                                node.SelectedWorkspace = latest.Name;
                                node.SelectionSource = "Last Active";
                                foreach (var w in wsList)
                                {
                                    w.IsSelected = string.Equals(w.Name, latest.Name, StringComparison.OrdinalIgnoreCase);
                                    w.SelectionSource = w.IsSelected ? "Last Active" : "";
                                }
                            }
                        }
                    }
                }

                ScheduleBroadcast();
            }
            catch (Exception ex)
            {
                AppendLog(_localHost, "error", "Catalog refresh error: " + ex.Message);
            }
        }

        private void CatalogRefreshLoop()
        {
            while (_running)
            {
                for (int i = 0; i < 150 && _running; i++) Thread.Sleep(100);
                if (!_running) break;
                RefreshServerCatalog();
            }
        }

        private void DiscoveryLoop()
        {
            try
            {
                _discoveryUdp = new UdpClient(AppConstants.DefaultDiscoveryPort);
                _discoveryUdp.EnableBroadcast = true;
                while (_running)
                {
                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _discoveryUdp.Receive(ref remote);
                    string msg = Encoding.UTF8.GetString(data).Trim();
                    if (msg == AppConstants.DiscoveryProbe)
                    {
                        string reply = AppConstants.DiscoveryReplyPrefix + _localIp + "|" + _agentPort;
                        byte[] replyBytes = Encoding.UTF8.GetBytes(reply);
                        _discoveryUdp.Send(replyBytes, replyBytes.Length, remote);
                    }
                }
            }
            catch { }
        }

        private void AcceptAgentsLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _agentListener.AcceptTcpClient();
                    client.NoDelay = true;
                    ThreadPool.QueueUserWorkItem(_ => HandleAgentConnection(client));
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void HandleAgentConnection(TcpClient client)
        {
            string remoteIp = "";
            try
            {
                var ep = client.Client.RemoteEndPoint as IPEndPoint;
                if (ep != null) remoteIp = ep.Address.ToString();
            }
            catch { }

            AgentSession session = null;
            try
            {
                using (client)
                using (var stream = client.GetStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8, false, 8192))
                {
                    string line;
                    while (_running && (line = reader.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        WireMessage msg;
                        try { msg = JsonUtil.Deserialize<WireMessage>(line); }
                        catch { continue; }
                        if (msg == null) continue;

                        if (msg.Type == "hello" || msg.Type == "heartbeat")
                        {
                            if (msg.Status == null || string.IsNullOrWhiteSpace(msg.Status.Hostname))
                                continue;

                            string host = msg.Status.Hostname.Trim();
                            if (session == null)
                            {
                                session = new AgentSession
                                {
                                    Hostname = host,
                                    RemoteIp = remoteIp,
                                    Client = client,
                                    Stream = stream
                                };

                                lock (_stateLock)
                                {
                                    AgentSession prev;
                                    if (_sessions.TryGetValue(host, out prev) && prev != session)
                                    {
                                        try { prev.Client.Close(); } catch { }
                                    }
                                    _sessions[host] = session;
                                }

                                AppendLog(host, "success", string.Format("Client connected from {0} ({1} workspaces, selected: {2})",
                                    string.IsNullOrEmpty(remoteIp) ? msg.Status.LocalIp : remoteIp,
                                    msg.Status.WorkspaceCount,
                                    string.IsNullOrEmpty(msg.Status.SelectedWorkspace) ? "None" : msg.Status.SelectedWorkspace));
                            }

                            ApplyClientStatus(host, remoteIp, msg.Status);
                        }
                        else if (msg.Type == "log" && session != null)
                        {
                            AppendLog(session.Hostname, msg.Level, msg.Text, msg.Timestamp);
                        }
                        else if (msg.Type == "sync_result" && session != null)
                        {
                            if (msg.Status != null) ApplyClientStatus(session.Hostname, remoteIp, msg.Status);
                            AppendLog(session.Hostname, msg.Success ? "success" : "error",
                                string.Format("Sync result: {0}", msg.Text), msg.Timestamp);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (session != null)
                {
                    bool removedCurrent = false;
                    lock (_stateLock)
                    {
                        AgentSession current;
                        if (_sessions.TryGetValue(session.Hostname, out current) && current == session)
                        {
                            _sessions.Remove(session.Hostname);
                            removedCurrent = true;
                            NodeRecord node;
                            if (_nodes.TryGetValue(session.Hostname, out node) && !node.IsLocal)
                            {
                                node.Online = false;
                                node.SyncState = "idle";
                                node.ActiveWorkspace = "";
                            }
                        }
                    }
                    if (removedCurrent)
                    {
                        AppendLog(session.Hostname, "warn", "Client disconnected.");
                        ScheduleBroadcast();
                    }
                }
            }
        }

        private void ApplyClientStatus(string host, string remoteIp, ClientStatusPayload st)
        {
            lock (_stateLock)
            {
                var node = GetOrCreateNodeLocked(host);
                node.Online = true;
                node.Ip = !string.IsNullOrEmpty(remoteIp) && remoteIp != "127.0.0.1" ? remoteIp : st.LocalIp;
                node.OsUser = st.OsUser;
                node.P4Port = st.P4Port;
                node.P4User = st.P4User;
                node.P4ClientCli = st.P4ClientCli;
                node.Workspaces = st.Workspaces ?? new List<WorkspaceInfo>();
                node.SelectedWorkspace = st.SelectedWorkspace ?? "";
                node.SelectionSource = st.SelectionSource ?? "";
                node.SyncState = string.IsNullOrEmpty(st.SyncState) ? "idle" : st.SyncState;
                node.ActiveWorkspace = st.ActiveWorkspace ?? "";
                if (!string.IsNullOrEmpty(st.LastSyncSummary)) node.LastSyncSummary = st.LastSyncSummary;
                if (!string.IsNullOrEmpty(st.LastSyncTime)) node.LastSyncTime = st.LastSyncTime;
                node.LastFilesUpdated = st.LastFilesUpdated;
                node.StartupEnabled = st.StartupEnabled;
                node.ErrorMessage = st.ErrorMessage;
                node.LastSeen = DateTime.Now.ToString("HH:mm:ss");
            }
            ScheduleBroadcast();
        }

        public void ExecuteAction(string action, List<string> targets, string workspace)
        {
            string act = (action ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(act)) return;

            if (act == "refresh")
            {
                ThreadPool.QueueUserWorkItem(_ => RefreshServerCatalog());
            }

            List<string> resolvedTargets = new List<string>();
            lock (_stateLock)
            {
                if (targets == null || targets.Count == 0 || targets.Any(t => t == "__ALL_ONLINE__"))
                {
                    resolvedTargets = _nodes.Values.Where(n => n.Online).Select(n => n.Hostname).ToList();
                }
                else
                {
                    foreach (var t in targets)
                    {
                        NodeRecord n;
                        if (_nodes.TryGetValue(t, out n) && n.Online)
                            resolvedTargets.Add(n.Hostname);
                    }
                }
            }

            string reqId = Guid.NewGuid().ToString("N").Substring(0, 8);
            foreach (string host in resolvedTargets)
            {
                AgentSession remoteSession = null;
                bool isLocal = string.Equals(host, _localHost, StringComparison.OrdinalIgnoreCase);

                lock (_stateLock)
                {
                    _sessions.TryGetValue(host, out remoteSession);
                }

                if (remoteSession != null)
                {
                    var cmdMsg = new WireMessage
                    {
                        Type = "command",
                        RequestId = reqId,
                        Command = act,
                        Workspace = workspace ?? "__SELECTED__",
                        P4Port = _serverP4Port,
                        Timestamp = DateTime.Now.ToString("HH:mm:ss")
                    };
                    if (!NetUtil.SendLine(remoteSession.Stream, remoteSession.SendLock, cmdMsg))
                    {
                        AppendLog(host, "error", "Failed to send command to client (connection lost).");
                    }
                }
                else if (isLocal)
                {
                    HandleLocalServerCommand(act, workspace ?? "__SELECTED__");
                }
            }
        }

        private void CancelLocalSync()
        {
            _localCancel = true;
            var p = _localActiveProc;
            if (p != null)
            {
                try
                {
                    if (!p.HasExited)
                    {
                        p.Kill();
                        AppendLog(_localHost, "warn", "Local sync cancelled.");
                    }
                }
                catch { }
            }
        }

        private void HandleLocalServerCommand(string cmd, string requestedWorkspace)
        {
            if (cmd == "cancel")
            {
                CancelLocalSync();
                return;
            }
            if (cmd == "refresh")
            {
                ThreadPool.QueueUserWorkItem(_ => RefreshServerCatalog());
                return;
            }
            if (cmd == "set_client")
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string msg;
                    bool ok = P4Helper.SetP4ClientCli(string.IsNullOrEmpty(_serverP4Exe) ? P4Helper.FindP4Exe() : _serverP4Exe, requestedWorkspace, out msg);
                    AppendLog(_localHost, ok ? "success" : "error", msg);
                    RefreshServerCatalog();
                });
                return;
            }

            bool previewOnly = cmd == "preview";
            bool forceSync = cmd == "force_sync";
            bool allWs = cmd == "sync_all" || string.Equals(requestedWorkspace, "__ALL__", StringComparison.OrdinalIgnoreCase);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                lock (_localSyncLock)
                {
                    if (_localSyncing)
                    {
                        AppendLog(_localHost, "warn", "A sync is already running on this server PC.");
                        return;
                    }
                    _localSyncing = true;
                    _localCancel = false;
                }

                try
                {
                    var env = P4Helper.GetP4Environment(_localIp + ":1666");
                    string activePort = !string.IsNullOrEmpty(_config.P4PortOverride) ? _config.P4PortOverride : env.P4Port;
                    string activeUser = !string.IsNullOrEmpty(_config.P4UserOverride) ? _config.P4UserOverride : env.P4User;
                    string listErr;
                    var allWsList = P4Helper.ListAllServerWorkspaces(env.P4ExePath, activePort, activeUser, out listErr);
                    var myWorkspaces = P4Helper.FilterWorkspacesForHost(allWsList, _localHost, activeUser);
                    string selWsName, selWsSource;
                    P4Helper.DetectSelectedWorkspace(myWorkspaces, env.P4ClientCli, out selWsName, out selWsSource);

                    var targets = new List<WorkspaceInfo>();
                    if (allWs)
                    {
                        targets.AddRange(myWorkspaces);
                    }
                    else
                    {
                        string wsName = string.IsNullOrWhiteSpace(requestedWorkspace) || requestedWorkspace == "__SELECTED__"
                            ? selWsName
                            : requestedWorkspace;
                        var match = myWorkspaces.FirstOrDefault(w => string.Equals(w.Name, wsName, StringComparison.OrdinalIgnoreCase));
                        if (match != null) targets.Add(match);
                    }

                    if (targets.Count == 0)
                    {
                        UpdateLocalSyncState("error", "", "No matching workspace found on " + _localHost, 0);
                        AppendLog(_localHost, "error", "No matching workspace found on " + _localHost);
                        return;
                    }

                    int totalFiles = 0;
                    bool allOk = true;
                    var summaries = new List<string>();

                    foreach (var ws in targets)
                    {
                        if (_localCancel) break;
                        UpdateLocalSyncState(previewOnly ? "previewing" : "syncing", ws.Name, null, totalFiles);
                        AppendLog(_localHost, "info", string.Format("Starting {0} on '{1}' (Root: {2})...",
                            previewOnly ? "Preview (-n)" : (forceSync ? "Force Sync (-f)" : "Get Latest"),
                            ws.Name, ws.Root ?? ""));

                        var res = P4Helper.RunSync(
                            env.P4ExePath,
                            activePort,
                            !string.IsNullOrEmpty(ws.Owner) ? ws.Owner : activeUser,
                            ws.Name,
                            previewOnly,
                            forceSync,
                            (lvl, txt) => AppendLog(_localHost, lvl, txt),
                            proc => _localActiveProc = proc,
                            () => _localCancel
                        );
                        _localActiveProc = null;

                        totalFiles += res.FilesUpdated;
                        if (!res.Success) allOk = false;
                        summaries.Add(ws.Name + ": " + res.Summary);
                    }

                    string summary = string.Join(" | ", summaries);
                    string finalState = _localCancel ? "cancelled" : (allOk ? "done" : "error");
                    UpdateLocalSyncState(finalState, "", summary, totalFiles);
                    AppendLog(_localHost, allOk && !_localCancel ? "success" : "error", "Completed: " + summary);
                }
                finally
                {
                    _localActiveProc = null;
                    _localSyncing = false;
                    RefreshServerCatalog();
                }
            });
        }

        private void UpdateLocalSyncState(string state, string activeWs, string summary, int files)
        {
            lock (_stateLock)
            {
                var n = GetOrCreateNodeLocked(_localHost);
                n.SyncState = state;
                n.ActiveWorkspace = activeWs ?? "";
                if (summary != null)
                {
                    n.LastSyncSummary = summary;
                    n.LastSyncTime = DateTime.Now.ToString("HH:mm:ss");
                    n.LastFilesUpdated = files;
                }
            }
            ScheduleBroadcast();
        }

        public string BuildStateJson()
        {
            lock (_stateLock)
            {
                var ordered = _nodes.Values
                    .OrderByDescending(n => n.IsLocal)
                    .ThenByDescending(n => n.Online)
                    .ThenBy(n => n.Hostname)
                    .Select(n => new NodeView
                    {
                        hostname = n.Hostname,
                        ip = n.Ip ?? "",
                        online = n.Online,
                        isLocal = n.IsLocal,
                        osUser = n.OsUser ?? "",
                        p4User = n.P4User ?? "",
                        p4Port = n.P4Port ?? _serverP4Port,
                        p4ClientCli = n.P4ClientCli ?? "",
                        workspaceCount = n.Workspaces.Count,
                        workspaces = n.Workspaces.Select(w => new WorkspaceView
                        {
                            name = w.Name,
                            owner = w.Owner ?? "",
                            root = w.Root ?? "",
                            stream = w.Stream ?? "",
                            accessTimeText = w.AccessTimeText ?? "",
                            isSelected = w.IsSelected,
                            selectionSource = w.SelectionSource ?? ""
                        }).ToList(),
                        selectedWorkspace = n.SelectedWorkspace ?? "",
                        selectionSource = n.SelectionSource ?? "",
                        syncState = n.SyncState ?? "idle",
                        activeWorkspace = n.ActiveWorkspace ?? "",
                        lastSyncSummary = n.LastSyncSummary ?? "",
                        lastSyncTime = n.LastSyncTime ?? "",
                        lastFilesUpdated = n.LastFilesUpdated,
                        lastSeen = n.LastSeen ?? "",
                        startupEnabled = n.StartupEnabled,
                        errorMessage = n.ErrorMessage ?? "",
                        logs = n.Logs.ToList()
                    }).ToList();

                var payload = new
                {
                    server = new
                    {
                        hostname = _localHost,
                        localIp = _localIp,
                        agentPort = _agentPort,
                        webPort = _webPort,
                        p4Port = _serverP4Port,
                        p4User = _serverP4User,
                        p4PortOverride = _config.P4PortOverride ?? "",
                        p4UserOverride = _config.P4UserOverride ?? "",
                        totalPcs = ordered.Count,
                        onlinePcs = ordered.Count(x => x.online),
                        totalWorkspaces = ordered.Sum(x => x.workspaceCount),
                        syncingPcs = ordered.Count(x => x.syncState == "syncing" || x.syncState == "previewing"),
                        version = AppConstants.AppVersion
                    },
                    nodes = ordered,
                    globalLogs = _globalLogs.ToList()
                };

                return JsonUtil.Serialize(payload);
            }
        }

        private void ScheduleBroadcast()
        {
            if (OnStateChanged != null)
            {
                try { OnStateChanged(); } catch { }
            }

            // Throttle rapid log bursts to max ~6 updates/sec
            if (Interlocked.Exchange(ref _broadcastPending, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                long elapsedMs = (DateTime.UtcNow.Ticks - Interlocked.Read(ref _lastBroadcastTicks)) / TimeSpan.TicksPerMillisecond;
                if (elapsedMs < 160) Thread.Sleep((int)(160 - elapsedMs));

                Interlocked.Exchange(ref _broadcastPending, 0);
                Interlocked.Exchange(ref _lastBroadcastTicks, DateTime.UtcNow.Ticks);
                BroadcastSseState();
            });
        }

        private void BroadcastSseState()
        {
            List<SseClient> targets;
            lock (_sseLock)
            {
                if (_sseClients.Count == 0) return;
                targets = _sseClients.ToList();
            }

            string frame = "data: " + BuildStateJson() + "\n\n";
            byte[] bytes = Encoding.UTF8.GetBytes(frame);

            var dead = new List<SseClient>();
            foreach (var c in targets)
            {
                if (!c.Alive) { dead.Add(c); continue; }
                try
                {
                    lock (c.WriteLock)
                    {
                        c.Stream.Write(bytes, 0, bytes.Length);
                        c.Stream.Flush();
                    }
                }
                catch
                {
                    c.Alive = false;
                    dead.Add(c);
                }
            }

            if (dead.Count > 0)
            {
                lock (_sseLock)
                {
                    foreach (var d in dead)
                    {
                        _sseClients.Remove(d);
                        try { d.Tcp.Close(); } catch { }
                    }
                }
            }
        }

        private void SseKeepaliveLoop()
        {
            byte[] ping = Encoding.UTF8.GetBytes(": keepalive\n\n");
            while (_running)
            {
                for (int i = 0; i < 150 && _running; i++) Thread.Sleep(100);
                if (!_running) break;

                List<SseClient> targets;
                lock (_sseLock) targets = _sseClients.ToList();

                foreach (var c in targets)
                {
                    if (!c.Alive) continue;
                    try
                    {
                        lock (c.WriteLock)
                        {
                            c.Stream.Write(ping, 0, ping.Length);
                            c.Stream.Flush();
                        }
                    }
                    catch
                    {
                        c.Alive = false;
                        lock (_sseLock) { _sseClients.Remove(c); }
                        try { c.Tcp.Close(); } catch { }
                    }
                }
            }
        }

        // ==================== Embedded Lightweight HTTP/1.1 Server ====================
        private void AcceptWebLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient tcp = _webListener.AcceptTcpClient();
                    tcp.NoDelay = true;
                    ThreadPool.QueueUserWorkItem(_ => HandleHttpClient(tcp));
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(200);
                }
            }
        }

        private void HandleHttpClient(TcpClient tcp)
        {
            bool keepOpenForSse = false;
            try
            {
                tcp.ReceiveTimeout = 8000;
                var stream = tcp.GetStream();

                string reqLine;
                Dictionary<string, string> headers;
                byte[] bodyBytes;
                if (!ReadHttpRequest(stream, out reqLine, out headers, out bodyBytes))
                    return;

                string[] parts = reqLine.Split(' ');
                if (parts.Length < 2) return;
                string method = parts[0].ToUpperInvariant();
                string rawPath = parts[1];
                int qIdx = rawPath.IndexOf('?');
                string path = qIdx >= 0 ? rawPath.Substring(0, qIdx) : rawPath;

                if (method == "GET" && path == "/api/events")
                {
                    tcp.ReceiveTimeout = 0;
                    string sseHeaders =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: text/event-stream; charset=utf-8\r\n" +
                        "Cache-Control: no-cache\r\n" +
                        "Connection: keep-alive\r\n" +
                        "X-Accel-Buffering: no\r\n\r\n";
                    byte[] hdrBytes = Encoding.ASCII.GetBytes(sseHeaders);
                    stream.Write(hdrBytes, 0, hdrBytes.Length);

                    byte[] initFrame = Encoding.UTF8.GetBytes("data: " + BuildStateJson() + "\n\n");
                    stream.Write(initFrame, 0, initFrame.Length);
                    stream.Flush();

                    var sse = new SseClient { Tcp = tcp, Stream = stream };
                    lock (_sseLock) _sseClients.Add(sse);
                    keepOpenForSse = true;
                    return;
                }

                if (method == "GET" && (path == "/" || path == "/index.html"))
                {
                    WriteHttpResponse(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(DashboardHtml.GetMainDashboardHtml()));
                    return;
                }

                if (method == "GET" && path == "/setup")
                {
                    string html = DashboardHtml.GetSetupPageHtml(_localIp, _agentPort, _webPort);
                    WriteHttpResponse(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
                    return;
                }

                if (method == "GET" && path == "/api/state")
                {
                    WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(BuildStateJson()));
                    return;
                }

                if (method == "POST" && path == "/api/action")
                {
                    string json = Encoding.UTF8.GetString(bodyBytes);
                    var req = JsonUtil.Deserialize<ActionRequest>(json);
                    if (req != null) ExecuteAction(req.action, req.targets, req.workspace);
                    WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                    return;
                }

                if (method == "POST" && path == "/api/config")
                {
                    string json = Encoding.UTF8.GetString(bodyBytes);
                    var req = JsonUtil.Deserialize<ConfigUpdateRequest>(json);
                    if (req != null) UpdateP4Overrides(req.p4PortOverride, req.p4UserOverride);
                    WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                    return;
                }

                if (method == "POST" && path == "/api/clear-logs")
                {
                    lock (_stateLock)
                    {
                        _globalLogs.Clear();
                        foreach (var n in _nodes.Values) n.Logs.Clear();
                    }
                    ScheduleBroadcast();
                    WriteHttpResponse(stream, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                    return;
                }

                if (method == "GET" && path == "/download/P4SyncClient.exe")
                {
                    string clientExePath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "P4SyncClient.exe");
                    if (File.Exists(clientExePath))
                    {
                        byte[] exeBytes = File.ReadAllBytes(clientExePath);
                        WriteHttpResponse(stream, "200 OK", "application/octet-stream", exeBytes, "attachment; filename=\"P4SyncClient.exe\"");
                    }
                    else
                    {
                        WriteHttpResponse(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("P4SyncClient.exe not found next to P4SyncServer.exe"));
                    }
                    return;
                }

                if (method == "GET" && path == "/download/Install-P4SyncClient.bat")
                {
                    string bat = BuildDynamicBatInstaller();
                    WriteHttpResponse(stream, "200 OK", "application/octet-stream", Encoding.ASCII.GetBytes(bat), "attachment; filename=\"Install-P4SyncClient.bat\"");
                    return;
                }

                if (method == "GET" && path == "/install.ps1")
                {
                    string ps1 = BuildDynamicPsInstaller();
                    WriteHttpResponse(stream, "200 OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ps1));
                    return;
                }

                WriteHttpResponse(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not found"));
            }
            catch { }
            finally
            {
                if (!keepOpenForSse)
                {
                    try { tcp.Close(); } catch { }
                }
            }
        }

        private string BuildDynamicBatInstaller()
        {
            string url = string.Format("http://{0}:{1}/download/P4SyncClient.exe", _localIp, _webPort);
            return
                "@echo off\r\n" +
                "echo Installing P4 Sync Background Client (hidden system tray + Windows Startup)...\r\n" +
                "set \"TMPEXE=%TEMP%\\P4SyncClient_setup.exe\"\r\n" +
                "powershell -NoProfile -ExecutionPolicy Bypass -Command \"Invoke-WebRequest -UseBasicParsing -Uri '" + url + "' -OutFile '%TMPEXE%'\"\r\n" +
                "if not exist \"%TMPEXE%\" (\r\n" +
                "  echo ERROR: Could not download P4SyncClient.exe from " + url + "\r\n" +
                "  pause\r\n" +
                "  exit /b 1\r\n" +
                ")\r\n" +
                "\"%TMPEXE%\" --install --server " + _localIp + " --port " + _agentPort + " --silent\r\n" +
                "echo.\r\n" +
                "echo Done! P4 Sync Client is now running hidden in your System Tray and enabled on Windows Startup.\r\n" +
                "timeout /t 3 >nul\r\n";
        }

        private string BuildDynamicPsInstaller()
        {
            string url = string.Format("http://{0}:{1}/download/P4SyncClient.exe", _localIp, _webPort);
            return
                "$ErrorActionPreference = 'Stop'\r\n" +
                "$tmp = Join-Path $env:TEMP 'P4SyncClient_setup.exe'\r\n" +
                "Write-Host 'Downloading P4SyncClient.exe from " + _localIp + "...' -ForegroundColor Cyan\r\n" +
                "Invoke-WebRequest -UseBasicParsing -Uri '" + url + "' -OutFile $tmp\r\n" +
                "Start-Process -FilePath $tmp -ArgumentList '--install','--server','" + _localIp + "','--port','" + _agentPort + "','--silent' -Wait\r\n" +
                "Write-Host 'Installed! P4 Sync Client is running hidden in your System Tray and registered for Windows Startup.' -ForegroundColor Green\r\n";
        }

        private static bool ReadHttpRequest(NetworkStream stream, out string reqLine, out Dictionary<string, string> headers, out byte[] body)
        {
            reqLine = null;
            headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            body = new byte[0];

            var ms = new MemoryStream();
            byte[] buf = new byte[4096];
            int headerEnd = -1;

            while (headerEnd < 0 && ms.Length < 65536)
            {
                int n = stream.Read(buf, 0, buf.Length);
                if (n <= 0) return false;
                ms.Write(buf, 0, n);
                byte[] arr = ms.ToArray();
                headerEnd = FindHeaderEnd(arr);
            }
            if (headerEnd < 0) return false;

            byte[] all = ms.ToArray();
            string headerText = Encoding.ASCII.GetString(all, 0, headerEnd);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return false;
            reqLine = lines[0];

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                {
                    string k = lines[i].Substring(0, colon).Trim();
                    string v = lines[i].Substring(colon + 1).Trim();
                    headers[k] = v;
                }
            }

            int bodyStart = headerEnd + 4;
            int contentLen = 0;
            string clVal;
            if (headers.TryGetValue("Content-Length", out clVal)) int.TryParse(clVal, out contentLen);
            if (contentLen > 1024 * 1024) contentLen = 1024 * 1024;

            if (contentLen > 0)
            {
                var bodyMs = new MemoryStream();
                int already = all.Length - bodyStart;
                if (already > 0) bodyMs.Write(all, bodyStart, Math.Min(already, contentLen));
                while (bodyMs.Length < contentLen)
                {
                    int toRead = (int)Math.Min(buf.Length, contentLen - bodyMs.Length);
                    int n = stream.Read(buf, 0, toRead);
                    if (n <= 0) break;
                    bodyMs.Write(buf, 0, n);
                }
                body = bodyMs.ToArray();
            }

            return true;
        }

        private static int FindHeaderEnd(byte[] arr)
        {
            for (int i = 0; i <= arr.Length - 4; i++)
            {
                if (arr[i] == 13 && arr[i + 1] == 10 && arr[i + 2] == 13 && arr[i + 3] == 10)
                    return i;
            }
            return -1;
        }

        private static void WriteHttpResponse(NetworkStream stream, string status, string contentType, byte[] body, string contentDisposition = null)
        {
            var sb = new StringBuilder();
            sb.AppendFormat("HTTP/1.1 {0}\r\n", status);
            sb.AppendFormat("Content-Type: {0}\r\n", contentType);
            sb.AppendFormat("Content-Length: {0}\r\n", body.Length);
            if (!string.IsNullOrEmpty(contentDisposition))
                sb.AppendFormat("Content-Disposition: {0}\r\n", contentDisposition);
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Connection: close\r\n\r\n");

            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(hdr, 0, hdr.Length);
            if (body.Length > 0) stream.Write(body, 0, body.Length);
            stream.Flush();
        }
    }

    internal static class ServerIconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateServerIcon(Color accentColor)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                using (var br = new LinearGradientBrush(new Rectangle(1, 1, 30, 30), Color.FromArgb(99, 102, 241), Color.FromArgb(14, 165, 233), 45f))
                using (var path = CreateRoundRect(1, 1, 29, 29, 8))
                {
                    g.FillPath(br, path);
                }

                using (var font = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point))
                using (var textBrush = new SolidBrush(Color.White))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("P4S", font, textBrush, new RectangleF(0, 1, 32, 28), sf);
                }

                using (var dotBorder = new SolidBrush(Color.FromArgb(15, 23, 42)))
                    g.FillEllipse(dotBorder, 20, 20, 11, 11);
                using (var dotBrush = new SolidBrush(accentColor))
                    g.FillEllipse(dotBrush, 22, 22, 7, 7);

                IntPtr hIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(hIcon).Clone(); }
                finally { DestroyIcon(hIcon); }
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

    internal class ServerTrayContext : ApplicationContext
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        private readonly SyncHubServer _server;
        private readonly NotifyIcon _tray;
        private readonly Form _marshalForm;
        private readonly ToolStripMenuItem _miStatus;
        private readonly ToolStripMenuItem _miStartup;
        private Icon _currentIcon;

        public ServerTrayContext(SyncHubServer server, bool openDashboardNow)
        {
            _server = server;
            _marshalForm = new Form { ShowInTaskbar = false, WindowState = FormWindowState.Minimized, Visible = false };
            IntPtr _ = _marshalForm.Handle;

            var menu = new ContextMenuStrip();
            _miStatus = new ToolStripMenuItem("P4 Sync Server — Starting...") { Enabled = false };
            var miOpen = new ToolStripMenuItem("Open Control Dashboard", null, (s, e) => OpenDashboard(_server.WebPort)) { Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            var miSyncAll = new ToolStripMenuItem("Get Latest — ALL Online PCs", null, (s, e) => _server.ExecuteAction("sync", new List<string> { "__ALL_ONLINE__" }, "__SELECTED__"));
            var miPrevAll = new ToolStripMenuItem("Preview All Online PCs (-n)", null, (s, e) => _server.ExecuteAction("preview", new List<string> { "__ALL_ONLINE__" }, "__SELECTED__"));
            var miRefresh = new ToolStripMenuItem("Refresh All Workspaces", null, (s, e) => _server.ExecuteAction("refresh", new List<string> { "__ALL_ONLINE__" }, ""));
            var miCopyUrl = new ToolStripMenuItem("Copy Client Setup URL", null, (s, e) =>
            {
                string url = string.Format("http://{0}:{1}/setup", _server.LocalIp, _server.WebPort);
                try { Clipboard.SetText(url); } catch { }
                _tray.ShowBalloonTip(2500, "Client Setup URL Copied", url, ToolTipIcon.Info);
            });
            _miStartup = new ToolStripMenuItem("Start Server with Windows", null, (s, e) => ToggleServerStartup())
            {
                Checked = IsServerStartupEnabled()
            };
            var miExit = new ToolStripMenuItem("Exit Server", null, (s, e) => ExitServer());

            menu.Items.Add(_miStatus);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miOpen);
            menu.Items.Add(miSyncAll);
            menu.Items.Add(miPrevAll);
            menu.Items.Add(miRefresh);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miCopyUrl);
            menu.Items.Add(_miStartup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);

            _currentIcon = ServerIconFactory.CreateServerIcon(Color.FromArgb(52, 211, 153));
            _tray = new NotifyIcon
            {
                Icon = _currentIcon,
                Visible = true,
                ContextMenuStrip = menu,
                Text = "P4 Sync Server — Running"
            };
            _tray.DoubleClick += (s, e) => OpenDashboard(_server.WebPort);

            _server.OnStateChanged += () =>
            {
                try { _marshalForm.BeginInvoke(new Action(UpdateTraySummary)); } catch { }
            };

            _server.Start();
            UpdateTraySummary();

            if (openDashboardNow)
            {
                OpenDashboard(_server.WebPort);
            }
        }

        private void UpdateTraySummary()
        {
            int online, total, ws, syncing;
            _server.GetCounts(out online, out total, out ws, out syncing);
            _miStatus.Text = string.Format("P4 Sync Server — {0}/{1} PCs Online ({2} ws)", online, total, ws);
            string tip = string.Format("P4 Sync Server | {0}/{1} PCs | {2} ws{3}",
                online, total, ws, syncing > 0 ? " | Syncing" : "");
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;
        }

        private static bool IsServerStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object v = key.GetValue(AppConstants.ServerStartupRegistryName);
                    return v != null && !string.IsNullOrWhiteSpace(v.ToString());
                }
            }
            catch { return false; }
        }

        private void ToggleServerStartup()
        {
            bool next = !_miStartup.Checked;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (next)
                        key.SetValue(AppConstants.ServerStartupRegistryName, "\"" + Application.ExecutablePath + "\" --no-browser");
                    else if (key.GetValue(AppConstants.ServerStartupRegistryName) != null)
                        key.DeleteValue(AppConstants.ServerStartupRegistryName, false);
                }
                _miStartup.Checked = next;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not update Windows Startup: " + ex.Message, "P4 Sync Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public static void OpenDashboard(int webPort)
        {
            string url = string.Format("http://127.0.0.1:{0}", webPort);
            string[] appBrowsers = new string[]
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
            };

            foreach (string browser in appBrowsers)
            {
                if (File.Exists(browser))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = browser,
                            Arguments = "--app=" + url + " --window-size=1280,820",
                            UseShellExecute = false
                        });
                        return;
                    }
                    catch { }
                }
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch { }
        }

        private void ExitServer()
        {
            _server.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            if (_currentIcon != null) { try { _currentIcon.Dispose(); } catch { } }
            ExitThread();
        }
    }

    internal static class ServerProgram
    {
        private static ServerConfig LoadServerConfig(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var cfg = JsonUtil.Deserialize<ServerConfig>(File.ReadAllText(path, Encoding.UTF8));
                    if (cfg != null) return cfg;
                }
            }
            catch { }
            return new ServerConfig();
        }

        private static void UninstallServer(bool silent)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key != null && key.GetValue(AppConstants.ServerStartupRegistryName) != null)
                        key.DeleteValue(AppConstants.ServerStartupRegistryName, false);
                }
            }
            catch { }
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\P4SyncServer", false);
            }
            catch { }
            try
            {
                string desktopShortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "P4 Sync Server.lnk");
                if (File.Exists(desktopShortcut)) File.Delete(desktopShortcut);
                string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "P4 Sync Manager");
                if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);
            }
            catch { }
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (var p in Process.GetProcessesByName("P4SyncServer"))
                {
                    if (p.Id == myPid) continue;
                    try { p.Kill(); p.WaitForExit(2000); } catch { }
                }
            }
            catch { }
            try
            {
                string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "P4SyncManager", "Server");
                if (Directory.Exists(installDir))
                {
                    string cmd = string.Format("/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"{0}\"", installDir);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = cmd,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
            }
            catch { }
            if (!silent)
                MessageBox.Show("P4 Sync Server has been uninstalled.", "P4 Sync Server", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string configPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "server_config.json");
            var cfg = LoadServerConfig(configPath);

            bool noBrowser = false;
            bool flagUninstall = false;
            bool flagSilent = false;
            string instanceId = "";

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--no-browser") noBrowser = true;
                else if (a == "--uninstall") flagUninstall = true;
                else if (a == "--silent") flagSilent = true;
                else if (a == "--agent-port" && i + 1 < args.Length) { int p; if (int.TryParse(args[++i], out p)) cfg.AgentPort = p; }
                else if (a == "--web-port" && i + 1 < args.Length) { int p; if (int.TryParse(args[++i], out p)) cfg.WebPort = p; }
                else if (a == "--p4port" && i + 1 < args.Length) cfg.P4PortOverride = args[++i];
                else if (a == "--p4user" && i + 1 < args.Length) cfg.P4UserOverride = args[++i];
                else if (a == "--instance-id" && i + 1 < args.Length) instanceId = args[++i];
            }

            if (flagUninstall)
            {
                UninstallServer(flagSilent);
                return;
            }

            if (cfg.AgentPort <= 0) cfg.AgentPort = AppConstants.DefaultAgentPort;
            if (cfg.WebPort <= 0) cfg.WebPort = AppConstants.DefaultWebPort;

            string mutexName = string.IsNullOrEmpty(instanceId)
                ? "Local\\P4SyncServer_SingleInstance_V1"
                : "Local\\P4SyncServer_" + instanceId;

            bool createdNew;
            using (var mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!noBrowser) ServerTrayContext.OpenDashboard(cfg.WebPort);
                    return;
                }

                try
                {
                    var hub = new SyncHubServer(cfg, configPath);
                    Application.Run(new ServerTrayContext(hub, !noBrowser));
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to start P4 Sync Server:\n\n" + ex.Message, "P4 Sync Server", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
