# AMI 3D Shooting Simulation (Unity)

A 3D shooting range simulation built in Unity 6 (URP) featuring a pre-session 3D Weapon Armory, session lifecycle controls, 5-zone concentric circle target scoring, local trajectory recording and non-destructive replay, shot analysis, transactional MySQL persistence, multi-port threaded UDP listening, and exportable/printable CSV & HTML reports.

---

## 1. Project & Script Architecture

### Folder Structure
```text
Assets/
├── Audio/                      # Real .mp3/.wav SFX clips (gunshot, suppressed, hit, bullseye, miss, UI)
├── Generated/                  # Procedural CircleTarget texture & material
├── Materials/                  # URP Lit & Unlit materials (tracers, laser sight, impact markers)
├── Plugins/MySqlConnector/     # MySqlConnector.dll for direct MySQL persistence
├── Prefabs/
│   ├── Weapons/                # Pistol_K..O prefabs with authored WeaponSockets
│   ├── Accessories/            # Optics/, Muzzles/, Tactical/ prefabs with baked mount origins
│   └── VFX/                    # MuzzleFlash, ShellEject, Hit/Miss VFX, BulletTracer, ShotMarker
├── Scenes/ShootingRange.unity  # Main range scene (Lighting, Environment, Gameplay, Systems, UI)
├── Scripts/
│   ├── Analysis/               # ShotAnalyzer.cs
│   ├── Core/                   # Session, Shooter, Target, Weapon, Armory, Audio, VFX, Models
│   ├── Networking/             # MultiPortUdpListener.cs
│   ├── Persistence/            # DatabaseConfigLoader.cs, MySqlSessionRepository.cs
│   ├── Replay/                 # ReplayController.cs
│   ├── Reporting/              # SessionReportExporter.cs
│   └── UI/                     # Modular UI Toolkit presenters + SimulationHUDController.cs
├── Settings/                   # URP Pipeline & ShootingRangeVolumeProfile (ACES, Bloom, Vignette)
├── StreamingAssets/
│   ├── Templates/              # session_report_template.html
│   └── db_config.example.json  # Template for local DB config (never commit db_config.json)
├── ThirdParty/                 # Layer Lab icons & Low Poly Pistol Weapon Pack 3
└── UI/                         # ShootingRangeHUD.uxml, ShootingRangeHUD.uss, PanelSettings, Fonts
```

### Module Responsibilities
| Module | Scripts | Responsibility |
| :--- | :--- | :--- |
| **Session & Models** | `SessionManager.cs`, `SimulationModels.cs` | Session state machine (`Ready`, `Active`, `Paused`, `Ended`), 60s timer, 10-shot cap, and `ShotRecord` / `SessionRecord` models. |
| **Mouse Firing** | `ShooterController.cs` | New Input System (`Mouse.current`) raycasting, trajectory sampling, pooled/prefab `BulletTracer` rendering, and shot recording. |
| **Target & Scoring** | `TargetController.cs` | 3D `CircleTarget` hit evaluation in local XY plane, procedural ring texture, and pooled `ShotMarkerPrefab` markers. |
| **Weapon & Armory** | `WeaponController.cs`, `WeaponArmoryController.cs`, `WeaponLoadoutCatalog.cs`, `WeaponAttachmentAssembler.cs`, `WeaponShowcasePresenter.cs`, `WeaponSockets.cs` | Pre-session 3D weapon showcase with orbit drag, socket-based optic/muzzle/tactical mounting, recoil/sway/laser/flashlight modifiers, and post-session laser shutoff. |
| **Audio & VFX** | `ShootingAudioController.cs`, `ShootingVfxController.cs` | Clip-based audio playback and ParticleSystem/PointLight muzzle & impact VFX. |
| **Replay** | `ReplayController.cs` | Non-destructive local replay of recorded shots in original order with projectile animation, trails, markers, and timing. |
| **Shot Analysis** | `ShotAnalyzer.cs` | Computes accuracy %, score verification (`sum == total`), average score, best shot, and mean radial error. |
| **MySQL Persistence** | `DatabaseConfigLoader.cs`, `MySqlSessionRepository.cs` | Async transactional MySQL save via `MySqlConnector` with `MySqlConnectionStringBuilder`, auto DB/table provisioning, and multi-source config resolution (excludes trajectory/replay data). |
| **UDP Telemetry** | `MultiPortUdpListener.cs` | Bidirectional non-blocking UDP: dedicated background `Thread` per RX port (`5005`, `5006`) + async continuous TX (`TELEMETRY`, `SHOT`, `STATE`, `PING`) with `ConcurrentQueue<UdpMessageEvent>` main-thread marshalling. |
| **Reporting** | `SessionReportExporter.cs` | Exports editable `.csv` and printable `.html` (via `session_report_template.html` + embedded SVG target map). |
| **UI Presenters** | `SimulationHUDController.cs`, `HudTelemetryPresenter.cs`, `AnalysisDrawerPresenter.cs`, `UdpMonitorPresenter.cs`, `ArmoryOverlayPresenter.cs`, `DbSettingsPresenter.cs` | UI Toolkit HUD, 3D socket-anchored armory tags, post-round delayed analysis drawer, replay controls, live UDP TX/RX monitor, and in-app MySQL settings modal. |

