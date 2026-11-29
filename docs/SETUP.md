# Paper Pushers — Setup Guide (Milestones 1–3)

> Companion to [ARCHITECTURE.md](ARCHITECTURE.md) §9 (Build Order).
> **Goal:** by the end of this guide you can **join a friend over Steam and both walk around a greybox office**.

| Milestone | You'll be able to… | Rough time |
|---|---|---|
| 0. Project setup | Open the Unity project, everything installed, committed to git | 1–2 h |
| 1. Walk around | Host alone, walk/jump/sprint, 1st ⇄ 3rd person camera | 2–3 h |
| 2. Two players | Run two copies in the editor and see each other move | 1–2 h |
| 3. Steam | Invite a friend through Steam and play together | 2–4 h |

Each milestone ends with a **✅ Checkpoint**. Don't move on until it passes, and **commit to git after every checkpoint**.

> ⚠️ **Verify-as-you-go note:** library UIs change between versions. Where this guide names a menu or inspector field that doesn't match what you see, look for the closest equivalent — the concept is what matters. Items marked *(check)* couldn't be verified against current docs when this was written.

---

## 0. Project Setup

### 0.1 Install the tools

| Tool | Notes |
|---|---|
| **Unity Hub** | https://unity.com/download |
| **Unity 6 LTS** | In Hub → *Installs* → *Install Editor* → pick the latest **Unity 6 LTS** release. Add modules: **Windows Build Support** (plus Mac/Linux if you want them) and **Microsoft Visual Studio Community** if you don't already have an IDE. |
| **IDE** | Visual Studio, VS Code (with the C# Dev Kit + Unity extensions) or JetBrains Rider. Set it in Unity → *Edit → Preferences → External Tools*. |
| **Git** | https://git-scm.com — and clone this repo to your PC. |
| **Git LFS** *(optional, later)* | Worth it once you have big art/audio files. Not needed yet. |
| **Steam** | Installed and logged in. For Milestone 3 you'll also need **a second PC with a second Steam account** (a friend's is fine). |

### 0.2 Create the Unity project

1. Unity Hub → **New project**.
2. Template: **Universal 3D** (URP).
3. Project name: **`PaperPushers`**.
4. Location: **the folder where you cloned this repo** (so you get `Steamgame/PaperPushers/`).
5. Untick any "connect to Unity Cloud / Version Control" options — we use git.
6. **Create project**.

This repo already has a `.gitignore` at its root that ignores Unity's generated folders (`Library/`, `Temp/`, `Logs/`, etc.) inside `PaperPushers/`.

### 0.3 Check project settings

*Edit → Project Settings:*

| Setting | Value | Why |
|---|---|---|
| *Editor → Asset Serialization → Mode* | **Force Text** | Git-friendly scene/prefab files |
| *Editor → Version Control → Mode* | **Visible Meta Files** | `.meta` files must be committed |
| *Player → Other Settings → Active Input Handling* | **Input System Package (New)** or **Both** | Our scripts use the new Input System |
| *Player → Company Name / Product Name* | Your name / `Paper Pushers` | |

Unity 6 defaults to the first two; just confirm.

### 0.4 Create the folder structure

In the *Project* window, create:

```
Assets/_Project/
├── Scripts/
│   ├── Networking/
│   ├── Platform/
│   └── Player/
├── Prefabs/
├── Scenes/
└── Materials/
```

