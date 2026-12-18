"""
VELOCITY X - "Noctis GT": original front-engine 2+2 performance coupe (the intro hero car).

An original design (no real brand's grille, lights, badges or plates): long power-dome hood, tall
blunt nose with a wide trapezoid grille, angular double-strip LED headlights, rising waistline,
painted coupe roof with B-pillars, L-shaped taillights, quad exhausts, satin matte-black paint,
gloss-black forged wheels with red calipers.

Reuses the VX-01 scripts as a library (body cage + subdivision + arch booleans, conformed detail
panels, wheels/calipers, LOD export) with its own proportions and details, and writes:
  Blender/NoctisGT/NoctisGT.blend, Blender/NoctisGT/renders/*.png
  Assets/_Project/Art/Cars/NoctisGT/NoctisGT.fbx  (Body_LOD0/1/2, Wheel_XX, WheelLow_XX, Caliper_XX)

Run:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python Blender/scripts/noctis_gt.py
Environment: VX_FAST=1 renders 3 quick views instead of 5 full ones.
"""
import importlib.util
import math
import os
import shutil
import bpy
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
OUT = os.path.join(ROOT, "NoctisGT")
RENDERS = os.path.join(OUT, "renders")
UNITY_DIR = os.path.abspath(os.path.join(ROOT, "..", "Assets", "_Project", "Art", "Cars", "NoctisGT"))
VX_TEX = os.path.join(ROOT, "VX01_Phantom", "textures")
CONCRETE = os.path.abspath(os.path.join(ROOT, "..", "Assets", "_Project", "Art", "ThirdParty", "PolyHaven", "Textures", "concrete_diff.jpg"))
FAST = bool(os.environ.get("VX_FAST"))
os.makedirs(RENDERS, exist_ok=True)


def load(name):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, name + ".py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


s1 = load("vx01_stage1_body")
s2 = load("vx01_stage2_details")
s3 = load("vx01_stage3_wheels_interior")
s4 = load("vx01_stage4_export")
smooth, lerp = s1.smooth, s1.lerp

# ----------------------------------------------------------------------------- dimensions
L, W, WB, FO = 4.80, 1.92, 2.86, 0.86          # length, width, wheelbase, front overhang
WHEEL_R, RIM_R, TRACK_HALF = 0.345, 0.254, 0.815
Y_NOSE, Y_TAIL = -L / 2, L / 2
Y_FA = Y_NOSE + FO
Y_RA = Y_FA + WB
S_FA, S_RA = FO / L, (FO + WB) / L
WS0, ROOF0, ROOF1, BACK1, ROOF_Z = 0.37, 0.52, 0.635, 0.885, 1.37


def bump(s, c, w):
    t = (s - c) / w
    return math.exp(-t * t)


# ----------------------------------------------------------------------------- profiles
def half_width(s):
    w = lerp(0.72, 0.935, smooth(0.0, 0.12, s))
    w += 0.028 * bump(s, S_FA, 0.08)                     # front arch flare
    w = lerp(w, 0.925, smooth(0.30, 0.40, s) * (1 - smooth(0.58, 0.68, s)))
    w += 0.032 * bump(s, S_RA, 0.10)                     # rear shoulders
    w = lerp(w, 0.925, smooth(0.94, 1.0, s))
    return w


def belt(s):
    """Shoulder line: tall blunt nose, waistline rising towards a high tail."""
    z = lerp(0.60, 0.76, smooth(0.0, 0.10, s))
    z += 0.03 * bump(s, S_FA, 0.07)
    z = lerp(z, 0.82, smooth(0.15, 0.40, s))
    z = lerp(z, 0.89, smooth(0.40, 0.75, s))
    z += 0.02 * bump(s, S_RA, 0.08)
    z = lerp(z, 0.95, smooth(0.80, 0.97, s))
    return z


def hood_centre(s):
    """Long hood with a raised power dome, then a high short trunk lid."""
    z = lerp(0.70, 0.86, smooth(0.0, 0.36, s))
    z += 0.028 * bump(s, 0.22, 0.10)
    z = lerp(z, 0.965, smooth(0.80, 0.90, s))
    z = lerp(z, 0.97, smooth(0.95, 1.0, s))
    return z


def bottom(s):
    z = 0.13
    z = lerp(0.10, z, smooth(0.0, 0.05, s))
    z = lerp(z, 0.27, smooth(0.92, 1.0, s))
    return z


