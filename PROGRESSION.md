# Progression Design

Living design doc for how a run progresses. Adjust it as the design changes; code should follow
this document, not the other way around.

> This is a **game-design** doc. Git workflow rules live in `GIT_GALATEO.md`. For how to edit the
> tuning assets, see `AUTHORING.md`.

## Direction

The game is a **Hades-style** action roguelite, not a Vampire-Survivors-style loot collector:

- The run starts in **Samsara**, a no-enemy superpower-selection room with three doors and four physical
  superpower pickups. The player can try and swap freely, but must pick a superpower before leaving; the exit
  locks that superpower for the run. Samsara is only the opening room: progression does not loop back to it,
  so superpowers cannot be selected again mid-run.
- After Samsara, the run is a sequence of discrete rooms. Enemies are already in the room when it
  starts.
- Clear every enemy to unlock the exits; then **walk into a door** to advance.
- Each door advertises the reward category that will be offered when the *next* room is cleared, so
  the exit is a choice about future build direction, not just a hallway. The three seeded door
  categories are **Upgrades**, Mobility and Vitality; only **Upgrades** currently has stage cards.
- **Stage upgrades and level-up upgrades are separate pools.** `UpgradeDefinition.source` decides
  where a card can appear, and the two sources never mix. The seven Superstrength and nine Telekinesis
  uniques below are stage-only; tiered stat cards remain level-up-only and repeatable.
- No XP pickups. Killing an enemy grants XP **directly**, scaled by the enemy's level.
- Level-ups still happen and offer a choice drawn only from the level-up source.

Consequence: early rooms are weak and give low XP, so the player levels up slowly. Later rooms hit
harder and pay more XP, while the door choice nudges which upgrades can appear at clear time.

## Model

| Level          | Owner        | Grows with            | Drives                          |
|----------------|--------------|-----------------------|---------------------------------|
| Player level   | `Experience` | XP from kills         | XP-to-next curve, upgrade picks |
| Monster level  | `LevelDirector` | Stage progression  | Enemy stats and XP              |

### Player level

- `Experience` banks XP and resolves level-ups.
- XP-to-next comes from a `ProgressionDefinition` asset: `baseXp * growth^(level - startingLevel)`.
- Each level-up raises `Experience.LeveledUp`; `LevelUpController` pauses and offers upgrades.

### Monster level and the room

- Stages are authored as `StageDefinition` assets; `StageProgression_Default` lists them in play
  order. Each stage sets its **monster level** and a fixed `EnemyPlacement[]` (type + position).
- A stage can also be marked `superpowerSelectionStage`, which suppresses enemy spawning, shows the
  superpower pickups, and gates the exits on a selection. `activeDoorIndices` limits which shared door
  fixtures are enabled; Samsara leaves it empty so all three are reachable.
- `EnemySpawner` places those enemies once when the stage starts. They are pooled, but there is no
  timer, kill quota or replacement wave.
- Enemies are stationed: they wait until the player enters their `EnemyDefinition.aggroRadius`, then
  chase permanently.
- `LevelDirector` starts the stage, resets the player to `GameSettings.roomEntrance`, and watches
  the spawner's remaining count.
- **Advance rule: clear then walk.** When the last enemy dies, the doors unlock and show their
  category labels. A trigger on an unlocked door calls `LevelDirector.SelectExit`, which commits the
  category and starts the next stage. Locked doors do nothing on contact.
- After the last authored stage the run **escalates**: the final room's placements repeat while
  monster level keeps climbing. Setting `loopStages` on the progression restarts from stage one.
- `MonsterScaling` turns a monster level into stat and XP multipliers (health / damage / speed / XP
  grow linearly above level 1). An enemy's final XP is
  `EnemyDefinition.xpReward * MonsterScaling.XpMultiplier(level)`.

### Door-picked reward categories

- Doors are shared map fixtures in `GameSettings.doorPositions`; each is wired to one
  `UpgradeCategoryDefinition` in the generated scene.
- Picking a door stores a **pending category** on the director. It does not grant anything yet.
- When the following stage is cleared, the director calls
  `LevelUpController.QueueCategoryReward(pendingCategory)`. The controller then offers a **three-card
  choice filtered to that category**, with a title naming the category.
