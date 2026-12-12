# Round 13 continuation scenario

Read this file if usage runs out or you move to another account. A new Claude session can pick up from here.

Project: Unity 6.5 URP, `D:\unity oyun\primal`, MCP instance `primal@e19d508f48b22195`.

Always read first:
- `Captures/agents/round12/RULES.md`: play lock, backups, compile check, execute_code rules.
- The last 2 sections of `DEVAM_PLANI.md`.

## User request (round 13, translated from Turkish)

**1. Realistic attacks and heavy injuries.**
- A heavy attack can take out an eye; the eye socket stays as a permanent wound.
- A heavy attack can break a leg or arm. The animal then limps, is slower, and fights worse.
- Applies to animal vs animal attacks and to strong spear hits.

**2. Realistic carcass bites.**
- The bite crater is shaped like the biter's jaw (tooth row arc, sized per species).
- The animal eats slowly: grips, pulls with its head, tears the skin off in strips, swallows.
- Quality animation and texture work.

**3. Blood effect.**
- It currently looks like "sediment". Make it fit for blood: droplets, spurts on hit, drips, small pools or decals on the ground.
- Stylized to fit the game, not hyper-real.
- Blood stays on the animal's coat: streaks running down from the wound, matted fur.
- REMOVE the ugly ball-shaped dust cloud effect ("top top bulut").

**4. Blood loss and infection.**
- Wounds bleed over time. An animal can die from blood loss.
- A balanced system: not every hit animal dies; small wounds clot.
- Wounds can get infected (swelling, pus visual, weakness) and an infection can kill.
- A carcass that died of wounds or infection, or was wounded earlier, and is found dead and taken to the altar is worth fewer coins (the currency is "Kabuk").

## Agents and file ownership

### Agent "ai" (resumed): items 1 and 4, gameplay
- **Owns:**
  - `PrimalPrey.cs`
  - `PrimalPreyMind.cs`
  - `PrimalPreyRoutine.cs`
  - `PrimalPackHunt.cs`
  - `PreySpecies.cs`
  - new `PrimalInjury.cs`
  - `PrimalCreatureRig.cs` (limp and broken-limb locomotion only)
- **Provides `PrimalInjury`.** It sits on each prey and holds blood volume, bleed rate, infection, lost eyes, a broken-leg mask, and the cause of death. Writes `Captures/agents/round13/API_READY_injury.txt` when it compiles.
- **Effects:**
  - A lost eye cuts that side's vision and detection.
  - A broken leg means limping, about 40–60% speed, and worse fighting.
  - Bleeding scales with wound severity and clots over time. Blood-loss death is possible.
  - Infection risk grows with dirty or untreated deep wounds. Infection brings fever and weakness, and can kill over game hours.
- **Sale value hook:** carcass `SaleValue` is multiplied by `PrimalInjury.CarcassValueFactor()`. Infected or bled-out carcasses lose value; old wounds give a small penalty.

### Agent "carcass" (resumed): items 2 and 3, plus visuals for 1 and 4
- **Owns:**
  - `PrimalCarcass.cs`
  - `PrimalButcher.cs`
  - `PrimalWounds.cs`
  - `PrimalDecay.cs`
  - `PrimalFx.cs` (blood FX, dust removal)
  - the creature shaders
  - the feed/tear head motion in `PrimalCreatureRig` (small, isolated block)
- **Visuals:**
  - empty eye socket and scar;
  - broken-limb bruise;
  - infection swelling, pus and a yellow-green rim;
  - blood streaks and matted fur on the coat;
  - new blood particles and ground decals;
  - jaw-shaped bite craters;
  - skin-strip tearing during feeding.
- **Reads** `PrimalInjury` public fields (contract below).

## Contract: `PrimalInjury` (ai implements, carcass reads)

```
public class PrimalInjury : MonoBehaviour {
  public float Blood01;            // 1 = full blood volume
  public float BleedPerHour;       // current loss per game hour
  public float Infection01;        // 0..1
  public bool LeftEyeLost, RightEyeLost;
  public int BrokenLegMask;        // bit0 FL, bit1 FR, bit2 HL, bit3 HR
  public string DeathCause;        // "", "bleed", "infection", "kill"
  public float CarcassValueFactor(); // 0..1, used by PrimalCarcass.SaleValue
  public static event System.Action<PrimalInjury,int,Vector3> Injured; // kind: 0 gash, 1 bite, 2 eye, 3 limb
}
```

## Progress (agents append here; a new session continues from the first unchecked item)

- [x] ai: `PrimalInjury` stub plus `API_READY_injury`
- [x] ai: heavy hits → eye loss / broken leg (limp in rig)
- [x] ai: bleeding, clotting, blood-loss death; infection and death; balance test numbers
- [x] ai: sale value factor hook
- [x] carcass: dust balls removed; new blood FX and ground decals
- [x] carcass: blood on coat (streaks, matted fur)
- [x] carcass: jaw-shaped bites plus slow tear-feeding animation
- [x] carcass: eye socket, broken-limb, infection visuals
- [ ] lead: review renders, send to user, update `DEVAM_PLANI.md`

Detailed per-agent logs: `Captures/agents/round13/PROGRESS_<agent>.md`.
