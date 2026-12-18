"""
VELOCITY X - "Noctis GT" v2, step 1: BODY SHAPE ONLY (for design review).

Original fictional matte-black 2-door fastback coupe. No brand styling, badges or names.
This step builds:
  * the painted body shell (subdivision cage, mirrored, arch cut-outs filled by the wheels)
  * window frames + glass as separate objects that sit exactly on the body surface
  * plain placeholder wheels (tyre + dark disc) only to judge the stance
Details (grille, intakes, lights, vents, skirts, spoiler, mirrors, real wheels) come in step 2,
after the design is approved. Nothing is exported to Unity in this step.

Run:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python Blender/scripts/noctis_v2_body.py
Env: VX_FAST=1 quick low-sample renders.
Conventions: metres, nose towards -Y, ground Z = 0, the car's left side is +X.
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
OUT = os.path.join(ROOT, "NoctisGT_v2")
RENDERS = os.path.join(OUT, "renders")
HDRI = os.path.join(ROOT, "shared", "studio_small_09_2k.hdr")
CONCRETE = os.path.abspath(os.path.join(ROOT, "..", "Assets", "_Project", "Art", "ThirdParty", "PolyHaven", "Textures", "concrete_diff.jpg"))
FAST = bool(os.environ.get("VX_FAST"))
os.makedirs(RENDERS, exist_ok=True)

# ----------------------------------------------------------------------------- dimensions
L, WB, FO = 4.62, 2.78, 0.90          # length, wheelbase, front overhang
WHEEL_R = 0.345                        # 20" rim with low-profile tyre
TRACK_F, TRACK_R = 0.805, 0.825        # half tracks (tyre centre lines)
TYRE_W_F, TYRE_W_R = 0.275, 0.295
Y_NOSE = -L / 2
Y_FA = Y_NOSE + FO
Y_RA = Y_FA + WB
S_FA, S_RA = FO / L, (FO + WB) / L
# Cabin stations: windscreen base, roof start, roof end, fastback end (deck start)
WS0, ROOF0, ROOF1, BACK1 = 0.385, 0.53, 0.60, 0.90
ROOF_Z = 1.30


def smooth(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def bump(s, c, w):
    t = (s - c) / w
    return math.exp(-t * t)


def y_of(s):
    return Y_NOSE + s * L


# ----------------------------------------------------------------------------- profiles (s: 0 nose .. 1 tail)
def half_width(s):
    w = 0.925
    w += 0.040 * bump(s, S_FA, 0.075)                   # front arch flare
    w -= 0.012 * bump(s, 0.45, 0.10)                    # waist between the wheels
    w += 0.060 * bump(s, S_RA - 0.01, 0.085)            # muscular rear haunch
    w = lerp(w, 0.90, smooth(0.93, 1.0, s))
    return w


def bottom(s):
    z = lerp(0.22, 0.125, smooth(0.0, 0.045, s))        # chin
    z = lerp(z, 0.31, smooth(0.90, 1.0, s))             # diffuser kick
    return z


def shoulder(s):
    """Height of the shoulder / fender crown line along the side."""
    z = lerp(0.52, 0.67, smooth(0.0, 0.06, s))
    z += 0.12 * bump(s, S_FA, 0.085)                    # front fender crown
    z = lerp(z, lerp(0.755, 0.80, smooth(0.30, 0.62, s)), smooth(0.22, 0.32, s))
    z += 0.085 * bump(s, S_RA - 0.01, 0.09)             # rear haunch crown
    z = lerp(z, 0.90, smooth(0.92, 1.0, s))
    return z


def hood(s):
    """Centre line of the hood (front) and the short rear deck (back)."""
    z = lerp(0.52, 0.64, smooth(0.0, 0.05, s))
    z = lerp(z, 0.80, smooth(0.05, WS0, s) ** 1.15)
    z = lerp(z, 0.955, smooth(0.80, 0.91, s))           # deck height
    z += 0.012 * smooth(0.95, 1.0, s)                   # little kick at the tail edge
    return z


def hood_bulge(s):
    return smooth(0.06, 0.16, s) * (1 - smooth(0.30, 0.38, s))


def roof(s):
    """Centre line over the cabin: fast windscreen, short roof, long fastback."""
    if s <= WS0:
        return hood(s)
    if s < ROOF0:
        t = (s - WS0) / (ROOF0 - WS0)
        return lerp(hood(WS0), ROOF_Z, math.sin(t * math.pi / 2) ** 1.35)
    if s < ROOF1:
        return ROOF_Z + 0.006 * math.sin((s - ROOF0) / (ROOF1 - ROOF0) * math.pi)
    if s < BACK1:
        t = (s - ROOF1) / (BACK1 - ROOF1)
        return lerp(ROOF_Z, hood(BACK1), t ** 1.55)    # convex fastback
    return hood(s)


def cabin_weight(s):
    return smooth(WS0 - 0.03, WS0 + 0.03, s) * (1 - smooth(BACK1 - 0.05, BACK1 + 0.02, s))


def roof_half_width(s):
    w = half_width(s)
    return lerp(0.58 * w, 0.47 * w, smooth(ROOF1, BACK1, s))


RING = 14


def ring(s):
    """Half cross-section, bottom centre -> sill -> side -> shoulder -> cabin/hood -> top centre."""
    w = half_width(s)
    zb, zs = bottom(s), shoulder(s)
    h = zs - zb
    cw = cabin_weight(s)
    zh = hood(s)
    zr = roof(s)
    hb = hood_bulge(s)
    lower = [
        (0.0, zb), (0.60 * w, zb), (0.905 * w, zb + 0.012),
        (0.935 * w, zb + 0.15 * h),                     # side skirt, tucked in
        (0.975 * w, zb + 0.40 * h),
        (w, zb + 0.66 * h),                             # widest
        (0.985 * w, zb + 0.88 * h),
        (0.945 * w, zs),                                # shoulder crease
        (0.880 * w, zs + 0.010),
    ]
    deck = [
        (0.80 * w, zs + 0.004),
        (0.64 * w, lerp(zs, zh, 0.62)),
        (0.44 * w, zh - 0.004),
        (0.22 * w, zh + 0.010 * hb),
        (0.0, zh + 0.016 * hb),
    ]
    zre = zr - 0.05                                     # roof side edge
    rw = roof_half_width(s)
    base = 0.80 * w
    cabin = [
        (base, zs + 0.012),
        (lerp(base, rw, 0.42), lerp(zs + 0.012, zre, 0.58)),
        (rw, zre),
        (0.50 * rw, zr - 0.010),
        (0.0, zr),
    ]
    top = [(lerp(a[0], b[0], cw), lerp(a[1], b[1], cw)) for a, b in zip(deck, cabin)]
    return lower + top


def end_roll(s, x, z, zmid):
    """Rounds the nose and tail (plan and elevation) with a quarter-circle so the ends wrap round."""
    front = s < 0.5
    e = s if front else 1 - s
    ef = 0.050 if front else 0.042                      # corner radius as a share of the length
    u = min(e / ef, 1.0)
    c = math.sqrt(max(0.0, 1 - (1 - u) ** 2))           # 0 at the very end, 1 once round the corner
    plan = lerp(0.42 if front else 0.55, 1.0, c)
    squeeze = lerp(0.78 if front else 0.86, 1.0, c)
    return x * plan, zmid + (z - zmid) * squeeze


def build_body():
    n = 72
    stations = [0.5 - 0.5 * math.cos(math.pi * i / n) for i in range(n + 1)]
    bm = bmesh.new()
    rows = []
    for s in stations:
        pts = ring(s)
        zmid = 0.5 * (pts[0][1] + pts[-1][1])
        rows.append([bm.verts.new((*end_roll(s, x, z, zmid)[:1], y_of(s), end_roll(s, x, z, zmid)[1])) for (x, z) in pts])
    for a, b in zip(rows[:-1], rows[1:]):
        for k in range(RING - 1):
            bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    bm.faces.new(list(reversed(rows[0])))
    bm.faces.new(rows[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Body")
    bm.to_mesh(me)
    bm.free()
    crease = me.attributes.new("crease_edge", 'FLOAT', 'EDGE')
    for e in me.edges:
        a, b = e.vertices
        if a % RING == b % RING:
            k = a % RING
            crease.data[e.index].value = {7: 0.55, 2: 0.45, 3: 0.2}.get(k, 0.0)
    ob = bpy.data.objects.new("Body", me)
    bpy.context.collection.objects.link(ob)
    paint, black = paint_material(), flat("VX_MatteBlack", (0.012, 0.012, 0.013), 0.8)
    me.materials.append(paint); me.materials.append(black)
    for p in me.polygons:
        ks = {v % RING for v in p.vertices}
        p.material_index = 1 if len(p.vertices) == 4 and max(ks) <= 1 else 0     # underside
    mir = ob.modifiers.new("Mirror", 'MIRROR'); mir.use_clip = True; mir.use_mirror_merge = True
    sub = ob.modifiers.new("Subdivision", 'SUBSURF'); sub.levels = 2; sub.render_levels = 2
    cutters, liners = arch_cutters(ob)
    bo = ob.modifiers.new("WheelArches", 'BOOLEAN')
    bo.operation = 'DIFFERENCE'; bo.operand_type = 'COLLECTION'; bo.collection = cutters; bo.solver = 'EXACT'
    for p in me.polygons:
        p.use_smooth = True
    return ob


def arch_cutters(body):
    col = bpy.data.collections.new("ArchCutters")
    bpy.context.scene.collection.children.link(col)
    col.hide_render = True
    well = flat("VX_WheelWell", (0.01, 0.01, 0.01), 0.9)
    vol = body.copy(); vol.data = body.data.copy(); vol.name = "BodyVolume"
    bpy.context.collection.objects.link(vol)
    vol.hide_render = vol.hide_viewport = True
    liners = []
    for y, track, tw in ((Y_FA, TRACK_F, TYRE_W_F), (Y_RA, TRACK_R, TYRE_W_R)):
        for side in (-1, 1):
            bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R + 0.04, depth=0.8,
                                                location=(side * (track + 0.25), y, WHEEL_R + 0.015), rotation=(0, math.pi / 2, 0))
            c = bpy.context.active_object; c.name = "ArchCutter"
            for u in c.users_collection:
                u.objects.unlink(c)
            col.objects.link(c)
            bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=WHEEL_R + 0.035, depth=tw + 0.12, end_fill_type='NOTHING',
                                                location=(side * track, y, WHEEL_R + 0.015), rotation=(0, math.pi / 2, 0))
            lnr = bpy.context.active_object; lnr.name = "WheelWell"
            lnr.data.materials.append(well)
            so = lnr.modifiers.new("Solidify", 'SOLIDIFY'); so.thickness = 0.01
            bi = lnr.modifiers.new("InsideBody", 'BOOLEAN'); bi.operation = 'INTERSECT'; bi.object = vol; bi.solver = 'EXACT'
            bpy.ops.object.shade_smooth()
            liners.append(lnr)
    return col, liners


# ----------------------------------------------------------------------------- windows: conformed frame + glass
def body_bvh(body):
    dg = bpy.context.evaluated_depsgraph_get()
    return BVHTree.FromObject(body, dg)


def ruled_grid(top, bottom_, nv):
    """Quad grid between two polylines with the same number of points (u along them, v across)."""
    verts, faces = [], []
    nu = len(top)
    for j in range(nv + 1):
        t = j / nv
        for i in range(nu):
            verts.append(tuple(lerp(bottom_[i][c], top[i][c], t) for c in range(len(top[i]))))
    for j in range(nv):
        for i in range(nu - 1):
            a = j * nu + i
            faces.append((a, a + 1, a + nu + 1, a + nu))
    return verts, faces


def project(name, verts2d, faces, axis, bvh, offset, mat, mirror=True, thick=0.0):
    """Drops 2D grid points onto the body along an axis ('x' = from the +X side, 'z' = from above)."""
    pts = []
    for p in verts2d:
        if axis == 'x':
            origin, d = Vector((2.5, p[0], p[1])), Vector((-1, 0, 0))
        else:
            origin, d = Vector((p[0], p[1], 3.0)), Vector((0, 0, -1))
        hit, nrm, _, _ = bvh.ray_cast(origin, d)
        if hit is None:
            hit, nrm = origin + d * 2.0, -d
        if nrm.dot(-d) < 0:
            nrm = -nrm
        pts.append(hit + nrm * offset)
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in pts], [], faces)
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    for p in me.polygons:
        p.use_smooth = True
    me.update()
    # make the panel face outwards
    if me.polygons and me.polygons[0].normal.dot(Vector((1, 0, 0)) if axis == 'x' else Vector((0, 0, 1))) < 0:
        me.flip_normals()
    if thick:
        so = ob.modifiers.new("Solidify", 'SOLIDIFY'); so.thickness = thick; so.offset = -1
    if mirror:
        m = ob.modifiers.new("Mirror", 'MIRROR'); m.use_mirror_merge = axis != 'x'
    return ob


def side_window_lines(inset):
    """Side window outline (y, z): bottom along the beltline, top under the roof edge, tapering into the fastback."""
    n = 28
    s0, s1_ = WS0 + 0.045 + inset * 0.6, BACK1 - 0.115 - inset * 0.8
    top, bot = [], []
    for i in range(n + 1):
        t = i / n
        s = lerp(s0, s1_, t)
        zb = shoulder(s) + 0.035 + inset
        zt_full = roof(s) - 0.065 - inset
        # front: rake with the A-pillar; rear: top line drops to meet the belt in a sharp point
        a = smooth(0.0, 0.26, t)                          # A-pillar rise
        zt = lerp(zb + 0.02, zt_full, a)
        zt = lerp(zt, zb + 0.005, smooth(0.80, 1.0, t) ** 1.3)
        top.append((y_of(s) + (1 - a) * 0.0, zt))
        bot.append((y_of(s), zb))
    return top, bot


def screen_lines(s_bot, s_top, wb, wt, inset, n=24):
    """Windscreen / rear window outline in plan (x, y): curved lower edge, straight upper edge."""
    top, bot = [], []
    for i in range(n + 1):
        u = -1 + 2 * i / n
        top.append((u * (wt - inset), y_of(s_top) + (-inset if s_top > s_bot else inset)))
        curve = 0.06 * (1 - u * u)                       # base curves forward/back at the centre
        bot.append((u * (wb - inset), y_of(s_bot) + (inset if s_top > s_bot else -inset) - (curve if s_top > s_bot else -curve)))
    return top, bot


def build_windows(body):
    bvh = body_bvh(body)
    frame = flat("VX_GlossBlack", (0.008, 0.008, 0.009), 0.2)
    glass = glass_material()
    col = bpy.data.collections.new("Windows")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Windows"]
    made = []
    # Side windows: black frame (DLO) and the glass inside it
    for nm, inset, off, mat, thick in (("WindowFrame_Side", 0.0, 0.003, frame, 0.0), ("Glass_Side", 0.022, 0.006, glass, 0.004)):
        top, bot = side_window_lines(inset)
        v, f = ruled_grid(top, bot, 6)
        made.append(project(nm, v, f, 'x', bvh, off, mat, mirror=True, thick=thick))
    # Windscreen and rear window (projected from above)
    ws = (WS0 + 0.008, ROOF0 - 0.004, 0.80 * half_width(WS0 + 0.01), roof_half_width(ROOF0) * 0.97)
    rw = (BACK1 - 0.035, ROOF1 + 0.012, roof_half_width(BACK1 - 0.04) * 0.98, roof_half_width(ROOF1) * 0.97)
    for tag, (sb, st, wb, wt) in (("Windscreen", ws), ("RearWindow", rw)):
        for nm, inset, off, mat, thick in (("WindowFrame_" + tag, 0.0, 0.003, frame, 0.0), ("Glass_" + tag, 0.03, 0.006, glass, 0.004)):
            top, bot = screen_lines(sb, st, wb, wt, inset)
            v, f = ruled_grid(top, bot, 10)
            made.append(project(nm, v, f, 'z', bvh, off, mat, mirror=False, thick=thick))
    return made


# ----------------------------------------------------------------------------- placeholder wheels
def preview_wheels():
    tyre = flat("Preview_Tyre", (0.02, 0.02, 0.021), 0.75)
    disc = flat("Preview_Rim", (0.015, 0.015, 0.017), 0.25, 1.0)
    col = bpy.data.collections.new("PreviewWheels")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["PreviewWheels"]
    for tag, y, track, tw in (("FL", Y_FA, TRACK_F, TYRE_W_F), ("FR", Y_FA, -TRACK_F, TYRE_W_F),
                              ("RL", Y_RA, TRACK_R, TYRE_W_R), ("RR", Y_RA, -TRACK_R, TYRE_W_R)):
        bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R, depth=tw, location=(track, y, WHEEL_R), rotation=(0, math.pi / 2, 0))
        t = bpy.context.active_object; t.name = "Wheel_" + tag
        bev = t.modifiers.new("Bevel", 'BEVEL'); bev.width = 0.045; bev.segments = 5
        t.data.materials.append(tyre)
        bpy.ops.object.shade_smooth()
        side = 1 if track > 0 else -1
        bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=WHEEL_R * 0.74, depth=0.02,
                                            location=(track + side * (tw / 2 - 0.02), y, WHEEL_R), rotation=(0, math.pi / 2, 0))
        r = bpy.context.active_object; r.name = "RimDisc_" + tag
        r.data.materials.append(disc)


# ----------------------------------------------------------------------------- materials
def principled(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    return m, m.node_tree.nodes["Principled BSDF"]


def flat(name, rgb, rough, metal=0.0):
    m, b = principled(name)
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def paint_material():
    m, b = principled("VX_Paint_NoctisSatinBlack")
    b.inputs["Base Color"].default_value = (0.010, 0.010, 0.011, 1)
    b.inputs["Metallic"].default_value = 0.25
    b.inputs["Roughness"].default_value = 0.42
    b.inputs["Coat Weight"].default_value = 0.2
    b.inputs["Coat Roughness"].default_value = 0.4
    return m


def glass_material():
    """Evenly tinted: dark, low specular and slightly soft so softboxes don't burn white patches into it."""
    m, b = principled("VX_Glass")
    b.inputs["Base Color"].default_value = (0.012, 0.014, 0.017, 1)
    b.inputs["Roughness"].default_value = 0.2
    b.inputs["Specular IOR Level"].default_value = 0.15
    return m