def side_scoop(s):
    return 0.35 * smooth(0.30, 0.42, s) * (1 - smooth(0.62, 0.70, s))


def ring(s):
    """Half cross-section (15 points). A coupe: upright greenhouse with a wide, flat roof."""
    w = half_width(s)
    zb, zt = bottom(s), belt(s)
    cw = s1.cabin_weight(s)
    zr = s1.roof(s) if s1.roof(s) is not None else hood_centre(s)
    zr = lerp(hood_centre(s), zr, cw)
    scoop = side_scoop(s)
    zc = hood_centre(s)
    cab_base = lerp(0.45 * w, 0.84 * w, cw)
    roof_w = lerp(0.30 * w, 0.64 * w, cw)
    mid = zb + (zt - zb) * 0.5
    return [
        (0.0, zb), (0.55 * w, zb), (0.88 * w, zb + 0.015), (0.935 * w, zb + 0.11),
        (0.975 * w - 0.10 * scoop, mid - 0.04),
        (w - 0.05 * scoop, mid + 0.13),
        (0.98 * w, zt - 0.05),
        (0.92 * w, zt),
        (lerp(0.82, 0.84, cw) * w, zt + 0.006),
        (lerp(0.62 * w, cab_base, cw), lerp(zc + 0.01, zt + 0.015, cw)),
        (lerp(0.45 * w, cab_base * 0.97, cw), lerp(zc, zt + 0.09, cw)),
        (lerp(0.32 * w, lerp(cab_base, roof_w, 0.6), cw), lerp(zc, lerp(zt, zr, 0.65), cw)),
        (lerp(0.20 * w, roof_w, cw), lerp(zc, zr - 0.035, cw)),
        (lerp(0.10 * w, roof_w * 0.5, cw), lerp(zc, zr - 0.006, cw)),
        (0.0, zr),
    ]


def configure_library():
    """Points the VX-01 body/wheel builders at the Noctis GT dimensions and profiles."""
    for name, val in dict(L=L, W=W, WB=WB, FRONT_OVERHANG=FO, WHEEL_R=WHEEL_R, TRACK_HALF=TRACK_HALF,
                          Y_NOSE=Y_NOSE, Y_FA=Y_FA, Y_RA=Y_RA, S_FA=S_FA, S_RA=S_RA,
                          WS0=WS0, ROOF0=ROOF0, ROOF1=ROOF1, BACK1=BACK1, ROOF_Z=ROOF_Z,
                          half_width=half_width, belt=belt, fender_z=belt, hood_centre=hood_centre,
                          bottom=bottom, side_scoop=side_scoop, ring=ring,
                          fender_bump=lambda s: 0.0).items():
        setattr(s1, name, val)
    s3.WHEEL_R, s3.RIM_R = WHEEL_R, RIM_R


# ----------------------------------------------------------------------------- materials
def paint_material():
    m, b = s1.principled("VX_Paint_NoctisSatinBlack")
    b.inputs["Base Color"].default_value = (0.014, 0.014, 0.016, 1)
    b.inputs["Metallic"].default_value = 0.35
    b.inputs["Roughness"].default_value = 0.42        # satin / matte, soft wide highlights
    b.inputs["Coat Weight"].default_value = 0.25
    b.inputs["Coat Roughness"].default_value = 0.35
    return m


def glass_material():
    m, b = s1.principled("VX_Glass")
    b.inputs["Base Color"].default_value = (0.03, 0.035, 0.04, 1)
    b.inputs["Roughness"].default_value = 0.0
    b.inputs["Alpha"].default_value = 0.85
    try:
        m.surface_render_method = 'BLENDED'
    except Exception:
        pass
    return m


def assign_materials(ob):
    """Paint body and roof; glass for windscreen, side windows (with a painted B-pillar) and rear window."""
    me = ob.data
    for m in (paint_material(), glass_material(), s1.make_black()):
        me.materials.append(m)
    for poly in me.polygons:
        s = (poly.center.y - Y_NOSE) / L
        ks = sorted({v % s1.RING for v in poly.vertices})
        k = ks[0] if ks else 0
        idx = 0
        in_cabin = WS0 + 0.02 < s < BACK1 - 0.04
        if len(poly.vertices) > 4:
            idx = 0
        elif k <= 1:
            idx = 2
        elif k in (10, 11) and in_cabin and not (0.615 < s < 0.645):
            idx = 1                                     # side glass, B-pillar stays painted
        elif k in (12, 13) and in_cabin and (s < ROOF0 + 0.01 or s > ROOF1 - 0.01):
            idx = 1                                     # windscreen and rear window
        poly.material_index = idx


