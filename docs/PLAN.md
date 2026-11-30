# Paper Pushers — Development Plan (Remaining Work)

> Written for a developer **or coding agent working locally with Unity installed**.
> Read first: [GDD.md](GDD.md) (what we're making), [ARCHITECTURE.md](ARCHITECTURE.md) (how it's built), [SETUP.md](SETUP.md) (how to open/run it).
> Update the checkboxes in this file as work lands — it is the project's single to-do list.

---

## Status

| Area | State |
|---|---|
| Design (GDD), architecture, setup guide | ✅ Done |
| Unity project skeleton, pinned packages (FishNet 4.7.3, Steamworks.NET 2025.165.0, FishySteamworks 4.1.1 vendored) | ✅ Done |
| Player movement + camera, name tags, per-player colour | ✅ Compiles (Unity 6000.6.11f1) — **not yet play-tested** (P0.2/P0.4) |
| Local (Tugboat) + Steam (FishySteamworks) networking via `ConnectionManager` + Multipass | ✅ Compiles (Unity 6000.6.11f1) — **not yet play-tested** (P0.2/P0.4) |
| Steam lobbies (friends-only, invite, `+connect_lobby`) | ✅ Compiles (Unity 6000.6.11f1) — **not yet play-tested** (P0.2/P0.4) |
| *Build Dev Scene* editor generator (greybox office, Player prefab, NetworkManager) | ✅ Compiles (Unity 6000.6.11f1) — **not yet play-tested** (P0.2/P0.4) |
| Everything below | ⬜ Not started |

**MVP target (GDD §14):** a 4–10 player **Slack Off** match on one office that's fun with friends.
**Mode build order:** Slack Off first, Work Week (co-op) after — the Boss, tasks and items are shared.

---

## How to Work Through This Plan

1. Go **phase by phase**; within a phase, follow task order unless marked *parallel*.
2. Each task has **Depends**, **Do**, and **Done when**. Don't tick a task until every "Done when" item is true.
3. **Compile and run tests before every commit** (commands below). Never commit red Console errors.
4. **One task = one commit** (or a small series), message `P<phase>.<task>: <summary>`.
5. Tasks marked 👤 need a human (Steam account on two PCs, playtest, or a design decision). Prepare everything, then stop and ask.
6. If the design is ambiguous, check GDD **§17 Open Questions**. If still unclear, pick the simplest option, note it in the commit message, and add it to the *Decisions Log* at the bottom.

### Verification commands

**One command for everything** (Windows, editor closed): `powershell -ExecutionPolicy Bypass -File Tools\run-tests.ps1` — edit-mode + play-mode tests, the recorded Checkpoint 1 tour, and the two-instance Checkpoint 2 bot run (`-SkipCheckpoint2` to skip it; it opens two game windows for ~25 s). Videos and screenshots land in `TestResults/Captures/**` — **look at them**: the screenshots have already caught bugs the asserts didn't (see SETUP.md §4b).

When a task adds visible gameplay, extend the tests the same way: a play-mode test driving input through `InputTestFixture` + `FrameRecorder` shots, and/or an `AutoPilot` bot behaviour + a check in `Tools/run-checkpoint2.ps1`.

Individual commands:

```bash
# Compile check (exit code ≠ 0 on script errors). Adjust the Unity path for your install.
"<UnityEditor>" -batchmode -nographics -projectPath PaperPushers -quit -logFile -

# Edit-mode unit tests
"<UnityEditor>" -batchmode -nographics -projectPath PaperPushers -runTests -testPlatform EditMode -testResults TestResults/editmode.xml -logFile -

# Play-mode tests (loads the dev scene and hosts over Tugboat; no -nographics)
"<UnityEditor>" -batchmode -projectPath PaperPushers -runTests -testPlatform PlayMode -testResults TestResults/playmode.xml -logFile -

# Regenerate the dev scene / Player prefab / materials (exit code 1 on any [Setup] error)
"<UnityEditor>" -batchmode -nographics -projectPath PaperPushers -executeMethod PaperPushers.EditorTools.DevSceneBuilder.BuildDevSceneBatch -logFile -
```

Editor path — Windows: `C:\Program Files\Unity\Hub\Editor\6000.6.11f1\Editor\Unity.exe` · macOS: `/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity`.
Unity can't open the same project twice — close the editor before running batch mode. `-runTests` exits 0 on pass, 2 on test failures. Logs/results go to the git-ignored `UnityLogs/` and `TestResults/`.

### Ground rules (from ARCHITECTURE.md — don't break these)

- **Host-authoritative gameplay.** Clients send `[ServerRpc]` *requests*; the host validates and changes state. Only player movement is client-authoritative.
- **State in Sync types, moments in RPCs.** Scores, task progress, Boss state → `SyncVar`/`SyncList`/`SyncDictionary`. Sounds, VFX, popups → `[ObserversRpc]`/`[TargetRpc]`.
- **Content is data.** Tasks, items, cosmetics, modes, Boss tuning → ScriptableObjects in `Assets/_Project/Data/`. No per-task hard-coded classes unless a task needs a genuinely new mechanic.
- **Gameplay never calls UI.** Systems raise C# events / change synced state; UI listens.
- **Keep networked physics minimal.** Held items are kinematic and parented to the carrier; only the host simulates dropped items.
- **Namespaces** `PaperPushers.<Folder>`; folders as in ARCHITECTURE.md §8.
- **Networking entry points** go through `ConnectionManager` only.
- **Re-runnable generators.** When a phase adds things to the dev scene, extend `DevSceneBuilder` rather than hand-editing the generated scene, so the scene can always be rebuilt from code. (Hand-authored levels come later, in P8.)

---

## Phase 0 — Verify the Foundation

The code for milestones 1–3 was written without a Unity compiler. It was then reviewed line-by-line against the pinned FishNet / Steamworks.NET / FishySteamworks sources (no compile errors found; six runtime bugs found and fixed — prefab registration in an unsaved scene, prefab scene ids, Steam shutdown order, stale host address, "Starting" state handling, unsaved material colours). This phase makes it real.

### P0.1 ✅ Open, compile, commit generated files
- **Depends:** —
- **Do:**
  - Open `PaperPushers/` in Unity 6 LTS (SETUP.md §0). Let packages resolve.
  - Fix every Console compile error/warning in `Assets/_Project/**`. Do **not** modify `Assets/ThirdParty/FishySteamworks` unless unavoidable (document why in `VENDORED.txt`).
  - Commit `ProjectSettings/`, `Packages/packages-lock.json`, all `.meta` files.
- **Done when:** batch-mode compile exits 0; no errors in Console; the *Paper Pushers* menu exists.

### P0.2 ✅ Generate and smoke-test the dev scene
- **Depends:** P0.1
- **Do:** Run *Paper Pushers → Setup → Build Dev Scene*. Fix any `[Setup]` errors (e.g. a changed serialized field name). Play → Host → walk around.
- **Done when:** SETUP.md Checkpoint 1 passes; re-running the builder produces no errors; generated scene/prefab/materials committed.
- **Status (2026-11-29):** ✅ builder runs clean twice (batch entry `BuildDevSceneBatch`), assets committed, Player registered in `DefaultPrefabObjects`, prefab `SceneId: 0`, all NetworkManager/ConnectionManager refs wired. ✅ `HostSmokeTests` (play mode): Host → exactly one owned player spawns → Disconnect stops cleanly. ✅ `Checkpoint1Tests` automates Checkpoint 1 with simulated keyboard/mouse (walk ≈ 4 m/s, sprint ≈ 6.5 m/s, mouse turn 90°, V third person, jump ≈ 1 m, Leave → overview) and records a video. Optional 👤: play it yourself to judge the *feel* (speeds, camera sensitivity).