- Category rewards and XP level-ups share one queue, so a category choice never interrupts a panel
  that is already open. A category with fewer than three cards falls back to the rest of the **stage
  source only**; it never pulls a level-up card into a stage reward.

### Samsara: superpower selection

Samsara is the first stage in `StageProgression_Default`. It is a staging room, not a combat room:

1. No enemies are placed, so the room starts cleared. Four physical pickups — sword, spear,
   **Telekinesis** (levitating crystal) in Bow's old slot, and **Superstrength** (fists) — stand on
   the first four pedestals authored in `GameSettings.superpowerPedestalPositions`. Bow is no longer
   offered; its definition and filtered cards stay authored for later.
2. Walking into a pickup equips it. The player may pick up another at any time; the previously
   selected prop reappears at its original pedestal, so every superpower stays available to try.
3. All three doors are active. They stay locked (no label, closed art) until a superpower has been picked.
4. Walking into an unlocked door calls `SuperpowerSelection.Lock()` and advances to the next stage. The
   choice is now final for the run: swapping is no longer possible and the pickups are hidden for all
   later stages.
5. **Samsara only happens once, at the start.** `StageProgression_Default` does not loop, so there is no
   mid-run return to the pickups. Opening Samsara still initialises base stats, health/XP and an empty
   `RunUpgradeState` so every run begins from the same state.

`SuperpowerSelection` owns the selection state, `SuperpowerController` receives the chosen definition, and
`LevelDirector` drives the door gate from the stage rule. None of this uses static state or scene-wide
searches; the builder wires the references directly.

### Superpowers and two actions

Each superpower has exactly two Input System actions — **primary** and **special** — mapped to
`PrimaryAttack` / `SecondaryAttack`. Gameplay code never reads a keyboard directly. Attacks are
manual: nothing auto-fires.

| Superpower | Primary | Special | Delivery |
|---|---|---|---|
| Sword | Slash | Cleave | close melee arc; wider special |
| Spear | Thrust | Sweep | long line reach; wider special |
| Telekinesis | Thought Bolt | Psi Slash | long-range tether bolt; close cone special |
| Superstrength | Punch | Uppercut | fast short-range fists; rooted hits and a lunge/knockback special |

Bow's Shot/Spread assets remain authored but Bow is **not offered in Samsara**; Telekinesis took its
pedestal and pickup slot. Superpower-specific behaviours are **upgrades**, not extra actions. The
two-action input surface never changes.

> Sword and spear are still placeholders, and Bow is an unoffered placeholder. Superstrength and
> Telekinesis are the first two real superpowers; all of their numbers are provisional.

### Superstrength (first real superpower)

Superstrength swaps the placeholder prop for fists. Its inherent **Defense is 12**; every other
superpower has 0. Attacks are manual, with cooldowns matching the placeholder animation lengths, so a
new attack is possible by the time the last frame finishes.

- **Punch** — fast 0.28s primary, short 1.05-unit arc with a **0.5-unit forward step**. It hits in
  front once; every hit roots a plain `Foe` for 0.3s, knocks it back slightly, and disables its
  contact damage for 0.35s so a hit foe cannot punch back at close range.
- **Uppercut** — slower 1.6s special that **moves the player 1.5 world units** in the locked facing
  direction. It is a real body movement, not a physics jump: the upward "hop" is still a **sprite
  offset only**. During the movement the player is **immune to damage** and passes through enemies
  (walls/obstacles still block). The melee query sweeps the whole path and hits **each foe once**,
  with stronger knockback and contact-damage suppression.
- **Attack movement** — a dedicated `AttackMovement` component drives both steps with
  `Rigidbody2D.MovePosition` over the authored duration. Input is suspended for the step, the
  direction is captured once, and the body finishes exactly at the authored distance. It replaced
  the old velocity lunge, which blended with held input and let contacts shove the player off course.
  The attack routine was rewritten around this single step; it never writes the player's transform.
- **Visual/body split** — the player sprite lives on a `Visual` child; the root owns only physics.
  The pose player used to write its hop and captured base position to the root renderer, snapping the
  body back to the button-press position on every attack with **every** superpower. That was the
  source of the strange movement; visual code now refuses to run on the root.