# ----------------------------------------------------------------------------- body
def build_body():
    body, stations = s1.build_cage()
    body.name = "Noctis_Body"
    assign_materials(body)
    mirror = body.modifiers.new("Mirror", 'MIRROR')
    mirror.use_axis[0] = True; mirror.use_clip = True; mirror.use_mirror_merge = True
    sub = body.modifiers.new("Subdivision", 'SUBSURF'); sub.levels = 2; sub.render_levels = 3
    cutters, liners = s1.arch_cutters()
    vol = body.copy(); vol.data = body.data.copy(); vol.name = "Noctis_BodyVolume"
    bpy.context.collection.objects.link(vol)
    vol.hide_render = True; vol.hide_viewport = True
    for lnr in liners:
        bi = lnr.modifiers.new("InsideBody", 'BOOLEAN'); bi.operation = 'INTERSECT'; bi.object = vol; bi.solver = 'EXACT'
    bo = body.modifiers.new("WheelArches", 'BOOLEAN')
    bo.operation = 'DIFFERENCE'; bo.operand_type = 'COLLECTION'; bo.collection = cutters; bo.solver = 'EXACT'
    bpy.context.view_layer.objects.active = body
    body.select_set(True)
    bpy.ops.object.shade_smooth()
    return body


# ----------------------------------------------------------------------------- details
def build_details(body):
    col = bpy.data.collections.new("Details")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Details"]
    honey = bpy.data.images.load(os.path.join(VX_TEX, "vx_honeycomb.png"))
    carb = bpy.data.images.load(os.path.join(VX_TEX, "vx_carbon.png"))
    hc = s2.textured("VX_Grille", honey, 0.45, 0.4)
    cf = s2.textured("VX_Carbon", carb, 0.25, 0.0, coat=0.8)
    gloss = s2.flat("VX_GlossBlack", (0.008, 0.008, 0.009), 0.18)
    housing = s2.flat("VX_LightHousing", (0.012, 0.013, 0.016), 0.08, 0.6)
    led = s2.emissive("VX_Headlight", (0.85, 0.93, 1.0), 30.0)
    tail = s2.emissive("VX_Taillight", (1.0, 0.02, 0.01), 20.0)
    lens = s2.flat("VX_TailLens", (0.10, 0.0, 0.0), 0.05)
    ti = s2.flat("VX_Titanium", (0.28, 0.27, 0.26), 0.3, 1.0)
    C = lambda *a, **k: s2.conformed(*a, body=body, **k)

    # ---- front: wide trapezoid grille (wider at the top), lower intake, corner air curtains
    C("Grille", [(-0.40, Y_NOSE, 0.30), (0.40, Y_NOSE, 0.30), (0.46, Y_NOSE, 0.60), (-0.46, Y_NOSE, 0.60)], (0, -1, 0), hc, mirror=False, res=(20, 12))
    C("GrilleSurround", [(-0.47, Y_NOSE, 0.59), (0.47, Y_NOSE, 0.59), (0.47, Y_NOSE, 0.615), (-0.47, Y_NOSE, 0.615)], (0, -1, 0), gloss, mirror=False, res=(20, 1), offset=0.007)
    C("LowerIntake", [(-0.36, Y_NOSE, 0.13), (0.36, Y_NOSE, 0.13), (0.38, Y_NOSE, 0.25), (-0.38, Y_NOSE, 0.25)], (0, -1, 0), hc, mirror=False)
    C("AirCurtain", [(0.56, Y_NOSE + 0.04, 0.16), (0.80, Y_NOSE + 0.18, 0.18), (0.80, Y_NOSE + 0.21, 0.44), (0.62, Y_NOSE + 0.05, 0.40)], (0, -1, 0), hc)
    sp = s2.airfoil(0.24, 0.05)
    s2.extrude_profile("Splitter", [(Y_NOSE + 0.17 + y, 0.095 + z * 0.4) for (y, z) in sp], -0.78, 0.78, cf, 8)
    # ---- headlights: angular units, an upper "eyebrow" LED and a lower LED blade
    C("HeadlightHousing", [(0.50, Y_NOSE + 0.03, 0.60), (0.86, Y_NOSE + 0.30, 0.655), (0.84, Y_NOSE + 0.35, 0.74), (0.50, Y_NOSE + 0.06, 0.70)], (0, -1, 0.3), housing, offset=0.003)
    C("HeadlightDRL", [(0.52, Y_NOSE + 0.05, 0.672), (0.84, Y_NOSE + 0.31, 0.712), (0.835, Y_NOSE + 0.33, 0.727), (0.52, Y_NOSE + 0.06, 0.687)], (0, -1, 0.3), led, offset=0.008, thick=0.002, res=(24, 2))
    C("HeadlightLED", [(0.58, Y_NOSE + 0.05, 0.622), (0.76, Y_NOSE + 0.17, 0.645), (0.76, Y_NOSE + 0.18, 0.657), (0.58, Y_NOSE + 0.06, 0.634)], (0, -1, 0.3), led, offset=0.008, thick=0.002, res=(16, 2))
    # ---- hood: two vents either side of the power dome
    C("HoodVent", [(0.17, Y_NOSE + 0.55, 0.80), (0.33, Y_NOSE + 0.55, 0.80), (0.31, Y_NOSE + 0.88, 0.84), (0.19, Y_NOSE + 0.88, 0.84)], (0, 0, 1), gloss)

    # ---- sides: fender gill, carbon sill, door shut lines, flush handle, mirrors
    C("FenderGill", [(W / 2, Y_FA + 0.44, 0.47), (W / 2, Y_FA + 0.62, 0.47), (W / 2, Y_FA + 0.62, 0.60), (W / 2, Y_FA + 0.50, 0.62)], (1, 0, 0), hc, offset=0.002)
    C("SideSill", [(W / 2, Y_FA + 0.45, 0.14), (W / 2, Y_RA - 0.45, 0.14), (W / 2, Y_RA - 0.45, 0.23), (W / 2, Y_FA + 0.45, 0.24)], (1, 0, 0), cf)
    for (y0, y1, z0, z1) in ((Y_FA + 0.66, Y_FA + 0.62, 0.22, 0.84), (Y_FA + 1.78, Y_FA + 1.74, 0.24, 0.86)):
        C("ShutLine", [(W / 2, y0, z0), (W / 2, y0 + 0.006, z0), (W / 2, y1 + 0.006, z1), (W / 2, y1, z1)], (1, 0, 0), gloss, offset=0.0015, thick=0.0, res=(1, 14))
    C("DoorHandle", [(W / 2, Y_FA + 1.42, 0.79), (W / 2, Y_FA + 1.58, 0.79), (W / 2, Y_FA + 1.58, 0.81), (W / 2, Y_FA + 1.42, 0.81)], (1, 0, 0), gloss, offset=0.003, res=(4, 1))
    y_m = Y_NOSE + WS0 * L + 0.10
    for side in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1, location=(side * 0.97, y_m, 0.93))
        pod = bpy.context.active_object; pod.name = "MirrorPod"
        pod.scale = (0.10, 0.065, 0.055); pod.rotation_euler = (0, 0, side * math.radians(10))
        pod.data.materials.append(bpy.data.materials["VX_Paint_NoctisSatinBlack"]); bpy.ops.object.shade_smooth()
        bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.014, depth=0.16, location=(side * 0.89, y_m + 0.02, 0.90),
                                            rotation=(0, math.radians(90 + side * 30), 0))
        st = bpy.context.active_object; st.name = "MirrorStalk"; st.data.materials.append(gloss)

    # ---- rear: L-shaped taillights, trunk lip spoiler, black lower bumper, diffuser, quad exhausts
    C("TaillightLens", [(0.42, Y_TAIL, 0.80), (0.91, Y_TAIL - 0.13, 0.80), (0.89, Y_TAIL - 0.16, 0.93), (0.42, Y_TAIL, 0.93)], (0, 1, 0), lens, offset=0.004, res=(20, 4))
    C("TaillightBar", [(0.46, Y_TAIL, 0.875), (0.87, Y_TAIL - 0.11, 0.875), (0.87, Y_TAIL - 0.11, 0.89), (0.46, Y_TAIL, 0.89)], (0, 1, 0), tail, offset=0.008, thick=0.002, res=(20, 2))
    C("TaillightReturn", [(0.84, Y_TAIL - 0.10, 0.82), (0.875, Y_TAIL - 0.115, 0.82), (0.875, Y_TAIL - 0.115, 0.89), (0.84, Y_TAIL - 0.10, 0.89)], (0, 1, 0), tail, offset=0.008, thick=0.002, res=(2, 8))
    s2.extrude_profile("Spoiler", [(Y_TAIL - 0.20, 0.962), (Y_TAIL - 0.02, 0.962), (Y_TAIL - 0.035, 1.005)], -0.72, 0.72, cf, 8)
    C("RearBumperLower", [(-0.82, Y_TAIL, 0.17), (0.82, Y_TAIL, 0.17), (0.84, Y_TAIL, 0.40), (-0.84, Y_TAIL, 0.40)], (0, 1, 0), gloss, mirror=False)
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, Y_TAIL - 0.42, 0.17))
    dif = bpy.context.active_object; dif.name = "Diffuser"
    dif.scale = (1.5, 0.55, 0.03); dif.rotation_euler = (math.radians(-12), 0, 0); dif.data.materials.append(cf)
    for k in (-0.24, -0.08, 0.08, 0.24):
        bpy.ops.mesh.primitive_cube_add(size=1, location=(k, Y_TAIL - 0.32, 0.18))
        fin = bpy.context.active_object; fin.name = "DiffuserFin"
        fin.scale = (0.012, 0.36, 0.13); fin.rotation_euler = (math.radians(-12), 0, 0); fin.data.materials.append(cf)
    for x in (-0.55, -0.41, 0.41, 0.55):
        bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=0.048, depth=0.2, location=(x, Y_TAIL - 0.03, 0.27), rotation=(math.radians(90), 0, 0))
        ex = bpy.context.active_object; ex.name = "ExhaustTip"; ex.data.materials.append(ti)
        so = ex.modifiers.new("Wall", 'SOLIDIFY'); so.thickness = 0.006
        bpy.ops.object.shade_smooth()
    # Two-tone sill: the lower body band is carbon/black
    ci = len(body.data.materials); body.data.materials.append(cf)
    for poly in body.data.polygons:
        ks = sorted({v % s1.RING for v in poly.vertices})
        if len(poly.vertices) == 4 and ks and ks[0] == 2 and poly.material_index == 0:
            poly.material_index = ci
    return col


