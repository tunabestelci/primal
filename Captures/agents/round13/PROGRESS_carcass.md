# PROGRESS carcass (round 13)
- [x] 1 Dust balls removed: PrimalFx.Burst/Chunks (same signatures, no caller edits) now route non-blood colours to a low flat flake spray; no sphere puffs anywhere.
- [x] 2 Blood FX: new shader Primal/Blood (glossy dark-red velocity-stretched droplets, ground pools that spread, dry brown in ~1.2 game h, fade 2.5-4.5 h). Blood colours auto-route; crit hits (Chunks count>=14) add a 3-4 pulse arterial spurt; PrimalFx.BloodHit/Spurt/Drip API. Drips from fresh wounds, rate from PrimalInjury.BleedPerHour (read by reflection).
- [x] 3 Coat blood: rivulet streaks run down in rest space (per-mesh gravity axis, Blender axes fixed), wet red -> dry dark over hours -> fade on heal; fur matted along streaks.
- [x] 4 Jaw bites: elliptical crater along the biter's jaw axis, sized by jaw width, tooth-puncture arc, peeled hide underside rim, fat band, bone deeper with eaten kg. PrimalFeedAnim (own component, runs after the rig; no rig edit): grip -> head/neck pull-back -> hide strip ribbon stretches/tears -> chew.
- [x] 5 Injury visuals from PrimalInjury: empty dark eye socket + scar (glossy eye killed), broken-leg bruise + swelling, infection swelling + yellow-green pus rim + dark veins. All stored as wounds -> persist on carcass and pieces.
- [x] Extra: butchered pieces inherit the injury value factor (PrimalCarcass.InjuryFactor via PrimalDecay.InheritPiece) -> no full-price exploit.
- Sheet: Captures/agents/carcass/r13_contact_sheet.png. Weak frames: eye close-up framing, tear strip small in still.