- **Enemy ranks** — `Foe`, `SpecialFoe`, `Boss`. Root and knockback only reach `SpecialFoe` when the
  action opts in; bosses ignore root, stun and knockback entirely. Knockback always pushes away from
  the attacker along the hit direction. **Contact-damage suppression is rank-independent**: a landed
  melee hit briefly makes even a boss harmless, including while it is being knocked back.
- **Level-ups** — hits have a separate 20%-per-card chance to stun for 0.25s, capped at **50%** for
  this superpower. The cap is enforced in `PlayerStats`, not on the asset. A stun is not the same as the
  guaranteed 0.3s `Foe` root; they can overlap.
- **Stage upgrades** — Charge, Super Charge, Power-up, Hulk, Man of Steel, Northern Star Strike and
  Body Slam. They are **stage-clear only** and Superstrength-only. "Unique" means **once per run**;
  level-up cards remain repeatable.
  Hulk and Man of Steel share the `superstrength-form` exclusive group, so they can never both be taken.
  Super Charge requires Charge.
- **Charge** — dashing through a foe damages it once and knocks it back along the dash direction.
- **Super Charge** — **hold** Dash up to 2s for up to 2x Charge damage, then **release** to fire. A tap
  deals the same damage as plain Charge (1x). Charge progress is exposed for a future HUD meter.
- **Northern Star Strike** — replaces Punch with three full-damage hits. Its cooldown is authored at
  twice Punch's because the animation is correspondingly longer.
- **Body Slam** — replaces Uppercut with a heavier arc, the same 1.5-unit immune sweep and a larger
  sprite-only hop.

> **Tune later:** all percentages and damage values above are first-pass placeholders. Treat them as
> tuning knobs, not balancing decisions.

> **Observe:** Northern Star currently deals **full damage on every hit**. Track whether that is too
> strong once three damage frames land reliably; the simple fix is to author a per-hit damage ratio.

> **Observe:** the bonus stun is deliberately separate from the root. Watch whether a rooted-and-stunned
> `Foe` feels over-controlled before changing the chance or the root duration.

### Telekinesis (second real superpower)

Telekinesis is the **spacing / control** power. It has **0 inherent Defense**, like every power except
Superstrength. Its two manual actions are:

- **Thought Bolt** — a 0.4s-cooldown projectile: 2 damage, 9-unit range, one straight bolt. Every hit
  applies the inherent **Kinetic Tether**: the struck foe is pulled off its AI path to a 2.2-unit ring
  around the player and held for 0.25s, then released. Tethers are short external-control leases, so
  AI, root and knockback cannot fight them; bosses ignore the lease but still take the damage.
- **Psi Slash** — a 1.5s-cooldown forward `MeleeArc`: 120° cone, 2.4-unit range, 3 damage on a single
  damage frame, with a forward psi-wave VFX and two-palm cast. It is the close-range answer to
  Thought Bolt's reach.

Telekinesis bolts have **no geometry reflection**. Ricochet remains a Bow-only, geometry-reflecting
upgrade; Telekinesis' shot variants are enemy-to-enemy effects instead.

Unique Telekinesis behaviours come from typed `PowerBehaviorDefinition` assets under
`Superpowers/Behaviors`, not generic magic fields on the action:

- **MultiShot** — three straight/spread bolts at full damage (±22.5°).
- **HyperShot** — requires MultiShot and replaces it with eight bolts at 45° spacing and 60% damage
  each. One cooldown and one charge, never eight independent shots.
- **MindPierce** — hold Thought Bolt up to 0.8s to scale range and damage from 50% to 150%, with a
  dynamic trajectory preview. Release fires one piercing bolt; each extra enemy loses 10% damage
  (`0.9^n`) down to a 50% floor. Mind Pierce and Homing Chain share the `telekinesis-trajectory`
  exclusive group.
- **HomingChain** — after hitting a foe, the bolt seeks the next one within 4 units, for up to three
  hops; it expires if no next foe is in range. Damage loss is 10% per hop for the base bolt, 20% with
  MultiShot and 30% with HyperShot, floored at 50%.
- **ParallaxWave** — extends Psi Slash's cone to 2.9 units and fans hit foes out to the outer radius
  over ~0.15s. Bosses take the damage but resist the displacement.
- **Vanishing**, **Invisibility** and **Ambush Pulse** share one stealth state. Vanishing hides the
  player for 2s when a dash begins; standing still for 5s becomes indefinite invisibility. Normal
  enemies lose the target; bosses keep their lock. Stealth breaks only on attacks, never on taking
  damage, and contact damage still applies. Ambush Pulse gives the attack that breaks stealth +30%
  damage and a 0.2s stagger.

