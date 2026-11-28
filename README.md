# P4 Sync Manager

A lightweight, zero-dependency **Server & Client** multi-PC Perforce (Helix Core) sync manager for Windows 10/11 studios and local networks.

Works with **any Perforce server** (local, remote, SSL, Streams, or Classic depots) — no hardcoded IPs, no Python, and no extra runtimes required.

---

## Features

- **Single Installer (`P4SyncManager-Setup.exe`)** — Download one ~250 KB executable, choose **Server** or **Client**, and install in seconds.
- **Server Mode (Controller PC)**
  - Real-time dark-mode **Control Dashboard** + system tray icon (`P4S`).
  - Automatically discovers all PCs and workspaces from your Perforce server (`p4 -ztag clients`).
  - Shows **how many workspaces** each PC has and **which workspace is currently selected in P4V** (live detection).
  - **1-Click Controls**: **Get Latest — ALL Online PCs**, **Get Latest Selected PCs**, per-PC **Get Latest**, **Preview (`-n`)**, **Force Sync (`-f`)**, **Sync All Workspaces**, and **Stop/Cancel**.
  - **Auto-detects new workspaces** within 8–15 seconds (zero restart required).
  - Supports multiple Perforce servers via the built-in **P4 Settings** (`P4PORT` / `P4USER` override).
  - Hosts a built-in LAN setup page (`http://<server-ip>:17667/setup`) so other local PCs can install the client in one click.
- **Client Mode (Background Workstation PC)**
  - Runs completely **hidden in the background** — **no visible window, no console, no taskbar button**.
  - Visible **only as a small `P4` icon in the Windows System Tray** (Green = Online, Blue = Syncing, Amber = Reconnecting, Red = Error).
  - Registers **Windows Startup** automatically and includes **UDP LAN Auto-Discovery** so clients find your Server even if its IP changes.
  - Registers cleanly in **Windows Add/Remove Programs** for one-click uninstall.

---

## Quick Start (For End Users)

### 1. Download `P4SyncManager-Setup.exe`
Download **`P4SyncManager-Setup.exe`** from the [Releases](https://github.com/gubbalapoornasandeep/p4SyncManager/releases) page (or build it yourself with `.\build.ps1`).

### 2. Install on Your Main / Controller PC (**Server**)
1. Double-click **`P4SyncManager-Setup.exe`**.
2. Select **SERVER (Controller)**.
3. Leave `P4PORT` blank to auto-detect from `p4 set` / P4V (or enter a specific Perforce server).
4. Click **Install Server** — creates shortcuts, configures Private LAN firewall rules, and launches the Control Dashboard (`http://127.0.0.1:17667`).

### 3. Install on Every Local Workstation PC (**Client**)
Choose whichever is easiest:
- **Using the same installer:** Double-click **`P4SyncManager-Setup.exe`** → select **CLIENT (Workstation)** → click **Scan LAN** (auto-fills your Server IP) → click **Install Client**.
- **Or via LAN browser:** Open `http://<server-ip>:17667/setup` on any workstation PC and click **1-Click Silent Installer (.bat)**.
- **Or 1-line PowerShell:**
  ```powershell
  irm http://<server-ip>:17667/install.ps1 | iex
  ```

Once installed, the client runs silently in the background (System Tray icon only) and starts automatically on every Windows boot.

---

## Silent CLI Deployment (Studio / IT Admins)

```powershell
# Install Server silently
.\P4SyncManager-Setup.exe --install-server --startup --firewall --silent

# Install Client silently with LAN auto-discovery (hidden tray + Windows Startup)
.\P4SyncManager-Setup.exe --install-client --server auto --startup --silent

# Install Client pointing to a specific Server IP
.\P4SyncManager-Setup.exe --install-client --server 192.168.1.50 --port 17666 --startup --silent

# Uninstall cleanly
.\P4SyncManager-Setup.exe --uninstall-client --silent
.\P4SyncManager-Setup.exe --uninstall-server --silent
```

---

## How Selected Workspace Detection Works

Each PC detects its currently selected Perforce workspace using a 4-tier priority chain:
1. **P4V Live** — inspects active visible P4V window titles.
2. **P4V Config** — reads `%USERPROFILE%\.p4qt\ApplicationSettings.xml` and `WorkspaceSettings.xml`.
3. **P4CLIENT** — checks `p4 set` CLI configuration.
4. **Last Active** — falls back to the most recently accessed workspace for that PC's `Host` on the Perforce server.

---

## Architecture & Ports

| Port | Protocol | Purpose |
| :--- | :--- | :--- |
| `17666` *(default)* | TCP | Persistent JSON-line connection (Client → Server outbound, so clients need no inbound firewall rules) |
| `17667` *(default)* | TCP | Control Dashboard Web UI, SSE live stream, & LAN `/setup` page |
| `17668` | UDP | Local LAN Server auto-discovery |

### Security Notes
- Designed for **trusted local networks (LAN)**.
- Clients execute **only whitelisted `p4` commands** (`sync`, `sync -n`, `sync -f`, `clients`, `set P4CLIENT=...`) with strict identifier validation — **never arbitrary shell commands**.
- Uses each workstation's existing Perforce (`p4 login` / P4V) authentication and never stores passwords.

---

## Build From Source

Requires only Windows 10/11 (uses the built-in .NET Framework `csc.exe` compiler — zero external SDKs or NuGet packages needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs in `dist\`:
- `P4SyncManager-Setup.exe` — Unified all-in-one Server/Client installer
- `P4SyncServer.exe` — Standalone Server controller
- `P4SyncClient.exe` — Standalone hidden background tray client

### Publishing a GitHub Release
Push a version tag and GitHub Actions (`.github/workflows/release.yml`) automatically builds and attaches all 3 executables to a GitHub Release:
```bash
git tag v1.0.0
git push origin v1.0.0
```

---

## License

MIT License — see [LICENSE](LICENSE).
