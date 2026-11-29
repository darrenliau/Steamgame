# Paper Pushers — Technical Architecture

> Companion to the [Game Design Document](GDD.md). Living document.
>
> **Assumptions (change here if decided otherwise):**
> - Engine: **Unity 6 (LTS), C#** — ✅ decided. (A Godot mapping is kept in [Appendix A](#appendix-a--godot-4-mapping) for reference.)
> - Getting started: [SETUP.md](SETUP.md) walks through build steps 1–3.
> - First mode built: **Slack Off** (team versus). The architecture supports Work Week (co-op) without structural changes.

---

## 1. Goals & Constraints

| Constraint | Architectural consequence |
|---|---|
| Solo developer | Few moving parts, prefer proven libraries, data-driven content (designers = you, so make content editable without code) |
| Up to 10 players online | Host-authoritative networking, low-frequency sync, no physics-heavy replication |
| No server budget | One player hosts; Steam relay handles NAT traversal |
| Friends-only party game | Light anti-cheat is fine — trust clients for movement, validate gameplay on the host |
| Two game modes, more later | Game rules are a pluggable `GameMode`; tasks, Boss, scoring are shared systems configured by data |
| Player-drawn content | Drawings are images synced once, never streamed |

## 2. Tech Stack

| Concern | Choice | Notes |
|---|---|---|
| Engine | Unity 6 LTS | Built-in render pipeline for the greybox; move to URP in the art pass |
| Language | C# | |
| Networking | **FishNet 4.7.4** (pinned) | Free, server-authoritative, good performance, active community |
| Transport | **Multipass** → **Tugboat** (local/LAN) + **FishySteamworks** (Steam relay) | Transport chosen at host/join time by `ConnectionManager`; FishySteamworks is vendored in `Assets/ThirdParty/` |
| Steam API | **Steamworks.NET 2025.165.0** (pinned) | Lobbies, invites, rich presence, achievements, cloud saves, voice |
| Voice chat | Steam Voice → our own 3D `AudioSource` per player | Free. Upgrade path: a dedicated voice plugin if quality/latency disappoints |
| Input | Unity Input System | Keyboard/mouse + gamepad |
| UI | uGUI (or UI Toolkit for menus) | |
| Save data | JSON on disk + Steam Cloud | Cosmetics, drawings, progression |
| Local multiplayer testing | Unity Multiplayer Play Mode (or ParrelSync) | Run several clients from one editor |
| Steam testing | App ID **480** (Spacewar) until our own App ID exists | |

> **Alternative networking:** Netcode for GameObjects + a Steam transport is equally viable. FishNet is chosen for its built-in Steam transport and features like client-side prediction should we need them later. Pick one and do not mix.

## 3. High-Level Overview

```mermaid
flowchart TB
    subgraph Platform["Platform Layer"]
        Steam["SteamService<br/>(lobbies, invites, presence,<br/>achievements, cloud, voice)"]
    end

    subgraph Net["Network Layer"]
        Conn["ConnectionManager<br/>(host / join / disconnect)"]
        FishNet["FishNet + FishySteamworks"]
    end

    subgraph Core["Core Services (persistent)"]
        Events["EventBus"]
        Save["SaveService"]
        Content["ContentDatabase<br/>(ScriptableObjects)"]
        Settings["SettingsService"]
    end

    subgraph Match["Match Systems (host-authoritative)"]
        Mode["GameMode<br/>(SlackOff / WorkWeek)"]
        Clock["ShiftClock"]
        Teams["TeamManager"]
        Tasks["TaskSystem"]
        Boss["BossAI"]
        Noise["NoiseSystem"]
        Score["ScoreSystem"]
        Penalty["PenaltySystem"]
    end

    subgraph Player["Player"]
        Ctrl["PlayerController"]
        Interact["Interactor"]
        Carry["CarrySystem"]
        Look["PlayerAppearance<br/>(drawing + cosmetics)"]
        Voice["ProximityVoice"]
    end

    subgraph Pres["Presentation"]
        UI["UI / HUD"]
        Audio["Audio / VFX"]
        Cam["Camera (1st / 3rd)"]
    end

    Steam --> Conn --> FishNet
    FishNet --> Match
    FishNet --> Player
    Mode --> Clock & Teams & Tasks & Score & Penalty
    Tasks --> Noise --> Boss
    Boss --> Penalty --> Score
    Interact --> Tasks
    Carry --> Tasks
    Match --> Events --> UI & Audio
    Content --> Mode & Tasks & Look
    Save --> Look
```

