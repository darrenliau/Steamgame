# Paper Pushers — Game Design Document

> **Working title.** Living document — update it as decisions are made.
> **Status:** Pre-production / concept
> **Team:** Solo developer
> **Platform:** PC (Steam)

---

## 1. One-Line Pitch

A goofy online party game for up to 10 friends where you play hand-drawn paper office workers — either cooperating across departments to survive a chaotic workday, or splitting into rival teams to slack off better than the other team — all before the Boss notices.

## 2. Design Pillars

Every feature should support at least one of these. If it doesn't, cut it.

1. **Nobody can do it alone.** Every meaningful task requires teamwork — across departments in co-op, within your team in versus. Communication is the core skill.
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

How a shift is won or lost depends on the game mode — see §5.

## 5. Game Modes

| Mode | Type | Players | Goal |
|---|---|---|---|
| **Work Week** | Co-op | 1–10 | Do your *job* together and survive to Friday |
| **Slack Off** | Team vs Team | 4–10 (2 teams) | Do the *forbidden* things better than the other team without getting caught |

### 5.1 Work Week (Co-op)

Everyone is on the same team. Winning happens on three layers so there is always a goal.

**Layer 1 — Win the shift (10–15 min)**
- Hit the **daily productivity quota** before 17:00.
- Earn **1–3 stars** for exceeding it (⭐ clocked out on time · ⭐⭐ Boss impressed · ⭐⭐⭐ Employee of the Month day).

**Layer 2 — Win the work week (one run, ~1 hour)**
- Monday–Thursday: rising quotas, more chaos.
- **Friday = finale shift** (boss-fight equivalent). Candidates: *The Big Pitch*, *The Audit*, *The CEO Visit* (see Open Questions).
- Survive Friday → **week won**: payday, team promotion, office party celebration.
- Missing a quota = a "Formal Warning". **3 warnings in a week = the whole team is fired** (run over; cosmetics and unlocks are kept).

**Layer 3 — Win the career (long term)**
- Each week won unlocks the next office and raises everyone's job title.
- Final goal: unlock **"Hostile Takeover"** — a last week where the team stages a boardroom coup. Beating it = the game's ending + credits.
- Afterwards: endless **Overtime** mode.

### 5.2 Slack Off (Team vs Team)

> *Two rival departments share an open-plan floor. Both are supposed to be working. Neither is.*

**Pitch:** Players split into two teams (e.g. **Accounts** vs **Marketing**, shown by lanyard and shirt colour). Each team races to complete **forbidden office activities** to earn **Slack Points**. The Boss patrols the floor — anyone caught slacking gets points deducted and a warning. The team with the most Slack Points at 17:00 wins.

#### Match flow
1. **Lobby:** players join a team (auto-balance option). Host picks office and match length.
2. **09:00 — Shift starts.** Each team gets its own **Slacker List** — a rotating set of forbidden tasks on a secret clipboard. A few **contested tasks** appear for both teams at once.
3. **Play (~10–12 min):** complete tasks, avoid the Boss, mess with the other team.
4. **17:00 — Clock-out.** Final scores, a replay of the funniest "caught" moments, and awards.

**Win condition:** most Slack Points at 17:00.
**Tiebreaker:** fewer total warnings → then whoever completed the last task first.

#### Forbidden tasks (examples)

| Task | How it works | Points | Risk |
|---|---|---|---|
| **Power Nap** | Hide under a desk/in a supply closet and hold to sleep. Snoring is audible nearby. | Low | Low |
| **Microwave Fish** | Carry fish from the fridge to the microwave, wait for it to cook. Stink spreads through the office and attracts the Boss. | Med | High |
| **Paper Airplane Strike** | Fold and throw planes at targets in the other team's area. | Low (per hit) | Med |
| **Photocopy Your Face** | Climb on the copier and press print. Bright flash! | Med | Med |
| **Office Chair Race** | Two teammates race a chair lap around the floor. | High | High |
| **Steal the Stapler** | Capture-the-flag: grab the rival team's prized red stapler and bring it to your desk. | High | Med |
| **Eat the "DO NOT EAT" Cake** | Contested: one cake in the break room — first team to finish it scores. | High | Med |
| **Sneak in Pizza** | Collect delivery at reception and get it to your team's desks unseen. Needs two players (big box). | High | High |
| **Arcade on the Work PC** | Play a short minigame on a computer; must alt-tab (look busy) when the Boss is near. | Med | Low |
| **Sticky-Note Prank** | Cover a rival's desk in sticky notes (hold to apply). | Med | Med |
| **Secret Birthday Party** | Big team task: balloons + cake + all teammates in the meeting room at once. | Very high | Very high |