Telekinesis level-up cards are repeatable three-tier families: Focus (+5/+10/+15% damage), Tempo
(+5/+10/+15% fire rate) and Reach (+0.1/+0.25/+0.5 flat range). They are filtered to Telekinesis and
never replace tiers in later rooms. The nine stage-clear uniques above are once-per-run and
Telekinesis-only.

- **Invisible Shield** — a projectile-only radial defence with a 1.6-unit radius. Each hostile bolt
  entering it gets one 25% deflect roll; after three consecutive misses the next bolt is guaranteed.
  A deflected bolt turns friendly and flies back toward its original shooter, and each block grants
  +1 XP. Melee, contact damage and geometry are unaffected. The upgrade unlocks conditional shooter
  placements; those enemies fire hostile bolts only while the shield is owned.

> **Tune later:** all cooldowns, ranges, damage numbers and percentages above are first-pass values.
> The mechanics and their invariants are what this slice locks down.

### Dash

A dedicated `Dash` action (Space / gamepad A) dashes the player in their current facing direction.
`PlayerDash` owns the run state: one normal charge with a cooldown, plus optional always-ready
charges from upgrades. While dashing the player ignores all enemy colliders and takes no damage; a
short grace window after the dash protects against an enemy they land on. `PlayerMovement` holds the
dash velocity for the authored duration, then normal movement resumes. A stage teleport cancels an
active dash and clears its immunity and collision overrides.

The seeded **Phase Step** Mobility upgrade grants one instant dash charge. Instant charges are not
consumed permanently — they refill whenever a dash ends — so taking it always leaves one
cooldown-free dash available. Stacking the upgrade grants more consecutive free dashes.

With Superstrength's **Charge** upgrade, the dash also damages each enemy it passes through once
(with knockback). **Super Charge** turns the dash button into a hold-to-charge input: holding for the
authored 2s doubles that damage, releasing fires the dash, and a quick tap stays at 1x. The charge
window is cancelled when the game is paused.

### XP flow

1. Enemy dies → `EnemySpawner.EnemyDied` and its live count drops.
2. `KillXpGranter` reads `Enemy.XpReward` and calls `Experience.AddXp`.
3. When the live count reaches zero → `EnemySpawner.Cleared` → director unlocks doors and queues any
   pending category reward.
4. Player walks into an unlocked door → director picks that category and advances the stage.
5. When `Experience` crosses a threshold, `LevelUpController` pauses and offers a choice from the
   level-up source only, queued behind any category reward.

No pickups, no pools for XP, no magnet radius. Samsara grants no XP; the flow above starts on the
stage after the superpower is chosen.

## Upgrades

All upgrades are `UpgradeDefinition` assets in `UpgradePool`. `UpgradeDefinition.source` is the hard
split: `LevelUp` cards only appear on XP level-ups; `StageClear` cards only appear after clearing a
room with a pending door category. `category` only groups stage cards; level-ups ignore it.
`PlayerStats` aggregates chosen mods and pushes them into `Health`, `SuperpowerController`,
`PlayerMovement` and `PlayerDash`.

Seeded door categories: **Upgrades**, Mobility and Vitality. Only **Upgrades** currently has authored
stage cards; the other two remain placeholders and fall back to the same stage source rather than
soft-locking the run.

An upgrade can also carry a **superpower filter**. Global upgrades (mobility and vitality) have an
empty filter and roll for every superpower. Superpower-specific effects only appear while the matching
superpower is equipped, so a sword run never sees spear-only cards and vice versa. The generic
projectile cards — Sharpened Bolts, Rapid Fire, Split Shot and Velocity — are Bow-only and currently
**unoffered**, because Bow is not selectable. Telekinesis uses its own filtered shot cards instead.
`PlayerStats` keeps one set of accumulated totals across superpower swaps inside Samsara, so
trying a different superpower never loses an upgrade — but entering Samsara again clears everything.

`RunUpgradeState` records picks for the current run. `maxStacks: 1` makes an upgrade unique,
`exclusiveGroup` makes a group mutually exclusive, and `requires` hides a card until its prerequisite
is taken. `LevelUpController` filters with `CanOffer` and marks a pick **before** `PlayerStats.Apply`,
so action overrides are visible on the same frame the card is chosen.