**Dependency rule:** arrows point *down* the stack. Gameplay systems never call UI directly — they raise events (or change synced state) and the UI listens. This keeps the gameplay testable and the UI replaceable.

## 4. Networking Model

### 4.1 Topology

```mermaid
flowchart LR
    H["Host player<br/>(Server + Client)"]
    C1["Client 2"] & C2["Client 3"] & C3["... Client 10"]
    R(("Steam Relay"))
    C1 <--> R
    C2 <--> R
    C3 <--> R
    R <--> H
```

- The **host** runs the authoritative game simulation *and* plays as a normal client.
- Clients connect through **Steam Networking Sockets** using the host's SteamID — no IP addresses, no port forwarding.
- **If the host leaves, the match ends** (everyone returns to the menu). Host migration is out of scope — it is expensive to build and rare in friend lobbies.

### 4.2 Authority — who decides what

| Thing | Authority | Why |
|---|---|---|
| Player movement & camera | **Owning client** (client-authoritative, host sanity-checks speed/teleports) | Responsive feel without prediction code; cheating is not a concern among friends |
| Interactions (start/stop task, pick up item) | **Host** — client sends a request, host validates | Prevents two players grabbing the same cake |
| Task progress & completion | **Host** | Single source of truth for scoring |
| Carried items | **Host** owns; item attaches to carrier's hand, kinematic while held | Avoids networked rigidbody fights |
| Boss AI (movement, perception, decisions) | **Host only**; clients receive position + state | AI runs in one place; clients just render it |
| Score, warnings, clock, teams | **Host** (synced variables) | |
| Appearance (drawing, cosmetics) | **Owning client** submits; host relays & stores for late joiners | |
| Voice | Peer data relayed via host; played back positionally on each client | |

### 4.3 Communication patterns (FishNet terms)

| Pattern | Used for |
|---|---|
| `[ServerRpc]` | Client → host requests: `RequestInteract(targetId)`, `RequestDrop()`, `SubmitAppearance(bytes)` |
| `[ObserversRpc]` | Host → everyone one-off events: `TaskCompleted`, `PlayerCaught`, `PlayNoise` |
| `[TargetRpc]` | Host → one client: "your Slacker List", "you got a warning" |
| `SyncVar` / `SyncList` / `SyncDictionary` | Persistent state: scores, clock, Boss state, task progress, team rosters |
| `NetworkTransform` | Players (client-owned), Boss and items (host-owned) at ~15–20 Hz |

**Rule of thumb:** *state* goes in Sync types (late joiners get it automatically); *moments* (sounds, VFX, popups) go in Rpcs.

### 4.4 Bandwidth budget (10 players, rough)

| Stream | Estimate |
|---|---|
| 10 player transforms @ 20 Hz | ~4 KB/s total |
| Boss + ~20 active items | ~1–2 KB/s |
| Game state changes | < 1 KB/s |
| Voice (only while talking, ~2–3 speakers at once) | ~3–5 KB/s per speaker |
| Drawings (one-time, per player join/update) | ~10–40 KB each, compressed PNG |

Well within a home connection for the host. The main thing to avoid is syncing physics every frame.

## 5. Scene & Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Boot
    Boot --> MainMenu: services initialised
    MainMenu --> Lobby: Host / Join via Steam invite
    Lobby --> Match: host starts shift
    Match --> Results: 17:00 or win/lose
    Results --> Lobby: play again
    Lobby --> MainMenu: leave
    Match --> MainMenu: host disconnected
```

| Scene | Contents |
|---|---|
| **Boot** | Persistent `DontDestroyOnLoad` services: `SteamService`, `ConnectionManager`, `SaveService`, `SettingsService`, `ContentDatabase`. Loads MainMenu. |
| **MainMenu** | Host / Join / Customise (drawing + dress-up, offline) / Settings |
| **Lobby** | A small break-room space. Players walk around, pick teams, change look. Host picks mode + office. |
| **Office_*** | The play level (e.g. `Office_PaperclipCo`). Contains level geometry, task stations, Boss patrol waypoints, zone volumes. Match systems spawn here. |
| **Results** | Can be an overlay in the Office scene to avoid a load — show scores, awards, caught replays. |

Scene loading is **host-driven** through FishNet's scene manager so all clients load together.

## 6. Core Systems

### 6.1 Game Mode (the rules plug-in)

Each mode is a class that configures the shared systems. Adding a mode = adding one class + data, not touching systems.

```csharp
public abstract class GameMode : NetworkBehaviour
{
    public abstract GameModeDefinition Definition { get; }