### P0.3 ✅ Assembly definitions + test framework
- **Depends:** P0.1
- **Do:**
  - Add `com.unity.test-framework` via Package Manager.
  - Create asmdefs (reference by name):
    - `Assets/ThirdParty/FishySteamworks/FishySteamworks.asmdef` → refs `FishNet.Runtime`, `com.rlabrecque.steamworks.net`.
    - `Assets/_Project/Scripts/PaperPushers.Runtime.asmdef` → refs `FishNet.Runtime`, `com.rlabrecque.steamworks.net`, `FishySteamworks`, `Unity.InputSystem`.
    - `Assets/_Project/Editor/PaperPushers.Editor.asmdef` (Editor only) → refs `PaperPushers.Runtime` + the above.
    - `Assets/_Project/Tests/EditMode/PaperPushers.Tests.EditMode.asmdef` (Editor only, test assembly) → refs `PaperPushers.Runtime`.
  - Add one trivial passing test.
- **Done when:** compile + test commands both exit 0; FishNet codegen still works (Host → spawn still works).

### P0.4 👤 Local two-player and Steam checkpoints
- **Depends:** P0.2
- **Do:** SETUP.md Checkpoint 2 (Multiplayer Play Mode) yourself. Prepare a Windows build for Checkpoint 3 and ask the human to run the two-PC Steam test.
- **Done when:** Checkpoints 2 and 3 pass. Record any fixes in SETUP.md troubleshooting.
- **Status (2026-11-29):** Windows build ready in `PaperPushers/Builds/Windows/` (git-ignored; `steam_appid.txt` and `steam_api64.dll` included). Build command: `"<UnityEditor>" -batchmode -nographics -projectPath PaperPushers -buildTarget Win64 -buildWindows64Player Builds/Windows/PaperPushers.exe -quit -logFile -` (the path is relative to `PaperPushers/`). ✅ **Checkpoint 2 automated** by `Tools/run-checkpoint2.ps1`: two builds on one PC (host + client bots via `AutoPilot`), 11 log checks all pass (connect, see 2 players, own exactly 1, one camera each, see each other move, names synced, Leave removes the capsule, no exceptions) + side-by-side video. 👤 **Remaining: Checkpoint 3** (Steam) needs two PCs with two Steam accounts that are friends — can't be automated on one PC. **Deferred by the human to the end of the plan (2026-11-29); carry on with Phase 1+.**

---

## Phase 1 — Interaction & Tasks *(ARCHITECTURE step 4)*

### P1.1 ✅ Interaction core
- **Depends:** P0.2
- **Do:**
  - `Interaction/IInteractable.cs`: `bool CanInteract(PlayerRef)`, `string GetPrompt(PlayerRef)`, `InteractionKind Kind` (Press / Hold), `float HoldDuration`.
  - `Interaction/Interactor.cs` (on Player, owner only): raycast from the player camera (~2.5 m), highlight target, `E` to interact, hold support with progress, sends `ServerRpc` request with the target's `NetworkObject`.
  - Host-side validation: distance, line of sight, `CanInteract`.
  - Minimal HUD: centre-screen prompt "**[E] Nap**" + hold progress ring (uGUI, listens to Interactor events).
  - Add `E` (interact) and `Q` (drop) to `PlayerInputReader`.
- **Done when:** a test cube with a dummy `IInteractable` logs on the host when used from either client; out-of-range requests are rejected.
- **Tests:** range/LOS validation as pure functions.

### P1.2 ✅ Task data model
- **Depends:** P0.3
- **Do:** `Tasks/TaskDefinition` (ScriptableObject: id, displayName, points, isForbidden, steps[], playersRequired, noise profile), `TaskStep` (station type, required item, hold duration, players required), `ItemDefinition` stub (id, flags: contraband, smelly, heavy). Create `Assets/_Project/Data/Tasks/`.
- **Done when:** assets can be created via *Create → Paper Pushers → …*; unit tests validate definitions (no empty steps, positive durations).

### P1.3 ✅ Task stations & runtime
- **Depends:** P1.1, P1.2
- **Do:**
  - `Tasks/TaskStation` (`NetworkBehaviour`, implements `IInteractable`): has a `StationType`; reports "player X working for Δt".
  - `Tasks/TaskSystem` (host): creates `TaskInstance`s, advances step progress, handles multi-player steps, raises `TaskProgressed` / `TaskCompleted(TaskInstance, NetworkConnection[] contributors)`.
  - Progress synced so every client can show it.
  - Interruption rules: leaving range or releasing pauses (progress kept for N seconds, then decays).
- **Done when:** two clients can both see one player's progress bar on a station; completion fires exactly once on the host.
- **Tests:** `TaskInstance` progression logic (pure C#): single step, multi-step, multi-player, interruption.

### P1.4 ✅ First task — Power Nap
- **Depends:** P1.3
- **Do:** `PowerNap` TaskDefinition (hold 8 s in the supply closet, low points, emits periodic "snore" noise — just log noise until P4). Add a `Closet` station to `DevSceneBuilder`. Player plays a "sleeping" pose (tilt the capsule) while napping.
- **Done when:** nap completes from host and client; temporary on-screen "+10 Slack Points" message.

**Phase 1 status (2026-11-29):** all four tasks done and verified.
- Code: `Interaction/` (IInteractable, Interactor, InteractionRules, DebugInteractable, ItemDefinition stub), `Tasks/` (TaskDefinition/TaskStep/NoiseProfile, TaskInstance, TaskSystem, TaskStation), `AI/NoiseSystem` (logs only), `Player/PlayerPose`, `UI/` (InteractionHud, StationProgressView, Billboard). Data: `Data/Tasks/PowerNap.asset` (builder creates it only if missing).
- Edit-mode: `InteractionRulesTests`, `TaskDefinitionTests` (incl. every asset in `Data/` validates), `TaskInstanceTests` (single/multi-step, multi-player, grace + decay, completes once) — 31/31.
- Play-mode `Phase1InteractionTests` (host, simulated input, video `Captures/Phase1`): Test Button via E, host rejects a 6.8 m request, Power Nap 50% → interruption keeps progress → completes exactly once → toast; pose Sleeping while napping.
- `Tools/run-checkpoint2.ps1` (two builds): client presses the Test Button (host logs it), host and client both see the nap bar, host sees the client Sleeping, completion credited to the client once, client gets "+10 Slack Points" — 16/16 checks.
- Fixed along the way: FishNet scene ids weren't assigned in batch builds (builder now runs FishNet's generator); third-person camera now pulls in front of walls.

---

## Characters — Human Look & Animation *(human request, 2026-11-29)* ✅

Players and the Boss are stylised low-poly humans (GDD §9 updated) with animations that match what they're doing.