Current **level-up** upgrades:

- Global: Fleet Footed, Swift Stride, Sure Footing, Phase Step, Vitality, Iron Will, Tough Skin.
- Bow-only (retained, currently unoffered): Sharpened Bolts, Rapid Fire, Split Shot, Velocity, Split
  Arrow, Ricochet, Explosive Tip.
- Sword-only: Longer Slash, Impact Wave, Keen Edge.
- Spear-only: Long Reach, Broadhead, Quick Thrust.
- Superstrength-only: Strength, Heavy Fists, Swift Punch, Critical Chance, Critical Damage, Stun
  Chance, Toughness, Vigor, Firm Grip, plus the new tiered Strength-up Low/Mid/High, Critical Hit
  Low/Mid/High and Critical Damage Low/Mid/High.
- Telekinesis-only: Focus Low/Mid/High (+5/+10/+15% damage), Tempo Low/Mid/High (+5/+10/+15% fire
  rate) and Reach Low/Mid/High (+0.1/+0.25/+0.5 flat range). All nine are repeatable tiers; later
  tiers replace nothing and a new run starts from tier one.

Current **stage** upgrades: the seven Superstrength-only uniques (Charge, Super Charge, Power-up,
Hulk, Man of Steel, Northern Star Strike and Body Slam) and the nine Telekinesis-only uniques
(Vanishing, Invisibility, Ambush Pulse, MultiShot, HyperShot, Mind Pierce, Homing Chain,
Parallax Wave and Invisible Shield). Both sets are once per run. Ricochet and impact burst remain inert-by-default
effects: they do nothing until their upgrade is taken.

### Formulas and caps

All caps live in `PlayerStats`; assets only contribute raw modifier values.

| Rule | Formula |
|---|---|
| Damage | `(base + Strength + DamageFlat) * DamagePercent` |
| Hulk low-health attack | `damage *= 1 + 0.5 * (1 - health.Normalized)` (up to +50% near 0 HP) |
| Critical | `chance` capped at 100%; on crit `damage *= 2 + CriticalDamage`, with `CriticalDamage` capped at +50% |
| Defense (Health) | `reduction = min(0.8, defense / (defense + knee))`, knee default 50; incoming damage is multiplied by `1 - reduction` |
| Man of Steel low-health defense | `defense += 40 * (1 - health.Normalized)` on top of its flat +30; refreshed whenever health changes |
| Bonus stun | `chance` capped at 50%; a successful roll adds a 0.25s stun on top of any authored root |

> **TODO — tune later:** every percentage and damage value above is provisional. In particular the
> Hulk/Man of Steel low-health curves, the 0.8 defense cap and the 2x critical baseline need playtest data.

> **TODO — Hulk/Man of Steel sprites:** the current growth/tint hooks are placeholders. Retune the
> scale and tint when the final character sprites arrive; the formulas above should not move with art.

### Experimental tracking (not final design)

- **Guard Break** — `HitEffects.GuardBreak` turns a boss's immunity to knockback into a 1.25x damage
  multiplier instead. It is implemented but no authored action enables it yet. Decide later whether
  bosses should have a breakable guard at all.
- **Hit feedback / crit flash** — melee/line VFX turn yellow and grow 20% on a critical hit. This is a
  cheap readability experiment, not a promised final feedback style.

## Decisions log

Agreed choices that shape the design. Update this when a decision changes.

- **Samsara and superpowers.** The run starts in a no-enemy superpower-selection room with four physical
  pickups; the chosen superpower is locked for the run on exit. Each superpower has exactly two manual
  actions (primary/special) and never auto-fires. Sword and spear attacks get pooled one-shot hit
  VFX (a slash and a thrust respectively). Superpower-specific behaviours are upgrade effects, not
  extra actions. Sword and spear remain placeholders, Bow is an unoffered placeholder, and
  Superstrength and Telekinesis are the first two real designs. Telekinesis replaces Bow in Samsara.
- **Dash.** It uses its own button (Space / gamepad A) rather than reusing the existing Jump action.
  The upgrade effect is **+1 always-ready charge** that refills after each dash — not a global
  cooldown removal — granted by a **new Mobility upgrade** (Phase Step) instead of replacing one of
  the existing speed upgrades. Dash passes through enemies with damage suppression and a short
  grace window afterwards.