    // Setup
    public abstract void AssignTeams(IReadOnlyList<PlayerInfo> players);   // SlackOff: 2 teams; WorkWeek: 1 team + departments
    public abstract ITaskSource CreateTaskSource();                         // where tasks come from

    // Rules
    public abstract void OnTaskCompleted(TaskInstance task, TeamId team);
    public abstract void OnPlayerCaught(PlayerInfo player, TaskInstance task);
    public abstract MatchResult? CheckEndCondition(ShiftClock clock, ScoreSystem score);
}
```

| | `SlackOffMode` | `WorkWeekMode` |
|---|---|---|
| Teams | 2 teams, auto-balanced | 1 team, players get departments |
| Task source | Per-team rotating Slacker Lists + contested tasks | Ticket queue on the Admin board |
| Boss caught | −points, warning, reset task | −productivity, warning |
| End | 17:00 → highest Slack Points wins | 17:00 → quota met? Week progress |

### 6.2 Task System (shared by both modes)

Tasks are **data** (ScriptableObjects) executed by a generic runtime. A "Microwave Fish" and an "Onboard the New Hire" are the same code, different data.

```mermaid
classDiagram
    class TaskDefinition {
        <<ScriptableObject>>
        string id
        string displayName
        int points
        bool isForbidden
        TaskStep[] steps
        Requirement requirements
        NoiseProfile noise
    }
    class TaskStep {
        StationType station
        ItemDefinition requiredItem
        float holdDuration
        int playersRequired
        MinigameDefinition minigame
    }
    class TaskInstance {
        TaskDefinition def
        TeamId owner
        int currentStep
        float progress
        TaskState state
    }
    class TaskStation {
        <<NetworkBehaviour>>
        StationType type
        IInteractable
    }
    TaskDefinition "1" --> "*" TaskStep
    TaskInstance --> TaskDefinition
    TaskStep ..> TaskStation : performed at
```

- **TaskDefinition** — what the task is (steps, points, noise, requirements like team/department/player count).
- **TaskInstance** — a live task in this match (host-owned, progress synced).
- **TaskStation** — a place in the level where steps happen (microwave, copier, desk, closet). Stations know nothing about specific tasks; they just report "player X is using me for Y seconds".
- **ITaskSource** — the mode's way of handing out tasks (Slacker List vs. Admin board).

### 6.3 Interaction & Carry

- `IInteractable` on anything usable: `CanInteract(player)`, `GetPrompt()`, `Interact()`, `HoldInteract(delta)`.
- **Interactor** (on the player) raycasts from the camera, shows the prompt, sends `RequestInteract` to host.
- **CarrySystem**: one item per player; heavy items (`playersRequired = 2`) become carryable only when two players hold them. Held items are parented to the hand socket and kinematic. Dropped items get simple physics on the host only.
- Items have flags like `isContraband` (Boss notices) and `isSmelly` (emits smell noise).

### 6.4 Boss AI (host only)

```mermaid
stateDiagram-v2
    [*] --> Patrol
    Patrol --> Investigate: suspicion full / noise / snitch tip
    Investigate --> Confront: sees forbidden act
    Investigate --> Patrol: nothing found (timeout)
    Patrol --> Confront: sees forbidden act directly
    Confront --> Lecture: catches player
    Lecture --> Patrol: penalty applied
    Patrol --> Distracted: fire alarm / phone ring
    Distracted --> Patrol: timeout