# ----------------------------------------------------------------------------- wheels + interior
def build_wheels_and_interior():
    tyre = s3.flat("VX_Tyre", (0.018, 0.018, 0.019), 0.82)
    rim = s3.flat("VX_Rim_GlossBlack", (0.02, 0.021, 0.024), 0.25, 1.0, coat=0.5)
    nut = s3.flat("VX_Chrome", (0.8, 0.8, 0.8), 0.15, 1.0)
    disc = s3.flat("VX_BrakeDisc", (0.16, 0.16, 0.16), 0.45, 0.6)
    caliper = s3.flat("VX_Caliper_Red", (0.6, 0.02, 0.015), 0.3, 0.0, coat=0.6)
    leather = s3.flat("VX_Leather", (0.02, 0.02, 0.021), 0.55)
    alcantara = s3.flat("VX_Alcantara", (0.03, 0.03, 0.032), 0.9)
    carbon = bpy.data.materials["VX_Carbon"]
    col = bpy.data.collections.new("Wheels")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Wheels"]
    for tag, y, width in (("FL", Y_FA, 0.275), ("FR", Y_FA, 0.275), ("RL", Y_RA, 0.285), ("RR", Y_RA, 0.285)):
        left = tag[1] == "L"
        x = TRACK_HALF if left else -TRACK_HALF          # nose is -Y: the driver's left is +X
        wheel = s3.build_wheel(width, (tyre, rim, nut, disc))
        cal = s3.join([s3.build_caliper(width, caliper)], "Caliper")
        for ob in (wheel, cal):
            if not left:
                ob.data.transform(Matrix.Scale(-1, 4, (1, 0, 0))); ob.data.flip_normals()
            if ob is cal and tag[0] == "F":
                ob.data.transform(Matrix.Scale(-1, 4, (0, 1, 0))); ob.data.flip_normals()
            ob.location = (x, y, WHEEL_R)
        wheel.name = wheel.data.name = "Wheel_" + tag
        cal.name = cal.data.name = "Caliper_" + tag

    icol = bpy.data.collections.new("Interior")
    bpy.context.scene.collection.children.link(icol)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Interior"]
    rb = s3.rounded_block
    parts = []
    for side in (-1, 1):
        x = side * 0.40
        parts.append(rb("SeatBase", (x, 0.30, 0.36), (0.50, 0.52, 0.12), leather, 0.04))
        back = rb("SeatBack", (x, 0.56, 0.68), (0.50, 0.10, 0.66), leather, 0.04); back.rotation_euler = (math.radians(-15), 0, 0); parts.append(back)
        parts.append(rb("RearSeat", (side * 0.36, 1.10, 0.38), (0.46, 0.46, 0.12), leather, 0.04))
        rback = rb("RearBack", (side * 0.36, 1.36, 0.66), (0.46, 0.10, 0.52), leather, 0.04); rback.rotation_euler = (math.radians(-22), 0, 0); parts.append(rback)
    parts.append(rb("Dash", (0, -0.30, 0.76), (1.40, 0.36, 0.14), leather, 0.05))
    parts.append(rb("Tunnel", (0, 0.20, 0.36), (0.24, 1.0, 0.18), carbon, 0.03))
    bpy.ops.mesh.primitive_torus_add(major_radius=0.18, minor_radius=0.02, major_segments=40, minor_segments=10,
                                     location=(0.40, -0.06, 0.86), rotation=(math.radians(90 - 24), 0, 0))
    sw = bpy.context.active_object; sw.name = "SteeringRim"; sw.data.materials.append(alcantara); bpy.ops.object.shade_smooth()
    parts.append(sw)
    return s3.join(parts, "Interior")