---

## 2. Target Zones & Scoring Rules

`CircleTarget` has a **0.75 m radius** (1.5 m diameter) evaluated in the target's local XY plane:

| Zone | Max Radius (m) | Points | Color |
| :--- | :--- | :--- | :--- |
| **Bullseye (10)** | `0.12 m` | `10` | Red |
| **Inner (8)** | `0.27 m` | `8` | Yellow |
| **Middle (6)** | `0.43 m` | `6` | Blue |
| **Outer (4)** | `0.59 m` | `4` | Dark Slate |
| **Edge (2)** | `0.75 m` | `2` | Light Gray |
| **Outside / Off-Target** | `> 0.75 m` or missed collider | `0` | Marked `Miss (0)` |

---

## 3. Running a Session

1. Launch the standalone build (`Builds/Windows/AMI-Shooting-Simulation.exe`) or open `Assets/Scenes/ShootingRange.unity` in Unity and enter **Play Mode**.
2. In the **Ready** showcase, optionally:
   - Edit the placeholder shooter name (`Shooter_01`) in the top-left field.
   - Switch pistols with the left/right arrows, click the floating **OPTIC**, **MUZZLE**, and **TACTICAL** tags on the gun, or drag to inspect the 3D weapon (**Reset** returns to default angle).
3. Click **Start** to begin a **60-second, 10-shot** session.
4. **Left-click** in the 3D viewport to fire (UI elements are ignored by the weapon raycaster).
   - Shots cannot be recorded before **Start**, while **Paused**, after **Ended**, or after **10 shots**.
5. Use **Pause** / **Resume** to freeze/unfreeze the timer and firing without losing shots or score.
6. Use **Restart** to reset the scenario; a confirmation modal warns that current progress will be discarded.
7. The session ends automatically when **10 shots are fired**, **60 seconds expire**, or you click **End**. After the 10th shot, the weapon settles, the laser turns off, and the Analysis drawer opens after a `1.5s` delay.

---

## 4. Shot Analysis & Replay

- **Shot Analysis**: Displays total score, verified sum of individual shot scores (`Match: True`), hits/misses, accuracy %, average points/shot, best shot, mean radial error (grouping tightness), and a per-shot breakdown table.
- **Trajectory & Replay Data Relationship**: Each `ShotRecord` stores `firingOrigin`, `impactWorldPosition`, `trajectoryPoints` (sampled path), `elapsedSeconds`, and `targetLocalPosition` locally in memory. `ReplayController` reads this list non-destructively—replaying never mutates the recorded session or score.
- **Replay Controls**:
  - **Play**: Reproduces shots `1..N` in original order using recorded `elapsedSeconds` pacing, animating a projectile and `LineRenderer` trail to each impact and spawning numbered markers.
  - **Pause / Resume** & **Stop**: Pause mid-replay or stop and restore session markers.
  - **Prev / Next**: Step through shots one by one.
  - **Speed**: Cycle `0.5x`, `1x`, and `2x` playback speeds.

---

## 5. MySQL Database Setup & Persistence