# ----------------------------------------------------------------------------- studio
def studio():
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = 24 if FAST else 96
    sc.cycles.use_denoising = True
    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        prefs.compute_device_type = 'METAL'; prefs.get_devices()
        for d in prefs.devices:
            d.use = True
        sc.cycles.device = 'GPU'
    except Exception as e:
        print("[VX] GPU not available:", e)
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.render.resolution_percentage = 60 if FAST else 100
    sc.view_settings.view_transform = 'Khronos PBR Neutral'
    world = bpy.data.worlds.new("Studio"); sc.world = world; world.use_nodes = True
    nt = world.node_tree
    env = nt.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(HDRI)
    nt.nodes["Background"].inputs["Strength"].default_value = 0.35
    nt.links.new(env.outputs["Color"], nt.nodes["Background"].inputs["Color"])

    img = bpy.data.images.load(CONCRETE)

    def concrete(name, tint, rough, scale):
        m, b = principled(name)
        t = m.node_tree
        tex = t.nodes.new("ShaderNodeTexImage"); tex.image = img
        mp = t.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (scale, scale, scale)
        co = t.nodes.new("ShaderNodeTexCoord")
        hs = t.nodes.new("ShaderNodeHueSaturation"); hs.inputs["Saturation"].default_value = 0.1
        mix = t.nodes.new("ShaderNodeMixRGB"); mix.blend_type = 'MULTIPLY'; mix.inputs["Fac"].default_value = 1
        mix.inputs["Color2"].default_value = (*tint, 1)
        t.links.new(co.outputs["Generated"], mp.inputs["Vector"]); t.links.new(mp.outputs["Vector"], tex.inputs["Vector"])
        t.links.new(tex.outputs["Color"], hs.inputs["Color"]); t.links.new(hs.outputs["Color"], mix.inputs["Color1"])
        t.links.new(mix.outputs["Color"], b.inputs["Base Color"])
        b.inputs["Roughness"].default_value = rough
        return m

    bpy.ops.mesh.primitive_plane_add(size=60)
    fl = bpy.context.active_object; fl.name = "StudioFloor"; fl.data.materials.append(concrete("ConcreteFloor", (0.5, 0.5, 0.52), 0.6, 6))
    wallm = concrete("ConcreteWall", (0.4, 0.4, 0.42), 0.85, 3)
    for loc, rz in (((0, 10, 5), 0), ((-10, 0, 5), 90), ((10, 0, 5), 90), ((0, -12, 5), 0)):
        bpy.ops.mesh.primitive_plane_add(size=1, location=loc)
        w = bpy.context.active_object; w.scale = (40, 10, 1); w.rotation_euler = (math.radians(90), 0, math.radians(rz))
        w.data.materials.append(wallm)

    def area(name, loc, rot, size, energy, shape='SQUARE', sy=None):
        bpy.ops.object.light_add(type='AREA', location=loc, rotation=[math.radians(a) for a in rot])
        l = bpy.context.active_object; l.name = name
        l.data.shape = shape; l.data.size = size; l.data.energy = energy
        if sy:
            l.data.size_y = sy
        return l
    area("TopSoftbox", (0, 0, 5.0), (0, 0, 0), 4.0, 900, 'RECTANGLE', 7.0)
    area("KeyLeft", (-5.5, -3.5, 2.6), (68, 0, -122), 3.0, 450)
    area("RimRight", (5.5, 3.5, 2.2), (72, 0, 58), 3.0, 450)
    area("StripLeft", (-4.5, 0, 1.6), (90, 0, -90), 0.4, 220, 'RECTANGLE', 6.0)   # long highlight along the side
    area("FrontFill", (0, -6.5, 1.0), (90, 0, 0), 3.0, 260)
    area("RearFill", (0, 6.5, 1.2), (-90, 0, 0), 3.0, 220)
    area("StripRight", (4.5, 0, 1.6), (90, 0, 90), 0.4, 160, 'RECTANGLE', 6.0)


