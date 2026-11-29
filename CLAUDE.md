# Paper Pushers — Agent Notes

Goofy online office party game (Unity 6, 1–10 players, Steam). Current focus: the **Slack Off** team-versus MVP.

## Start here
- **What to do next:** `docs/PLAN.md` — work the phases in order, tick checkboxes as tasks land.
- Design: `docs/GDD.md` · Architecture & rules: `docs/ARCHITECTURE.md` · Opening/running the project: `docs/SETUP.md`.

## Project facts
- Unity project is in `PaperPushers/` (Unity 6.6 — 6000.6.11f1, see `ProjectSettings/ProjectVersion.txt`; built-in render pipeline for now).
- Networking: FishNet 4.7.3 (pinned in `Packages/manifest.json`), Multipass → Tugboat (local) + FishySteamworks (Steam). Steam API: Steamworks.NET 2025.165.0. Dev App ID 480 (`PaperPushers/steam_appid.txt`).
- Our code: `PaperPushers/Assets/_Project/` — namespaces `PaperPushers.<Folder>`.
- `Assets/ThirdParty/FishySteamworks` and `Assets/ThirdParty/Quaternius` (CC0 characters + animations) are vendored — avoid editing; note any change in their `VENDORED.txt`.
- Characters are humanoid (Quaternius rig). The Player prefab's `HumanVisual`, `Animation/Human.controller` and character materials are **generated** by `Editor/CharacterRigBuilder.cs` (via Build Dev Scene). New actions = a pose or trigger in the controller + `CharacterAnimator`: lasting poses come from synced state (`PlayerPose`), one-off moments from gameplay RPCs/events (e.g. `Interactor.Interacted`, `TaskStation.Celebrated`). Speed/jump are derived from movement — no extra sync.
- The dev scene, Player prefab and materials are **generated** by `Editor/DevSceneBuilder.cs` (menu *Paper Pushers → Setup → Build Dev Scene*). Extend the builder instead of hand-editing generated assets.

## Rules
- Host-authoritative gameplay: clients send `[ServerRpc]` requests, host validates. Only player movement is client-authoritative.
- Persistent state → SyncVar/SyncList/SyncDictionary; one-off effects → Rpcs.
- Content (tasks, items, cosmetics, modes, Boss tuning) → ScriptableObjects under `Assets/_Project/Data/`.
- Gameplay code raises events; UI subscribes. No gameplay → UI calls.
- Start/stop networking only via `ConnectionManager`.
- Before committing: `Tools/run-tests.ps1` must pass (or at least compile + edit-mode + play-mode; commands in `docs/PLAN.md`). Look at the screenshots/videos it writes to `TestResults/Captures/`. Commit `.meta` files; never commit `Library/`, `Temp/`, `Logs/`, `Builds/`.
- Commit messages: `P<phase>.<task>: <summary>`.