### Quick Setup (In-App or Local MySQL / XAMPP)
1. Start a local or LAN **MySQL 8.x** / **MariaDB** server (e.g., **XAMPP Control Panel** → Start **MySQL** on port `3306`).
2. **No manual SQL import required:** On **Test Connection**, **Save & Apply**, or session end, `MySqlSessionRepository` automatically runs `CREATE DATABASE IF NOT EXISTS` and `CREATE TABLE IF NOT EXISTS` for `shooting_sessions` and `session_shots` (if your DB user has privileges). You can still import `Database/schema.sql` manually if preferred.
3. **Configure connection credentials** (never committed to Git):
   - **Option A (In-App `DB` Modal — Recommended):** Click **DB** in the top-right HUD bar (or **DB Settings** in the Analysis banner), enter `Host / IP`, `Port`, `Database Name`, `Username`, and `Password`, then click **Test Connection** and **Save & Apply**.
   - **Option B (`db_config.json` next to `.exe`):** Place `db_config.json` next to `AMI-Shooting-Simulation.exe` (or copy `Assets/StreamingAssets/db_config.example.json` to `Assets/StreamingAssets/db_config.json` in Editor). `.json.txt` aliases created by Notepad are also supported.
   - **Option C (Environment Variables):** Set `AMI_DB_HOST`, `AMI_DB_PORT`, `AMI_DB_NAME`, `AMI_DB_USER`, `AMI_DB_PASSWORD`, and optional `AMI_DB_SSL_MODE`.

**Configuration Precedence (lowest → highest):**
`Built-in defaults` → `StreamingAssets/db_config.json` → `<ExeDir>/db_config.json` → `Application.persistentDataPath/db_config.json` (In-App DB Settings) → `AMI_DB_*` Environment Variables.

### Persistence Behavior & Error Handling
- On session end, `MySqlSessionRepository` saves `shooting_sessions` and `session_shots` inside an async SQL transaction using parameterized queries and `MySqlConnectionStringBuilder` (`AllowPublicKeyRetrieval = true`, `SslMode = Preferred` by default).
- **Trajectory and replay data remain strictly local and are NOT sent to MySQL.**
- The Analysis drawer banner shows **Saved to MySQL** or exact diagnostics including `<host>:<port>/<database> | <configSource>: <reason>`.
- If MySQL is offline or unreachable, the simulation **does not crash**—in-memory results remain available for replay and report export, and **Retry Save** / **DB Settings** let you fix and retry immediately.

---

## 6. Continuous Bidirectional UDP Telemetry

`MultiPortUdpListener` runs continuous non-blocking UDP **Receive (`Rx`)** and **Send (`Tx`)**:

- **Multi-Port Receive (`Rx`):** Listens on configured ports (default: **`5005`**, **`5006`**) using one dedicated background `Thread` per port (`IsBackground = true`, `ReceiveTimeout = 500 ms`).
- **Continuous Send (`Tx`):** Sends non-blocking async UDP JSON packets (`SendAsync`) every `1.0s` (`TELEMETRY` heartbeat with session ID, state, shots, score, remaining time) plus instant event packets (`SHOT`, `STATE`, `PING`, `TARGET_SET`).
- **In-App Controls:** The top-right UDP dock displays live `Tx` / `Rx` / `Err` counters, **`Stream: ON/OFF`**, **`Send Ping`**, and runtime **`TX: [Host] [Port] [Apply]`** fields (default `127.0.0.1:5005` loopback, or point to any external IP/port).
- **Lifecycle & Thread Safety:** Background threads never touch Unity objects; events pass through a bounded `ConcurrentQueue<UdpMessageEvent>` (max 256 queued, 2048-byte payload cap) drained on the main thread, and sockets/threads close cleanly on `OnDisable()` / `OnApplicationQuit()`.
- **Supported Inbound Message Formats:**
  - Plain text: `PING`, `NOTE:<message>`, `START`, `PAUSE`, `RESUME`, `END`
  - JSON: `{"command":"NOTE","detail":"Range telemetry online"}`

### Demonstrating Two-Way UDP Communication
While the simulation is running (in Unity Editor or the standalone `.exe`), set `TX` port in the UDP dock to **`5007`** and click **Apply**, then run:
```bash
python Tools/send_udp_test.py --listen-port 5007
```
PowerShell prints both outbound `[UNITY -> PY]` telemetry arriving on `:5007` and `[PY -> UNITY]` packets streaming continuously to `:5005` / `:5006` (use `--once` for a single 5-packet validation burst).

---

## 7. Exportable & Printable Reports

From the Analysis drawer:
- **Export CSV**: Writes an editable `.csv` file with session metadata, analysis summary, and per-shot rows (CSV formula-safe).
- **Export & Print HTML**: Generates a styled `.html` report from `Assets/StreamingAssets/Templates/session_report_template.html` with an embedded SVG target landing map and opens it in your browser with a **Print / Save PDF** button.
- **Reports Folder**: Opens `Application.persistentDataPath/Reports`.

Sample exported reports are included in `Reports/sample_session_report.csv` and `Reports/sample_session_report.html`.
