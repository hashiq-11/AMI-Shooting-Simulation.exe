# AMI 3D Shooting Simulation (Unity)

A complete 3D shooting simulation built in Unity with session lifecycle controls, concentric circle target scoring, local trajectory recording & replay, shot analysis, MySQL result persistence, multi-port threaded UDP listening, and exportable/printable session reports.

---

## 1. Architecture Overview

| Module | Scripts | Responsibility |
| :--- | :--- | :--- |
| **Core & Models** | `Assets/Scripts/Core/SimulationModels.cs`, `SessionManager.cs` | Session state machine (`Ready`, `Active`, `Paused`, `Ended`), 60s timer, 10-shot cap, and coordination. |
| **Target & Scoring** | `Assets/Scripts/Core/TargetController.cs` | 3D circle target, local XY radial hit evaluation, procedural ring texture, numbered 3D bullet markers. |
| **Mouse Firing** | `Assets/Scripts/Core/ShooterController.cs` | Unity Input System (`Mouse.current`) raycasting, live `LineRenderer` tracers, shot recording. |
| **Replay** | `Assets/Scripts/Replay/ReplayController.cs` | Non-destructive local replay of recorded shots in order with projectile animation, trails, markers, and timing. |
| **Shot Analysis** | `Assets/Scripts/Analysis/ShotAnalyzer.cs` | Computes accuracy %, score verification (`sum == total`), average score, best shot, and mean radial error. |
| **MySQL Persistence** | `Assets/Scripts/Persistence/DatabaseConfigLoader.cs`, `MySqlSessionRepository.cs` | Async transactional MySQL save via `MySqlConnector` (excludes local trajectory/replay data). |
| **UDP Listener** | `Assets/Scripts/Networking/MultiPortUdpListener.cs` | Background-thread `UdpClient` listeners on multiple ports with `ConcurrentQueue` main-thread marshalling. |
| **Reporting** | `Assets/Scripts/Reporting/SessionReportExporter.cs` | Exports editable CSV and printable HTML (with SVG target landing map) from the build. |
| **UI & Scene Setup** | `Assets/Scripts/UI/SimulationHUDController.cs`, `Assets/Editor/ShootingRangeSceneSetup.cs` | Complete HUD, modals, analysis/replay controls, and automated scene/build generator. |

---

## 2. Target Zones & Scoring Rules

The 3D `CircleTarget` has a **0.75 m radius** (1.5 m diameter) with five concentric scoring zones evaluated in the target's local XY plane:

| Zone | Max Radius (m) | Points | Color |
| :--- | :--- | :--- | :--- |
| **Bullseye (10)** | `0.12 m` | `10` | Red |
| **Inner (8)** | `0.27 m` | `8` | Yellow |
| **Middle (6)** | `0.43 m` | `6` | Blue |
| **Outer (4)** | `0.59 m` | `4` | Dark Slate |
| **Edge (2)** | `0.75 m` | `2` | Light Gray |
| **Outside / Off-Target** | `> 0.75 m` or missed collider | `0` | Marked `Miss` |

---

## 3. Running a Session

1. Launch the standalone build (`Builds/Windows/AMI-Shooting-Simulation.exe`) or open `Assets/Scenes/ShootingRange.unity` in Unity and enter **Play Mode**.
2. Optionally edit the placeholder shooter name (default: `Shooter_01`) in the top-left field.
3. Click **Start** to begin a 60-second, 10-shot session.
4. **Left-click** anywhere in the 3D viewport to fire. UI clicks are ignored by the weapon raycaster.
   - Shots cannot be recorded before `Start`, while `Paused`, after `Ended`, or after 10 shots.
5. Use **Pause** / **Resume** to freeze/unfreeze the timer and firing without losing shots or score.
6. Use **Restart** to reset the scenario; a confirmation modal warns that current progress will be discarded.
7. The session ends automatically when **60 seconds expire**, **10 shots are fired**, or you click **End**.

---

## 4. Replay & Shot Analysis

