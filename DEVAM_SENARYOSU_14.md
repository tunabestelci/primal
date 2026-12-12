# Round 14 continuation scenario (12 Aralık 2026)

A new Claude session can resume from this file alone: read it, then `Captures/agents/round14/PROGRESS_*.md`, and continue from the first unchecked item.

Project: Unity 6.5 URP, `D:\unity oyun\primal`. MCP instance `primal@e19d508f48b22195`. If `execute_code` is missing, call `mcp__unityMCP__manage_tools` with action `activate`, group `scripting_ext`.

**Check `Application.dataPath` before any action.** The user has a second Unity project (`sorry-its-not-my-voice`). Never touch it.

Read `Captures/agents/round12/RULES.md` first: backups, PLAY.lock, compile checks, `execute_code` limits. The ownership table below replaces the one in that file. Reply to the user in Turkish.

## What the user asked for (translated; * = "important, needs special effort")

**1\*. Blood.** He dislikes the current spurt, the flow and the cutting blood. He wants it realistic, fluid, smooth, satisfying "like ASMR". Flawless motion matters more than gore.

**2\*. Wounds must match the attack.** No automatic generic scratch. Each animal leaves its own mark: a bite leaves that species' mouth and tooth pattern, a claw leaves that species' claw pattern, and so on.

**3. World.** Some grass floats above the ground. Some parts of the mountains are blurry. Mountain ridges are unrealistically sharp and triangular.

**4. Meat cutting needs a real animation.** Now only the hand moves. The knife must visibly cut the meat and take the piece out.

**5. Entelodon:** cutting the "head" cuts the bristles on its back instead.

**6\*. Spear grip like his reference image.** First person, TWO hands closed around the lower part of the shaft, at the bottom of the screen just right of centre. Fists stacked, thumbs wrapped, only wrists and hands visible. The shaft rises away from the camera toward the middle of the screen, tip slightly left of the hands and a little above mid-height, strongly foreshortened. Integrate the existing toss/catch/throw (he loves it) without breaking it. The charge must pull the spear back clearly further than now so the tension can be felt.

## Agents and ownership

| Agent | Items | Owns |
|---|---|---|
| **blood** | 1, 2 | `PrimalFx.cs`, `PrimalWounds.cs`, `PrimalFeedAnim.cs`, `PrimalDecay.cs`, `PrimalBlood.shader`, creature shaders and `PrimalCreatureCommon.hlsl`, new blood files |
| **hands** | 4, 6 | `PrimalSpearThrower*.cs`, `PrimalCarry.cs`, `PrimalHandRig.cs`, `PrimalHandsKit.cs`, `PrimalMeatPiece.cs`, `PrimalMeatCut.shader`, `Editor/PrimalKnifeShots.cs`, new cut-animation files |
| **world** | 3, 5 | `Editor/PrimalIslandBuilder.cs`, `Editor/PrimalForestBuilder.cs`, terrain, rock and grass shaders, the scene `Faz0_Ada.unity`, `PrimalButcher.cs` |

Only `world` may save the scene. Hooks of 1-3 lines in someone else's file are fine: re-read first, and report them.

## Contract between blood and hands

`blood` adds these to `PrimalFx` first and writes `Captures/agents/round14/API_READY_blood.txt`:

```
// Called every frame while the knife is in the meat. a-b: the open cut line (world), normal: out of the body,
// progress: 0..1 of this cut, stroke: -1..1 knife speed along the line. follow: transform the blood sticks to.
public static void CutFlow(Vector3 a, Vector3 b, Vector3 normal, float progress, float stroke, Transform follow);
// The piece has come free: stretch strands and drips between the two faces.
public static void CutRelease(Vector3 center, Vector3 normal, float radius, Transform piece, Transform body);
```

## Already done by the lead on 12 Aralık, before this round

Backups in `Captures/agents/lead13/backup/`.
- `PrimalWounds.EyeRest`: eyes are found as perfect sphere islands on the Head bone. Checked offline on all 19 models. The old colour test picked the antler base.
- Ground pools: opaque (5% see-through grass turned the red brown), mesh conforms to the terrain, no `atan2` seam, they fade by shrinking.
- `PrimalStreak`: depth limit, so streaks no longer pass through the body to the far side.
- Tools in `Captures/agents/lead13/`: `mkrsp.py` compiles all scripts without Unity, `fxc.py` checks HLSL without Unity.

## Progress

- [x] blood: API stubs and `API_READY_blood.txt`
- [ ] blood: fluid spurt, flow down the body, drips, pools
- [ ] blood: cut blood (CutFlow, CutRelease)
- [ ] blood: attack marks per species and attack type
- [x] hands: two-hand spear grip like the reference
- [ ] hands: charge pulls back further; toss/catch/throw still intact
- [ ] hands: cutting animation, the piece opens and comes out
- [x] world: floating grass
- [x] world: blurry mountain parts
- [x] world: ridges less sharp
- [x] world: Entelodon head cut
- [x] lead: eye socket and pools checked in play (position right on 19/19 species; pool colour too magenta and socket look passed to blood)
- [ ] world (lead review failed): cut head has skin cracks and no clean neck cap; cliffs still blurry from afar, contour-line look up close; pyramid mounds in low ground. See `Captures/agents/world14/lead_zoom.png`
- [ ] lead: review every item (moved to round 15: see `DEVAM_SENARYOSU_15.md`)
**Superseded: continue from `DEVAM_SENARYOSU_15.md`.**
