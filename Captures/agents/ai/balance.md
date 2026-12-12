# Balance (round 12, agent ai)

## Spear damage path
Source: `PrimalSpear.cs` (read only).
- Damage = `BaseDamage` 42 × Lerp(0.55, 1.25, speed/46) × zone multiplier.
- A full-charge body hit is about **52**. It is 65 on the spine/chest zone (×1.25) and 26–37 on a leg (×0.5–0.7).
- A "good body hit" is taken as **≈55** (average of hips and chest).

`PrimalPrey.TakeHit` now applies three things (`EffectiveDamage`):
- **Head multiplier from the species asset.** The prefab zones were baked with the old values, so the asset value replaces them at runtime.
- **Hide.** A flat amount is subtracted per spear hit (stone tip against a thick hide). The minimum is 25% of the hit.
- **MaxHitFrac.** On giants, one hit can take at most this fraction of max HP, so a giant never dies to one spear even if spear damage goes up later.
- Debug kills (damage ≥ 5000) are not affected.

## Table (adults)
Juveniles: HP ×0.3–0.8 and damage ×0.25–0.8, scaled by age.

| Species | HP | Hide | MaxHitFrac | Head× | Good body hits | Head hits | Damage to player | Cooldown (s) | Windup (s) |
|---|---|---|---|---|---|---|---|---|---|
| T-Rex | 640 | 6 | 0.22 | 2.2 | **13** | 6 | **85** | 2.8 | 0.75 |
| Mammoth | 560 | 5 | 0.25 | 2.0 | **11** | 5.6 | 50 | 2.4 | 0.6 |
| Triceratops | 400 | 4 | 0.30 | 2.0 | **8** (frill deflects frontal hits) | 4 | 50 | 2.4 | 0.55 (+charge display) |
| Woolly rhino | 380 | 4 | 0.30 | 2.0 | **7.5** | 3.8 | 45 | 2.2 | 0.5 |
| Cave bear | 360 | 3 | 0.30 | 2.2 | **7** | 3.2 | **40** | 1.9 | 0.55 |
| Stegosaurus | 420 | 4 | 0.30 | 2.5 | 8 | 3.4 | 45 | 2.6 | 0.5 |
| Ankylosaurus | 380 | 5 | 0.30 | 2.0 | 7.6 (back armour deflects) | 3.8 | 50 | 2.6 | 0.55 |
| Megatherium | 400 | 4 | 0.30 | 2.0 | 8 | 4 | 42 | 2.4 | 0.6 |
| Parasaurolophus | 300 | 3 | – | 2.0 | 6 | 3 | – | – | – |
| Glyptodon | 200 | 2 | – | 2.6 | 4 (shell deflects) | 1.5 | 28 | 2.4 | 0.45 |
| Megaloceros | 150 | 1 | – | 2.0 | 3 | 1.5 | – | – | – |
| Entelodon | 170 | 1 | – | 2.0 | 3 | 1.6 | 22 | 1.6 | 0.35 |
| Gastornis | 150 | 0 | – | 2.2 | 2.7 | 1.3 | 25 | 1.6 | 0.35 |
| Smilodon | 140 | 0 | – | 2.8 | **2.5** | 1 (full-power head shot kills) | **36** | 1.7 | 0.38 |
| Dire wolf | 110 | 0 | – | 2.4 | **2** | 1 | **10** | 1.3 | 0.3 (+pounce 0.28) |
| Velociraptor | 105 | 0 | – | 2.5 | **2** | 1 | **12** | 1.2 | 0.3 (+pounce 0.42) |
| Protoceratops | 85 | 1 | – | 1.8 | 1.6 | 1 | 12 | 1.7 | 0.32 |
| Hipparion | 60 | 0 | – | 2.2 | **1–2** | 1 | – | – | – |
| Compsognathus | 20 | 0 | – | 2.0 | **1** | 1 | 4 | 1.1 | 0.25 |

Notes:
- **Hit counts** are full-charge throws. Weaker throws (speed 0.6) do about 40 per hit, so they need about 30% more hits.
- **Windups** are telegraphed: the rig attack pose, a crouch before a pounce, and pawing/display before a charge. Juveniles add up to +0.3 s of windup and miss up to 40% of attacks.
- **Animal vs animal** damage is `AttackDamage × 1.6 × scale`. For example, a T-Rex bite on another animal does 136. Rivals (not hunting each other) give up at 45% HP. Hunted prey fights back down to its flee threshold.

## Where the values live
- **Assets:** `Assets/_Game/Data/Species/Species_*.asset`. The new fields are `Hide`, `MaxHitFrac`, `SmellRange` and `AttackWindup`.
- **Setup:** `Editor/PrimalHuntSetup.cs` (now owned by ai) applies this table via `BalanceTable` / `ApplyBalance()` after each `Roster()` fill, so re-running "Av Testini Kur" keeps these values.
- **Backup:** the old assets are in `Captures/agents/ai/backup/species/`.
