# Rehearsal: UVR Studio

Gold: `dark-bento` (quiet dark app surface, one accent, content-led) + `linear` (sidebar app, one primary action).
Kept: the desktop window shape, a sidebar, one accent, real content in the widest pane.
Changed: the product is an audio separator, so the subject is a waveform and two stem rows; the window uses a green accent and a two-column input/output workspace.

Beats: 1 open on a loaded file → 2 press Separate → 3 progress fills in the output header → 4 both stem rows become playable and "Ready" lands → payoff 2.5s → 5 Clear (trash) removes the outputs → loop ~8.4s.

Captured:
- `shots/uvr-loop.png` — wide loop, 20 frames / 500 ms
- `shots/uvr-loop-phone.png` — 390 viewport (compact design), 20 frames / 500 ms
- `shots/uvr-states.png` — opening, each mark, end
- `shots/uvr-open.png` — wide opening still
- `shots/uvr-poster.png`, `shots/uvr-poster-phone.png` — reduced-motion posters

Gate:
- wide: `rehearsal passed (necessary, not sufficient: references/verify.md and the fresh eye in review.md still stand)`
- 390: `rehearsal passed (…)`
- states: `rehearsal passed (…)`
- stills: `film: no-issues-detected`

Film:
- `manual: same-box content change: uv-status "0%" …` → the live percentage is meant to change in place every 300 ms; the bar carries the motion, so the digits stepping is intentional.
- `incomplete: sampling gaps` → Playwright screenshot overhead on this machine (large gaps 180–380 ms), not a scene animation; gate passed, but motion between gaps was not judged by the tool. Watched the contact sheets end to end.
- `touching: uv-status … 1px from sign` → fixed by making `13%` one text node.
- `lopsided` / `appears with no entrance` on the button icon and spinner → fixed: the button now has one fixed label slot (`States`) and no swapping icon.
- `layout: output leaves -1px` / `svg runs into padding` (compact) → fixed: the progress bar is now a 3 px line that always reserves its height, so rows never move.
- `framing: window narrower than tall` / `10px short of edge` (compact) → fixed by making the compact design a responsive app panel at the stage width, not a shrunken desktop window.

Review:
- Fresh eye: the eye lands on the waveform, then follows the accent to Separate, then to the output. The payoff (two bright, playable stems + Ready) is the only strong color change. Fixed the opening rows from 0.55 to 0.66 opacity so their names are readable before the run.
- The window keeps one 30 px gutter and bleeds off the bottom; no word or action is cut.
- Compact is a second design (single column, same beats), not a squeeze.

Assumptions:
- Product name stays "UVR"; the wordmark is plain text, no invented mark.
- The model name and file name are plausible sample content.
- FPS/animations are illustrative, not tied to real inference speed.

Unresolved:
- Real backend timings; the progress steps are scripted.

Not checked:
- Integration with `separate.py`, PyTorch/ONNX inference, real audio playback.
- A production implementation (PySide6 / Qt) — this is a design concept in the Stageshow kit.
