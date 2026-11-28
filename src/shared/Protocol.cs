using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace P4SyncManager
{
    public static class AppConstants
    {
        public const int DefaultAgentPort = 17666;
        public const int DefaultWebPort = 17667;
        public const int DefaultDiscoveryPort = 17668;
        public const string AutoServerHost = "auto";
        public const string DiscoveryProbe = "P4SYNC_DISCOVER_V1";
        public const string DiscoveryReplyPrefix = "P4SYNC_SERVER_V1|";
        public const string StartupRegistryName = "P4SyncClient";
        public const string ServerStartupRegistryName = "P4SyncServer";
        public const string AppVersion = "1.0.0";
    }

    public class ServerConfig
    {
        public int AgentPort { get; set; }
        public int WebPort { get; set; }
        public string P4PortOverride { get; set; }
        public string P4UserOverride { get; set; }

        public ServerConfig()
        {
            AgentPort = AppConstants.DefaultAgentPort;
            WebPort = AppConstants.DefaultWebPort;
            P4PortOverride = "";
            P4UserOverride = "";
        }
    }

    public class WorkspaceInfo
    {
        public string Name { get; set; }
        public string Owner { get; set; }
        public string Host { get; set; }
        public string Root { get; set; }
        public string Stream { get; set; }
        public long AccessEpoch { get; set; }
        public long UpdateEpoch { get; set; }
        public string AccessTimeText { get; set; }
        public bool IsSelected { get; set; }
        public string SelectionSource { get; set; }
    }

    public class ClientStatusPayload
    {
        public string Hostname { get; set; }
        public string LocalIp { get; set; }
        public string OsUser { get; set; }
        public string P4Port { get; set; }
        public string P4User { get; set; }
        public string P4ClientCli { get; set; }
        public string P4ExePath { get; set; }
        public string SelectedWorkspace { get; set; }
        public string SelectionSource { get; set; }
        public int WorkspaceCount { get; set; }
        public List<WorkspaceInfo> Workspaces { get; set; }
        public string SyncState { get; set; }        // idle | syncing | previewing | done | error | cancelled
        public string ActiveWorkspace { get; set; }
        public string LastSyncSummary { get; set; }
        public string LastSyncTime { get; set; }
        public int LastFilesUpdated { get; set; }
        public string AgentVersion { get; set; }
        public bool StartupEnabled { get; set; }
        public bool IsLocalServer { get; set; }
        public string ErrorMessage { get; set; }

        public ClientStatusPayload()
        {
            Workspaces = new List<WorkspaceInfo>();
            SyncState = "idle";
            AgentVersion = AppConstants.AppVersion;
        }
    }

    public class WireMessage
    {
        public string Type { get; set; }             // hello, heartbeat, command, log, sync_result, ack
        public string RequestId { get; set; }
        public string Command { get; set; }          // sync, preview, force_sync, sync_all, cancel, refresh, set_client
        public string Workspace { get; set; }        // workspace name or "__SELECTED__" or "__ALL__"
        public string P4User { get; set; }
        public string P4Port { get; set; }
        public string Level { get; set; }            // info, warn, error, success
        public string Text { get; set; }
        public string Timestamp { get; set; }
        public bool Success { get; set; }
        public int FilesUpdated { get; set; }
        public double ElapsedSeconds { get; set; }
        public ClientStatusPayload Status { get; set; }
    }

    public static class JsonUtil
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = 16 * 1024 * 1024;
            return js;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static T Deserialize<T>(string json)
        {
            return CreateSerializer().Deserialize<T>(json);
        }
    }

    public static class InputValidator
    {
        private static readonly Regex SafeIdentifier = new Regex(@"^[A-Za-z0-9_.\-@:]+$", RegexOptions.Compiled);

        public static bool IsSafeIdentifier(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            if (value.Length > 128) return false;
            if (value.StartsWith("-")) return false;
            return SafeIdentifier.IsMatch(value);
        }
    }

    public static class NetUtil
    {
        public static string ExtractHostFromP4Port(string p4Port)
        {
            if (string.IsNullOrWhiteSpace(p4Port)) return null;
            string s = p4Port.Trim();
            // Strip transport prefixes like ssl:, tcp:, tcp4:, tcp6:
            string[] parts = s.Split(':');
            if (parts.Length == 1) return parts[0];
            if (parts.Length == 2) return parts[0];
            if (parts.Length >= 3) return parts[1];
            return null;
        }

        public static string GetPrimaryLocalIp(string p4PortHint = null)
        {
            string hintHost = ExtractHostFromP4Port(p4PortHint);

            // 1. If P4PORT points to one of this machine's own IPv4 addresses, prefer that exact NIC!
            if (!string.IsNullOrWhiteSpace(hintHost))
            {
                try
                {
                    foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) continue;
                        foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                                string.Equals(ua.Address.ToString(), hintHost, StringComparison.OrdinalIgnoreCase))
                            {
                                return ua.Address.ToString();
                            }
                        }
                    }

                    // Otherwise pick the local NIC routed toward the Perforce server
                    using (var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
                    {
                        sock.Connect(hintHost, 1666);
                        var ep = sock.LocalEndPoint as IPEndPoint;
                        if (ep != null && !IPAddress.IsLoopback(ep.Address))
                            return ep.Address.ToString();
                    }
                }
                catch { }
            }

            // 2. Prefer active physical Ethernet/Wi-Fi IPv4 interface with a default gateway (works on offline LANs too)
            try
            {
                string fallbackLanIp = null;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    string desc = ((ni.Description ?? "") + " " + (ni.Name ?? "")).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") ||
                        desc.Contains("hyper-v") || desc.Contains("wsl") || desc.Contains("loopback") ||
                        desc.Contains("tailscale") || desc.Contains("zerotier") || desc.Contains("wireguard"))
                        continue;

                    var props = ni.GetIPProperties();
                    bool hasGateway = props.GatewayAddresses != null && props.GatewayAddresses.Count > 0;
                    foreach (var ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue; // skip APIPA
                        if (hasGateway) return ip;
                        if (fallbackLanIp == null) fallbackLanIp = ip;
                    }
                }
                if (fallbackLanIp != null) return fallbackLanIp;
            }
            catch { }

            // 3. UDP route-table probe fallback (no packet sent)
            try
            {
                using (var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0))
                {
                    sock.Connect("8.8.8.8", 53);
                    var ep = sock.LocalEndPoint as IPEndPoint;
                    if (ep != null && !IPAddress.IsLoopback(ep.Address))
                        return ep.Address.ToString();
                }
            }
            catch { }

            // 4. DNS hostname lookup fallback
            try
            {
                string host = Dns.GetHostName();
                foreach (var ip in Dns.GetHostAddresses(host))
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                        return ip.ToString();
                }
            }
            catch { }

            return "127.0.0.1";
        }

        public static bool DiscoverLanServer(int timeoutMs, out string serverIp, out int agentPort)
        {
            serverIp = null;
            agentPort = AppConstants.DefaultAgentPort;
            try
            {
                using (var udp = new UdpClient())
                {
                    udp.EnableBroadcast = true;
                    udp.Client.ReceiveTimeout = timeoutMs;
                    byte[] probe = Encoding.UTF8.GetBytes(AppConstants.DiscoveryProbe);
                    udp.Send(probe, probe.Length, new IPEndPoint(IPAddress.Broadcast, AppConstants.DefaultDiscoveryPort));

                    var remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] resp = udp.Receive(ref remote);
                    string text = Encoding.UTF8.GetString(resp).Trim();
                    if (text.StartsWith(AppConstants.DiscoveryReplyPrefix))
                    {
                        string[] parts = text.Substring(AppConstants.DiscoveryReplyPrefix.Length).Split('|');
                        if (parts.Length >= 2)
                        {
                            string ip = string.IsNullOrWhiteSpace(parts[0]) ? remote.Address.ToString() : parts[0].Trim();
                            int port;
                            if (int.TryParse(parts[1].Trim(), out port) && port > 0 && port <= 65535)
                            {
                                serverIp = ip;
                                agentPort = port;
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool SendLine(NetworkStream stream, object lockObj, WireMessage msg)
        {
            try
            {
                string line = JsonUtil.Serialize(msg) + "\n";
                byte[] bytes = Encoding.UTF8.GetBytes(line);
                lock (lockObj)
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
