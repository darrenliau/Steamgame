# Paper Pushers — Setup Guide (Milestones 1–3)

> Companion to [ARCHITECTURE.md](ARCHITECTURE.md) §9 (Build Order).
> **Goal:** by the end of this guide you can **join a friend over Steam and both walk around a greybox office**.

The Unity project lives in [`PaperPushers/`](../PaperPushers). The code for milestones 1–3 is already written. Your job is to open it, generate the scene with one menu click, and test.

| Milestone | You'll be able to… | Rough time |
|---|---|---|
| 0. Open the project | Unity opens the project and downloads its packages | 30–60 min |
| 1. Walk around | Host alone, walk/jump/sprint, 1st ⇄ 3rd person camera | 15 min |
| 2. Two players | Run two copies in the editor and see each other move | 20 min |
| 3. Steam | Invite a friend through Steam and play together | 1–2 h |

Each milestone ends with a **✅ Checkpoint**. Don't move on until it passes, and **commit after every checkpoint**.

---

## 0. Open the Project

### 0.1 Install the tools

| Tool | Notes |
|---|---|
| **Unity Hub** | https://unity.com/download |
| **Unity 6.6** | Hub → *Installs* → *Install Editor* → **6000.6.11f1** (the exact version is in `PaperPushers/ProjectSettings/ProjectVersion.txt`). Windows Build Support is included on Windows; add Mac/Linux if wanted, and **Visual Studio Community** if you have no IDE. |
| **Git** | https://git-scm.com — **must be on your PATH**: Unity uses it to download FishNet and Steamworks.NET. |
| **IDE** | Visual Studio, VS Code (C# Dev Kit + Unity extension) or Rider. Set it in *Edit → Preferences → External Tools*. |
| **Steam** | Installed and logged in. Milestone 3 also needs **a second PC with a different Steam account** that is your Steam friend. |

### 0.2 Open it

1. Clone this repo and check out the development branch.
2. Unity Hub → **Projects → Add → Add project from disk** → select the **`PaperPushers`** folder inside the repo.
3. If Hub asks which editor version to use, pick **6000.6.11f1**.
4. Open it. The first import takes a while — Unity downloads:
   - **FishNet 4.7.3** (networking)
   - **Steamworks.NET 2025.165.0** (Steam API)
   - Input System, uGUI

   These versions are pinned in `PaperPushers/Packages/manifest.json`.
5. *Active Input Handling* is already set to **Input System** in the committed project settings. If Unity still asks **"enable the new Input System backends?"** → **Yes**.

> The **FishySteamworks** transport is already included in `Assets/ThirdParty/FishySteamworks/` — no `.unitypackage` to import.

### 0.3 Commit the generated files

Unity creates `ProjectSettings/`, `Packages/packages-lock.json` and `.meta` files on first open. These belong in git (the root `.gitignore` already excludes `Library/`, `Temp/`, `Logs/` etc.):

```bash
git add PaperPushers
git commit -m "First open of Unity project"
```

**✅ Checkpoint 0:** the **Console** has no red errors, and there's a **Paper Pushers** menu in the top menu bar.

---

## 1. Milestone 1 — Walk Around

### 1.1 Generate the dev scene

Menu: **Paper Pushers → Setup → Build Dev Scene**

This creates (and can safely re-create at any time):

| Generated | What it is |
|---|---|
| `Assets/_Project/Scenes/Office_PaperclipCo.unity` | Greybox office: open-plan desks, meeting room, the Boss's office, break room (fridge + microwave), supply closet, reception, copier. Added to the build's scene list. |
| `Assets/_Project/Prefabs/Player.prefab` | Capsule worker with a "nose" (shows facing), name tag, camera rig, `NetworkObject`, `NetworkTransform` (client authoritative), `PlayerController`, `PlayerIdentity`. |
| `NetworkManager` object in the scene | FishNet `NetworkManager` + **Multipass** transport wrapping **Tugboat** (local/LAN) and **FishySteamworks** (Steam, peer-to-peer relay), `PlayerSpawner` with 10 spawn points, our `ConnectionManager` and `DevMenu`. |
| `Steam` object in the scene | `SteamBootstrap` (starts Steam) + `SteamLobby` (create / invite / join). |
| `Assets/_Project/Materials/*.mat` | Flat colours for the greybox. |
| Player Settings | Run in background (needed for multi-instance testing), 1280×720 windowed, product name. |

### 1.2 Play

1. Open `Assets/_Project/Scenes/Office_PaperclipCo.unity`.
2. Press **Play**.
3. In the **Dev Menu** (top-left) click **Host** under *Local / LAN*.

**Controls:** `WASD` move · `Shift` sprint · `Space` jump · mouse look · `V` 1st/3rd person · `Esc` free the mouse (click the game to re-capture) · `F1` hide/show the Dev Menu.

**✅ Checkpoint 1:** you spawn in the middle of the office, can walk/sprint/jump, look around, and `V` shows your coloured capsule in third person. `Esc` then **Leave** returns you to the overview camera. **Commit.**

---

## 2. Milestone 2 — Two Players See Each Other

1. *Window → Package Manager* → **Unity Registry** → **Multiplayer Play Mode** → **Install**.
2. *Window → Multiplayer → Multiplayer Play Mode* → tick **Player 2** (first boot takes a minute).
3. Press **Play**.
4. Main editor: **Host**. Player 2 window: **Join** (address `localhost`).

**✅ Checkpoint 2:**
- Each window controls only its own capsule.
- Each sees the other move and turn, in a different colour, with a name tag overhead.
- Only one camera is active per window.
- Clicking **Leave** in Player 2 removes its capsule from the host's view.

**Commit.**

> **LAN test with a second PC:** host on PC A, then on PC B type PC A's local IP (e.g. `192.168.1.20`) into the Join box. Allow the game through the firewall if prompted (UDP port 7770).

---

## 3. Milestone 3 — Join a Friend over Steam

During development we use Valve's public test app **Spacewar (App ID 480)** — `PaperPushers/steam_appid.txt` already contains `480`. Friends will see you "playing Spacewar"; that's expected until you register your own App ID.

### How it works

```mermaid
sequenceDiagram
    participant A as Host (PC A)
    participant S as Steam
    participant B as Friend (PC B)
    A->>S: CreateLobby(FriendsOnly, 10)
    S-->>A: LobbyCreated
    A->>S: SetLobbyData("HostAddress", my SteamID)
    A->>A: ConnectionManager.HostSteam() — server + client on FishySteamworks
    A->>S: Invite friend (overlay)
    S-->>B: Invite appears in Steam chat
    B->>S: Accept → JoinLobby
    S-->>B: LobbyEnter
    B->>S: GetLobbyData("HostAddress")
    B->>A: ConnectionManager.JoinSteam(hostId) via Steam relay
```

### 3.1 Quick editor check

Press **Play** with Steam running. The Dev Menu should say **"Signed in as &lt;your Steam name&gt;"**. If it says *Steam not available*, see troubleshooting below.

### 3.2 Make a build

1. *File → Build Profiles* → **Windows** (or your OS) → **Build** into `PaperPushers/Builds/Windows/` (git-ignored).
2. A post-build step copies `steam_appid.txt` next to the `.exe` automatically (Console logs `[Build] Copied steam_appid.txt`).
3. Zip the build folder and send it to your friend (or copy it to your second PC).

### 3.3 Test with a friend

1. **Both PCs:** Steam running, **different** accounts, and you're **Steam friends**.
2. **Friend (PC B):** start the game first and leave it on the menu.
3. **You (PC A):** start the build → **Host Steam Lobby** → **Invite Friends** → pick your friend.
   - Hosting from the **editor** works too, but the invite overlay doesn't — your friend can instead right-click you in their Steam friends list → **Join Game**.
4. **Friend:** accept the invite in Steam chat.

**✅ Checkpoint 3:** your friend spawns in the office, you see each other's name tags and movement. 🎉 **Commit and push.**

> Two copies on the **same PC** can't connect over Steam — use the Local section (Milestone 2) for same-PC tests.

---

## 4. Troubleshooting

| Symptom | Fix |
|---|---|
| Package errors on first open mentioning git | Git isn't installed or not on PATH. Install it, restart Unity Hub, reopen. |
| Red compile errors in our scripts | Copy the first error from the Console and share it. Check you're on the editor version in `ProjectVersion.txt`. |
| Compile errors inside `FishNet/Runtime/Plugins/Yak` | You're on FishNet **4.7.4**, whose public release ships broken Yak transport code. Keep the manifest pinned to **4.7.3**. |
| No **Paper Pushers** menu | Scripts didn't compile — fix Console errors first. |
| Setup logs *"has no serialized field …"* | A library changed a field name. Set that field by hand in the inspector (the log names it). |
| Spawning fails: prefab not registered | Run *Tools → Fish-Networking → Utility → Refresh Default Prefabs*, then Play again. |
| Can't click the Dev Menu | Press `Esc` to free the mouse. |
| Both windows move the same capsule / see through each other's eyes | Re-run *Build Dev Scene* — the Player prefab is miswired. |
| *Steam not available* in Dev Menu | Steam client not running/logged in, or `steam_appid.txt` missing (project root for the editor; next to the `.exe` for builds). Restart the game after fixing. |
| `DllNotFoundException: steam_api` | Steamworks.NET's native plugin didn't import — reimport the package; check you're building for Windows/macOS/Linux. |
| Invite button does nothing | Expected in the editor (no overlay). In a build, make sure the Steam overlay is enabled in Steam settings. |
| Friend accepts invite but nothing happens | Check their Console/log for `[SteamLobby]` lines. Both must use the same build. |
| Friend joins lobby but never spawns | Check the host's log for `[Connection]` errors; make sure the host build isn't blocked by a firewall prompt. |

Player logs for builds: `%USERPROFILE%\AppData\LocalLow\Paper Pushers Team\Paper Pushers\Player.log` (Windows).

---

## 4b. Automated Testing

Close the Unity editor, then from the repo root:

```powershell
powershell -ExecutionPolicy Bypass -File Tools\run-tests.ps1
```

| What runs | Covers | Output |
|---|---|---|
| Edit-mode tests | Assembly wiring, `ConnectionManager` guards | `TestResults/editmode.xml` |
| Play-mode `HostSmokeTests` | Host → one owned player → Leave | `TestResults/playmode.xml` |
| Play-mode `Checkpoint1Tests` | **Checkpoint 1** with simulated keyboard/mouse: walk, sprint, mouse look, `V`, jump, Leave | `TestResults/Captures/Checkpoint1/` — `.mp4` + `shots/*.png` |
| `Tools/run-checkpoint2.ps1` | **Checkpoint 2**: two builds on this PC, host + client bots, 11 checks from their logs | `TestResults/Captures/Checkpoint2/` — host/client/side-by-side `.mp4`, shots, logs |

The Checkpoint 2 run opens two small game windows for ~25 s (your mouse stays free). Windows may ask to allow *PaperPushers* through the firewall the first time — local tests work either way.

**Checkpoint 3 (Steam) still needs two PCs** with two Steam accounts that are friends.

Run a bot yourself, e.g. a host that records itself: `PaperPushers.exe -autohost -bot circle-right -capture C:\temp\run -quitAfter 30` (all options are listed in `AutoPilot.cs`).

## 5. Code Map

| File | Role |
|---|---|
| `Scripts/Platform/SteamBootstrap.cs` | Initialises Steam once, pumps callbacks, exposes your Steam name/ID. Game still runs if Steam is missing. |
| `Scripts/Networking/ConnectionManager.cs` | The only place that starts/stops networking: `HostLocal`, `JoinLocal`, `HostSteam`, `JoinSteam`, `Disconnect`. Picks the transport inside Multipass. |
| `Scripts/Networking/SteamLobby.cs` | Friends-only lobby: create, invite, join from invite or `+connect_lobby` launch argument, leave when the host disconnects. |
| `Scripts/Networking/DevMenu.cs` | Temporary IMGUI menu (F1). |
| `Scripts/Player/PlayerController.cs` | Owner-only movement and camera (client-authoritative). |
| `Scripts/Player/PlayerIdentity.cs` | Synced display name (Steam name), name tag, per-player colour. |
| `Scripts/Player/PlayerInputReader.cs` | Keyboard/mouse reading that works with either Unity input backend. |
| `Editor/DevSceneBuilder.cs` | The *Build Dev Scene* menu. |
| `Editor/SteamAppIdPostBuild.cs` | Copies `steam_appid.txt` into test builds. |
| `Scripts/Diagnostics/FrameRecorder.cs` | Saves PNG frames + screenshots (camera in tests, whole window in builds). |
| `Scripts/Diagnostics/AutoPilot.cs` | Command-line bot for builds (`-autohost`, `-autojoin`, `-bot`, `-capture`, …). |
| `Editor/CaptureEncoder.cs` | Frames → `.mp4` (and side-by-side), via Unity's built-in encoder. |
| `Shaders/WorldText.shader` | Depth-tested, one-sided 3D text for signs and name tags. |
| `Tests/EditMode`, `Tests/PlayMode` | Automated tests (see §4b). |
| `../Tools/run-tests.ps1`, `../Tools/run-checkpoint2.ps1` | Run everything / the two-instance bot test. |

## 6. Known Limitations

- **Compiled, not yet play-tested.** The code compiles cleanly in Unity 6000.6.11f1 with FishNet 4.7.3, FishySteamworks 4.1.1 and Steamworks.NET 2025.165.0. Checkpoints 1–3 below still need a human run.
- **Built-in render pipeline** for now (simplest setup). Switching to URP is part of the later art pass.
- **If the host leaves, the session ends** (no host migration — by design, ARCHITECTURE.md §11).
- The Dev Menu is a placeholder for a real main menu.

## 7. What's Next

Architecture build steps 1–3 are done. Next (ARCHITECTURE.md §9):

- **Step 4 — Do a thing:** `IInteractable`, an `Interactor` (look-at + prompt), a `TaskStation`, the first `TaskDefinition` — *Power Nap* in the supply closet.
- **Step 5 — Carry a thing:** `CarrySystem` + the fish 🐟 from the break-room fridge.