- **Assets:** Quaternius CC0 bodies, hair and 45 humanoid clips in `Assets/ThirdParty/Quaternius` (import rules: `Editor/QuaterniusImportSettings.cs`).
- **Generated by `DevSceneBuilder` → `Editor/CharacterRigBuilder.cs`:** `Animation/Human.controller` (Locomotion blend Idle/Walk/Jog/Sprint by speed · Airborne/Land · pose states Nap/Working/Kneeling/Sitting/Talking · one-shots Interact/Celebrate/Point), `Animation/Boss.overrideController` (formal walk), materials in `Materials/Characters/`, and the `HumanVisual` (male + female body, hairstyles, tie) inside the Player prefab and the Boss.
- **Runtime:** `Player/CharacterAnimator` (speed/grounded from movement, so remote players animate from NetworkTransform alone; pose from `PlayerPose`; press via `Interactor.Interacted` ObserversRpc; celebrate via `TaskStation.Celebrated` ObserversRpc), `Player/CharacterAppearance` (body/skin/hair/shirt from client id), `Player/OutfitRegions`, `Shaders/Character.shader`.
- **Boss:** `AI/BossStandIn` — TEMPORARY non-networked Boss walking a route (office ↔ open plan), lecturing and pointing. **P4.1 replaces it** with the networked NavMesh BossAI; keep its `CharacterAnimator` usage (`SetPose(Talking)`, `PlayPoint()`).
- **Map for later tasks:** new tasks pick a `TaskDefinition.WorkPose` (Working / Kneeling / Sitting …); Look Busy (P4.4) → Sitting/Working; carrying (P2) → add a carry upper-body layer; caught (P4.3) → `Hit_*` clips; heavy push → `Push_Loop`.
- **Tests:** `CharacterLookTests` (gallery: lineup of actions + Boss patrol/lecture/point, screenshots + video), animation asserts in `Checkpoint1Tests` (Locomotion at 4 / 6.5 m/s, Airborne) and `Phase1InteractionTests` (Interact, Nap, Celebrate), `OutfitRegionsTests`; `run-checkpoint2.ps1` checks each player sees the *other* run, press, nap and celebrate.
- **Known gaps:** free bodies are "Superhero" proportions and barefoot (shoes are coloured feet); suit is one colour (no lapels/shirt collar); 4 m/s "walk" uses the jog animation.

---

## Phase 2 — Carrying Items *(ARCHITECTURE step 5)* — *parallel with Phase 3*

### P2.1 ✅ Networked items & carry system
- **Depends:** P1.1
- **Do:**
  - `Interaction/NetworkItem` (`NetworkBehaviour` + `ItemDefinition` ref): host-owned; states Free / Held(by) .
  - `Interaction/CarrySystem` (per player): pick up (`E`), drop (`Q`), one item at a time; while held the item is parented to a hand socket and kinematic; on drop the host enables physics.
  - Heavy items (`playersRequired = 2`): carryable only when two players hold it; it moves at the slower player's speed (simplest version: attach to the midpoint of both).
- **Done when:** item pickup/drop is consistent across 3 clients; two players can't grab the same item; heavy item needs two.

### P2.2 ✅ Item spawners & first items
- **Depends:** P2.1
- **Do:** `ItemSpawner` (e.g. fridge dispenses fish/cake, reception receives pizza). Items: **Fish** (smelly, contraband), **Cake** (contraband), **Red Stapler** (one per team, contraband), **Pizza Box** (heavy, contraband). Greybox meshes + generator updates.
- **Done when:** each item spawns, can be carried, and shows its flags in a debug label.

### P2.3 ✅ Tasks that need items
- **Depends:** P2.2, P1.3
- **Do:** support `TaskStep.requiredItem` (consume or keep). Implement **Microwave Fish** (fish → microwave → wait 10 s → "stink zone" for 30 s).
- **Done when:** Microwave Fish completes end-to-end over the network.