```

- **Movement:** Unity `NavMeshAgent` along patrol waypoints. Speed + check frequency scale with `ShiftClock`.
- **Perception (`BossPerception`):**
  - *Vision:* cone + raycast line-of-sight to players. A player is "suspicious" if doing a forbidden task, holding contraband, or in a forbidden zone — and *not* in Look Busy.
  - *Hearing:* subscribes to `NoiseSystem`; loudness falls off with distance and walls.
  - *Smell:* smelly items/zones register as long-lived low noise.
- **Suspicion meter:** accumulates from perception; decays over time; full → Investigate. Synced so clients can render the meter above his head.
- **Catch:** on Confront within range → host calls `GameMode.OnPlayerCaught` → `PenaltySystem` applies points loss / warning / HR timeout.

### 6.5 Noise System

A host-side event bus: `NoiseSystem.Emit(position, loudness, type, sourceTeam)`. Tasks and items emit noise; the Boss listens; clients receive `PlayNoise` Rpcs for audio/VFX. One system → stealth, audio, and gameplay stay consistent.

### 6.6 Score, Penalty & Clock

- **ShiftClock** — synced game time 09:00→17:00 (maps to ~10–15 real minutes). Raises `OnHourChanged` for escalation.
- **ScoreSystem** — `SyncDictionary<TeamId, int>`; applies multipliers (e.g. odd-team bonus).
- **PenaltySystem** — warnings per player; at 3 → HR timeout (player teleported to HR office, controls locked, timer).
- **AwardTracker** — listens to events and counts stats for the end-of-match awards.

### 6.7 Player Appearance (drawing + dress-up)

```mermaid
sequenceDiagram
    participant P as Player (client)
    participant H as Host
    participant O as Other clients
    P->>P: Draw face on 256×256 canvas (local, offline)
    P->>P: Encode PNG (~10–40 KB), save locally + Steam Cloud
    P->>H: SubmitAppearance(cosmeticIds, png bytes)
    H->>H: Validate size, store in AppearanceRegistry
    H->>O: Broadcast appearance (chunked)
    Note over H,O: Late joiner → host sends all stored appearances on connect
    O->>O: Decode PNG → Texture2D → apply to paper head material
```

- **Drawing tool:** a `Texture2D` canvas painted via CPU brush stamps (simple, good enough at 256²). Palette-limited.
- **Cosmetics:** referenced by **ID only** (`"hat_pillow"`, colour index). The client has all cosmetic assets; nothing but IDs crosses the network.
- **Privacy/safety:** local setting "hide custom drawings" swaps every texture for a default face on that client only.

### 6.8 Proximity Voice

1. Each client captures mic via Steam Voice (compressed) while push-to-talk / voice activity is on.
2. Sends packets to host → host relays to all other clients (unreliable channel).
3. Each client decompresses and plays through an `AudioSource` attached to the speaker's avatar, with 3D rolloff + a low-pass filter when occluded by walls.
4. Special channels: **PA system** (2D, global) and **desk phone** (2D between two players).

### 6.9 Persistence

| Data | Where | Synced? |
|---|---|---|
| Drawings (face, badge) | Local JSON/PNG + Steam Cloud | Sent to lobby on join |
| Unlocked cosmetics, Promotion Points, titles | Local JSON + Steam Cloud | Only equipped IDs sent |
| Settings (audio, controls, hide drawings) | Local | No |
| Achievements | Steam | — |

Progression is **client-side**. In a friends game this is fine; it only gates cosmetics.

## 7. Data-Driven Content

All tunable content lives in ScriptableObjects under `Assets/_Project/Data/`, loaded through `ContentDatabase` by ID:

| Asset type | Examples |
|---|---|
| `GameModeDefinition` | Slack Off settings: match length, team count, Slacker List size, multipliers |
| `TaskDefinition` | Microwave Fish, Power Nap, Steal the Stapler |
| `ItemDefinition` | Fish, Cake, Pizza Box, Red Stapler (contraband/smelly/heavy flags) |
| `CosmeticDefinition` | Hats, ties, mugs (slot, prefab, unlock cost) |
| `OfficeDefinition` | Scene name, display name, supported modes, player limits |
| `BossProfile` | Speeds, vision angle/range, suspicion rates, escalation curve |

Balancing the game = editing data, not code.

## 8. Project Structure

```
Assets/
└── _Project/
    ├── Scripts/
    │   ├── Core/            # EventBus, ServiceLocator, SaveService, Settings, ContentDatabase
    │   ├── Platform/        # SteamService, achievements, rich presence
    │   ├── Networking/      # ConnectionManager, lobby flow, scene loading
    │   ├── GameModes/       # GameMode base, SlackOffMode, WorkWeekMode
    │   ├── Match/           # ShiftClock, TeamManager, ScoreSystem, PenaltySystem, AwardTracker
    │   ├── Tasks/           # TaskDefinition, TaskInstance, TaskStation, task sources
    │   ├── Interaction/     # IInteractable, Interactor, CarrySystem, items
    │   ├── AI/              # BossAI, BossPerception, NoiseSystem
    │   ├── Player/          # PlayerController, camera, Look Busy, emotes
    │   ├── Appearance/      # Drawing tool, AppearanceRegistry, cosmetics
    │   ├── Voice/           # Capture, relay, positional playback, PA/phone
    │   └── UI/              # HUD, menus, results, prompts
    ├── Data/                # ScriptableObject assets (tasks, items, cosmetics, modes, offices)
    ├── Prefabs/
    ├── Scenes/              # Boot, MainMenu, Lobby, Office_PaperclipCo
    ├── Art/
    └── Audio/
