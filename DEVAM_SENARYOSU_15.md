# Round 15 continuation scenario (12 Aralık 2026)

A new Claude session can resume from this file alone: read it, then `Captures/agents/round15/PROGRESS_*.md`, and continue from the first unchecked item. Round 14 history: `DEVAM_SENARYOSU_14.md`.

Project: Unity 6.5 URP, `D:\unity oyun\primal`. MCP instance `primal@e19d508f48b22195`. If `execute_code` is missing, call `mcp__unityMCP__manage_tools` with action `activate`, group `scripting_ext`. Blender: reachable through `mcp__unityMCP__blender_bridge` (the separate `blender` MCP server does not start), or headless `D:/blender.exe -b --factory-startup --python x.py`.

**Check `Application.dataPath` before any action.** The user has a second Unity project (`sorry-its-not-my-voice`). Never touch it.

Read `Captures/agents/round12/RULES.md` (backups, no git, execute_code limits, renders). The ownership table below replaces the one there. Reply to the user in Turkish.

Tools for round 15:
- `bash Captures/agents/round15/lock.sh <agent> take|free`: the play-mode lock (atomic, stale after 4 min).
- `bash Captures/agents/round15/cc.sh <agent>`: compiles all scripts offline, no Unity. Use it before every `refresh_unity`.
- Spear reference: `Captures/agents/round15/ref_spear.png`.

## What the user asked for in round 15 (translated)

The user saw round 14 partly working.

**B. Blood quantity and spreading.** He partly liked the new blood animation. But too little blood comes out and it does not spread on the ground. Make it behave like real physical blood: how much comes out and how it spreads must be high quality. Logically, the spreading must not stop easily.

**C. Cutting animation.** He liked the cutting animation a lot. But the hand position and the knife motion must be adjusted. The knife looks too stable, which is wrong. Big texture problems: the cut line is visible before cutting; the cut does not look clean; textures mix into each other. While cutting a part, the hand must really grab the fur and the meat, and blood must flow: ASMR-like, not exaggerated, realistic, pleasant.

**D. Spear wounds** do not appear where the spear went in.

**E. Blood loss is too strong.** A giant dinosaur with a spiky back that hits with its tail (Stegosaurus) attacked near the water. He threw the spear into its head for 70 damage. It died while running at him, though he did nothing more.

**G. Two-hand spear grip is broken**, very far from his reference image (`ref_spear.png`). Both hands do not need to be visible. If you look down a lot you may see the other hand. Left hand forward on the shaft, right hand at the front of the shoulder, gripping from below. Aim at the reference image exactly. In the reference: one right fist, palm up, fingers wrapped from below around the lower shaft, at the bottom of the screen, just right of centre. The shaft rises away from the camera toward the middle, tip slightly left of the hand and a bit above mid-height, strongly foreshortened. Keep toss/catch/throw (he loves it); the charge must pull further back than now.

**W. Round 14 leftover (lead review failed):** cliffs still blurry from afar and look like contour lines up close; pyramid mounds in low ground. See `Captures/agents/world14/lead_zoom.png`. The cut head skin cracks and the missing neck cap moved to `cut`.

## Agents and ownership (replaces RULES.md table)

| Agent | Items | Owns |
|---|---|---|
| **blood** | B, blood of C | `PrimalFx.cs`, `PrimalLiquid*.cs`, `PrimalDecay.cs`, `PrimalTrailEmitter.cs`, `PrimalBlood.shader`, blood shaders, `Editor/PrimalBlood*.cs`, new blood files |
| **damage** | D, E | `PrimalInjury.cs`, `PrimalWounds*.cs`, `PrimalWoundMarks.cs`, `Editor/PrimalWoundMarksBake.cs`, `PrimalSpear.cs`, damage/HP parts of `PrimalPrey.cs`, `PreySpecies.cs`, creature shaders and `PrimalCreatureCommon.hlsl` |
| **grip** | G | `PrimalSpearThrower.cs`, `PrimalSpearThrower.Melee.cs`, `PrimalHandRig.cs`, `PrimalHandsKit.cs`, `PrimalPlayer.cs`, `PrimalViewmodel.shader` |
| **cut** | C (hands, knife, textures), neck cap | `PrimalCutAnim.cs`, `PrimalSpearThrower.Knife.cs`, `PrimalCarry.cs`, `PrimalMeatPiece.cs`, `PrimalButcher*.cs`, `PrimalMeatCut.shader`, `Editor/PrimalHandsPlay.cs`, `Editor/PrimalKnifeShots.cs` |
| **world** | W | `Editor/PrimalIslandBuilder.cs`, `Editor/PrimalForestBuilder.cs`, `Editor/PrimalWorld14.cs`, terrain, rock and grass shaders, the scene `Faz0_Ada.unity` |

