# Paper Pushers — Game Design Document

> **Working title.** Living document — update it as decisions are made.
> **Status:** Pre-production / concept
> **Team:** Solo developer
> **Platform:** PC (Steam)

---

## 1. One-Line Pitch

A goofy online co-op game for up to 10 friends where you play hand-drawn paper office workers who must cooperate across departments to survive a chaotic workday — before the Boss notices.

## 2. Design Pillars

Every feature should support at least one of these. If it doesn't, cut it.

1. **Nobody can do it alone.** Every meaningful task requires at least two departments. Communication is the core skill.
2. **Mundane made chaotic.** Ordinary office tasks (printing, filing, fixing the Wi-Fi) under absurd pressure and comic disasters.
3. **Your worker, your mark.** Players draw their own face and ID badge and dress up their character. Self-expression is a reward in itself.
4. **Funny with friends.** Proximity voice, physical comedy, and clip-worthy moments matter more than precision or difficulty.

## 3. Target Experience

| | |
|---|---|
| **Tone** | Goofy, lighthearted, satirical office humour. No horror, no gore. |
| **Players** | 1–10 online (sweet spot 4–8) |
| **Session length** | One shift ≈ 10–15 minutes; a "work week" run ≈ 5 shifts |
| **Camera** | First person by default; toggle to third person to show off your outfit |
| **Audience** | Friend groups who play party co-op games together on Discord/Steam |
| **Comparable feel** | Party co-op games with proximity chat and task chaos; cooperative "talk to win" puzzle games |

## 4. Core Gameplay Loop

```
Lobby (Your Desk)  →  Morning Briefing  →  The Shift  →  Performance Review  →  Rewards / Promotion
      ↑                                                                                   │
      └───────────────────────────────────────────────────────────────────────────────────┘
```

1. **Lobby — Your Desk.** Players gather in the office, draw faces, dress up, and decorate desks. Host picks the office/level.
2. **Morning Briefing.** Departments are assigned (or chosen). Admin receives the day's task board.
3. **The Shift (9:00 → 17:00).** In-game clock runs ~10–15 real minutes. Task tickets stream in; chaos events fire; the Boss patrols.
4. **Performance Review.** Team score vs. quota, plus silly individual awards.
5. **Rewards.** Earn Promotion Points (PP) → unlock cosmetics, desk items, perks, and new offices.

**Win/lose:** The team must hit a **daily productivity quota**. Missing it earns a "Formal Warning". Three warnings in a work week = the whole team is **fired** (run over, but cosmetics and unlocks are kept).

## 5. Departments (Roles)

Each department has exclusive abilities, tools, or access. Tasks chain across departments so players must coordinate.

| Department | Exclusive ability / access | Example responsibilities |
|---|---|---|
| **IT** | Can repair machines, reset passwords, access the server room | Fix printers, reboot Wi-Fi, set up PCs |
| **HR** | Holds the forms and the official stamp; required for signatures | Contracts, complaints, approving leave |
| **Facilities** | Carries the key ring, ladder, and mop | Unlock doors, clean spills, change light bulbs |
| **Admin** | Only role that sees the full task board and the Boss's schedule | Directing others, booking meeting rooms, answering phones |
| **Mailroom** *(6+ players)* | Mail cart (carries many items fast), access to the loading dock | Delivering packages and documents |
| **Marketing** *(8+ players)* | Can run the projector / meeting-room presentations | Client meetings, "synergy" presentations |

- **Scaling:** 1–3 players: departments merge (e.g. IT+Facilities). 4–5: core four. 6–10: 2–3 players per department, plus Mailroom/Marketing.
- **Solo play:** Supported but not the focus — one player holds all roles with a reduced quota.

## 6. Tasks

Tasks are tickets on the Admin board. Each lists the departments involved, a deadline, and a point value.

### Example task chains

