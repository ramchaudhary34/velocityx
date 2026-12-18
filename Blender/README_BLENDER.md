# Velocity X: Blender workflow (beginner guide)

Blender 5.3.1 is installed at `/Applications/Blender.app`. Every model is made by a Python script in `Blender/scripts/`. Scripts can be run again at any time, and each one saves a `.blend` file and preview renders.

The `Blender/` folder sits **outside** `Assets/` on purpose. Unity would otherwise try to import every `.blend` file. Only the finished FBX exports go into `Assets/_Project/Art/`.

## Stages

| Stage | Script | Output | Status |
|---|---|---|---|
| 1 Body shell | `vx01_stage1_body.py` | `VX01_Phantom/VX01_Phantom_stage1.blend`, `renders/stage1_*.png` | done |
| 2 Lights, intakes, splitter, diffuser, wing, mirrors | `vx01_stage2_details.py` | `VX01_Phantom/VX01_Phantom_stage2.blend`, `renders/stage2_*.png`, `textures/vx_honeycomb.png`, `textures/vx_carbon.png` | done |
| 3 Wheels, brakes, interior | `vx01_stage3_wheels_interior.py` | `VX01_Phantom/VX01_Phantom_stage3.blend`, `renders/stage3_*.png` | done |
| 4 Materials, baking, LODs, FBX export | `vx01_stage4_export.py` | `Assets/_Project/Art/Cars/VX01_Phantom/VX01_Phantom.fbx` (3 body LODs, 4 wheels, 4 calipers), `VX01_Phantom_final.blend` | done |
| 5+ Mountain Highway props, showroom | | | planned |

## Design (version 2)

The VX-01 Phantom is an original design, not a copy of any brand:
- **Body:** a low valley hood between raised front fenders, a pinched waist at the doors, a large teardrop canopy and muscular rear haunches. A crease runs along the shoulder line.
- **Colour:** racing yellow over a black/carbon lower body.
- **Lights:** slim, swept-back LED headlight blades and a full-width LED taillight.
- **Aero:** a side intake in a deep door scoop, a carbon rear wing on swan-neck struts, a diffuser with fins and twin exhausts.
- **Wheels:** forged gunmetal twin-spoke wheels with yellow calipers.

Game budget per car: about 52k triangles up close (body 34k plus 4 wheels at 4k each) and about 9k far away. That's 3 body detail levels and 2 wheel detail levels. Look-alike materials are merged, so the body uses 10 materials.

## Run a stage yourself

1. Open the **Terminal** app (press Cmd + Space, type `Terminal`, then press Enter).
2. Go to the project folder:
   ```
   cd ~/velocityx
   ```
3. Run the script. Blender works in the background, without a window, and finishes in about 2 minutes:
   ```
   /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python Blender/scripts/vx01_stage1_body.py
   ```
4. **Check:** the last lines printed should include `[VX] saved ...` and six `[VX] rendered ...` lines.

## Look at the result in Blender

1. Open Blender. In the menu bar choose **File > Open**, go to `velocityx/Blender/VX01_Phantom/` and open `VX01_Phantom_stage1.blend`.
2. Hover over the 3D view and press **Numpad .** (or use **View > Frame Selected**) to frame the car. On a MacBook without a numpad, use the **View** menu.
3. To see the materials, click the **Material Preview** sphere icon at the top right of the 3D view (the third of the four shading circles).
4. In the **Outliner** (top right), these objects make up the car:
   - `VX01_Body` is the car body, with its modifiers.
   - `WheelWell` objects are the dark liners inside the arches.
   - `PreviewWheels` are placeholder tyres that Stage 3 replaces.
   - `Cutters` are hidden cylinders that cut the wheel arches.
5. Click `VX01_Body`, then the blue **wrench** tab in the Properties panel. It shows the modifier stack:
   - **Mirror** builds the right half from the left.
   - **Subdivision** smooths the low-poly cage.
   - **WheelArches** cuts out the arches.

   Click the screen icon on **Subdivision** to switch it off and see the control cage underneath.

**Check:** the body is about 4.70 m long, 2.05 m wide and 1.14 m tall. Press **N** in the 3D view and read **Dimensions** in the Item tab.

## How the body is built (so you can tweak it)

At the top of `vx01_stage1_body.py`, short functions describe the car in metres:

| Function | Controls |
|---|---|
| `half_width(s)` | Plan view: nose, waist, rear haunches |
| `belt(s)` | Shoulder height along the car |
| `roof(s)` | Windscreen, roof and fastback line |
| `fender_bump(s)` | How far the wheel-arch crowns rise |
| `side_scoop(s)` | Depth of the sculpted door scoop |

`s` runs from 0 at the nose to 1 at the tail. Change a number, run the script again and compare the renders.

## About realism

A script-built car gets clean, smooth geometry and realistic materials. It will not match a car that a professional modeller spent weeks on.

If you want that level, the plan is the licensed-model route from `docs/CAR_STYLE.md`:

1. Download a properly licensed model (CC0 or CC-BY on Sketchfab, or the Unity Asset Store). Avoid real brand cars and logos.
2. Rename its parts as described in `docs/CAR_IMPORT.md` (Unity side, coming in Stage 4).
3. Unity swaps it in for the generated body automatically.

## Noctis GT (intro hero car)

`scripts/noctis_gt.py` builds an original satin-black front-engine 2+2 coupe. It reuses the VX-01 stage scripts as a library and has its own proportions and details.

```
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python Blender/scripts/noctis_gt.py
```

It writes these files:
- `NoctisGT/NoctisGT.blend`
- renders in `NoctisGT/renders/`
- `Assets/_Project/Art/Cars/NoctisGT/NoctisGT.fbx`: about 55k triangles close up and 9k far away

Two environment variables change what it does:
- `VX_FAST=1`: only 3 quick renders
- `VX_NO_EXPORT=1`: skip the FBX export

In Unity, **Velocity X > Import Car Models (Blender)**, or Build Game, imports the FBX and assigns it to `noctis_gt`.