```

Use **Assembly Definitions** per top-level folder (e.g. `Core`, `Gameplay`, `UI`) to keep compile times down and enforce the dependency rule.

## 9. Build Order (maps to GDD Roadmap)

Each step should be playable before moving on.

| # | Milestone | Systems |
|---|---|---|
| 1 | **Walk around** | Boot scene, PlayerController (1st/3rd camera), greybox office |
| 2 | **Two players see each other** | FishNet + local testing (Multiplayer Play Mode), NetworkTransform |
| 3 | **Join a friend over Steam** | SteamService, lobby, invite, FishySteamworks, App ID 480 |
| 4 | **Do a thing** | IInteractable, Interactor, TaskStation, 1 TaskDefinition, host validation |
| 5 | **Carry a thing** | CarrySystem, items, 2-person heavy item |
| 6 | **Teams & score** | TeamManager, ScoreSystem, ShiftClock, SlackOffMode, results overlay |
| 7 | **The Boss** | NavMesh patrol, vision, NoiseSystem, suspicion, catch → PenaltySystem |
| 8 | **Talk** | Proximity voice |
| 9 | **Be yourself** | Drawing tool + appearance sync |
| 10 | **Slack Off MVP** | 6–8 forbidden tasks, contested tasks, snitch/distract, 10-player playtest |
| 11 | **Work Week** | WorkWeekMode, departments, ticket board — reusing everything above |

Steps 1–3 are the riskiest (networking + Steam). Do them first so problems appear early.

## 10. Testing Strategy

- **Local multi-client:** Unity Multiplayer Play Mode / ParrelSync for 2–4 instances in the editor.
- **Steam testing:** two Steam accounts on two machines (or a friend) using App ID 480.
- **Network conditions:** FishNet's latency simulator — test at 150 ms + 2% loss.
- **10-player load:** headless build bots that walk and spam interactions, to check host CPU and bandwidth.
- **Weekly friend playtests** from milestone 6 onward — the real test of "is it fun".
- **Unit tests** (Unity Test Framework) for pure logic: scoring, penalty rules, task progression, game-mode end conditions.

## 11. Key Decisions Log

| Decision | Choice | Alternatives considered | Reason |
|---|---|---|---|
| Hosting | Player-hosted via Steam relay | Dedicated servers | No running cost; fine for friend lobbies |
| Movement authority | Client-authoritative | Server-authoritative + prediction | Much simpler; low cheating risk among friends |
| Host migration | Not supported | Migrate on host leave | High complexity, low value |
| Physics | Kinematic carried items, host-only drop physics | Fully networked rigidbodies | Bandwidth + desync risk at 10 players |
| Tasks | Data-driven ScriptableObjects | Hard-coded per task | Fast iteration, both modes share it |
| Drawings | PNG sent once | Stroke streaming | Simple, small, late-joiner friendly |

---

## Appendix A — Godot 4 Mapping

If the engine switches to Godot, the architecture holds; only the building blocks change.

| Unity / FishNet | Godot 4 |
|---|---|
| FishNet + FishySteamworks | High-level Multiplayer API + **GodotSteam** (SteamMultiplayerPeer) |
| `[ServerRpc]` / `[ObserversRpc]` | `@rpc("any_peer")` / `@rpc("authority", "call_local")` |
| `SyncVar` / `NetworkTransform` | `MultiplayerSynchronizer` |
| Network spawning | `MultiplayerSpawner` |
| ScriptableObject | Custom `Resource` (`.tres`) |
| `DontDestroyOnLoad` services | Autoload singletons |
| NavMeshAgent | `NavigationAgent3D` |
| Assembly Definitions | Folder conventions (no equivalent) |
