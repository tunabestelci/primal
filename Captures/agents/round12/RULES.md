# Round 12: shared rules for all agents (read fully before you start)

Project: Unity 6.5 URP at `D:\unity oyun\primal`. MCP Unity instance: `primal@e19d508f48b22195`.

## Hard rules

- **No git.** Before you edit a file, copy it to `Captures/agents/<yourname>/backup/`.
- **Never kill or restart** the MCP server or Unity.
- **Never steal window focus.** Do not open GUI apps. Blender runs headless only: `D:/blender.exe -b --factory-startup --python x.py`. At most 1 Blender process per agent.
- **Write your report in English.** Keep it short.
- **Save screenshots as PNG** to `Captures/agents/<yourname>/`.

## execute_code (CodeDom, C# 6)

- No `out var`, no tuples, no local functions.
- Write `UnityEngine.Object.` explicitly.
- No `GetInstanceID`.

## Compiling

- The editor log is `D:/unity oyun/primal/Logs/Editor.log`.
- After you edit scripts, call `refresh_unity`, but **only if Unity is not playing**.
- To check the result, find the last `error CS` line and the last `Domain Reload Profiling` line in the log. An error is real only if it comes after the last domain reload. Errors around log line ~28758 are old.
- Make all related edits first, then refresh once. Every recompile interrupts the other 4 agents.

## Play mode lock (5 agents share one Unity)

- Lock file: `Captures/agents/round12/PLAY.lock`.
- **To take the lock:** check that the file is missing, or older than 4 minutes (then it is stale). Write your agent name and the time into it.
- **To release it:** exit play mode, then delete the file.
- Keep play sessions ≤ 90 s of wall time. Leave play mode quickly.
- Never step, enter or exit play mode while another agent holds the lock. Wait and retry, and do edit-mode work meanwhile.
- Never refresh or recompile while anyone holds the lock.
- How to play: `EditorApplication.isPaused=true; isPlaying=true;`, then `EditorApplication.Step()` in loops. About 700 steps is about 14 s.
- `PrimalFeel` overrides `Time.timeScale`.
- Time of day: `PrimalEcology.SetHour(h)`. One game hour is 50 s.

## Renders

Make a temporary Camera, render it to a RenderTexture, save a PNG, then destroy the camera. Save renders to your own folder. Use renders and Read to look at what you made.

## File ownership

Edit only files you own. If you truly need a hook in another agent's file:
- add only 1–3 lines with the Edit tool;
- re-read the file right before the edit;
- never rewrite another agent's file whole;
- mention the hook in your report.

| Agent | Owns |
|---|---|
| **cam** | New `PrimalSpectatorCam*.cs`. `PrimalFeel.cs`: only the time-scale multiplier hook. |
| **ai** | `PrimalPrey.cs` (AI, state, combat, HP), `PrimalPackHunt.cs`, `PrimalPreyRoutine.cs`, `PrimalHerd.cs`, `PreySpecies.cs`, `PrimalEcology.cs`. New AI files. |
| **player** | `PrimalSpearThrower.cs`, `PrimalSpear.cs`, `PrimalPlayer.cs`, `PrimalHandRig.cs`, `PrimalHandsKit.cs`, `PrimalCarry.cs`. New knife files. Knife model in Blender. |
| **carcass** | `PrimalCarcass.cs`, `PrimalButcher.cs`, `PrimalMeatPiece.cs`, `PrimalBodyFall.cs`. New scavenge, decay, wound and scar files and shaders. |
| **bugs** | `PrimalCreatureRig.cs` (locomotion, ragdoll), `PrimalTracks.cs`, `PrimalTrailEmitter.cs`, `Editor/PrimalIslandBuilder.cs` (ice spikes), rocks and colliders. |

`PrimalHud.cs`: anyone may append small, isolated methods or blocks. Re-read the file before you edit it.

## Where earlier work lives

- Status doc: `DEVAM_PLANI.md` (read the last 2 sections).
- Earlier agent notes: `Captures/agents/*/`.