| Task | Chain |
|---|---|
| **Onboard the New Hire** | IT sets up PC → HR prints and stamps contract → Facilities unlocks desk → Admin books welcome meeting |
| **Client Visit** | Admin books room → Facilities cleans it → Marketing sets up projector → someone brings coffee |
| **Printer Jam Emergency** | IT unjams printer → Facilities mops up the toner spill → HR reprints the lost forms |
| **Expense Report** | Employee finds receipt (somewhere in the office) → HR stamps → Admin files |
| **Fire Drill** | Everyone must reach the assembly point in time; Facilities unlocks the exit |

### Task interaction verbs (MVP set)
- **Carry** an item (one at a time; heavy items need two players)
- **Use** a station (printer, coffee machine, computer, filing cabinet)
- **Hold-to-complete** actions (typing, stamping, mopping)
- **Simple minigames** (rewire a cable, match a password, sort mail) — short, readable, funny

## 7. Chaos & Threats

### The Boss (NPC)
- Wanders the floor on a semi-predictable route (Admin can see his schedule).
- Catches players who are idle, running, holding forbidden items (e.g. the office fish), or in the wrong area.
- Being caught = productivity penalty + a public "Please see me in my office" humiliation cutscene.
- Players can **look busy** (hold a button to fake-type) to avoid getting caught.

### Chaos events (random, escalating through the week)
- Wi-Fi outage — computers stop working until IT fixes the router
- Someone microwaved fish — area becomes "stinky" and slows players down
- Printer gains sentience and runs away
- Surprise all-hands meeting — everyone must attend within 30 seconds
- Coffee machine breaks — players get "sleepy" (slower) until fixed
- Fire alarm (real or drill?)
- Power cut — lights out, find the fuse box

## 8. Characters & Customisation *(key feature)*

### Art direction
Characters are **flat paper cutout office workers** with blank paper heads. The look is deliberately simple:
- Makes player drawings feel native, not tacked on
- Cheap to animate and model for a solo developer
- Naturally funny (paper flapping, crumpling when knocked over)

### Draw-your-own
| Canvas | Details |
|---|---|
| **Face** | Drawn onto the blank head. Visible to all players. |
| **ID Badge** | "Photo", name, and job title. Worn on a lanyard; readable up close. |
| **Desk art** | Drawings pinned to your cubicle wall. |

**Drawing tool (MVP):** fixed-size canvas (e.g. 256×256), brush with 3 sizes, a 12–16 colour palette, eraser, undo, clear. No layers. Save presets locally.

### Dress-up
- Slots: **head** (hats, hair), **neck** (ties, lanyards), **body** (shirts, cardigans, vests), **held item** (mug, stress ball, clipboard).
- Colour tinting for each item.
- Unlocked through Promotion Points; some unlocked by achievements.

### Moderation (friend-lobby scale)
- Per-player "hide custom drawings" setting (replaces with default faces).
- Host can kick/ban.
- No public sharing gallery at launch.

## 9. Social & Communication

- **Proximity voice chat** — volume and muffling based on distance and walls.
- **PA system** — a microphone at reception that broadcasts to the whole office (anyone can grab it; chaos encouraged).
- **Office phones** — call another department's desk phone for long-range talk.
- **Emotes** — wave, thumbs up, facepalm, shrug, "look busy".
- **Text ping** — point at an object to place a marker ("need this here!").

## 10. Progression & Meta

- **Promotion Points (PP):** earned per shift based on team score and personal awards.
- **Job titles:** Intern → Junior → Associate → Senior → Manager → Regional Manager → VP of Synergy. Cosmetic only (shown on ID badge).
- **Unlocks:** cosmetics, desk decor, office perks (e.g. better coffee machine = shorter sleepy debuff), new offices.
- **No pay-to-win.** Any future paid content is cosmetic or new offices only.

### Performance Review awards (examples)
Employee of the Month · Most Printer Jams Caused · Best Slacker (never caught) · Distance Walked · Most Coffee Consumed · Caught by the Boss the Most

## 11. Levels / Offices

Each office adds a twist mechanic.