(The full structure from ARCHITECTURE.md §8 will grow from here — no need to create empty folders you won't use yet.)

### 0.5 Install FishNet (networking)

1. *Window → Package Manager* → **+** (top-left) → **Install package from git URL…**
2. Paste:
   ```
   https://github.com/FirstGearGames/FishNet.git?path=Assets/FishNet
   ```
3. Wait for import and compile. Accept any prompts it shows.

*(Alternative: install "FishNet: Networking Evolved" from the Unity Asset Store. Use one method, not both.)*

### 0.6 Install Multiplayer Play Mode (local testing)

*Window → Package Manager* → **Unity Registry** → search **Multiplayer Play Mode** → **Install**.

This lets you run extra "virtual players" from one editor (Milestone 2).

### 0.7 Commit

```bash
git add .
git commit -m "Create Unity project with FishNet"
git push
```

**✅ Checkpoint 0:** Project opens with no red errors in the *Console*. `git status` doesn't show `Library/` or `Temp/`.

---

## 1. Milestone 1 — Walk Around

### 1.1 Greybox office scene

1. *File → New Scene* → **Basic (URP)** → save as `Assets/_Project/Scenes/Office_PaperclipCo.unity`.
2. Build a rough office out of cubes (*GameObject → 3D Object → Cube*):
   - **Floor:** scale `(40, 1, 30)`, position `(0, -0.5, 0)`.
   - **Outer walls:** 4 cubes, height 3.
   - **A few desks:** cubes ~`(1.6, 0.75, 0.8)`.
   - **A "meeting room":** two inner walls with a gap for a door.
3. Make 2–3 plain materials (light grey floor, white walls, brown desks) in `_Project/Materials/` so you can tell things apart.
4. Keep the scene's **Main Camera** — it's the menu view before you connect. Position it somewhere with a nice overview.

> Tip: install **ProBuilder** (Package Manager → Unity Registry) later if you want to build rooms faster. Cubes are fine for now.

### 1.2 The PlayerController script

Create `Assets/_Project/Scripts/Player/PlayerController.cs`:

```csharp
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace PaperPushers.Player
{
    /// <summary>
    /// First/third-person movement for the local (owning) player.
    /// Movement is client-authoritative (see ARCHITECTURE.md §4.2):
    /// the owner moves itself and NetworkTransform syncs it to everyone else.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : NetworkBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float sprintSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1.0f;
        [SerializeField] private float gravity = -20f;

        [Header("Camera")]
        [Tooltip("Empty child at head height. Pitch (look up/down) rotates this.")]
        [SerializeField] private Transform cameraPivot;
        [Tooltip("Camera that is a child of cameraPivot. Disabled until we know we own this player.")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private float mouseSensitivity = 0.1f;
        [SerializeField] private Vector3 thirdPersonOffset = new Vector3(0.6f, 0.3f, -3f);

        [Header("Body")]
        [Tooltip("Renderers of this player's own body. Hidden (shadows only) in first person.")]
        [SerializeField] private Renderer[] bodyRenderers;

        private CharacterController _controller;
        private GameObject _sceneCamera;
        private float _verticalVelocity;
        private float _pitch;
        private bool _thirdPerson;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            // Every copy of the player starts with its camera off.
            // Only the owner turns theirs on (OnStartClient).
            playerCamera.gameObject.SetActive(false);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsOwner)
                return;

            // Swap the scene's menu camera for our own.
            if (Camera.main != null && Camera.main != playerCamera)
            {
                _sceneCamera = Camera.main.gameObject;
                _sceneCamera.SetActive(false);
            }

            playerCamera.gameObject.SetActive(true);
            SetThirdPerson(false);
            LockCursor(true);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsOwner)
                return;

            if (_sceneCamera != null)
                _sceneCamera.SetActive(true);
            LockCursor(false);
        }

        private void Update()
        {
            if (!IsOwner)
                return;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || mouse == null)
                return;

            HandleCursorAndCameraToggle(kb, mouse);
            HandleLook(mouse);
            HandleMovement(kb);
        }

        private void HandleCursorAndCameraToggle(Keyboard kb, Mouse mouse)
        {
            if (kb.escapeKey.wasPressedThisFrame)
                LockCursor(false);
            else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                LockCursor(true);

            if (kb.vKey.wasPressedThisFrame)
                SetThirdPerson(!_thirdPerson);
        }

        private void HandleLook(Mouse mouse)
        {
            if (Cursor.lockState != CursorLockMode.Locked)
                return;

            // Mouse delta is already "per frame" — don't multiply by deltaTime.
            Vector2 look = mouse.delta.ReadValue() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);                       // yaw turns the whole body
            _pitch = Mathf.Clamp(_pitch - look.y, -80f, 80f);       // pitch only tilts the camera
            cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void HandleMovement(Keyboard kb)
        {
            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed) input.y -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
            input = Vector2.ClampMagnitude(input, 1f);

            float speed = kb.leftShiftKey.isPressed ? sprintSpeed : walkSpeed;
            Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

            if (_controller.isGrounded)
            {
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f; // keep grounded on slopes/steps
                if (kb.spaceKey.wasPressedThisFrame)
                    _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }

            _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;
            _controller.Move(move * Time.deltaTime);
        }

        private void SetThirdPerson(bool thirdPerson)
        {
            _thirdPerson = thirdPerson;
            playerCamera.transform.localPosition = thirdPerson ? thirdPersonOffset : Vector3.zero;

            // In first person hide our own body from our camera but keep its shadow.
            ShadowCastingMode mode = thirdPerson ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (Renderer r in bodyRenderers)
                r.shadowCastingMode = mode;
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
```

**Controls:** `WASD` move · `Shift` sprint · `Space` jump · Mouse look · `V` toggle 1st/3rd person · `Esc` free the cursor (click to re-lock).

### 1.3 The Player prefab

Build it in the scene, then drag it into `_Project/Prefabs/`.

```
Player                    ← CharacterController, NetworkObject, NetworkTransform, PlayerController
├── Body                  ← Capsule (remove its CapsuleCollider), position (0, 1, 0)
├── Nose                  ← small Cube at (0, 1.6, 0.45) so you can see which way others face
└── CameraPivot           ← empty, position (0, 1.6, 0)
    └── PlayerCamera      ← Camera + AudioListener, position (0, 0, 0)
```

Steps:

1. **Create Empty** → name `Player`, position `(0, 0, 0)`.
2. Add **Character Controller**: *Center* `(0, 1, 0)`, *Height* `2`, *Radius* `0.4`.
3. Add child **Capsule** → name `Body`, position `(0, 1, 0)`. **Remove its Capsule Collider** (the Character Controller is the collider).
4. Add child **Cube** → name `Nose`, scale `(0.2, 0.2, 0.3)`, position `(0, 1.6, 0.45)`. Remove its Box Collider.
5. Add child **Create Empty** → `CameraPivot` at `(0, 1.6, 0)`.
6. Under `CameraPivot`, add **Camera** → `PlayerCamera`. Make sure it has an **Audio Listener**. Set its *Tag* to **Untagged** (not MainCamera).
7. On `Player`, add components:
   - **NetworkObject** (FishNet).
   - **NetworkTransform** (FishNet) → tick **Client Authoritative** *(check — the option name may differ slightly between FishNet versions; you want the owner's movement to be sent to the server)*.
   - **PlayerController** → assign *Camera Pivot*, *Player Camera*, and drag `Body` + `Nose` into *Body Renderers*.
8. Drag `Player` from the Hierarchy into `_Project/Prefabs/` → then **delete it from the scene** (it will be spawned by the network).

> FishNet keeps a list of spawnable prefabs and normally adds prefabs with a NetworkObject automatically. If you later see an error about the prefab not being registered, look in the **Fish-Networking** menu for a *Refresh Default Prefabs* option *(check)*.

### 1.4 The NetworkManager

1. **Create Empty** → `NetworkManager`.
2. Add component **NetworkManager** (FishNet). It adds/creates the other managers it needs.
3. Add component **Tugboat** (FishNet's default UDP transport — used for local testing).
4. Add component **PlayerSpawner** (FishNet) *(check)*:
   - *Player Prefab* → your `Player` prefab.
   - *Spawns* → create 3–4 empty GameObjects in the office named `SpawnPoint_1..4` (spread out, slightly above the floor) and assign them.

### 1.5 A temporary connect menu

Create `Assets/_Project/Scripts/Networking/DevConnectUI.cs`:

```csharp
using FishNet;
using FishNet.Managing;
using UnityEngine;

namespace PaperPushers.Networking
{
    /// <summary>
    /// Throwaway debug buttons for local testing with the Tugboat transport.
    /// Replaced by a real menu later.
    /// </summary>
    public class DevConnectUI : MonoBehaviour
    {
        private void OnGUI()
        {
            NetworkManager nm = InstanceFinder.NetworkManager;
            if (nm == null)
                return;

            GUILayout.BeginArea(new Rect(10, 10, 240, 200), GUI.skin.box);
            GUILayout.Label("Local (Tugboat)");

            bool serverOn = nm.ServerManager.Started;
            bool clientOn = nm.ClientManager.Started;

            if (!serverOn && !clientOn)
            {
                if (GUILayout.Button("Host"))
                {
                    nm.ServerManager.StartConnection();
                    nm.ClientManager.StartConnection();
                }
                if (GUILayout.Button("Join (localhost)"))
                    nm.ClientManager.StartConnection();
            }
            else
            {
                GUILayout.Label(serverOn ? "Hosting" : "Connected as client");
                if (GUILayout.Button("Disconnect"))
                {
                    nm.ClientManager.StopConnection();
                    if (serverOn)
                        nm.ServerManager.StopConnection(true);
                }
            }

            GUILayout.EndArea();
        }
    }
}
```

Add it to the `NetworkManager` GameObject (or any object in the scene).

### 1.6 Play

1. **Save** the scene. Add it to *File → Build Profiles → Scene List* (only scene for now).
2. Press **Play** → click **Host**.

**✅ Checkpoint 1:** You spawn at a spawn point, can walk/sprint/jump around the office, look with the mouse, and press `V` to see your capsule in third person. `Esc` frees the cursor so you can click Disconnect. **Commit.**

---

## 2. Milestone 2 — Two Players See Each Other

### 2.1 Enable a virtual player

1. *Window → Multiplayer → Multiplayer Play Mode*.
2. Tick **Player 2** (it boots a second editor instance — first time takes a minute).

### 2.2 Test

1. Press **Play**.
2. In the main editor → **Host**.
3. In Player 2's window → **Join (localhost)**.

**✅ Checkpoint 2:**
- Each window controls only its own capsule.
- Each window sees the other capsule move and turn (the "nose" shows direction).
- Only one camera is active per window (you're not seeing through the other player).
- Disconnecting the client removes its capsule on the host.

**Commit.**

### 2.3 Common problems

| Symptom | Likely cause / fix |
|---|---|
| Both windows move the same capsule | `if (!IsOwner) return;` missing in `Update`, or input code outside the owner check |
| You see through the other player's eyes | Player camera not disabled in `Awake`, or camera tagged *MainCamera* |
| Other player doesn't move on your screen | NetworkTransform missing, or not set to client authoritative |
| Other player is jittery | Normal at first — tune NetworkTransform interpolation later |
| "Prefab not registered / not found" | Refresh FishNet's default prefabs (see 1.3 note) |
| Can't click the GUI buttons | Press `Esc` to unlock the cursor |

---

## 3. Milestone 3 — Join a Friend over Steam

During development we use Valve's public test app **Spacewar (App ID 480)**. Your friends will see "Spacewar" as the game you're playing — that's expected. Swap to your own App ID once you've paid the Steam Direct fee and created your app.

### 3.1 Install Steamworks.NET

1. *Package Manager → + → Install package from git URL…*
2. Paste:
   ```
   https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net
   ```
   *(check — if this fails, follow the official instructions at https://steamworks.github.io/installation/)*
3. Make sure a file named **`steam_appid.txt`** containing just `480` exists in the **project root** (`PaperPushers/steam_appid.txt`, next to `Assets/`). Create it if it's not there. This tells Steam which app the editor is pretending to be.

### 3.2 Install FishySteamworks (FishNet's Steam transport)

1. Download the latest `FishySteamworks.unitypackage` from the **Releases** page of https://github.com/FirstGearGames/FishySteamworks.
2. *Assets → Import Package → Custom Package…* → select it → **Import**.
3. FishySteamworks ships an optional `SteamManager.unitypackage`. **Don't import it** — we use our own `SteamBootstrap` below. (Use one or the other; two would initialise Steam twice.)

### 3.3 SteamBootstrap — start Steam

Create `Assets/_Project/Scripts/Platform/SteamBootstrap.cs`:

```csharp
using Steamworks;
using UnityEngine;

namespace PaperPushers.Platform
{
    /// <summary>
    /// Initialises the Steam API once and pumps its callbacks every frame.
    /// Runs before other scripts so they can check SteamBootstrap.Initialized.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class SteamBootstrap : MonoBehaviour
    {
        public static bool Initialized { get; private set; }
        private static SteamBootstrap _instance;

        private void Awake()
        {
            if (_instance != null)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            try
            {
                Initialized = SteamAPI.Init();
            }
            catch (System.DllNotFoundException e)
            {
                Debug.LogError($"[Steam] steam_api library not found: {e.Message}");
            }

            if (Initialized)
                Debug.Log($"[Steam] Initialised. Logged in as {SteamFriends.GetPersonaName()}");
            else
                Debug.LogError("[Steam] SteamAPI.Init failed. Is Steam running and logged in? Is steam_appid.txt present?");
        }

        private void Update()
        {
            if (Initialized)
                SteamAPI.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            if (!Initialized)
                return;
            SteamAPI.Shutdown();
            Initialized = false;
        }
    }
}
```

In the scene: **Create Empty** → `Steam` → add **SteamBootstrap**.

### 3.4 SteamLobby — host, invite, join

How it works:

```mermaid
sequenceDiagram
    participant A as Host (PC A)
    participant S as Steam
    participant B as Friend (PC B)
    A->>S: CreateLobby(FriendsOnly, 10)
    S-->>A: LobbyCreated
    A->>S: SetLobbyData("HostAddress", my SteamID)
    A->>A: Start server + client (FishySteamworks)
    A->>S: Open invite dialog → invite friend
    S-->>B: Invite appears in Steam chat
    B->>S: Accept → JoinLobby
    S-->>B: LobbyEnter
    B->>S: GetLobbyData("HostAddress")
    B->>A: ClientManager.StartConnection(host SteamID) via Steam relay
```

Create `Assets/_Project/Scripts/Networking/SteamLobby.cs`:

```csharp
using FishNet;
using FishNet.Managing;
using PaperPushers.Platform;
using Steamworks;
using UnityEngine;

namespace PaperPushers.Networking
{
    /// <summary>
    /// Creates/joins Steam lobbies and starts FishNet over FishySteamworks.
    /// The lobby stores the host's SteamID; joiners connect to it via the Steam relay.
    /// </summary>
    public class SteamLobby : MonoBehaviour
    {
        private const string HostAddressKey = "HostAddress";

        [SerializeField] private int maxPlayers = 10;

        // Steamworks.NET callbacks must be kept in fields or they get garbage collected.
        private Callback<LobbyCreated_t> _lobbyCreated;
        private Callback<GameLobbyJoinRequested_t> _joinRequested;
        private Callback<LobbyEnter_t> _lobbyEntered;

        private bool _isHost;
        public CSteamID CurrentLobby { get; private set; } = CSteamID.Nil;

        private void Start()
        {
            if (!SteamBootstrap.Initialized)
            {
                Debug.LogWarning("[SteamLobby] Steam not initialised — Steam lobbies disabled.");
                enabled = false;
                return;
            }

            _lobbyCreated = Callback<LobbyCreated_t>.Create(OnLobbyCreated);
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            _lobbyEntered = Callback<LobbyEnter_t>.Create(OnLobbyEntered);
        }

        public void HostLobby()
        {
            _isHost = true;
            SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxPlayers);
        }

        public void InviteFriends()
        {
            if (CurrentLobby != CSteamID.Nil)
                SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobby);
        }

        public void LeaveLobby()
        {
            NetworkManager nm = InstanceFinder.NetworkManager;
            nm.ClientManager.StopConnection();
            if (nm.ServerManager.Started)
                nm.ServerManager.StopConnection(true);

            if (CurrentLobby != CSteamID.Nil)
                SteamMatchmaking.LeaveLobby(CurrentLobby);

            CurrentLobby = CSteamID.Nil;
            _isHost = false;
        }

        private void OnLobbyCreated(LobbyCreated_t result)
        {
            if (result.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"[SteamLobby] Failed to create lobby: {result.m_eResult}");
                _isHost = false;
                return;
            }

            CurrentLobby = new CSteamID(result.m_ulSteamIDLobby);
            SteamMatchmaking.SetLobbyData(CurrentLobby, HostAddressKey, SteamUser.GetSteamID().ToString());

            NetworkManager nm = InstanceFinder.NetworkManager;
            nm.ServerManager.StartConnection();
            nm.ClientManager.StartConnection();
            Debug.Log($"[SteamLobby] Hosting lobby {CurrentLobby}");
        }

        // Fired when the player accepts an invite / clicks "Join game" in Steam while the game is running.
        private void OnJoinRequested(GameLobbyJoinRequested_t request)
        {
            SteamMatchmaking.JoinLobby(request.m_steamIDLobby);
        }

        // Fired for everyone who enters a lobby — including the host right after creating it.
        private void OnLobbyEntered(LobbyEnter_t entered)
        {
            CurrentLobby = new CSteamID(entered.m_ulSteamIDLobby);
            if (_isHost)
                return; // host already started in OnLobbyCreated

            string hostAddress = SteamMatchmaking.GetLobbyData(CurrentLobby, HostAddressKey);
            Debug.Log($"[SteamLobby] Joined lobby {CurrentLobby}, connecting to host {hostAddress}");
            InstanceFinder.NetworkManager.ClientManager.StartConnection(hostAddress);
        }

        // Temporary debug UI (top-right). Replaced by a real menu later.
        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(Screen.width - 250, 10, 240, 160), GUI.skin.box);
            GUILayout.Label($"Steam: {SteamFriends.GetPersonaName()}");

            if (CurrentLobby == CSteamID.Nil)
            {
                if (GUILayout.Button("Host Steam Lobby"))
                    HostLobby();
                GUILayout.Label("To join: accept a friend's invite in Steam.");
            }
            else
            {
                GUILayout.Label(_isHost ? "Hosting lobby" : "In lobby");
                if (_isHost && GUILayout.Button("Invite Friends"))
                    InviteFriends();
                if (GUILayout.Button("Leave"))
                    LeaveLobby();
            }

            GUILayout.EndArea();
        }
    }
}
```

Add **SteamLobby** to the `Steam` GameObject.

### 3.5 Switch the transport to Steam

On the `NetworkManager` GameObject:

1. Add component **FishySteamworks**.
   - Tick **Peer To Peer** (uses the Steam relay — no port forwarding).
   - Leave *Client Address* empty — `SteamLobby` passes the host's SteamID in code.
   - If it has an *App ID* / *Steam App ID* field, set it to **480**.
2. Add (or find, if already present) **TransportManager** → set its *Transport* field to **FishySteamworks**.
3. Keep **Tugboat** on the object. To go back to local editor testing, set *Transport* back to **Tugboat**.

> **Important:** two copies of the game on the **same PC** can't connect to each other through Steam. Use **Tugboat + Multiplayer Play Mode** for same-PC testing, and **FishySteamworks** for real two-PC tests.

### 3.6 Make a build

1. *File → Build Profiles* → **Windows** → make sure `Office_PaperclipCo` is in the scene list → **Build** into `PaperPushers/Builds/Windows/` (git-ignored).
2. Check **`steam_appid.txt`** (containing `480`) is **next to the `.exe`**. Copy it there if not.
3. Zip the build folder and send it to your friend (or copy it to your second PC).

### 3.7 Test with a friend

1. **Both PCs:** Steam running, logged into **different** accounts that are **Steam friends**.
2. **PC A** (you): run the build (or press Play in the editor) → **Host Steam Lobby** → **Invite Friends**.
   - The invite overlay only works in a build, not in the editor. In the editor, have your friend right-click you in their Steam friends list → *Join Game* instead.
3. **PC B** (friend): run the build *first*, then accept the invite from Steam chat.

**✅ Checkpoint 3:** Your friend joins your lobby, spawns in the office, and you can both see each other walk around. 🎉 **Commit and push.**

### 3.8 Steam troubleshooting

| Symptom | Fix |
|---|---|
| `SteamAPI.Init failed` | Steam isn't running/logged in, or `steam_appid.txt` is missing (project root for the editor, next to the `.exe` for builds) |
| `DllNotFoundException: steam_api` | Steamworks.NET didn't install correctly — reinstall it; check your target platform is supported |
| Invite button does nothing in the editor | Expected — the Steam overlay only works in builds |
| Friend accepts invite but nothing happens | Their game must already be running. (Launching the game *from* an invite is a later improvement — handle the `+connect_lobby` launch argument.) |
| Friend joins lobby but never spawns | TransportManager still set to Tugboat; or *Peer To Peer* not ticked on FishySteamworks |
| Works on LAN, fails over the internet | *Peer To Peer* off — the Steam relay isn't being used |
| Two instances on one PC won't connect | Expected with Steam — use two PCs, or Tugboat for same-PC tests |

---

## 4. What's Next

You've completed **Architecture build steps 1–3** — the riskiest part of the project. Next up (ARCHITECTURE.md §9):

- **Step 4 — Do a thing:** `IInteractable`, the `Interactor` raycast + prompt, a `TaskStation`, and the first `TaskDefinition` ScriptableObject (e.g. *Power Nap*).
- **Step 5 — Carry a thing:** `CarrySystem` with the fish 🐟.

Housekeeping to do along the way:
- Replace `DevConnectUI` + the Steam debug GUI with a real main menu.
- Add **Assembly Definitions** (ARCHITECTURE.md §8) once you have more scripts — remember to reference FishNet's and Steamworks.NET's assemblies from them.
- Register your real Steam App ID and replace `480`.