Design rules for tasks:
- **Bigger points = bigger noise, longer duration, or more players needed.** Risk and reward stay linked.
- **Some tasks need 2+ teammates**, preserving the "nobody can do it alone" pillar inside each team.
- **Contested tasks** create direct clashes between teams in shared spaces (break room, reception, meeting room).
- Carried items (fish, pizza, stapler) are **contraband** — the Boss notices anyone holding them.

#### The Boss in Slack Off
- **Vision cone + hearing.** Noisy tasks (snoring, chair races, fish smell, copier flash) draw him over.
- **Suspicion meter** above his head fills when he sees something odd; when full, he investigates.
- **Caught =** the team **loses points** (based on the task's value), the player gets a **warning**, and the half-finished task is reset.
- **3 warnings = "See me in my office."** That player is stuck in a short HR meeting (≈20–30s timeout) before returning.
- **Escalation:** the Boss walks faster and checks more often as 17:00 approaches.

#### Messing with the other team
Ways to compete directly, without combat:
- **Snitch:** use the office phone to tip off the Boss about a location. He walks there to check. Long cooldown, and if nobody is slacking there, the snitching team gets a warning instead.
- **Distract:** set off the fire alarm, unplug the printer, or ring the Boss's phone to pull him *away* from your own team.
- **Lock doors / hide items:** grab the fish or the cake first so the other team can't use it.
- **Look Busy:** hold a button to fake-work; the Boss ignores you, but you can't move or do tasks.

#### Balance & team sizes
| Players | Teams |
|---|---|
| 4 | 2 v 2 |
| 6 | 3 v 3 |
| 8 | 4 v 4 |
| 10 | 5 v 5 |
| Odd numbers | Smaller team gets a Slack Point multiplier (e.g. ×1.25) |

- Each team has a **home zone** (their side of the floor) and there are **neutral zones** (break room, reception, meeting room, copier room).
- The Slacker List rotates so teams can't repeat the same safe task all match.

#### Rewards
Slack Off earns Promotion Points like co-op (winners get more), plus mode-specific cosmetics: a pillow hat, a "World's Best Slacker" mug, a fish-shaped tie.

#### Awards (Slack Off)
Master Napper · Most Wanted (most warnings) · Snitch of the Day · Ghost (zero sightings) · Fish Criminal

## 6. Departments (Roles)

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

## 7. Tasks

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

## 8. Chaos & Threats

### The Boss (NPC)
- Wanders the floor on a semi-predictable route (Admin can see his schedule).
- Catches players who are idle, running, holding forbidden items (e.g. the office fish), or in the wrong area.
- Being caught = productivity penalty + a public "Please see me in my office" humiliation cutscene.
- Players can **look busy** (hold a button to fake-type) to avoid getting caught.
- In **Slack Off** mode the Boss is the main threat, with vision cones, hearing, and a suspicion meter — see §5.2.
- **Build once, use in both modes:** the Boss AI (patrol, perception, catch) is shared tech, so time spent on it pays off twice.

### Chaos events (random, escalating through the week)
- Wi-Fi outage — computers stop working until IT fixes the router
- Someone microwaved fish — area becomes "stinky" and slows players down
- Printer gains sentience and runs away
- Surprise all-hands meeting — everyone must attend within 30 seconds
- Coffee machine breaks — players get "sleepy" (slower) until fixed
- Fire alarm (real or drill?)
- Power cut — lights out, find the fuse box

## 9. Characters & Customisation *(key feature)*

### Art direction
*Decided 2026-11-29 (replaces the earlier paper-cutout plan):* characters are **stylised low-poly 3D humans** — office workers and the Boss with full human bodies and humanoid animations that match what they're doing (idle, walk, run, jump, nap, press, type, carry; the Boss patrols, investigates, points, lectures).
- Reads instantly as "people in an office"; physical comedy comes from the animations
- One shared humanoid rig → any animation works on any character (cheap to extend)
- Player drawings still go on the face as a decal (P6), so self-expression stays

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

## 10. Social & Communication

- **Proximity voice chat** — volume and muffling based on distance and walls.
- **PA system** — a microphone at reception that broadcasts to the whole office (anyone can grab it; chaos encouraged).
- **Office phones** — call another department's desk phone for long-range talk.
- **Emotes** — wave, thumbs up, facepalm, shrug, "look busy".
- **Text ping** — point at an object to place a marker ("need this here!").

## 11. Progression & Meta

- **Promotion Points (PP):** earned per shift based on team score and personal awards.
- **Job titles:** Intern → Junior → Associate → Senior → Manager → Regional Manager → VP of Synergy. Cosmetic only (shown on ID badge).
- **Unlocks:** cosmetics, desk decor, office perks (e.g. better coffee machine = shorter sleepy debuff), new offices.
- **No pay-to-win.** Any future paid content is cosmetic or new offices only.

### Performance Review awards (examples)
Employee of the Month · Most Printer Jams Caused · Best Slacker (never caught) · Distance Walked · Most Coffee Consumed · Caught by the Boss the Most

## 12. Levels / Offices

Each office adds a twist mechanic.

| Office | Twist | Phase |
|---|---|---|
| **Paperclip & Co.** (starter) | Open-plan single floor — learn the basics | MVP |
| **Skyline Tower** | Multi-floor; slow elevators and stairwells | Post-MVP |
| **Startup Garage** | No rules, beanbags, a slide, the Boss is a 22-year-old | Post-MVP |
| **Department of Forms** | Government office — everything needs triplicate copies | Post-MVP |
| **Work From Home** | Everyone in separate houses; only video calls and mailed items | Stretch |

## 13. Technical Plan

> Full technical detail lives in [ARCHITECTURE.md](ARCHITECTURE.md). This section is the summary.

### Engine
**Decided: Unity 6 LTS (C#).** Most mature ecosystem for indie online co-op with proximity chat; abundant tutorials and Steam integration libraries. Setup steps: [SETUP.md](SETUP.md).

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

## 14. MVP Scope (First Playable)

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

## 15. Roadmap (rough)

| Phase | Goal |
|---|---|
| **0. Prototype** | Single-player greybox: move, carry, use station, one task chain |
| **1. Networked prototype** | 2–4 players online via Steam; carry/task sync works |
| **2. MVP** | Everything in §14; playtest with friends weekly |
| **3. Vertical slice** | Art pass, dress-up, progression, 10-player stability, Steam page + trailer |
| **4. Early Access** | 2 offices, all departments, achievements |
| **5. 1.0** | 4+ offices, polish, Workshop (stretch) |

## 16. Risks

| Risk | Mitigation |
|---|---|
| Netcode complexity at 10 players | Host-authoritative, minimal physics, test early with real players |
| Solo scope creep | Strict MVP list; every feature must serve a pillar |
| Offensive user drawings | Hide-drawings toggle, host kick/ban, no public gallery |
| Fun depends on a full lobby | Department merging for small lobbies; solo mode |
| Art workload | Free CC0 low-poly humans on one humanoid rig; reuse a shared animation set across all characters |

## 17. Open Questions

- [x] **Engine:** Unity 6 LTS (decided).
- [x] **Character style:** stylised low-poly 3D humans with humanoid animation (decided 2026-11-29; replaces paper cutouts).
- [ ] **Final title:** "Paper Pushers" is a placeholder.
- [ ] **Which mode is the MVP?** Slack Off may be faster to prototype (no department dependency chains) and is easier to pitch in a trailer; Work Week is the deeper co-op experience.
- [ ] **Friday finale (co-op):** The Big Pitch, The Audit, The CEO Visit — or rotate between them?
- [ ] **Slack Off teams:** fixed department names (Accounts vs Marketing) or player-named teams?
- [ ] **Snitching:** is it fun or too mean? Playtest with and without it.
- [ ] **Department assignment:** random, chosen, or host-assigned?
- [ ] **Failure state:** is "fired after 3 warnings" fun, or should runs never end?
- [ ] **Monetisation:** premium price point? Cosmetic DLC?