Only `world` may save the scene. Hooks of 1-3 lines in someone else's file are fine: re-read first, and report them.

Contracts: blood → cut: `PrimalFx.CutFlow` / `PrimalFx.CutRelease` (round 14, already in place). Blood visuals read bleeding from `PrimalWounds.Bleed01` and `PrimalInjury.BleedPerHour`; if `damage` changes their meaning it writes `Captures/agents/round15/NOTE_damage.txt`.

## Progress

- [x] blood: physical amount and spreading (B)
- [ ] blood: cut blood flows during cutting (C)
- [x] damage: spear wound at the entry point (D)
- [x] damage: bleed-out balanced by species size (E)
- [x] grip: grip like the reference, deeper charge, toss/catch/throw intact (G)
- [x] cut: knife motion, hand grabs fur/meat, no visible line before cutting, no texture mixing, neck cap (C)
- [x] world: cliffs sharp from afar and near, no pyramid mounds (W)
- [ ] lead: independent review of each item, images to user, update `DEVAM_PLANI.md`

## Running work

- 12 Aralık ~05:50: workflow `primal-round15` started (run `wf_9101728f-78b`): 5 build agents (blood, damage, grip, cut, world), each followed by an independent reviewer and up to 2 fix rounds. If this session dies, read `Captures/agents/round15/PROGRESS_*.md` and the reviewer folders `Captures/agents/rev_*15/`, then continue the unchecked items above.
- ~08:15: user has ~20% usage left and asked for speed (he will judge in game). Stopped the review loop. grip and damage builds were done (grip: Captures/agents/grip15/final/; damage verified in play, rev_damage found small issues). Started `primal-round15-finish` (run `wf_f646676e-e0a`): blood, cut, world, damage finish with at most 2 lock sessions each, no reviewers. Final images go to `Captures/agents/round15/final/`.
- ~09:00 finish workflow done. Final images: `Captures/agents/round15/final/`, grip: `Captures/agents/grip15/final/ref_vs_idle_play.png`. Waiting for the user's in-game verdict.
  Known weak points: cut arms (forearms) fill the lower screen and cover the wound; leg cut and CutFlow blood not checked in play; pool very dark/opaque, grass blades stick through, faint light rim; body runs look like thin strands for the first ~20 s; deer-size bleeding may now be too fast (blood saw 15.5 L in 20 s before damage raised mid-size bleeding x1.5); pyr5 mound still steep; sheer cliff close up is a flat grey wall.

## Round 15b (user feedback after seeing the images, translated)

1. Fix every weak point listed above.
2. While the knife cuts, the blood flows as if the removed surface were still there. Wrong: blood must flow as a physical liquid over the real remaining geometry.
3. While cutting meat the hands are badly placed, they come into the camera and the inner wrists show.
4. Spear grip: the hand pose is still wrong; look only at the hands.
5. Bug: animals cannot reach the creeks.
6. More blood should flow from the wound to the ground (the pool size on the ground is already more than enough).
7. Fleeing animals' blood trails must be more irregular: drop amounts close to each other except for rare outliers, but placement irregular.

Agents (speed mode, max 3 lock sessions each): cut (3 + arm weak points), blood (2, 6, 7, pool look, early strands), grip (4), creature = PrimalPrey*/PrimalInjury/PrimalPreyRoutine/PrimalEcology/PrimalHerd/PrimalPackHunt (5 + deer bleed speed), world (pyr5 mound, flat grey sheer cliff).
- Round 15b workflow `primal-round15b` started (run `wf_e035ec40-2f8`). Final images go to `Captures/agents/round15/final/b_*.png`.
- ~11:20 round 15b done (all 5 agents, images `Captures/agents/round15/final/b_*.png`). Lead refreshed Unity, 0 errors. Untested in play: cut final camera angles and leg cut, grip final thumb values. Usage limit renewed: user said "handle everything". Next: round 15c quality loop (independent review against the user's words, then fix, up to 2 rounds) for cut, blood, grip, creature, world.
- Round 15c workflow `primal-round15c` started (run `wf_71a548a4-cab`): reviewer -> fixer loops per area; reviewer images in `Captures/agents/rev_*15c/`, fix images `Captures/agents/round15/final/c_*.png`.
