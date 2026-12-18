"""
VELOCITY X - VX-01 Phantom, Stage 1: body shell.

Builds the main body as a low-poly control cage (quads, half car + mirror) that a
Subdivision Surface modifier smooths into the final surface. Wheel arches are cut
with booleans, glass and paint are separate material slots on the same skin, and a
studio scene renders reference views.

Run (Terminal):
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      --python Blender/scripts/vx01_stage1_body.py

Conventions: metres, car nose points to -Y (Blender "front" view), ground at Z = 0.
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
if not os.path.isdir(os.path.join(ROOT, "shared")):
    ROOT = "/Users/ram/velocityx/Blender"
OUT = os.environ.get("VX_OUT") or os.path.join(ROOT, "VX01_Phantom")
FAST = bool(os.environ.get("VX_FAST"))
RENDERS = os.path.join(OUT, "renders")
HDRI = os.path.join(ROOT, "shared", "studio_small_09_2k.hdr")
os.makedirs(RENDERS, exist_ok=True)

# ----------------------------------------------------------------------------- dimensions
L, W = 4.70, 2.06               # length, width
WB = 2.74                       # wheelbase
FRONT_OVERHANG = 0.98
WHEEL_R = 0.355
TRACK_HALF = 0.865
Y_NOSE = -L / 2
Y_FA = Y_NOSE + FRONT_OVERHANG              # front axle (negative Y)
Y_RA = Y_FA + WB                            # rear axle


def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


# ----------------------------------------------------------------------------- profiles
# s = 0 at the nose, 1 at the tail.

def y_of(s):
    return Y_NOSE + s * L


S_FA = FRONT_OVERHANG / L            # front axle station (~0.21)
S_RA = (FRONT_OVERHANG + WB) / L     # rear axle station (~0.79)


def bump(s, c, w):
    """Smooth bell centred on station c with half-width w."""
    t = (s - c) / w
    return math.exp(-t * t)


def half_width(s):
    """Plan view: narrow nose, flared front fenders, pinched waist, wide rear haunches."""
    w = lerp(0.62, 0.95, smooth(0.0, 0.14, s))
    w += 0.05 * bump(s, S_FA, 0.09)                     # front fender flare
    w = lerp(w, 0.925, smooth(0.30, 0.42, s) * (1 - smooth(0.58, 0.70, s)))   # waist
    w += 0.085 * bump(s, S_RA - 0.02, 0.11)             # rear haunch
    w = lerp(w, 0.955, smooth(0.93, 1.0, s))            # tail
    return w


def fender_z(s):
    """Height of the fender crowns / shoulder line: rises over both wheels, dips at the doors."""
    z = lerp(0.40, 0.66, smooth(0.0, 0.10, s))
    z += 0.17 * bump(s, S_FA + 0.005, 0.07)             # front wheel crown (covers the tyre)
    z = lerp(z, 0.635, smooth(0.30, 0.38, s))           # low waist at the doors
    z = lerp(z, 0.84, smooth(0.50, 0.68, s))            # climbs into the haunch
    z += 0.06 * bump(s, S_RA, 0.085)                    # rear wheel crown
    z = lerp(z, 0.885, smooth(0.90, 0.99, s))           # tail
    return z


def belt(s):
    return fender_z(s)


def hood_centre(s):
    """Centre line outside the cabin: a low valley hood between the fenders, a high rear deck."""
    z = lerp(0.43, 0.58, smooth(0.0, 0.25, s))
    z = lerp(z, 0.86, smooth(0.70, 0.86, s))
    z = lerp(z, 0.875, smooth(0.92, 1.0, s))
    return z


WS0, ROOF0, ROOF1, BACK1 = 0.245, 0.43, 0.53, 0.86
ROOF_Z = 1.12


def roof(s):
    """Cabin centre line: steep long windscreen, short roof, long fastback over the engine."""
    if s < WS0 or s > BACK1:
        return None
    if s < ROOF0:
        t = (s - WS0) / (ROOF0 - WS0)
        return lerp(hood_centre(WS0), ROOF_Z, math.sin(t * math.pi / 2) ** 1.25)
    if s < ROOF1:
        return ROOF_Z + 0.006 * math.sin((s - ROOF0) / (ROOF1 - ROOF0) * math.pi)
    t = (s - ROOF1) / (BACK1 - ROOF1)
    return lerp(ROOF_Z, hood_centre(BACK1) + 0.03, smooth(0, 1, t) ** 0.9)


def cabin_weight(s):
    return smooth(WS0 - 0.015, WS0 + 0.05, s) * (1 - smooth(BACK1 - 0.07, BACK1 + 0.01, s))


def bottom(s):
    z = 0.10
    z = lerp(0.075, z, smooth(0.0, 0.05, s))            # splitter lip
    z = lerp(z, 0.30, smooth(0.90, 1.0, s))             # diffuser kick
    return z


def fender_bump(s):
    return 0.0                                           # crowns are part of fender_z now


def side_scoop(s):
    """Deep sculpted channel along the door that feeds the side intake ahead of the rear wheel."""
    return smooth(0.36, 0.52, s) * (1 - smooth(0.62, 0.68, s))


# ----------------------------------------------------------------------------- ring
# Half cross-section from the bottom centre round the side to the roof centre.
RING = 15


def ring(s):
    w = half_width(s)
    zb, zt = bottom(s), belt(s)
    cw = cabin_weight(s)
    zr = roof(s) if roof(s) is not None else hood_centre(s)
    zr = lerp(hood_centre(s), zr, cw)
    fb = fender_bump(s)
    scoop = side_scoop(s)
    zc = hood_centre(s)
    # Cabin half widths (glass tumblehome)
    cab_base = lerp(0.42 * w, 0.80 * w, cw)
    roof_w = lerp(0.30 * w, 0.50 * w, cw)
    mid = zb + (zt - zb) * 0.45

    pts = [
        (0.0, zb),                                         # 0 bottom centre
        (0.55 * w, zb),                                    # 1
        (0.88 * w, zb + 0.015),                            # 2 bottom corner
        (0.935 * w, zb + 0.12),                            # 3 rocker, tucked under
        (0.975 * w - 0.13 * scoop, mid - 0.03),            # 4 lower side (scoop pulls in)
        (w - 0.07 * scoop, mid + 0.12),                    # 5 widest point
        (0.975 * w - 0.02 * scoop, zt - 0.05),             # 6 shoulder (creased)
        (0.90 * w, zt + fb),                               # 7 fender crown
        (lerp(0.80, 0.78, cw) * w, zt + fb * 0.6 - 0.01),  # 8 fender inner
        (lerp(0.62 * w, cab_base, cw), lerp(zc + 0.01, zt + 0.01, cw)),           # 9 cabin base / hood
        (lerp(0.45 * w, cab_base * 0.97, cw), lerp(zc, zt + 0.10, cw)),            # 10 lower window
        (lerp(0.32 * w, lerp(cab_base, roof_w, 0.55), cw), lerp(zc, lerp(zt, zr, 0.62), cw)),  # 11 window
        (lerp(0.20 * w, roof_w, cw), lerp(zc, zr - 0.03, cw)),                    # 12 roof edge
        (lerp(0.10 * w, roof_w * 0.5, cw), lerp(zc, zr - 0.005, cw)),             # 13 roof
        (0.0, zr),                                         # 14 roof centre
    ]
    return pts


# ----------------------------------------------------------------------------- build cage
def build_cage():
    stations = []
    n = 46
    for i in range(n + 1):
        t = i / n
        s = 0.5 - 0.5 * math.cos(t * math.pi)              # denser at both ends
        stations.append(s)

    bm = bmesh.new()
    rows = []
    for s in stations:
        y = y_of(s)
        pts = ring(s)
        # Round the plan view at nose and tail so the ends are not flat slabs.
        end = min(s, 1 - s)
        squash = lerp(0.55, 1.0, smooth(0.0, 0.05, end)) if end < 0.05 else 1.0
        row = [bm.verts.new((x * squash, y, z)) for (x, z) in pts]
        rows.append(row)
    bm.verts.ensure_lookup_table()

    for a, b in zip(rows[:-1], rows[1:]):
        for k in range(RING - 1):
            f = bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    # End caps as quad strips folded to the centre line
    for row, flip in ((rows[0], True), (rows[-1], False)):
        verts = list(row)
        f = bm.faces.new(list(reversed(verts)) if flip else verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    me = bpy.data.meshes.new("VX01_Body_Cage")
    bm.to_mesh(me)
    bm.free()
    # Sharp character lines: shoulder crease and the sill edge (stay crisp under subdivision).
    crease = me.attributes.get("crease_edge") or me.attributes.new("crease_edge", 'FLOAT', 'EDGE')
    vk = lambda v: v % RING
    for e in me.edges:
        a, b = e.vertices
        if vk(a) == vk(b):          # edge running along the car
            k = vk(a)
            if k == 6: crease.data[e.index].value = 0.75
            elif k == 3: crease.data[e.index].value = 0.55
            elif k == 7: crease.data[e.index].value = 0.35
    ob = bpy.data.objects.new("VX01_Body", me)
    bpy.context.collection.objects.link(ob)
    return ob, stations


def assign_materials(ob, stations):
    """Glass on the window band of the cabin, paint everywhere else, black underside."""
    me = ob.data
    paint = make_paint()
    glass = make_glass()
    black = make_black()
    for m in (paint, glass, black):
        me.materials.append(m)
    for poly in me.polygons:
        c = poly.center
        s = (c.y - Y_NOSE) / L
        # Ring index of the face: derive from its vertex order in the cage
        ks = sorted({v % RING for v in poly.vertices})
        k = ks[0] if ks else 0
        idx = 0
        if len(poly.vertices) > 4:
            idx = 0                                         # nose / tail caps are painted
        elif k <= 1:
            idx = 2                                         # underside
        elif 10 <= k <= 13 and WS0 + 0.02 < s < BACK1 - 0.05:
            # Windscreen, side glass, panoramic roof and rear screen in one canopy.
            idx = 1
        poly.material_index = idx


# ----------------------------------------------------------------------------- materials
def principled(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    return m, m.node_tree.nodes["Principled BSDF"]


def make_paint():
    m, b = principled("VX_Paint_RacingYellow")
    b.inputs["Base Color"].default_value = (1.0, 0.62, 0.02, 1)
    b.inputs["Metallic"].default_value = 0.65
    b.inputs["Roughness"].default_value = 0.32
    b.inputs["Coat Weight"].default_value = 1.0
    b.inputs["Coat Roughness"].default_value = 0.03
    return m


def make_glass():
    m, b = principled("VX_Glass")
    b.inputs["Base Color"].default_value = (0.02, 0.025, 0.03, 1)
    b.inputs["Metallic"].default_value = 0.0
    b.inputs["Roughness"].default_value = 0.02
    b.inputs["Coat Weight"].default_value = 1.0
    return m


def make_black():
    m, b = principled("VX_GlossBlack")
    b.inputs["Base Color"].default_value = (0.01, 0.01, 0.012, 1)
    b.inputs["Roughness"].default_value = 0.25
    return m


# ----------------------------------------------------------------------------- arches
def arch_cutters():
    col = bpy.data.collections.new("Cutters")
    bpy.context.scene.collection.children.link(col)
    cutters = []
    liners = []
    for y in (Y_FA, Y_RA):
      for side in (-1, 1):
        # One cutter per wheel, from just inside the tyre to beyond the body side.
        bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R + 0.05, depth=0.75,
                                            location=(side * (TRACK_HALF + 0.22), y, WHEEL_R + 0.02), rotation=(0, math.pi / 2, 0))
        c = bpy.context.active_object
        c.name = "ArchCutter"
        for coll in c.users_collection:
            coll.objects.unlink(c)
        col.objects.link(c)
        c.hide_render = True
        c.display_type = 'WIRE'
        cutters.append(c)
    # Wheel-well liners: dark half-cylinders inside each arch.
    liner_m, b = principled("VX_WheelWell")
    b.inputs["Base Color"].default_value = (0.012, 0.012, 0.012, 1)
    b.inputs["Roughness"].default_value = 0.85
    for y in (Y_FA, Y_RA):
        for side in (-1, 1):
            bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=WHEEL_R + 0.045, depth=0.42, end_fill_type='NOTHING',
                                                location=(side * (TRACK_HALF + 0.02), y, WHEEL_R + 0.02), rotation=(0, math.pi / 2, 0))
            lnr = bpy.context.active_object
            lnr.name = "WheelWell"
            lnr.data.materials.append(liner_m)
            sol = lnr.modifiers.new("Solidify", 'SOLIDIFY'); sol.thickness = 0.01
            bpy.ops.object.shade_smooth()
            liners.append(lnr)
    col.hide_render = True
    return col, liners


def preview_wheels():
    """Placeholder tyres so the proportions read correctly; replaced in Stage 3."""
    tyre_m, b = principled("Preview_Tyre")
    b.inputs["Base Color"].default_value = (0.02, 0.02, 0.02, 1)
    b.inputs["Roughness"].default_value = 0.7
    rim_m, b = principled("Preview_Rim")
    b.inputs["Base Color"].default_value = (0.08, 0.08, 0.09, 1)
    b.inputs["Metallic"].default_value = 1.0
    b.inputs["Roughness"].default_value = 0.25
    col = bpy.data.collections.new("PreviewWheels")
    bpy.context.scene.collection.children.link(col)
    for y in (Y_FA, Y_RA):
        for side in (-1, 1):
            bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R, depth=0.31,
                                                location=(side * TRACK_HALF, y, WHEEL_R), rotation=(0, math.pi / 2, 0))
            t = bpy.context.active_object
            bev = t.modifiers.new("Bevel", 'BEVEL'); bev.width = 0.05; bev.segments = 4
            t.data.materials.append(tyre_m)
            bpy.ops.object.shade_smooth()
            bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R * 0.72, depth=0.02,
                                                location=(side * (TRACK_HALF + 0.15), y, WHEEL_R), rotation=(0, math.pi / 2, 0))
            r = bpy.context.active_object
            r.data.materials.append(rim_m)
            for o in (t, r):
                for coll in o.users_collection:
                    coll.objects.unlink(o)
                col.objects.link(o)


# ----------------------------------------------------------------------------- studio
def studio_scene():
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = 64
    sc.cycles.use_denoising = True
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = 'METAL'
        prefs.get_devices()
        for d in prefs.devices:
            d.use = True
            print("[VX] device", d.name, d.type)
        sc.cycles.device = 'GPU'
    except Exception as e:
        print("GPU not available, using CPU:", e)
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.view_settings.view_transform = 'AgX'
    sc.view_settings.look = 'AgX - Medium High Contrast'

    world = bpy.data.worlds.new("Studio")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    env = nt.nodes.new("ShaderNodeTexEnvironment")
    env.image = bpy.data.images.load(HDRI)
    bg = nt.nodes["Background"]
    bg.inputs["Strength"].default_value = 0.9
    nt.links.new(env.outputs["Color"], bg.inputs["Color"])

    # Dark glossy floor
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
    floor = bpy.context.active_object
    floor.name = "StudioFloor"
    fm, b = principled("StudioFloor")
    b.inputs["Base Color"].default_value = (0.02, 0.02, 0.022, 1)
    b.inputs["Roughness"].default_value = 0.18
    floor.data.materials.append(fm)

    # Soft boxes
    def area(name, loc, rot, size, energy):
        bpy.ops.object.light_add(type='AREA', location=loc, rotation=rot)
        l = bpy.context.active_object
        l.name = name
        l.data.size = size
        l.data.energy = energy
        return l
    area("TopSoftbox", (0, 0, 5.5), (0, 0, 0), 5.0, 1800)
    area("KeyLeft", (-5, -3, 2.5), (math.radians(70), 0, math.radians(-120)), 3.0, 900)
    area("RimRight", (5, 3, 2.0), (math.radians(75), 0, math.radians(55)), 3.0, 700)


def camera(name, loc, target, lens=55):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    cam = bpy.data.objects.new(name, cam_data)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = loc
    direction = Vector(target) - Vector(loc)
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    return cam


def render_views(tag):
    sc = bpy.context.scene
    views = {
        "three_quarter_front": ((-5.6, -6.4, 1.9), (0, -0.2, 0.55), 50),
        "side": ((-9.5, 0, 0.8), (0, 0, 0.6), 50),
        "front": ((0, -9.5, 0.75), (0, 0, 0.6), 50),
        "rear": ((0, 9.5, 0.95), (0, 0, 0.6), 50),
        "top": ((0, 0, 11), (0, 0, 0), 45),
        "three_quarter_rear": ((5.4, 6.2, 1.7), (0, 0.3, 0.6), 50),
    }
    if FAST:
        views = {k: views[k] for k in ("side", "three_quarter_front", "three_quarter_rear")}
        bpy.context.scene.cycles.samples = 24
        bpy.context.scene.render.resolution_percentage = 60
    for name, (loc, tgt, lens) in views.items():
        cam = camera("Cam_" + name, loc, tgt, lens)
        sc.camera = cam
        sc.render.filepath = os.path.join(RENDERS, f"{tag}_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("[VX] rendered", sc.render.filepath)


# ----------------------------------------------------------------------------- main
def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = 'METRIC'
    sc.unit_settings.scale_length = 1.0

    body, stations = build_cage()
    assign_materials(body, stations)

    mirror = body.modifiers.new("Mirror", 'MIRROR')
    mirror.use_axis[0] = True
    mirror.use_clip = True
    mirror.use_mirror_merge = True
    sub = body.modifiers.new("Subdivision", 'SUBSURF')
    sub.levels = 2
    sub.render_levels = 3
    cutters, liners = arch_cutters()
    # Liners are trimmed to the inside of the body so they never poke through panels.
    vol = body.copy(); vol.data = body.data.copy(); vol.name = "VX01_BodyVolume"
    bpy.context.collection.objects.link(vol)
    for m in list(vol.modifiers):
        if m.type == 'BOOLEAN': vol.modifiers.remove(m)
    vol.hide_render = True; vol.hide_viewport = True
    for lnr in liners:
        bi = lnr.modifiers.new("InsideBody", 'BOOLEAN'); bi.operation = 'INTERSECT'; bi.object = vol; bi.solver = 'EXACT'

    boolean = body.modifiers.new("WheelArches", 'BOOLEAN')
    boolean.operation = 'DIFFERENCE'
    boolean.operand_type = 'COLLECTION'
    boolean.collection = cutters
    boolean.solver = 'EXACT'
    bpy.context.view_layer.objects.active = body
    body.select_set(True)
    bpy.ops.object.shade_smooth()
    try:
        bpy.ops.object.modifier_add_node_group(asset_library_type='ESSENTIALS', asset_library_identifier="",
                                               relative_asset_identifier="nodes/geometry_nodes_essentials.blend/NodeTree/Smooth by Angle")
    except Exception as e:
        print("Smooth by Angle not added:", e)

    preview_wheels()
    studio_scene()

    blend_path = os.path.join(OUT, "VX01_Phantom_stage1.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    print("[VX] saved", blend_path)

    # Stats of the evaluated body
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    m = ev.to_mesh()
    bb = [ev.matrix_world @ Vector(c) for c in ev.bound_box]
    size = Vector((max(v.x for v in bb) - min(v.x for v in bb), max(v.y for v in bb) - min(v.y for v in bb), max(v.z for v in bb)))
    print(f"[VX] body: {len(m.polygons)} faces after subdivision, size {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m")
    ev.to_mesh_clear()

    render_views("stage1")


if __name__ == "__main__":   # importable as a library by other car scripts
    main()