| Office | Twist | Phase |
|---|---|---|
| **Paperclip & Co.** (starter) | Open-plan single floor — learn the basics | MVP |
| **Skyline Tower** | Multi-floor; slow elevators and stairwells | Post-MVP |
| **Startup Garage** | No rules, beanbags, a slide, the Boss is a 22-year-old | Post-MVP |
| **Department of Forms** | Government office — everything needs triplicate copies | Post-MVP |
| **Work From Home** | Everyone in separate houses; only video calls and mailed items | Stretch |

## 12. Technical Plan

### Engine
**Recommended: Unity (C#).** Most mature ecosystem for indie online co-op with proximity chat; abundant tutorials and Steam integration libraries.
**Alternative: Godot 4** if a free/open-source engine and a lighter editor are preferred, accepting fewer multiplayer examples at 10-player scale.
*Decision pending — see Open Questions.*

### Networking
- **Topology:** Host-authoritative peer hosting (one player hosts). No dedicated servers → no server costs.
- **Transport:** Steam Networking Sockets (Steam relay) — handles NAT traversal; friends join via Steam invites.
- **Library (Unity):** FishNet or Netcode for GameObjects.
- **Lobbies:** Steam Lobbies (friends-only / invite-only / public).
- **Voice:** Steam Voice or a dedicated voice plugin with positional audio.
- **Max players:** 10.

### Key technical rules
- **Keep physics simple.** Carried items are host-owned and kinematic while held; avoid full networked rigidbody chaos. Fake "wobble" with animation, not physics.
- **Drawings sync once.** Each drawing is compressed (PNG) and sent when a player joins / updates their look — never streamed while drawing.
- **Deterministic task state on host.** Clients send requests; host validates and broadcasts.

### Steam features
- Lobbies & invites, Steam relay networking, achievements, rich presence ("In a meeting at Paperclip & Co."), cloud saves for drawings and unlocks.
- Later: Steam Workshop for desk decor / custom offices (stretch).

## 13. MVP Scope (First Playable)

The goal of the MVP is to answer one question: **is this fun with friends?**

**In:**
- [ ] 1 office (Paperclip & Co., single floor)
- [ ] 3 departments: IT, HR, Facilities (Admin task board visible to all for now)
- [ ] 5 task types
- [ ] The Boss NPC with basic patrol + catch
- [ ] 2–3 chaos events
- [ ] Face drawing (no badge, no desk art yet)
- [ ] Proximity voice chat
- [ ] Steam lobby + invite, up to 10 players
- [ ] Simple performance review screen

**Out (for now):** dress-up, progression, multiple offices, Mailroom/Marketing, achievements, emotes beyond 1–2.

## 14. Roadmap (rough)

| Phase | Goal |
|---|---|
| **0. Prototype** | Single-player greybox: move, carry, use station, one task chain |
| **1. Networked prototype** | 2–4 players online via Steam; carry/task sync works |
| **2. MVP** | Everything in §13; playtest with friends weekly |
| **3. Vertical slice** | Art pass, dress-up, progression, 10-player stability, Steam page + trailer |
| **4. Early Access** | 2 offices, all departments, achievements |
| **5. 1.0** | 4+ offices, polish, Workshop (stretch) |

## 15. Risks

| Risk | Mitigation |
|---|---|
| Netcode complexity at 10 players | Host-authoritative, minimal physics, test early with real players |
| Solo scope creep | Strict MVP list; every feature must serve a pillar |
| Offensive user drawings | Hide-drawings toggle, host kick/ban, no public gallery |
| Fun depends on a full lobby | Department merging for small lobbies; solo mode |
| Art workload | Paper cutout style is cheap; reuse a small set of animations |

## 16. Open Questions

- [ ] **Engine:** Unity vs Godot — depends on prior programming experience.
- [ ] **Character style:** confirm paper cutout direction (vs. blocky/jelly alternatives).
- [ ] **Final title:** "Paper Pushers" is a placeholder.
- [ ] **Department assignment:** random, chosen, or host-assigned?
- [ ] **Failure state:** is "fired after 3 warnings" fun, or should runs never end?
- [ ] **Monetisation:** premium price point? Cosmetic DLC?
