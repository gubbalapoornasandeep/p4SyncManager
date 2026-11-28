using System;

namespace P4SyncManager
{
    internal static class DashboardHtml
    {
        public static string GetSetupPageHtml(string serverIp, int agentPort, int webPort)
        {
            string baseUrl = string.Format("http://{0}:{1}", serverIp, webPort);
            return @"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>Install P4 Sync Client</title>
<style>
  :root { --bg:#0b0f17; --card:#131a27; --border:#253147; --text:#e6edf7; --muted:#8ea0bd; --accent:#10b981; --blue:#3b82f6; }
  * { box-sizing:border-box; margin:0; padding:0; }
  body { font-family:'Segoe UI',system-ui,sans-serif; background:var(--bg); color:var(--text); min-height:100vh; display:flex; align-items:center; justify-content:center; padding:24px; }
  .card { width:100%; max-width:640px; background:var(--card); border:1px solid var(--border); border-radius:16px; padding:28px; box-shadow:0 24px 60px rgba(0,0,0,.45); }
  h1 { font-size:22px; margin-bottom:6px; display:flex; align-items:center; gap:10px; }
  .pill { font-size:11px; padding:3px 9px; border-radius:999px; background:rgba(16,185,129,.15); color:#34d399; border:1px solid rgba(16,185,129,.35); font-weight:600; }
  p.sub { color:var(--muted); font-size:14px; line-height:1.5; margin-bottom:20px; }
  .info { background:#0d1320; border:1px solid var(--border); border-radius:10px; padding:12px 14px; font-size:13px; color:var(--muted); margin-bottom:20px; }
  .info strong { color:var(--text); }
  .btns { display:grid; grid-template-columns:1fr 1fr; gap:12px; margin-bottom:22px; }
  a.btn { text-decoration:none; text-align:center; padding:13px 16px; border-radius:10px; font-weight:600; font-size:14px; display:block; transition:transform .12s,opacity .12s; }
  a.btn:hover { transform:translateY(-1px); opacity:.95; }
  .btn-primary { background:var(--accent); color:#042117; }
  .btn-secondary { background:var(--blue); color:#fff; }
  .box { background:#0b101b; border:1px solid var(--border); border-radius:10px; padding:14px; margin-top:10px; }
  .box-title { font-size:12px; text-transform:uppercase; letter-spacing:.06em; color:var(--muted); margin-bottom:8px; font-weight:600; }
  code { display:block; font-family:Consolas,monospace; font-size:12.5px; color:#7dd3fc; word-break:break-all; line-height:1.5; }
  ol { margin-left:18px; color:var(--muted); font-size:13px; line-height:1.7; margin-top:8px; }
  ol strong { color:var(--text); }
  .back { display:inline-block; margin-top:18px; color:#60a5fa; text-decoration:none; font-size:13px; }
</style>
</head>
<body>
  <div class=""card"">
    <h1>P4 Sync Client Setup <span class=""pill"">Background Tray + Startup</span></h1>
    <p class=""sub"">Install on each local workstation on your network. Once installed, the client stays completely hidden (system tray icon only) and starts automatically with Windows.</p>

    <div class=""info"">
      Server Address: <strong>" + serverIp + ":" + agentPort + @"</strong> &nbsp;|&nbsp; Requirements: <strong>Windows 10/11 + p4.exe (No Python needed)</strong>
    </div>

    <div class=""btns"">
      <a class=""btn btn-primary"" href=""/download/Install-P4SyncClient.bat"">1-Click Silent Installer (.bat)</a>
      <a class=""btn btn-secondary"" href=""/download/P4SyncClient.exe"">Download P4SyncClient.exe</a>
    </div>

    <div class=""box"">
      <div class=""box-title"">Or Run 1-Line PowerShell Install on Any Local PC</div>
      <code>irm " + baseUrl + @"/install.ps1 | iex</code>
    </div>

    <div class=""box"">
      <div class=""box-title"">What happens after install</div>
      <ol>
        <li>Copies <strong>P4SyncClient.exe</strong> to <strong>%LOCALAPPDATA%\P4SyncClient\</strong>.</li>
        <li>Registers <strong>Windows Startup</strong> so it launches automatically every reboot.</li>
        <li>Runs completely <strong>hidden in the background</strong> — visible only as a small <strong>P4</strong> icon in the system tray.</li>
        <li>Automatically connects to this server so you can see its workspaces, active P4V workspace, and trigger <strong>Get Latest</strong> remotely.</li>
      </ol>
    </div>

    <a class=""back"" href=""/"">&larr; Back to Server Control Panel</a>
  </div>
</body>
</html>";
        }

        public static string GetMainDashboardHtml()
        {
            return @"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>P4 Sync Server — Multi-PC Perforce Control</title>
<style>
  :root {
    --bg: #0a0e16;
    --bg2: #111723;
    --card: #141c2b;
    --card-hover: #182235;
    --border: #233047;
    --border-bright: #334769;
    --text: #e8eef8;
    --muted: #8b9cb8;
    --dim: #5d6e8a;
    --green: #10b981;
    --green-soft: rgba(16,185,129,.14);
    --blue: #38bdf8;
    --blue-soft: rgba(56,189,248,.14);
    --indigo: #6366f1;
    --amber: #f59e0b;
    --amber-soft: rgba(245,158,11,.15);
    --red: #ef4444;
    --red-soft: rgba(239,68,68,.15);
  }
  * { box-sizing:border-box; margin:0; padding:0; }
  body {
    font-family: 'Segoe UI', system-ui, -apple-system, sans-serif;
    background: var(--bg);
    color: var(--text);
    min-height: 100vh;
    display: flex;
    flex-direction: column;
  }

  /* Header */
  header {
    background: linear-gradient(180deg, #131b2b 0%, #0f1522 100%);
    border-bottom: 1px solid var(--border);
    padding: 14px 22px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 14px;
    flex-wrap: wrap;
    position: sticky;
    top: 0;
    z-index: 20;
  }
  .brand { display:flex; align-items:center; gap:12px; }
  .logo {
    width: 38px; height: 38px; border-radius: 10px;
    background: linear-gradient(135deg, #6366f1, #0ea5e9);
    display: flex; align-items: center; justify-content: center;
    font-weight: 800; font-size: 15px; color: #fff;
    box-shadow: 0 4px 16px rgba(99,102,241,.35);
  }
  .brand h1 { font-size: 17px; font-weight: 700; letter-spacing: -.01em; }
  .brand-sub { font-size: 12px; color: var(--muted); display:flex; align-items:center; gap:8px; margin-top:2px; }
  .live-dot { width:8px; height:8px; border-radius:50%; background:var(--green); display:inline-block; box-shadow:0 0 8px var(--green); }
  .live-dot.off { background:var(--amber); box-shadow:0 0 8px var(--amber); }

  .toolbar { display:flex; align-items:center; gap:8px; flex-wrap:wrap; }
  button {
    font-family: inherit;
    border: 1px solid transparent;
    border-radius: 8px;
    padding: 8px 13px;
    font-size: 13px;
    font-weight: 600;
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    gap: 6px;
    transition: all .14s ease;
    color: var(--text);
    background: #1d273b;
    border-color: var(--border);
  }
  button:hover:not(:disabled) { filter: brightness(1.12); transform: translateY(-1px); }
  button:active:not(:disabled) { transform: translateY(0); }
  button:disabled { opacity: .45; cursor: not-allowed; }
  .btn-green { background: linear-gradient(135deg, #10b981, #059669); color:#031c14; border-color:#34d399; font-weight:700; }
  .btn-blue { background: linear-gradient(135deg, #0ea5e9, #2563eb); color:#fff; border-color:#38bdf8; }
  .btn-amber { background: rgba(245,158,11,.16); color:#fbbf24; border-color:rgba(245,158,11,.38); }
  .btn-red { background: rgba(239,68,68,.16); color:#f87171; border-color:rgba(239,68,68,.38); }
  .btn-ghost { background: #161f30; color: var(--muted); border-color: var(--border); }
  .btn-sm { padding: 6px 10px; font-size: 12px; border-radius: 7px; }

  /* Main Container */
  main { padding: 18px 22px 26px; max-width: 1520px; width: 100%; margin: 0 auto; flex: 1; }

  /* KPI Stats */
  .stats { display:grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 12px; margin-bottom: 18px; }
  .stat {
    background: var(--card);
    border: 1px solid var(--border);
    border-radius: 12px;
    padding: 14px 16px;
    display: flex;
    flex-direction: column;
    gap: 4px;
  }
  .stat-label { font-size: 11px; text-transform: uppercase; letter-spacing: .07em; color: var(--muted); font-weight: 600; }
  .stat-val { font-size: 24px; font-weight: 700; display:flex; align-items:baseline; gap:8px; }
  .stat-sub { font-size: 12px; color: var(--muted); }
  .c-green { color: #34d399; }
  .c-blue { color: #38bdf8; }
  .c-amber { color: #fbbf24; }

  /* Bulk Select Strip */
  .strip {
    display: flex; align-items: center; justify-content: space-between;
    flex-wrap: wrap; gap: 10px;
    margin-bottom: 14px;
    padding: 10px 14px;
    background: var(--bg2);
    border: 1px solid var(--border);
    border-radius: 10px;
    font-size: 13px;
  }
  .strip-left { display:flex; align-items:center; gap:12px; flex-wrap:wrap; }
  .strip-right { display:flex; align-items:center; gap:8px; flex-wrap:wrap; }
  label.chk { display:inline-flex; align-items:center; gap:7px; cursor:pointer; color:var(--text); font-weight:600; }
  input[type=checkbox] { width:16px; height:16px; accent-color:#10b981; cursor:pointer; }

  /* PC Cards Grid */
  .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(430px, 1fr)); gap: 14px; }
  @media (max-width: 520px) { .grid { grid-template-columns: 1fr; } }

  .pc-card {
    background: var(--card);
    border: 1px solid var(--border);
    border-radius: 14px;
    padding: 16px;
    display: flex;
    flex-direction: column;
    gap: 12px;
    transition: border-color .15s, box-shadow .15s;
  }
  .pc-card.online { border-color: #254052; }
  .pc-card.syncing { border-color: #38bdf8; box-shadow: 0 0 0 1px rgba(56,189,248,.3), 0 10px 30px rgba(14,165,233,.12); }
  .pc-card.offline { opacity: .8; border-style: dashed; }

  .pc-head { display:flex; align-items:flex-start; justify-content:space-between; gap:10px; }
  .pc-title-wrap { display:flex; align-items:flex-start; gap:10px; }
  .pc-name { font-size: 16px; font-weight: 700; display:flex; align-items:center; gap:7px; flex-wrap:wrap; }
  .pc-meta { font-size: 12px; color: var(--muted); margin-top: 3px; }

  .badge {
    font-size: 10.5px; font-weight: 700; padding: 3px 8px; border-radius: 999px;
    text-transform: uppercase; letter-spacing: .04em; white-space: nowrap;
  }
  .b-online { background: var(--green-soft); color: #34d399; border: 1px solid rgba(52,211,153,.35); }
  .b-syncing { background: var(--blue-soft); color: #38bdf8; border: 1px solid rgba(56,189,248,.4); animation: pulse 1.3s infinite; }
  .b-offline { background: rgba(148,163,184,.12); color: #94a3b8; border: 1px solid rgba(148,163,184,.25); }
  .b-error { background: var(--red-soft); color: #f87171; border: 1px solid rgba(248,113,113,.35); }
  .b-local { background: rgba(99,102,241,.2); color: #a5b4fc; border: 1px solid rgba(129,140,248,.35); }
  .b-count { background: #1e293b; color: #cbd5e1; border: 1px solid var(--border-bright); }

  @keyframes pulse { 0%,100%{opacity:1;} 50%{opacity:.55;} }

  /* Selected Workspace Box */
  .sel-box {
    background: #0d1421;
    border: 1px solid #22314a;
    border-radius: 10px;
    padding: 10px 12px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
  }
  .sel-label { font-size: 11px; color: var(--muted); text-transform: uppercase; letter-spacing:.05em; }
  .sel-name { font-size: 15px; font-weight: 700; color: #34d399; margin-top: 2px; }
  .sel-src { font-size: 11px; padding: 2px 7px; border-radius: 6px; background: rgba(56,189,248,.13); color: #7dd3fc; border: 1px solid rgba(56,189,248,.25); }

  /* Workspace List */
  .ws-list { display:flex; flex-direction:column; gap:6px; }
  .ws-row {
    background: #0f1624;
    border: 1px solid #1e2a3e;
    border-radius: 8px;
    padding: 8px 10px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    font-size: 12.5px;
  }
  .ws-row.is-sel { border-color: rgba(16,185,129,.45); background: rgba(16,185,129,.06); }
  .ws-main { display:flex; flex-direction:column; gap:2px; min-width:0; }
  .ws-name-line { font-weight: 700; color: var(--text); display:flex; align-items:center; gap:6px; }
  .ws-detail { color: var(--muted); font-size: 11.5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .ws-tag { font-size: 10px; padding: 1px 6px; border-radius: 4px; background:#1e293b; color:#93c5fd; }
  .ws-tag-sel { background:rgba(16,185,129,.2); color:#34d399; }

  /* Controls Row */
  .ctrl-row { display:flex; align-items:center; gap:7px; flex-wrap:wrap; }
  select {
    flex: 1;
    min-width: 155px;
    background: #0d1421;
    color: var(--text);
    border: 1px solid var(--border-bright);
    border-radius: 8px;
    padding: 7px 10px;
    font-size: 12.5px;
    font-family: inherit;
    outline: none;
  }
  select:focus { border-color: var(--blue); }

  .pc-foot {
    border-top: 1px solid #1d293d;
    padding-top: 9px;
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    font-size: 12px;
    color: var(--muted);
  }
  .foot-msg { overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }

  /* Per-PC expandable log */
  .pc-log {
    background: #070b12;
    border: 1px solid #1e293b;
    border-radius: 8px;
    padding: 9px 10px;
    font-family: Consolas, monospace;
    font-size: 11.5px;
    max-height: 170px;
    overflow-y: auto;
    line-height: 1.45;
    display: none;
  }
  .pc-log.open { display: block; }

  /* Global Console */
  .console-wrap {
    margin-top: 20px;
    background: var(--card);
    border: 1px solid var(--border);
    border-radius: 14px;
    overflow: hidden;
  }
  .console-head {
    padding: 10px 14px;
    background: #111827;
    border-bottom: 1px solid var(--border);
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 10px;
    flex-wrap: wrap;
  }
  .console-head h2 { font-size: 13px; text-transform: uppercase; letter-spacing: .06em; color: var(--muted); }
  .console-body {
    background: #070a11;
    padding: 12px 14px;
    font-family: Consolas, monospace;
    font-size: 12px;
    height: 220px;
    overflow-y: auto;
    line-height: 1.5;
  }
  .log-line { white-space: pre-wrap; word-break: break-word; }
  .lv-info { color: #cbd5e1; }
  .lv-success { color: #34d399; }
  .lv-warn { color: #fbbf24; }
  .lv-error { color: #f87171; }
  .log-host { color: #38bdf8; font-weight: 700; }
  .log-ts { color: #64748b; }

  /* Modal */
  .modal-backdrop {
    position: fixed; inset: 0; background: rgba(0,0,0,.68);
    display: none; align-items: center; justify-content: center;
    z-index: 50; padding: 20px;
  }
  .modal-backdrop.open { display: flex; }
  .modal {
    width: 100%; max-width: 600px;
    background: var(--card);
    border: 1px solid var(--border-bright);
    border-radius: 16px;
    padding: 22px;
    box-shadow: 0 24px 70px rgba(0,0,0,.6);
  }
  .modal h2 { font-size: 18px; margin-bottom: 8px; }
  .modal p { color: var(--muted); font-size: 13.5px; line-height: 1.5; margin-bottom: 14px; }
  .copy-box {
    background: #090e18; border: 1px solid var(--border);
    border-radius: 9px; padding: 11px 12px;
    font-family: Consolas, monospace; font-size: 12.5px; color: #7dd3fc;
    display: flex; align-items: center; justify-content: space-between; gap: 10px;
    margin-bottom: 12px; word-break: break-all;
  }
  .modal-foot { display:flex; justify-content:flex-end; gap:8px; margin-top:16px; }
</style>
</head>
<body>
  <header>
    <div class=""brand"">
      <div class=""logo"">P4</div>
      <div>
        <h1>P4 Sync Server Control</h1>
        <div class=""brand-sub"">
          <span id=""sseDot"" class=""live-dot""></span>
          <span id=""hdrServer"">Connecting...</span>
        </div>
      </div>
    </div>
    <div class=""toolbar"">
      <button class=""btn-green"" id=""btnSyncAll"" onclick=""syncAllOnline()"">&#11015; Get Latest — ALL Online PCs</button>
      <button class=""btn-blue"" id=""btnSyncSel"" onclick=""syncCheckedPcs()"">&#11015; Get Latest Selected</button>
      <button class=""btn-ghost"" onclick=""previewAllOnline()"">Preview All (-n)</button>
      <button class=""btn-ghost"" onclick=""refreshAll()"">&#8635; Refresh All</button>
      <button class=""btn-red"" onclick=""stopAllSyncs()"">&#9632; Stop All</button>
      <button class=""btn-amber"" onclick=""openSetupModal()"">+ Install Client on PC</button>
      <button class=""btn-ghost"" onclick=""openSettingsModal()"">&#9881; P4 Settings</button>
    </div>
  </header>

  <main>
    <section class=""stats"">
      <div class=""stat"">
        <span class=""stat-label"">Local PCs Online</span>
        <div class=""stat-val""><span id=""stOnline"" class=""c-green"">0</span> <span class=""stat-sub"">/ <span id=""stTotalPcs"">0</span> known</span></div>
        <span class=""stat-sub"">Server PC + connected tray agents</span>
      </div>
      <div class=""stat"">
        <span class=""stat-label"">Total Workspaces</span>
        <div class=""stat-val c-blue"" id=""stWorkspaces"">0</div>
        <span class=""stat-sub"">Across all Perforce clients</span>
      </div>
      <div class=""stat"">
        <span class=""stat-label"">Active Sync Jobs</span>
        <div class=""stat-val"" id=""stSyncing"">0</div>
        <span class=""stat-sub"" id=""stSyncSub"">All PCs idle</span>
      </div>
      <div class=""stat"">
        <span class=""stat-label"">Perforce Server</span>
        <div class=""stat-val"" style=""font-size:17px;margin-top:4px;"" id=""stP4Port"">—</div>
        <span class=""stat-sub"" id=""stLanUrl"">Client Setup URL</span>
      </div>
    </section>

    <div class=""strip"">
      <div class=""strip-left"">
        <label class=""chk""><input type=""checkbox"" id=""chkAll"" onchange=""toggleCheckAll(this.checked)""> Select All Online PCs</label>
        <span style=""color:var(--muted);"" id=""selCountText"">0 PCs checked</span>
      </div>
      <div class=""strip-right"">
        <span style=""color:var(--muted);"">Bulk Workspace Target:</span>
        <select id=""bulkTargetMode"" style=""min-width:210px;flex:0;"">
          <option value=""__SELECTED__"">Each PC's Selected Workspace (Default)</option>
          <option value=""__ALL__"">ALL Workspaces on Each PC</option>
        </select>
      </div>
    </div>

    <section class=""grid"" id=""pcGrid""></section>

    <section class=""console-wrap"">
      <div class=""console-head"">
        <h2>Live Multi-PC Sync Console</h2>
        <div style=""display:flex;gap:8px;align-items:center;"">
          <select id=""logFilter"" onchange=""renderGlobalLogs()"" style=""min-width:150px;padding:4px 8px;font-size:12px;"">
            <option value=""ALL"">All PCs</option>
          </select>
          <button class=""btn-sm btn-ghost"" onclick=""clearLogs()"">Clear</button>
        </div>
      </div>
      <div class=""console-body"" id=""globalConsole""></div>
    </section>
  </main>

  <!-- Client Setup Modal -->
  <div class=""modal-backdrop"" id=""setupModal"" onclick=""if(event.target===this)closeSetupModal()"">
    <div class=""modal"">
      <h2>Install Hidden Client on Other Local PCs</h2>
      <p>On any workstation PC on your local network, open the setup URL below in a browser or run the 1-line PowerShell command. Once installed, the client runs silently in the background (system tray icon only) and auto-starts with Windows.</p>

      <div style=""font-size:11.5px;color:var(--muted);margin-bottom:5px;text-transform:uppercase;"">Option 1 — Open in Browser on Client PC</div>
      <div class=""copy-box"">
        <span id=""modalSetupUrl"">http://&lt;server-ip&gt;:17667/setup</span>
        <button class=""btn-sm btn-blue"" onclick=""copyText('modalSetupUrl')"">Copy</button>
      </div>

      <div style=""font-size:11.5px;color:var(--muted);margin-bottom:5px;text-transform:uppercase;"">Option 2 — 1-Line Silent Install (PowerShell on Client PC)</div>
      <div class=""copy-box"">
        <span id=""modalPsCmd"">irm http://&lt;server-ip&gt;:17667/install.ps1 | iex</span>
        <button class=""btn-sm btn-green"" onclick=""copyText('modalPsCmd')"">Copy</button>
      </div>

      <p style=""font-size:12.5px;margin-top:8px;"">Note: Ensure Windows Firewall on this server PC allows TCP ports <strong id=""modalPorts"">17666 &amp; 17667</strong> and UDP <strong>17668</strong> on your Private LAN.</p>

      <div class=""modal-foot"">
        <a href=""/setup"" target=""_blank"" style=""text-decoration:none;""><button class=""btn-ghost"">Open Setup Page</button></a>
        <button class=""btn-blue"" onclick=""closeSetupModal()"">Close</button>
      </div>
    </div>
  </div>

  <!-- Perforce Server Settings Modal -->
  <div class=""modal-backdrop"" id=""settingsModal"" onclick=""if(event.target===this)closeSettingsModal()"">
    <div class=""modal"">
      <h2>Perforce Server Connection Settings</h2>
      <p>Leave fields blank to automatically detect <strong>P4PORT</strong> and <strong>P4USER</strong> from <code>p4 set</code> or P4V. Set an explicit override here if you switch between multiple local Perforce servers.</p>
      <div style=""display:flex;flex-direction:column;gap:10px;margin-bottom:14px;"">
        <div>
          <label style=""display:block;font-size:12px;color:var(--muted);margin-bottom:4px;"">Perforce Server Override (P4PORT, e.g. 192.168.1.50:1666 or ssl:p4.local:1666)</label>
          <input id=""cfgP4Port"" type=""text"" placeholder=""Auto-detect from p4 set / P4V"" style=""width:100%;padding:9px 11px;border-radius:8px;background:#090e18;border:1px solid var(--border-bright);color:var(--text);font-family:Consolas,monospace;font-size:13px;"">
        </div>
        <div>
          <label style=""display:block;font-size:12px;color:var(--muted);margin-bottom:4px;"">Perforce User Override (P4USER, optional)</label>
          <input id=""cfgP4User"" type=""text"" placeholder=""Auto-detect from p4 set / P4V"" style=""width:100%;padding:9px 11px;border-radius:8px;background:#090e18;border:1px solid var(--border-bright);color:var(--text);font-family:Consolas,monospace;font-size:13px;"">
        </div>
      </div>
      <div class=""modal-foot"">
        <button class=""btn-ghost"" onclick=""closeSettingsModal()"">Cancel</button>
        <button class=""btn-green"" onclick=""saveServerConfig()"">Save &amp; Refresh</button>
      </div>
    </div>
  </div>

<script>
let appState = null;
const checkedHosts = new Set();
const seenOnlineHosts = new Set();
const customWsChoice = {};
const openLogHosts = new Set();

function esc(s) {
  return String(s == null ? '' : s)
    .replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;')
    .replace(/""/g,'&quot;').replace(/'/g,'&#39;');
}

async function fetchState() {
  try {
    const r = await fetch('/api/state', { cache: 'no-store' });
    if (!r.ok) return;
    const data = await r.json();
    applyState(data);
  } catch (e) {}
}

function applyState(data) {
  appState = data;
  const s = data.server || {};
  document.getElementById('hdrServer').textContent =
    `${s.hostname || ''} (${s.localIp || ''})  •  Agent Port ${s.agentPort}  •  P4 ${s.p4Port || 'Not configured'}`;
  document.getElementById('stOnline').textContent = s.onlinePcs ?? 0;
  document.getElementById('stTotalPcs').textContent = s.totalPcs ?? 0;
  document.getElementById('stWorkspaces').textContent = s.totalWorkspaces ?? 0;
  const syncing = s.syncingPcs ?? 0;
  const stSyncEl = document.getElementById('stSyncing');
  stSyncEl.textContent = syncing;
  stSyncEl.className = 'stat-val ' + (syncing > 0 ? 'c-blue' : '');
  document.getElementById('stSyncSub').textContent = syncing > 0 ? `${syncing} PC(s) syncing right now...` : 'All PCs idle';
  document.getElementById('stP4Port').textContent = s.p4Port || 'Not set';

  const setupUrl = `http://${s.localIp || '127.0.0.1'}:${s.webPort || 17667}/setup`;
  document.getElementById('stLanUrl').textContent = `Client Setup: ${setupUrl}`;
  document.getElementById('modalSetupUrl').textContent = setupUrl;
  document.getElementById('modalPsCmd').textContent = `irm http://${s.localIp || '127.0.0.1'}:${s.webPort || 17667}/install.ps1 | iex`;
  document.getElementById('modalPorts').textContent = `${s.agentPort} & ${s.webPort}`;

  const nodes = data.nodes || [];
  nodes.forEach(n => {
    if (n.online && !seenOnlineHosts.has(n.hostname)) {
      seenOnlineHosts.add(n.hostname);
      checkedHosts.add(n.hostname);
    }
  });

  renderNodes(nodes);
  updateLogFilterOptions(nodes);
  renderGlobalLogs();
  updateSelectionSummary();
}

function renderNodes(nodes) {
  const grid = document.getElementById('pcGrid');
  if (!nodes || nodes.length === 0) {
    grid.innerHTML = `<div class=""pc-card""><div class=""pc-name"">No Perforce PCs detected yet</div><div class=""pc-meta"">Click Refresh All or install P4SyncClient.exe on your local PCs.</div></div>`;
    return;
  }

  grid.innerHTML = nodes.map(n => {
    const isSyncing = n.syncState === 'syncing' || n.syncState === 'previewing';
    const cardCls = `pc-card ${n.online ? 'online' : 'offline'} ${isSyncing ? 'syncing' : ''}`;
    let statusBadge = `<span class=""badge b-offline"">Offline • Agent Not Connected</span>`;
    if (isSyncing) statusBadge = `<span class=""badge b-syncing"">${n.syncState === 'previewing' ? 'Previewing' : 'Syncing'} ${esc(n.activeWorkspace || '')}</span>`;
    else if (n.online && n.syncState === 'error') statusBadge = `<span class=""badge b-error"">Online • Last Sync Error</span>`;
    else if (n.online) statusBadge = `<span class=""badge b-online"">Online</span>`;

    const wsList = n.workspaces || [];
    const selWs = n.selectedWorkspace || '';
    const currentChoice = customWsChoice[n.hostname] || '__SELECTED__';

    const wsRowsHtml = wsList.length === 0
      ? `<div class=""ws-row""><span style=""color:var(--muted);"">No workspaces mapped to this PC</span></div>`
      : wsList.map(w => `
        <div class=""ws-row ${w.isSelected ? 'is-sel' : ''}"">
          <div class=""ws-main"">
            <div class=""ws-name-line"">
              <span>${esc(w.name)}</span>
              ${w.isSelected ? `<span class=""ws-tag ws-tag-sel"">SELECTED</span>` : ''}
              ${w.stream ? `<span class=""ws-tag"">${esc(w.stream)}</span>` : `<span class=""ws-tag"">Classic</span>`}
            </div>
            <div class=""ws-detail"">Root: ${esc(w.root || '—')} &nbsp;•&nbsp; User: ${esc(w.owner || '—')} &nbsp;•&nbsp; Active: ${esc(w.accessTimeText || '—')}</div>
          </div>
          ${n.online ? `<button class=""btn-sm btn-ghost"" onclick=""runAction('sync',['${esc(n.hostname)}'],'${esc(w.name)}')"" ${isSyncing ? 'disabled' : ''}>Sync</button>` : ''}
        </div>
      `).join('');

    const optionsHtml = [
      `<option value=""__SELECTED__"" ${currentChoice === '__SELECTED__' ? 'selected' : ''}>Selected: ${esc(selWs || 'Auto')}</option>`,
      ...wsList.map(w => `<option value=""${esc(w.name)}"" ${currentChoice === w.name ? 'selected' : ''}>${esc(w.name)} (${esc(w.root || '')})</option>`),
      wsList.length > 1 ? `<option value=""__ALL__"" ${currentChoice === '__ALL__' ? 'selected' : ''}>ALL ${wsList.length} Workspaces on this PC</option>` : ''
    ].join('');

    const logs = n.logs || [];
    const logOpen = openLogHosts.has(n.hostname);
    const logHtml = logs.length === 0
      ? `<div class=""lv-info"" style=""color:var(--dim);"">No sync logs yet for ${esc(n.hostname)}.</div>`
      : logs.slice(-80).map(l => `<div class=""log-line lv-${esc(l.level || 'info')}""><span class=""log-ts"">[${esc(l.timestamp)}]</span> ${esc(l.text)}</div>`).join('');

    return `
      <article class=""${cardCls}"">
        <div class=""pc-head"">
          <div class=""pc-title-wrap"">
            <input type=""checkbox"" ${checkedHosts.has(n.hostname) ? 'checked' : ''} ${n.online ? '' : 'disabled'} onchange=""toggleHostCheck('${esc(n.hostname)}', this.checked)"">
            <div>
              <div class=""pc-name"">
                <span>${esc(n.hostname)}</span>
                ${n.isLocal ? `<span class=""badge b-local"">This Server PC</span>` : ''}
                <span class=""badge b-count"">${n.workspaceCount} Workspace${n.workspaceCount === 1 ? '' : 's'}</span>
              </div>
              <div class=""pc-meta"">IP: ${esc(n.ip || 'Not connected')} &nbsp;•&nbsp; P4 User: ${esc(n.p4User || '—')} ${n.p4ClientCli ? `&nbsp;•&nbsp; CLI: ${esc(n.p4ClientCli)}` : ''}</div>
            </div>
          </div>
          ${statusBadge}
        </div>

        <div class=""sel-box"">
          <div>
            <div class=""sel-label"">Currently Selected Workspace</div>
            <div class=""sel-name"">${esc(selWs || 'None detected')}</div>
          </div>
          <span class=""sel-src"">${esc(n.selectionSource || (n.online ? 'Detected' : 'Last Active'))}</span>
        </div>

        <div class=""ws-list"">${wsRowsHtml}</div>

        <div class=""ctrl-row"">
          <select onchange=""customWsChoice['${esc(n.hostname)}']=this.value"" ${n.online ? '' : 'disabled'}>
            ${optionsHtml}
          </select>
          ${isSyncing
            ? `<button class=""btn-sm btn-red"" onclick=""runAction('cancel',['${esc(n.hostname)}'])"">&#9632; Cancel</button>`
            : `<button class=""btn-sm btn-green"" onclick=""syncSinglePc('${esc(n.hostname)}','sync')"" ${n.online ? '' : 'disabled'}>&#11015; Get Latest</button>
               <button class=""btn-sm btn-ghost"" onclick=""syncSinglePc('${esc(n.hostname)}','preview')"" ${n.online ? '' : 'disabled'}>Preview</button>
               <button class=""btn-sm btn-amber"" onclick=""forceSyncSinglePc('${esc(n.hostname)}')"" ${n.online ? '' : 'disabled'} title=""Force re-download all files (-f)"">Force</button>`
          }
          <button class=""btn-sm btn-ghost"" onclick=""togglePcLog('${esc(n.hostname)}')"">${logOpen ? 'Hide Log' : 'Log'}</button>
        </div>

        <div class=""pc-log ${logOpen ? 'open' : ''}"" id=""log_${esc(n.hostname)}"">${logHtml}</div>

        <div class=""pc-foot"">
          <span class=""foot-msg"" title=""${esc(n.lastSyncSummary || '')}"">${esc(n.lastSyncSummary || (n.online ? 'Ready to sync' : 'Install P4SyncClient.exe on this PC for remote control'))}</span>
          <span>${esc(n.lastSyncTime ? 'Last: ' + n.lastSyncTime : (n.lastSeen ? 'Seen ' + n.lastSeen : ''))}</span>
        </div>
      </article>
    `;
  }).join('');
}

function updateLogFilterOptions(nodes) {
  const sel = document.getElementById('logFilter');
  const prev = sel.value || 'ALL';
  const hosts = nodes.map(n => n.hostname);
  const existing = Array.from(sel.options).map(o => o.value);
  if (existing.join('|') !== ['ALL', ...hosts].join('|')) {
    sel.innerHTML = `<option value=""ALL"">All PCs</option>` + hosts.map(h => `<option value=""${esc(h)}"">${esc(h)}</option>`).join('');
    sel.value = hosts.includes(prev) ? prev : 'ALL';
  }
}

function renderGlobalLogs() {
  if (!appState) return;
  const filter = document.getElementById('logFilter').value || 'ALL';
  const logs = (appState.globalLogs || []).filter(l => filter === 'ALL' || l.host === filter);
  const box = document.getElementById('globalConsole');
  const atBottom = (box.scrollHeight - box.scrollTop - box.clientHeight) < 40;
  box.innerHTML = logs.length === 0
    ? `<div style=""color:var(--dim);"">Waiting for activity... Click 'Get Latest' or 'Preview' on any PC.</div>`
    : logs.map(l => `<div class=""log-line lv-${esc(l.level || 'info')}""><span class=""log-ts"">[${esc(l.timestamp)}]</span> <span class=""log-host"">[${esc(l.host)}]</span> ${esc(l.text)}</div>`).join('');
  if (atBottom) box.scrollTop = box.scrollHeight;
}

function toggleHostCheck(host, checked) {
  if (checked) checkedHosts.add(host);
  else checkedHosts.delete(host);
  updateSelectionSummary();
}

function toggleCheckAll(checked) {
  if (!appState) return;
  checkedHosts.clear();
  if (checked) {
    (appState.nodes || []).forEach(n => { if (n.online) checkedHosts.add(n.hostname); });
  }
  renderNodes(appState.nodes || []);
  updateSelectionSummary();
}

function updateSelectionSummary() {
  if (!appState) return;
  const onlineHosts = (appState.nodes || []).filter(n => n.online).map(n => n.hostname);
  const checkedOnline = onlineHosts.filter(h => checkedHosts.has(h));
  document.getElementById('selCountText').textContent = `${checkedOnline.length} of ${onlineHosts.length} online PC(s) selected`;
  document.getElementById('chkAll').checked = onlineHosts.length > 0 && checkedOnline.length === onlineHosts.length;
}

function togglePcLog(host) {
  if (openLogHosts.has(host)) openLogHosts.delete(host);
  else openLogHosts.add(host);
  if (appState) renderNodes(appState.nodes || []);
}

async function runAction(action, targets, workspace) {
  try {
    await fetch('/api/action', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ action, targets, workspace: workspace || '__SELECTED__' })
    });
  } catch (e) {
    alert('Failed to send command: ' + e.message);
  }
}

function syncSinglePc(host, action) {
  const ws = customWsChoice[host] || '__SELECTED__';
  if (ws === '__ALL__' && action === 'sync') {
    runAction('sync_all', [host], '__ALL__');
  } else {
    runAction(action, [host], ws);
  }
}

function forceSyncSinglePc(host) {
  const ws = customWsChoice[host] || '__SELECTED__';
  if (!confirm(`Run FORCE SYNC (p4 sync -f) on ${host} (${ws === '__SELECTED__' ? 'selected workspace' : ws})? This re-downloads all files in the workspace.`)) return;
  runAction('force_sync', [host], ws);
}

function syncAllOnline() {
  const mode = document.getElementById('bulkTargetMode').value || '__SELECTED__';
  runAction(mode === '__ALL__' ? 'sync_all' : 'sync', ['__ALL_ONLINE__'], mode);
}

function syncCheckedPcs() {
  const targets = Array.from(checkedHosts);
  if (targets.length === 0) { alert('Check at least one online PC first.'); return; }
  const mode = document.getElementById('bulkTargetMode').value || '__SELECTED__';
  runAction(mode === '__ALL__' ? 'sync_all' : 'sync', targets, mode);
}

function previewAllOnline() {
  const mode = document.getElementById('bulkTargetMode').value || '__SELECTED__';
  runAction('preview', ['__ALL_ONLINE__'], mode);
}

function refreshAll() { runAction('refresh', ['__ALL_ONLINE__'], ''); }
function stopAllSyncs() { runAction('cancel', ['__ALL_ONLINE__'], ''); }
async function clearLogs() { await fetch('/api/clear-logs', { method: 'POST' }); fetchState(); }

function openSetupModal() { document.getElementById('setupModal').classList.add('open'); }
function closeSetupModal() { document.getElementById('setupModal').classList.remove('open'); }
function openSettingsModal() {
  const s = (appState && appState.server) || {};
  document.getElementById('cfgP4Port').value = s.p4PortOverride || '';
  document.getElementById('cfgP4User').value = s.p4UserOverride || '';
  document.getElementById('settingsModal').classList.add('open');
}
function closeSettingsModal() { document.getElementById('settingsModal').classList.remove('open'); }
async function saveServerConfig() {
  const p4PortOverride = document.getElementById('cfgP4Port').value.trim();
  const p4UserOverride = document.getElementById('cfgP4User').value.trim();
  try {
    await fetch('/api/config', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ p4PortOverride, p4UserOverride })
    });
    closeSettingsModal();
    fetchState();
  } catch (e) {
    alert('Failed to save settings: ' + e.message);
  }
}
function copyText(id) {
  const txt = document.getElementById(id).textContent;
  navigator.clipboard.writeText(txt).catch(() => {});
}

// Connect live Server-Sent Events stream
function connectSse() {
  const dot = document.getElementById('sseDot');
  const es = new EventSource('/api/events');
  es.onopen = () => { dot.classList.remove('off'); };
  es.onmessage = (ev) => {
    try {
      const payload = JSON.parse(ev.data);
      if (payload && payload.nodes) applyState(payload);
    } catch (e) {}
  };
  es.onerror = () => {
    dot.classList.add('off');
    es.close();
    setTimeout(connectSse, 2500);
  };
}

fetchState();
connectSse();
setInterval(fetchState, 12000);
</script>
</body>
</html>";
        }
    }
}