When a session ends, the **Session Analysis, Replay & Reporting** panel opens automatically (and can be toggled from the top bar):

- **Shot Analysis**: Displays total score, verified sum of individual shot scores (`Match: True`), hits/misses, accuracy %, average points/shot, best shot, mean radial error, and a per-shot breakdown table.
- **Trajectory & Replay Relationship**: Each `ShotRecord` stores `firingOrigin`, `impactWorldPosition`, `trajectoryPoints` (sampled path), `elapsedSeconds`, and `targetLocalPosition` locally in memory. `ReplayController` reads this list without modifying it.
- **Replay Controls**:
  - **Play Replay**: Reproduces shots `1..N` in original order using recorded `elapsedSeconds` pacing, animating a projectile and `LineRenderer` trail to each impact and spawning numbered markers.
  - **Pause / Resume** & **Stop**: Pause mid-replay or stop and restore all session markers.
  - **Prev / Next**: Step through shots one by one.
  - **Speed**: Cycle `0.5x`, `1x`, and `2x` playback speeds.

---

## 5. MySQL Database Setup & Persistence

### Local Setup
1. Install and start a local **MySQL 8.x** (or MariaDB) server.
2. Run the schema script to create the database and tables:
   ```bash
   mysql -u root -p < Database/schema.sql
   ```
3. Configure credentials **without committing secrets**:
   - **Option A (Config File)**: Copy `Assets/StreamingAssets/db_config.example.json` to `Assets/StreamingAssets/db_config.json` (gitignored) and fill in your local password.
   - **Option B (Environment Variables)**: Set `AMI_DB_HOST`, `AMI_DB_PORT`, `AMI_DB_NAME`, `AMI_DB_USER`, and `AMI_DB_PASSWORD`.

### Behavior & Error Handling
- On session end, `MySqlSessionRepository` saves `shooting_sessions` and `session_shots` in a transaction.
- **Trajectory and replay data are NOT sent to MySQL.**
- The UI banner clearly indicates **Saved to MySQL** or **MySQL Save Failed: &lt;reason&gt;**.
- If MySQL is offline or credentials fail, the simulation **does not crash**, in-memory session results are preserved for replay and report export, and a **Retry Save** button appears.

---

## 6. Multi-Port UDP Listener

`MultiPortUdpListener` listens on multiple configured ports (default: **`5005`**, **`5006`**) using one dedicated background `Thread` per port (`IsBackground = true`, `ReceiveTimeout = 500 ms`).

- **Main-Thread Safety**: Background threads never touch Unity objects. Received packets, malformed-packet warnings, and socket errors are pushed to a `ConcurrentQueue<UdpMessageEvent>` and drained on the main thread in `Update()`.
- **Lifecycle**: Starts automatically in `OnEnable()` and cleanly closes all `UdpClient` sockets and joins worker threads in `OnDisable()` / `OnApplicationQuit()`.
- **Supported Message Formats**:
  - Plain text: `PING`, `NOTE:<message>`, `START`, `PAUSE`, `RESUME`, `END`
  - JSON: `{"command":"NOTE","detail":"Range telemetry online"}`
- **Error Handling**: Empty datagrams, invalid JSON, and socket errors increment the error counter and log safely to the on-screen UDP Monitor without crashing or blocking.

### Demonstrating Non-Blocking UDP Reception
While a session is running in Unity, run the included test script:
```bash
python Tools/send_udp_test.py
```
The UDP Monitor panel (bottom-right) updates live on ports `5005` and `5006` while the 3D simulation continues running smoothly.

---

## 7. Exportable & Printable Reports

From the Analysis panel, click:
- **Export CSV**: Writes an editable `.csv` file with session metadata, analysis summary, and per-shot rows.
- **Export & Print HTML**: Writes a styled `.html` report with an embedded SVG target landing map and opens it in your default browser with a **Print / Save PDF** button.
- **Open Reports Folder**: Opens `Application.persistentDataPath/Reports`.

Sample exported reports are included in `Reports/sample_session_report.csv` and `Reports/sample_session_report.html`.