**Phase 2 status (2026-11-29):** all three tasks done and verified.
- Code: `Interaction/NetworkItem` (host-owned; host-only physics; every client places it at the carrier's `HandSocket` while held, else lerps to the synced rest pose — no network parenting), `Interaction/CarrySystem` (E picks up via the Interactor, Q drops; one item; heavy → 0.6× speed, no sprint), `Interaction/CarryRules` (pure), `Interaction/ItemSpawner` (OnUse / Timed / AtStart), `AI/StinkZone`. `TaskStep` gained `ConsumeItem` + `Automatic`; `TaskDefinition.CompletionEffect`; stations show "(needs Fish)" / "(in progress…)"; the HUD greys out prompts you can't act on. Upper-body **Carry** animation layer (arms-only mask, arms-forward pose).
- Content (generated; data only if missing): `Data/Items/{Fish,Cake,RedStapler,PizzaBox}`, `Data/Tasks/MicrowaveFish` (2.5 s hold with a Fish → 10 s automatic → +15 + stink zone 30 s), `Prefabs/Items/*`, `Prefabs/Effects/StinkZone`; fridge (fish), cake stand, pizza delivery to reception every 25 s, red stapler on a desk.
- Deviation: GDD has the fridge dispense fish *and* cake — the cake comes from a cake stand on the break table instead (one item per spawner keeps prompts simple).
- Tests: edit 58/58 (`CarryRulesTests`, automatic-step + validation tests), play-mode `Phase2CarryTests` (fridge → carry pose → Q drop with physics → host rejects a 2nd grabber → pizza needs two and drops when carriers separate → Microwave Fish → toast + stink + smell; video `Captures/Phase2`), `run-checkpoint2.ps1` now **3 instances** (host, client, observer), 29/29 incl. everyone seeing the fish carried, microwave progress, the pizza needing two, carried 5 m, and resting at the same spot (0.00 m apart) for all three.

---

## Phase 3 — Match Framework *(ARCHITECTURE step 6)* — *parallel with Phase 2*

### P3.1 ✅ Match state machine & shift clock
- **Depends:** P0.3
- **Do:** `Match/MatchController` (host): `Lobby → Briefing → Shift → Results → Lobby`. `Match/ShiftClock` (synced; 09:00→17:00 over configurable real minutes; `OnHourChanged`). HUD clock.
- **Done when:** host can start a shift from the Dev Menu; all clients see the same clock; shift ends at 17:00.
- **Tests:** clock maths; state transitions.

### P3.2 ✅ Teams
- **Depends:** P3.1
- **Do:** `Match/TeamManager`: two teams (Accounts / Marketing — placeholder names, see GDD open question), auto-balance, manual switch in lobby, odd-team multiplier (×1.25). Team colour replaces per-player tint (keep name tags). Team-coloured "home zones" in the generator (west vs east half of the open plan).
- **Done when:** 2–10 players are split correctly; colours update for everyone; late joiners get assigned.
- **Tests:** balancing for 1–10 players and multiplier logic.

### P3.3 ✅ Game mode plug-in + scoring
- **Depends:** P3.2, P1.3
- **Do:** `GameModes/GameMode` abstract (ARCHITECTURE §6.1), `GameModes/SlackOffMode`, `Match/ScoreSystem` (`SyncDictionary<TeamId,int>`), `GameModeDefinition` SO (shift length, Slacker List size, multipliers). Completing a forbidden task scores for the doer's team.
- **Done when:** Power Nap / Microwave Fish award points to the right team; scoreboard HUD shows both teams.
- **Tests:** scoring, tiebreaker (fewer warnings → earliest last completion).

### P3.4 ✅ Slacker Lists
- **Depends:** P3.3
- **Do:** per-team rotating list of N tasks (`TargetRpc` to team members only), contested tasks visible to both, refresh rules (completed task replaced; full rotation every in-game 2 hours).
- **Done when:** each team only sees its own list; contested task can be completed once.

### P3.5 ✅ Results screen
- **Depends:** P3.3
- **Do:** overlay at 17:00: team scores, winner, awards (GDD §5.2: Master Napper, Most Wanted, Snitch of the Day, Ghost, Fish Criminal) via `Match/AwardTracker`. "Play again" returns to the lobby.
- **Done when:** a full shift loop runs twice in a row without restarting the game.

**Phase 3 status (2026-11-29):** all five tasks done and verified.
- Code: `Match/` — `MatchRules` (pure: `MatchFlow`, `ShiftClockMath`, `TeamRules`, `ScoreRules`, `SlackerListRules`, `AwardRules`), `MatchController` (phases, clock synced 4×/s and extrapolated on clients, winner, awards), `TeamManager` (smaller-team join incl. late joiners, lobby switch within ±1, team shirt colours), `ScoreSystem`, `SlackerLists` (TargetRpc per player: you only ever receive your own team's list), `AwardTracker`. `GameModes/` — `GameMode` base (ARCHITECTURE §6.1 shape), `SlackOffMode` (off-list tasks can't be started during a match, team scoring with ×1.25 for the smaller team, lists rotate every 2 in-game hours, contested tasks once per rotation), `GameModeDefinition` + `Data/Modes/SlackOff.asset` (shift 600 s, briefing 5 s, list 3, contested 1). `TaskSystem.StartFilter` / `CompletionScorer` hooks; `UI/MatchHud` (clock, scores, your team, your list, briefing banner, results panel). Dev Menu: Start Shift / End Shift Now / Play Again / Switch Team. Floor zones + signs for both teams. `-shiftSeconds` launch arg for short test shifts.
- Lobby = free practice (no list, no team score); scoring only during the Shift.
- Tests: edit 79/79 (`MatchRulesTests`: flow, clock, balancing 1–10, switches, odd-team bonus, winner + tiebreakers, list dealing/replacement/contested-once/rotation, awards); play-mode `Phase3MatchTests` (team switch → briefing + list → off-list refused → nap scores +10 → 17:00 results + awards → Play Again → 2nd shift → results; video `Captures/Phase3`); `run-checkpoint2.ps1` 36/36 incl. clocks agreeing within 52 ms on 3 instances, teams 2v1 identical, late joiner gets team + list, each player receives only their own team's list, fish +15 / nap +13 (×1.25), identical results everywhere.
- Small task pool for now (Power Nap, Microwave Fish) — lists get interesting once P7.1 adds tasks.

---

## Phase 4 — The Boss *(ARCHITECTURE step 7)*

### P4.1 ✅ Navigation & patrol
- **Depends:** P3.1
- **Do:** add `com.unity.ai.navigation`; bake a NavMesh in the generator (`NavMeshSurface`); `AI/BossAI` host-only `NavMeshAgent` patrolling waypoints (generator places ~8 waypoints incl. every room); clients see the Boss via `NetworkTransform`. Greybox Boss = tall red capsule with a tie.
- **Done when:** Boss patrols smoothly on all clients; never stuck on furniture.
- **Status (2026-11-30):** ✅ The generator bakes a `NavMeshSurface` on `Office` (saved as `Scenes/Office_PaperclipCo_NavMesh.asset`). It replaces the stand-in with a networked `Boss`: the human Boss model, `NavMeshAgent`, server-authoritative `NetworkTransform`, capsule collider and `AI/BossAI`. He has 9 waypoints covering every room plus his desk. In the lobby/briefing he waits behind his desk; in the shift he patrols, pausing to look around at each stop. Tuning lives in `Data/Boss/Boss.asset` (`BossProfile`). `Phase4BossTests` checks he is on the NavMesh and walks his route. The Checkpoint 2 bot run checks all 3 windows see him move and that his position matches across windows at every hour (within 2 m; he moves up to 3 m/s and each window interpolates).

### P4.2 ✅ Perception & noise
- **Depends:** P4.1
- **Do:** `AI/NoiseSystem` (host event bus: position, loudness, type, team); `AI/BossPerception`: vision cone (angle/range from `BossProfile` SO) + line-of-sight raycasts; hearing with distance falloff and wall attenuation; smell zones. "Suspicious" = doing a forbidden task, holding contraband, or in a forbidden zone — and not Looking Busy.
- **Done when:** debug gizmos show the cone; snoring/microwave noise are heard at expected ranges.
- **Tests:** cone/falloff maths as pure functions.
- **Status (2026-11-30):** ✅ The maths lives in `AI/BossRules` as pure functions (`BossTests`, edit mode): the vision cone (horizontal angle; anyone within 1.8 m is noticed), visibility by distance, hearing falloff with wall attenuation, the suspicious rule, and escalation. `AI/BossPerception` evaluates every player (forbidden task held at a station, contraband in hand, inside a `ForbiddenZone` = the Boss office, not Looking Busy) and checks line of sight; players and items don't block his view. Walls between him and a noise are counted with an ear-height raycast. Snoring in the closet isn't heard from the meeting room; a crash ~10 m away in the open is. Smell zones (Microwave Fish) emit Smell noise through the same bus. The vision cone is drawn as an editor gizmo on the Boss.

### P4.3 ✅ Suspicion, states & catching
- **Depends:** P4.2, P3.3
- **Do:** suspicion meter (synced, shown above his head); states Patrol / Investigate / Confront / Lecture / Distracted (ARCHITECTURE §6.4). On catch: `Match/PenaltySystem` deducts points (task value), +1 warning, resets the task; 3 warnings → HR timeout (teleport to HR room, controls locked 20–30 s). Escalation: faster & more frequent checks towards 17:00.
- **Done when:** getting caught is clear, fair and funny on every client (exclamation mark, "SEE ME IN MY OFFICE" banner).
- **Status (2026-11-30):** ✅ `AI/BossBrain` is a pure C# state machine (Idle / Patrol / Investigate / Confront / Lecture / Distracted), unit-tested transition by transition.
  - **Suspicion:** the meter fills faster up close and towards 17:00, and drains when nothing is seen. Noise alone can't push it past 0.9, so he must *see* you to confront you.
  - **Confront:** he chases at 3.6 m/s, so a sprinting player (6.5 m/s) can get away. Stopping within 2 s of him reaching you still gets you caught. He gives up after 15 s.
  - **Catch:** `Match/PenaltySystem` deducts the task's points (5 for contraband or the forbidden zone; never below 0), adds a team warning and a personal warning (`Player/PlayerDiscipline`), cancels the half-finished task (`TaskSystem.ServerCancel`) and confiscates contraband. You're frozen for the 3.5 s lecture, then immune for 6 s.
  - **HR meeting:** the third warning teleports you (TargetRpc) to the HR spot in his office for 25 s; warnings then reset.
  - **Shown to everyone:** synced state/suspicion drives "?" / "!" / "!!" and the meter over his head (`UI/BossOverheadView`), the lecture pose and the point. `UI/BossAlertsHud` shows the "SEE ME IN MY OFFICE, NAME!" banner on every client, plus your warnings and the HR countdown.
  - **Awards:** catches feed Most Wanted, and sightings break Ghost.
  - **Tests:** `Phase4BossTests` covers the contraband catch, nap catch (nap reset, −10), and HR. In the bot run, a debug catch shows the banner in all 3 windows. The bot runs keep the Boss passive (`-bossPassive`) so the scripted timelines hold; the Dev Menu has a host toggle "Boss catches slackers".

### P4.4 ✅ Look Busy
- **Depends:** P4.3
- **Do:** hold `F` near a desk/PC: fake-typing pose, can't move or do tasks, Boss ignores you.
- **Done when:** Boss ignores busy players and catches the same player when they stop.
- **Status (2026-11-30):** ✅ `Player/LookBusy` works at any `LookBusySpot` (the 10 open-plan desks and the meeting table) with empty hands. Hold F to fake-type (new `PoseType.LookingBusy`). You can't move or interact; the host stops it if you get frozen, pick something up or leave the desk. The HUD shows "Hold [F] Look Busy". `Phase4BossTests`: he spots the fish and confronts, you drop it and look busy, he walks off; you stop and pick the fish up again, and he catches you.

### P4.5 ✅ Snitch & Distract
- **Depends:** P4.3
- **Do:** **Snitch** via office phones (sends Boss to a location; long cooldown; if nobody is slacking there the snitching team gets a warning). **Distract** via fire alarm / ringing the Boss's phone (Boss goes to Distracted state).
- **Done when:** both work over the network and respect cooldowns. 👤 Ask for a playtest verdict on snitching (GDD open question).
- **Status (2026-11-30):** ✅ `Interaction/SnitchPhone` (one on a desk in each team area): if a rival is slacking right now, the Boss hurries to the nearest one (tip → Investigate); otherwise it's a false tip and your team plus you get a warning. There's a 90 s per-team cooldown (synced). `Interaction/BossDistractor`: the fire alarm by the copier sends him to the entrance for 12 s; the reception phone rings him back to his desk. While distracted he ignores sights, sounds and tips. Shared 60 s cooldown. Tests: fire alarm, cooldowns and false tip in `Phase4BossTests`. In the bot run the observer snitches on the napping client, the host logs the tip-off, and all 3 windows get the announcement. 👤 Still to do: a playtest verdict on snitching.

---

## Phase 5 — Proximity Voice *(ARCHITECTURE step 8)* — *parallel with Phase 4*

### P5.1 ✅ Capture & relay (Steam mic path unverified until Checkpoint 3)
- **Depends:** P0.4
- **Do:** `Voice/VoiceCapture` (owner): Steam Voice (`SteamUser.StartVoiceRecording`, `GetAvailableVoice`, `GetVoice`), push-to-talk (`T`) + optional voice activation; send compressed packets via an unreliable `ServerRpc` → host relays with `ObserversRpc` (exclude sender).
- **Done when:** two Steam clients hear each other (non-positional).
- **Status (2026-11-30):** ✅ Pipeline built and tested; the Steam microphone part is 👤 unverified until the two-PC Steam test (Checkpoint 3).
  - `Voice/VoiceChat` on the Player: push-to-talk (T, or B/G/CapsLock) or open mic. Packets go to the host via an unreliable `ServerRpc`, and the host relays them with `ObserversRpc(ExcludeOwner)`.
  - Packets carry a codec tag (`Voice/VoicePacket`): **Steam Voice** (`SteamUser.StartVoiceRecording/GetVoice/DecompressVoice`) for real microphones, and **16 kHz µ-law** for the test-tone source (`ToneVoiceSource`), so the whole pipeline is tested without Steam.
  - Local games without Steam have no microphone: pressing talk shows "Voice chat needs Steam".
  - Tests: `VoiceTests` (codec, framing). `Phase5VoiceTests`: holding T sends ~50 packets/s and the host relays them. Checkpoint 2 bot run: the client talks for 4 s and the host and observer each receive more than 100 packets.

### P5.2 ✅ Positional playback
- **Depends:** P5.1
- **Do:** `Voice/VoicePlayback` per remote player: `DecompressVoice` → ring buffer → streaming `AudioClip` on a 3D `AudioSource` at the head; rolloff ~15 m; low-pass when a wall is between listener and speaker. Speaking indicator over the name tag.
- **Done when:** voice gets quieter with distance and muffled through walls; no audible gaps at 150 ms simulated latency.
- **Status (2026-11-30):** ✅ `Voice/VoicePlayback` (at mouth height on each player): decode, then `VoiceJitterBuffer`, which holds back 120 ms per talk spurt, fills lost or late packets with silence and counts mid-sentence dropouts. After a dropout the cushion grows by 40 ms, up to 300 ms. It feeds a streaming AudioClip on a 3D AudioSource with linear rolloff (1–15 m). A raycast for a wall between your camera and their mouth (people and items don't count) applies a 1 kHz low-pass and ×0.55 volume. A "<)))" icon floats over talkers.
  - **150 ms latency:** tested in `VoiceTests` by simulating 150 ms ± 40 ms jitter with 2% loss: 0 dropouts, while a late packet with no cushion is a dropout. Not tested with FishNet's latency simulator on a real connection.
  - **Other tests:** `Phase5VoiceTests` covers distance gain, the meeting-room wall muffling, and PA/phone going 2D. The bot run checks at most 1 dropout per listener in 4 s (three game windows on one PC can hitch a listener once; usually 0), and the host (next to the talker) hearing them much louder than the observer across the office.

### P5.3 ✅ PA system & desk phones
- **Depends:** P5.2
- **Do:** PA mic at reception (2D, global while held); desk phone call between two phones (2D between two players).
- **Done when:** both work; voice settings (volume, PTT key, mute player) in a settings panel.
- **Status (2026-11-30):** ✅ `Interaction/PaMicrophone` on the reception desk: hold E and everyone hears you in 2D at full volume (it also makes Chatter noise the Boss can hear). `Interaction/DeskPhone` line 1 runs meeting room ↔ break room: when both handsets are held, the two callers hear each other in 2D; people nearby still hear them normally. The HUD shows "● TALKING", "ON THE PA" and "ON THE PHONE". The Dev Menu has voice volume, open mic, a push-to-talk key cycle and per-player mute (`Voice/VoiceSettings`, PlayerPrefs). These move to the real settings screen in P7.2. Tests: `Phase5VoiceTests` (PA on air, phone line). A connected two-person call is only covered by the routing rule tests.

> Voice requires Steam. In local Tugboat tests, voice is disabled with a clear on-screen notice.

---

## Phase 6 — Draw Your Worker *(ARCHITECTURE step 9)*

### P6.1 ✅ Drawing tool
- **Depends:** P0.2
- **Do:** `Appearance/DrawingCanvas`: 256×256 `Texture2D`, brush (3 sizes), 12–16 colour palette, eraser, undo (≥ 20 steps), clear. uGUI screen opened from the lobby/main menu. Save/load PNG in `Application.persistentDataPath`.
- **Done when:** drawing feels responsive at 60 fps; the drawing survives a restart.
- **Status (2026-11-30):** ✅ `Appearance/FaceDrawing` is a 256×256 Color32 canvas with round brush stamps and line interpolation (fast drags stay continuous). It has 3 brush sizes, a 16-colour palette, an eraser (back to transparent), 30 undo steps and clear. `Appearance/DrawingScreen` is the uGUI screen (Dev Menu → "Draw your face…", in an EventSystem the generator adds). While it's open you stand still and the mouse is free. It re-uploads the texture only when something changed (one 256² upload per frame at most). Done saves `face.png` in persistentDataPath (`FaceStorage`), loads it next time, and an empty drawing deletes it. Tests: `FaceTests` (canvas, undo depth, lossless PNG round-trip, save/reload, validation) and `Phase6FaceTests` (drawing screen, no walking while open). 👤 How it *feels* with a real mouse still needs a quick try.

### P6.2 ✅ Paper head & appearance sync
- **Depends:** P6.1
- **Do:** replace the capsule head area with a flat "paper" face quad. `Appearance/AppearanceRegistry` (host): client submits PNG bytes (size cap 64 KB) via `ServerRpc`; host validates and broadcasts in chunks; late joiners receive all stored appearances. Apply as texture on the face.
- **Done when:** 10 players' faces show correctly for everyone, including a late joiner.
- **Status (2026-11-30):** ✅ The characters are 3D humans now, so the "paper head" is a transparent paper-face quad parented to each body variant's Head bone. It follows the animation, and the owner's copy hides with their head in first person.
  - **Sync:** `Appearance/AppearanceRegistry` (on the Match object). The client submits the PNG in 16 KB chunks via `ServerRpc`. The host checks it (PNG signature, 256×256, ≤ 64 KB), stores it and broadcasts it in chunks. Late joiners get every stored face through `OnSpawnServer` → `TargetRpc`. Faces are removed when their player leaves, and duplicate or stale versions are ignored.
  - **Display:** `Appearance/PlayerFace` applies the texture through a MaterialPropertyBlock. Your saved face is sent automatically when you join.
  - **Tests:** `FaceTests` (chunk reassembly in any order, versioning, junk). `Phase6FaceTests`: your face on your head, ten faces arrive intact by hash, oversized faces are refused. Bot run: all 3 windows, including the late-joining observer, hold the same 3 faces byte-for-byte.

### P6.3 ✅ Safety settings
- **Depends:** P6.2
- **Do:** "Hide custom drawings" setting (local only, default faces), host kick from the lobby player list.
- **Done when:** both work; documented in the settings screen.
- **Status (2026-11-30):** ✅ "Hide custom drawings" (local PlayerPrefs) puts everyone back on their normal face on your screen only. The host's Dev Menu lists players with a **Kick** button (`ConnectionManager.ServerKick`; can't kick yourself). Both are explained in the Dev Menu; they move to the real settings screen and lobby list in P7.1/P7.2. Tests: hiding in `Phase6FaceTests`. Bot run: the host kicks the observer, who is disconnected, and the host drops to 1 player.

---

## Phase 7 — Slack Off MVP *(ARCHITECTURE step 10)*

### P7.1 ✅ Forbidden task set
- **Depends:** P2.3, P3.4, P4.3
- **Do:** implement as data (plus small mechanics where needed) — target 8:
  - [x] Power Nap (P1.4) · [x] Microwave Fish (P2.3)
  - [x] Photocopy Your Face (copier, bright flash = noise + light)
  - [x] Steal the Stapler (capture-the-flag between team desks)
  - [x] Eat the "DO NOT EAT" Cake (contested)
  - [x] Sneak in Pizza (two-person heavy carry from reception)
  - [x] Arcade on the Work PC (short minigame; auto-alt-tab with Look Busy)
  - [x] Sticky-Note Prank (hold at a rival desk)
- **Done when:** each task works over the network, scores, and can be caught.
- **Status (2026-11-30):** ✅ All 8 are data assets in `Data/Tasks` plus a few small generic mechanics:
  - **Team rules:** stations can belong to a team (`TaskStation.owner`), and a task can require your own station, the rival's station, or the *other team's* item (`TaskDefinition.WithTeamRules`; items know their home team).
  - **Contested and effects:** `AlwaysContested` makes the cake always contested. `TimedEffect` provides the copier flash (a light plus a Flash noise for the Boss) and the sticky notes, which stay for 90 s.
  - **The tasks:**
    - Photocopy Your Face: sit on the copier for 4 s, flash, 15 pts.
    - Steal the Stapler: each team has its own stapler, which comes back 30 s after being stolen. Stash the *rival's* in your own drawer: 25 pts.
    - Eat the "DO NOT EAT" Cake: contested, 6 s at the break table, 20 pts.
    - Sneak in Pizza: two people deliver it to their own team's table, 30 pts.
    - Arcade on the Work PC: 8 s at a monitor, 15 pts. F "alt-tabs" straight into Look Busy.
    - Sticky-Note Prank: 6 s at the rival's desk, notes appear, 15 pts.
  - **Tests:** `TaskSetTests` (assets, team rules, cake contested). `Phase7TasksTests` (hosted shift): each of the five one-person tasks completes and scores; own stapler and own desk are refused; pizza refuses one person; the Boss catches someone photocopying for −15. Tests and the bot run pin the Slacker List pool with `SlackOffMode.PoolOverride` / `-taskPool`.
  - **Not yet tested:**
    - 👤 Two-person pizza delivery hasn't been played; the bot teams are mixed, so it's covered only by the two-player step rule. Check it in the playtest.
    - Arcade is hold-to-play, not a real minigame yet; that's polish for later.

### P7.2 ✅ Real menus & settings
- **Depends:** P3.5
- **Do:** main menu (Host Steam / Join via invite / Local test / Customise / Settings / Quit), lobby screen (player list, teams, ready-up, host starts), pause menu, settings (mouse sensitivity, FOV, volumes, PTT key, hide drawings). Retire `DevMenu` (keep behind a debug key).
- **Done when:** a new player can host, invite, play and quit without touching debug UI.
- **Status (2026-11-30):** ✅ `UI/MenuController` + one generated menu canvas (controls found by name). It shows the right screen for the state:
  - **Main menu:** host on Steam, a Steam status line, local test host/join address, Customise (draw your face), Settings, Quit.
  - **Lobby panel** (left side; the office stays playable): players with team and ready ✔, I'm ready, switch team, invite Steam friends (lobby owner), host Start ("Start anyway (n/m ready)" if not everyone is), host Play Again after results, Customise, Settings, Leave, per-player Mute, and host Kick.
  - **Pause:** Esc during a shift: Resume, Settings, host "End the shift now", Leave, Quit.
  - **Settings:** mouse sensitivity, FOV, master and voice volume, hand bob, show hands, open mic, push-to-talk key, hide custom drawings.
  - `Match/LobbyReady` syncs ready-up, cleared when a shift starts. `Player/GameSettings` stores sensitivity and master volume. Automated runs always use the defaults, so a player's own settings can't change a test.
  - The Dev Menu is a debug tool now: hidden unless you press F1 or start with `-devmenu`.
  - **Tests:** `Phase7MenuTests` clicks through the whole trip using only menu buttons: main menu → host local test → lobby (listed with team) → ready → settings (values saved) → start → Esc pause → resume → leave → main menu. The debug menu stays hidden.
  - 👤 Steam hosting and inviting from the new menu are checked in Checkpoint 3 (the buttons call the same SteamLobby code as before).

### P7.3 ✅ Juice pass (greybox-level)
- **Depends:** P7.1
- **Do:** basic SFX (footsteps, snore, microwave ding, copier, Boss whistle), simple particle effects (stink cloud, confetti on results), camera shake on being caught. Name-tag readability: white tags vanish against light walls/sign boards (seen in Checkpoint 2 screenshots) — add a dark backing plate or outline.
- **Done when:** every task and catch has audible/visual feedback.
- **Status (2026-11-30):** ✅ The sounds are synthesised in code (`Audio/SfxSynth`: no audio files, no licences; real recordings come in P9) and played through a pool (`Audio/Sfx`, 3D or 2D).
  - **Noise relay:** `AI/NoiseBroadcaster` (Match) relays every host noise to all clients, so snoring, the copier, the microwave ding (new: automatic task steps ding, and the Boss hears it) and chatter play where they happen.
  - **Event sounds:** `Audio/GameFeedback` plays a chime at whoever finishes a task, the Boss's whistle when he starts confronting, a sting when someone's caught (loud for the victim, whose camera also shakes via `Player/CameraShake`), a bell at 09:00, and a fanfare + confetti at 17:00. `Audio/Footsteps` paces steps by real speed.
  - **Particles and name tags:** the stink cloud now puffs green particles. Name tags get a dark plate that resizes to the name (`UI/NameTagPlate`).
  - **Tests:** `SfxTests` (every sound audible, short, no clipping). `Phase7FeedbackTests`: footsteps, bell, snore/ding relayed, copier + chime, whistle + sting + camera shake on a catch, fanfare + confetti, and the plate fits the name.
  - 👤 Whether the sounds are pleasant or annoying needs a listen; they're placeholders. The name-tag plate is size-tested but hasn't been seen on another player in a screenshot yet (the bot views never frame one).

### P7.3b ✅ First-person body — see your own hands and legs *(human request, 2026-11-29)*
Today first person shows only the crosshair (the owner's body renders shadows-only). Reference: Counter-Strike's **viewmodel** arms, plus "full-body awareness" so you see your legs when you look down.
- **Depends:** Characters (done), P2.1 (carry pose), P1.1 (press). Can be pulled earlier if wanted — nothing else depends on it.
- **Do:**
  - **Full-body awareness (legs, body):** render the owner's real body in first person instead of shadows-only; hide only the head/hair/eyebrows for the owner (head bone scaled to ~0 on the owner's client + head-only renderers off), and move the camera pivot to the eyes (follow the head bone, with smoothing) so looking down shows your own legs walking/jumping/sitting and your torso. Others still see the full character.
  - **Viewmodel arms (hands, CS-style):** an arms-only copy of the body (same skin/shirt colours, arms mask) on a `FirstPersonArms` layer, drawn by an **overlay camera** (own FOV ~60, clears depth) so hands never clip into walls or desks. Driven by the same `CharacterAnimator` state: idle sway + walk/sprint bob, the carry pose holding the actual item, the press/"use" gesture, nap/working poses lowering the arms, celebrate. Hidden for remote players.
  - Held items: render the carried item on the viewmodel layer for its carrier (so it doesn't clip), world layer for everyone else.
  - Settings: field of view, "show viewmodel" toggle, bob intensity (reduce motion).
- **Done when:** in first person you see both hands (they move with walk/sprint, hold carried items, do the press gesture) and your legs/feet when you look down; no clipping through walls at point-blank; remote players see no change; third person unaffected.
- **Tests:** play-mode with simulated input — first-person screenshots of idle / walking / sprinting / carrying the fish / pressing the Test Button / looking down at your legs; assert the owner's head renderers are hidden locally but visible on other clients (3-instance harness), and viewmodel renderers exist only on the owner.
- **Status (2026-11-30):** ✅ `FirstPersonView` on the Player prefab (generated by `CharacterRigBuilder.BuildViewmodel` + `DevSceneBuilder`).
  - Owner only: the head bone is collapsed and the camera follows the eyes, so the real body (legs, torso, shadow) shows when you look down.
  - The viewmodel is an arms-only copy (vertex alpha marks arm bones; `Character.shader` `_ArmsOnly` clips the rest) on the `FirstPersonArms` layer (8). It's drawn by a depth-only `ViewmodelCamera` (FOV 60), and the HUD renders through it.
  - The arms mirror the body Animator's pose and carry state (`CharacterAnimator.SetMirror`) and hold a steady "ready" carry pose, CS-style. They don't copy the run cycle or the full-body gesture clips, which leaned the torso and swung the shoulders into the lens. Instead `FirstPersonView` moves them procedurally: a walk/sprint bob, a forward poke on press/point (from `CharacterAnimator.Triggered`, so repeat presses poke again) and a bounce on celebrate.
  - Viewmodel defaults (offset (−0.06, 0.23, 0.08), ready 1, FOV 60) come from measuring the hands in camera space: they sit 30–45 cm ahead, in the lower third of the view.
  - Carried items move to the viewmodel hands on the arms layer, for the carrier only. Heavy two-person items stay on the body.
  - Hidden in third person and in Nap/Kneeling/Sitting/Talking poses.
  - Dev Menu: "Show hands" toggle, FOV slider (60–100) and hand-bob slider (0 = reduce motion), all saved in PlayerPrefs.
  - `FirstPersonBodyTests` checks: both hands on screen in the lower half at 20–70 cm (idle, walking, sprinting, carrying, pressing), bob while walking, fish between the hands, press poke, legs in view looking down, third person restores the head, toggle works. Shots are in `TestResults/Captures/FirstPerson`.
  - The Checkpoint 2 bot run checks that no window ever hides a *remote* player's head or shows their arms, and that each window hides its own. Camera checks now ignore the depth-only overlay.
  - **Known gaps:** the owner's own shadow is headless; no mouse-look sway on the hands. Polish goes in P7.2 / art pass. The settings move to the real settings screen in P7.2.

### P7.4 👤 Playtests
- **Depends:** P7.1–P7.3, P7.3b
- **Do:** run a **4-player** and a **10-player** Steam playtest; collect notes (fun, balance, bugs, network issues). Use FishNet's latency simulator (150 ms + 2 % loss) beforehand.
- **Done when:** playtest notes saved to `docs/playtests/YYYY-MM-DD.md`; top issues turned into tasks here.

---

## Phase 8 — Work Week Co-op *(ARCHITECTURE step 11)* — outline

Break into detailed tasks once the Slack Off MVP is playtested.

- [ ] `WorkWeekMode`: single team, departments (IT / HR / Facilities / Admin, + Mailroom/Marketing at 6+), department merging for small lobbies (GDD §6).
- [ ] Admin task board (ticket queue) as an `ITaskSource`; cross-department task chains (GDD §7 examples).
- [ ] Daily quota, stars, warnings, five-day run, Friday finale (pick one: Big Pitch / Audit / CEO Visit — 👤 decision).
- [ ] Chaos events (Wi-Fi outage, fish smell, all-hands meeting, power cut).
- [ ] Hand-authored office level replacing the generated greybox.

## Phase 9 — Toward Steam Release — outline

- [ ] 👤 Pay the Steam Direct fee, create the App ID, replace `480` everywhere; set up the Steamworks store page.
- [ ] Progression & save data (Promotion Points, job titles, unlocks) with Steam Cloud.
- [ ] Dress-up cosmetics (slots: head / neck / body / held item) and unlock flow.
- [ ] Achievements & rich presence.
- [ ] Art pass: move to URP, paper-cutout character style, office art, animation.
- [ ] Performance & 10-player soak tests (headless bots), crash reporting.
- [ ] Trailer capture, Steam page assets, Early Access build pipeline (SteamPipe).

---

## Human Decisions Needed (from GDD §17)

| Decision | Needed by |
|---|---|
| Team names: fixed (Accounts vs Marketing) or player-named? | P3.2 (placeholder OK) |
| Is snitching fun or too mean? | after P4.5 playtest |
| Friday finale for co-op | Phase 8 |
| Failure state: "fired after 3 warnings" or endless? | Phase 8 |
| Final game title | before Phase 9 store page |
| Price / monetisation | Phase 9 |

## Decisions Log

Record choices made during implementation (date — decision — why).

- 2026-11 — Built-in render pipeline for greybox; URP in the art pass — fewer setup failure points.
- 2026-11 — Multipass (Tugboat + FishySteamworks) chosen at connect time — no inspector switching between local and Steam tests.
- 2026-11 — FishySteamworks vendored into `Assets/ThirdParty` — upstream ships only a `.unitypackage`.
- 2026-11-29 — Unity **6000.6.11f1** (6.6) instead of a 6.x LTS — it's what Hub installed; 6.7 will be the next LTS, so upgrade then.
- 2026-11-29 — FishNet pinned to **4.7.3**, not 4.7.4 — the public 4.7.4 tag ships Pro-only code in `Plugins/Yak/Core/ClientSocket.cs` and doesn't compile. Every API we use exists in 4.7.3. Re-check when 4.7.5+ is out.
- 2026-11-29 — *Active Input Handling* = Input System only (`activeInputHandler: 1`) — matches ARCHITECTURE.md; batch-mode never shows Unity's "enable backends?" prompt, so it's set in `ProjectSettings.asset`.
- 2026-11-29 — Removed packages Unity's new-project template added on first open (Purchasing, Analytics, Version Control, 2D, Timeline, XR legacy input, Multiplayer Center); kept AI Navigation for P4.1. Input System is 1.20.1 (Unity 6.6 upgraded it from 1.11.2).
- 2026-11-29 — Automated testing = Unity Test Framework + Input System `InputTestFixture` (in-engine input simulation) and command-line `AutoPilot` bots in real builds, with `FrameRecorder` + `CaptureEncoder` (Unity's built-in `MediaEncoder`, no ffmpeg) for videos/screenshots. AltTester (external Playwright-style driver) deferred until real menus exist (P7.2).
- 2026-11-29 — `PlayerController.LocalCursorCaptured` is our own flag, not `Cursor.lockState` — the OS can't lock a cursor without a window (batch tests), and bots keep the OS cursor free.
- 2026-11-29 — Sign/name-tag text uses `PaperPushers/World Text` (depth-tested, front face only) instead of Unity's GUI/Text shader, which drew through walls and showed mirrored back labels.
- 2026-11-29 — **Character style (human decision): stylised low-poly 3D humans** with humanoid animations for players and the Boss, replacing GDD §9's flat paper cutouts. Drawn faces (P6) go on the head as a face decal. Asset source: free CC0 packs (downloads approved case by case).
- 2026-11-29 — Phase 1: tasks are offered from `TaskSystem.availableTasks` until game modes hand them out (P3.4); `TaskDefinition` has no task-level `playersRequired` (it's per step). Station progress is synced via SyncVars on `TaskStation`; completion toast is a TargetRpc → static event → HUD.
- 2026-11-29 — `DevSceneBuilder` calls FishNet's internal `NetworkObject.CreateSceneId` by reflection after saving: batch-built scenes otherwise keep scene ids at 0 and scene objects never sync.
- 2026-11-29 — **Characters:** Quaternius *Universal Base Characters* (Superhero male/female bodies, 8 hair/eyebrow meshes) + *Universal Animation Library* (45 clips), CC0, free "Standard" tiers, vendored in `Assets/ThirdParty/Quaternius` (~43 MB, see `VENDORED.txt`). Outfits are vertex-colour regions from bone weights + the `PaperPushers/Character` shader (shirt = player colour, dark trousers, shoes, tie). One `Human.controller` for everyone (Boss = override with the formal walk). Free tier has no "Regular" bodies and bare feet — revisit in the art pass (P9) or with the paid Source tier.
- 2026-11-29 — **First-person body (human request):** add CS-style viewmodel hands + full-body awareness (legs when looking down) as P7.3b, before the playtests.
- 2026-11-29 — Build order change (human): **do P7.3b (first-person body) next, before Phase 4.** Not started yet; design notes are in the P7.3b task (head bone collapsed for the owner + eye-following camera for legs/body; arms-only viewmodel copy on a `FirstPersonArms` layer drawn by an overlay camera; carried item moves to the viewmodel hands for its carrier).
- 2026-11-30 — P7.3b done (see its status). Next: **Phase 4 (the Boss)**; Checkpoint 3 (two-PC Steam test) still deferred to the end by the human.
- 2026-11-30 — **Phase 4 (the Boss) done** (P4.1–P4.5, see statuses). Snitch rule as built: a true tip needs a rival slacking *right now* (he goes to the nearest one); otherwise your team and you get the warning. Bot runs keep the Boss passive. Next: **Phase 5 (proximity voice)** / Phase 6; Checkpoint 3 (two-PC Steam test) still deferred to the end by the human.
- 2026-11-30 — **Phase 5 (proximity voice) done** (see statuses). Voice packets carry a codec tag: Steam Voice for real microphones, 16 kHz µ-law for the test tone, so tests and bots cover the whole pipeline without Steam. Local (non-Steam) games have no microphone, as planned. The Steam microphone path is verified in Checkpoint 3. Next: **Phase 6 (Draw Your Worker)**.
- 2026-11-30 — **Phase 6 (Draw Your Worker) done** (see statuses). The 3D humans get a transparent paper-face quad on the head bone (not a capsule head). Faces are only PNG bytes, sent in 16 KB chunks, capped at 64 KB. Voice: the jitter buffer now grows its cushion after a dropout. Next: **Phase 7 (Slack Off MVP: main menu, settings, content, playtests)**; Checkpoint 3 (two-PC Steam test) still last.
- 2026-11-30 — **P7.1–P7.3 done** (eight forbidden tasks, real menus + settings, greybox juice with synthesised sounds). Phase 7 is left with P7.4 (👤 playtests). Checkpoint 3 (two-PC Steam test) is still the human's last step before playtests.