def render(views, prefix):
    sc = bpy.context.scene
    for name, (loc, tgt, lens) in views.items():
        cd = bpy.data.cameras.new("Cam_" + name); cd.lens = lens
        cam = bpy.data.objects.new("Cam_" + name, cd); sc.collection.objects.link(cam)
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = os.path.join(RENDERS, f"{prefix}_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("[VX] rendered", sc.render.filepath)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = build_body()
    build_windows(body)
    preview_wheels()
    studio()
    dims = body.evaluated_get(bpy.context.evaluated_depsgraph_get()).dimensions
    print(f"[VX] body size: length {dims.y:.3f}  width {dims.x:.3f}  height {dims.z + bottom(0.5):.3f} m")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "NoctisGT_v2_body.blend"))
    views = {
        "front": ((0, -8.6, 0.95), (0, 0, 0.58), 50),
        "side": ((-9.4, 0.0, 0.85), (0, 0, 0.6), 50),
        "rear": ((0, 8.6, 1.15), (0, 0, 0.6), 50),
        "front34": ((-4.3, -5.3, 1.05), (0.1, -0.35, 0.55), 45),
        "rear34": ((4.4, 5.4, 1.35), (0, 0.4, 0.6), 45),
    }
    render(views, "body")


if __name__ == "__main__":
    main()