# ----------------------------------------------------------------------------- studio + renders
def concrete_studio():
    """Dark concrete studio with a big soft overhead light, like a premium car photo shoot."""
    s1.studio_scene()
    sc = bpy.context.scene
    try:
        sc.view_settings.view_transform = 'Khronos PBR Neutral'; sc.view_settings.look = 'None'
    except Exception:
        pass
    sc.world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.35
    img = bpy.data.images.load(CONCRETE)
    def concrete(name, tint, rough, scale):
        m, b = s1.principled(name)
        nt = m.node_tree
        tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = img
        mapn = nt.nodes.new("ShaderNodeMapping"); mapn.inputs["Scale"].default_value = (scale, scale, scale)
        coord = nt.nodes.new("ShaderNodeTexCoord")
        mix = nt.nodes.new("ShaderNodeMixRGB"); mix.blend_type = 'MULTIPLY'; mix.inputs["Fac"].default_value = 1.0
        mix.inputs["Color2"].default_value = (*tint, 1)
        nt.links.new(coord.outputs["Generated"], mapn.inputs["Vector"])
        nt.links.new(mapn.outputs["Vector"], tex.inputs["Vector"])
        hs = nt.nodes.new("ShaderNodeHueSaturation"); hs.inputs["Saturation"].default_value = 0.12
        nt.links.new(tex.outputs["Color"], hs.inputs["Color"])
        nt.links.new(hs.outputs["Color"], mix.inputs["Color1"])
        nt.links.new(mix.outputs["Color"], b.inputs["Base Color"])
        b.inputs["Roughness"].default_value = rough
        return m
    floor = bpy.data.objects["StudioFloor"]
    floor.data.materials.clear(); floor.data.materials.append(concrete("ConcreteFloor", (0.55, 0.55, 0.56), 0.55, 6))
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 9, 5))
    wall = bpy.context.active_object; wall.name = "ConcreteWall"
    wall.scale = (40, 10, 1); wall.rotation_euler = (math.radians(90), 0, 0)
    wall.data.materials.append(concrete("ConcreteWall", (0.42, 0.42, 0.43), 0.8, 3))
    bpy.ops.mesh.primitive_plane_add(size=1, location=(-9, 0, 5))
    wall2 = bpy.context.active_object; wall2.name = "ConcreteWallSide"
    wall2.scale = (40, 10, 1); wall2.rotation_euler = (math.radians(90), 0, math.radians(90))
    wall2.data.materials.append(bpy.data.materials["ConcreteWall"])
    for l in bpy.data.lights:
        l.energy *= 0.8
    bpy.data.objects["TopSoftbox"].data.size = 6.5


