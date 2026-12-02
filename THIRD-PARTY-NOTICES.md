# Third-party notices

StageTime Billiards is a port of **VRCBilliards: Community Edition** (VRCBCE) 1.6 by the VRCBilliards team
(<https://github.com/VRCBilliards/vrcbce>), MIT. The scripts are rewritten from VRCBCE's U# code (same rules and
physics); the models, textures, materials, sounds and animations are VRCBCE's. Please credit "VRCBilliards" (or
"VRCBCE Team") in worlds that use this table.

VRCBCE credits: FairlySadPanda (maintainer, lead programmer, networking), Table (maintainer, design, optimisation),
esnya (UI), M.O.O.N (UI: the menu used here), Ivylistar (Metal table), Juice (CottonFox table), akalink (Classic table,
UI, colour shaders), Varneon (optimisation), Xiexe (original fork), Silent (Filamented), Floatharr & Synergiance
(textures), Vowgan & Legoman99573 (misc. commits), Metaphira (the "Pool Parlour" fork whose physics the 1.6.0 rewrite
is based on) and harry_t (original prefab and physics code).

## VRCBilliards: Community Edition licence

```text
MIT License

Copyright (c) 2021 Hannah Giovanna Dawson

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Assets

| Asset | Source | Licence |
|---|---|---|
| Table, ball, cue, marker and label models (`Art/Models`), textures (`Art/Textures`), materials, sounds (`Art/Sounds`), toggle animations (`Art/Animations`), `Art/Fonts/VRCBCE_01.asset` | VRCBCE | MIT (VRCBCE `LICENSE`) |
| `Art/Shaders/GhostRim.shader` | Port of VRCBCE's `VRCBCE/Ghost Balls` shader | MIT |
| `Art/Fonts/Calistoga.ttf`, `Calistoga SDF.asset`, `Calistoga Atlas Outline.mat` | Calistoga, Copyright 2019 The Calistoga Project Authors (<https://github.com/SorkinType/Calistoga>), via VRCBCE | SIL Open Font License 1.1 (`Art/Fonts/OFL.txt`) |
| `Art/Textures/UI/EnableButton.png`, `Reset.png`, `ToggleUIButton.png`, `timer circle.png` | Font Awesome icons (<https://fontawesome.com>), some edited by esnya, via VRCBCE | Font Awesome icons: CC BY 4.0 (<https://creativecommons.org/licenses/by/4.0/>); edits: MIT |
| `Art/Textures/UI/Kenney_Circle_Unchecked.png` | Kenney UI Pack (<https://kenney.nl>), via VRCBCE | CC0 1.0 (Kenney's assets are public domain; VRCBCE ships no separate licence file for it) |
| `Art/Textures/UI/UI_Background.png`, `UI_Toggle_Background.png` | VRCBCE (M.O.O.N UI) | MIT |

Not included from VRCBCE: the TT Norms font (commercial licence) and the Filamented shaders (no licence; built-in
render pipeline only), and the other table themes.

## Provenance notes

- VRCBCE ships its art under its repository-wide MIT licence and has no per-file sources for the table model, ball
  textures and sound effects. Its README says the original creator, harry_t, published the same assets as public
  domain on their own GitHub, which no longer exists. The VRCBCE team's licence is the one this package relies on.
- The Font Awesome icons need attribution (CC BY 4.0): "Icons by Font Awesome (https://fontawesome.com), CC BY 4.0;
  edited by esnya." This notice provides it.