- **Superstrength.** First real superpower: fists, fast short-range Punch, Uppercut with a forward
  lunge and knockback, and higher inherent defense. Root/stun/knockback are separated by enemy rank;
  bosses ignore all control. Cooldowns are authored to match the placeholder animations, including
  Northern Star's doubled 3-hit animation. Super Charge **fires on release**, not on press.
- **Telekinesis.** Second real superpower, and Bow's replacement in Samsara: spacing and control
  instead of defense. Thought Bolt is a long-range projectile whose hit leases the foe to a 2.2-unit
  standoff; Psi Slash is a short psi-wave cone. Its pickup uses a levitating-crystal icon.
  Unique effects are typed `PowerBehaviorDefinition` assets linked from upgrades, never magic fields
  on the action. MultiShot/HyperShot are one cooldown and one charge; HyperShot replaces MultiShot
  after its prerequisite. Mind Pierce charges on hold and fires on release, and is mutually exclusive
  with enemy-to-enemy Homing Chain. Homing Chain expires when no next foe is in range and never
  reflects off walls — geometry reflection stays Bow-only. Vanishing, Invisibility and Ambush Pulse
  share one stealth state; attacks break stealth, damage does not, and bosses keep their lock. All
  Telekinesis stage uniques are once per run, while its tiered level-up cards repeat. Invisible Shield
  is the projectile-only deflect with pity XP, and it gates the shooter placements.
- **Samsara reset.** Nothing survives a loop back to the selection room: upgrades, stats and the
  superpower choice are all initialised. Neither real superpower has its own door; the seven
  Superstrength and nine Telekinesis uniques are once per run, while tiered level-up cards repeat.
- **No real jump.** Uppercut and Body Slam offset the sprite upward and move the body 1.5 units
  forward; never add a Rigidbody hop to sell the animation. Damage immunity lasts only for the
  movement window, and dash/attack immunity leases are independent so one ending cannot cancel the
  other.

## Open questions / to tune

- **Room shape / door count**: three doors on the far edge is the current placeholder. Positions live in
  `GameSettings`, so more or fewer can be authored without code. There is deliberately no Superpowers
  door.
- **Scaling shape**: linear per level for now. May become a curve asset.
- **Enemy variety per stage**: stages already list placements of any enemy type and an authored
  `EnemyRank`; more ranks/types still to author.
- **Category list**: Upgrades, Mobility and Vitality are the door categories; Superpowers is an
  authoring-only category. Only Upgrades has stage cards today; final categories remain to be designed.
- **Superpowers**: sword/spear remain placeholder props and Bow is a retained, unoffered placeholder.
  Superstrength and Telekinesis are the first two real designs, but all their numbers are provisional
  and their animation frames are crude stand-ins.
- **Tune percentages/damage later**: every Superstrength value, the defense knee/cap, crit baseline,
  stun chance and Charge/Super Charge multiplier needs a balancing pass. Do not treat the seeded
  values as final. The contact-suppression windows (0.35s Punch / 0.45s Uppercut / 0.5s Body Slam)
  and the step distances (0.5 Punch / 1.5 Uppercut and Body Slam) are provisional too. The same
  applies to Telekinesis' cooldowns, 9-unit bolt range, tether standoff/duration, volley counts,
  charge scaling, homing loss and stealth windows.
- **Observe — stun:** the 20%/50% bonus stun sits on top of a guaranteed 0.3s `Foe` root. Watch for
  perma-control before raising either number.
- **Observe — Northern Star:** each of the three hits currently deals full damage. Track whether that
  out-damages Uppercut by too much; a per-hit ratio can be authored later.
- **Experiment — Guard Break / hit feedback:** boss damage conversion and the crit flash are tracked
  above; keep or cut after playtests.
- **Telekinesis Slice 2 tuning:** watch the 25% deflect rate, four-bolt pity and +1 XP per block in
  playtests. Shooter bolt damage/range and the conditional placement count are authored on
  `Enemy_Shooter.asset` and the stage placements; keep them out of tiers until they feel fair.
- **Run end / boss stages**: not modelled yet. `Boss` rank exists and is immune to control effects, but
  no boss stage is authored.