def render(views):
    sc = bpy.context.scene
    if FAST:
        sc.cycles.samples = 24; sc.render.resolution_percentage = 60
    for name, (loc, tgt, lens) in views.items():
        cd = bpy.data.cameras.new("Cam_" + name); cd.lens = lens
        cam = bpy.data.objects.new("Cam_" + name, cd); sc.collection.objects.link(cam)
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = os.path.join(RENDERS, f"noctis_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("[VX] rendered", sc.render.filepath)


# ----------------------------------------------------------------------------- export
def export_fbx(body):
    os.makedirs(UNITY_DIR, exist_ok=True)
    details = bpy.data.collections["Details"].objects
    body_src = [body, bpy.data.objects["Interior"]] + [o for o in bpy.data.objects if o.name.startswith("WheelWell")] + [o for o in details if o.type == 'MESH']
    full = s4.baked_copy(body_src, "Body_full")
    lod0 = s4.decimated(full, 0.6, "Body_LOD0")
    lod1 = s4.decimated(full, 0.22, "Body_LOD1")
    bpy.data.objects.remove(full, do_unlink=True)
    outer = [o for o in body_src if o.name != "Interior" and not o.name.startswith("WheelWell")]
    far = s4.baked_copy(outer, "Body_far")
    lod2 = s4.decimated(far, 0.10, "Body_LOD2")
    bpy.data.objects.remove(far, do_unlink=True)
    export = [lod0, lod1, lod2]
    for ob in export:
        for p in ob.data.polygons:
            p.use_smooth = True
    for tag in ("FL", "FR", "RL", "RR"):
        for prefix in ("Wheel_", "Caliper_"):
            src = bpy.data.objects[prefix + tag]
            src.name = prefix + tag + "_src"
            cp = s4.baked_copy([src], prefix + tag + "_tmp")
            cp.data.transform(src.matrix_world.inverted())
            cp.location = src.location
            cp.name = cp.data.name = prefix + tag
            if prefix == "Wheel_":
                low = s4.decimated(cp, s4.WHEEL_LOW_RATIO, "WheelLow_" + tag)
                low.location = cp.location
                export.append(low)
            bpy.context.view_layer.objects.active = cp
            dm = cp.modifiers.new("Decimate", 'DECIMATE'); dm.ratio = s4.WHEEL_RATIO if prefix == "Wheel_" else s4.CALIPER_RATIO
            bpy.ops.object.modifier_apply(modifier=dm.name)
            export.append(cp)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in export:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = export[0]
    fbx = os.path.join(UNITY_DIR, "NoctisGT.fbx")
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'},
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type='FACE',
                             use_tspace=True, path_mode='STRIP', add_leaf_bones=False, bake_anim=False)
    for f in ("vx_carbon.png", "vx_honeycomb.png"):
        shutil.copy(os.path.join(VX_TEX, f), os.path.join(UNITY_DIR, f))
    for ob in export:
        print(f"[VX] {ob.name:13s} {s4.tris(ob):7d} tris  {[m.name for m in ob.data.materials]}")
    near = sum(s4.tris(o) for o in export if o.name == "Body_LOD0" or o.name.startswith(("Wheel_", "Caliper_")))
    far_t = sum(s4.tris(o) for o in export if o.name == "Body_LOD2" or o.name.startswith("WheelLow_"))
    print(f"[VX] whole car: {near} tris up close, {far_t} tris far away")
    print("[VX] exported", fbx, os.path.getsize(fbx) // 1024, "KB")
    for ob in export:   # keep the export meshes out of the beauty renders below
        ob.hide_render = True


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    configure_library()
    body = build_body()
    build_details(body)
    build_wheels_and_interior()
    concrete_studio()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "NoctisGT.blend"))
    print("[VX] saved", os.path.join(OUT, "NoctisGT.blend"))
    if not os.environ.get("VX_NO_EXPORT"):
        export_fbx(body)
    views = {
        "hero_front": ((-3.9, -5.2, 0.85), (0.1, -0.5, 0.62), 45),      # low front three-quarter, like a press photo
        "side": ((-9.0, 0.2, 0.9), (0, 0.2, 0.62), 50),
        "rear": ((4.6, 5.6, 1.4), (0, 0.4, 0.6), 50),
        "front": ((0, -8.5, 0.85), (0, 0, 0.6), 50),
        "wheel": ((-2.7, -2.8, 0.55), (-0.85, -1.54, 0.35), 60),
    }
    if FAST:
        views = {k: views[k] for k in ("hero_front", "side", "rear")}
    render(views)


if __name__ == "__main__":
    main()
