"""
VELOCITY X - VX-01 Phantom, Stage 2: exterior details.

Opens the Stage 1 file and adds the details that make the car read as a real
hypercar: two-tone body (carbon lower sills), honeycomb front intakes, carbon
splitter, slim LED headlights, side air intakes, mirrors on stalks, full-width LED
taillight, rear grille, diffuser with fins, exhausts and a ducktail spoiler.

Most details are "conformed" panels: a grid is projected onto the body with a
Shrinkwrap modifier so it follows the curved surface exactly, then given thickness.

Run:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      --python Blender/scripts/vx01_stage2_details.py
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "VX01_Phantom")
TEX = os.path.join(OUT, "textures")
os.makedirs(TEX, exist_ok=True)
STAGE1 = os.path.join(OUT, "VX01_Phantom_stage1.blend")

L, W, WB, FRONT_OVERHANG, WHEEL_R, TRACK_HALF = 4.70, 2.06, 2.74, 0.98, 0.355, 0.865
Y_NOSE, Y_TAIL = -L / 2, L / 2
Y_FA = Y_NOSE + FRONT_OVERHANG
Y_RA = Y_FA + WB


# ----------------------------------------------------------------------------- textures
def image(name, size, fn):
    """Creates an image from a per-pixel function returning (r,g,b,a); saved as PNG for Unity."""
    img = bpy.data.images.new(name, size, size, alpha=True)
    px = [0.0] * (size * size * 4)
    for y in range(size):
        for x in range(size):
            r, g, b, a = fn(x / size, y / size)
            i = (y * size + x) * 4
            px[i:i + 4] = (r, g, b, a)
    img.pixels = px
    img.filepath_raw = os.path.join(TEX, name + ".png")
    img.file_format = 'PNG'
    img.save()
    return img


def honeycomb(u, v):
    """Hexagonal mesh grille: dark metal ribs with black holes."""
    s = 16.0
    x, y = u * s, v * s * 1.1547
    row = math.floor(y)
    x += 0.5 * (row % 2)
    fx, fy = x - math.floor(x) - 0.5, y - row - 0.5
    d = max(abs(fx) * 1.0, abs(fx) * 0.5 + abs(fy) * 0.866)
    rib = 1.0 if d > 0.36 else 0.0
    c = 0.09 if rib else 0.006
    return (c, c, c * 1.1, 1.0)


def carbon(u, v):
    """2x2 twill carbon weave."""
    n = 24.0
    x, y = u * n, v * n
    cx, cy = math.floor(x), math.floor(y)
    tw = (cx + cy) % 4 < 2
    f = (x - cx) if tw else (y - cy)
    shade = 0.035 + 0.05 * (0.5 + 0.5 * math.sin(f * math.pi)) * (1.0 if tw else 0.75)
    return (shade, shade, shade * 1.08, 1.0)


# ----------------------------------------------------------------------------- materials
def principled(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    return m, m.node_tree.nodes["Principled BSDF"]


def textured(name, img, rough, metal=0.0, coat=0.0):
    m, b = principled(name)
    tex = m.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = img
    m.node_tree.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    return m


def emissive(name, color, strength):
    m, b = principled(name)
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Emission Color"].default_value = (*color, 1)
    b.inputs["Emission Strength"].default_value = strength
    b.inputs["Roughness"].default_value = 0.1
    return m


def flat(name, color, rough, metal=0.0):
    m, b = principled(name)
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


# ----------------------------------------------------------------------------- conformed panels
def conformed(name, corners, axis, mat, offset=0.004, thick=0.006, res=(16, 10), mirror=True, body=None):
    """
    Grid spanning the quad 'corners' (4 points, counter-clockwise seen from outside),
    pushed 1.5 m away from the body along 'axis' and projected back onto it.
    axis: unit vector pointing from the body surface outward (e.g. (0,-1,0) for the nose).
    """
    axis = Vector(axis)
    bm = bmesh.new()
    nu, nv = res
    grid = []
    a, b, c, d = [Vector(p) for p in corners]
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            u, v = i / nu, j / nv
            p = a.lerp(b, u).lerp(d.lerp(c, u), v)
            row.append(bm.verts.new(p))
        grid.append(row)
    for j in range(nv):
        for i in range(nu):
            bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    uv = bm.loops.layers.uv.new()
    for f in bm.faces:
        for loop in f.loops:
            # UV from the grid position (stretch the texture over the panel)
            co = loop.vert.co
            loop[uv].uv = ((co - a).dot((b - a).normalized()) / max(1e-4, (b - a).length) * 3,
                           (co - a).dot((d - a).normalized()) / max(1e-4, (d - a).length) * 2)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    sw = ob.modifiers.new("Conform", 'SHRINKWRAP')
    sw.target = body
    # Snap every grid point to the nearest point of the body surface, kept outside it.
    sw.wrap_method = 'NEAREST_SURFACEPOINT'
    sw.wrap_mode = 'OUTSIDE_SURFACE'
    sw.offset = offset
    if thick > 0:
        so = ob.modifiers.new("Thickness", 'SOLIDIFY')
        so.thickness = thick
        so.offset = 1.0
    if mirror:
        mi = ob.modifiers.new("Mirror", 'MIRROR')
        mi.use_axis[0] = True
    for poly in ob.data.polygons:
        poly.use_smooth = True
    return ob


# ----------------------------------------------------------------------------- solid parts
def add_mesh(name, verts, faces, mat, smooth=True):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = smooth
    return ob


def extrude_profile(name, profile, x0, x1, mat, segments=1):
    """Extrudes a closed 2D (y, z) profile along X from x0 to x1."""
    n = len(profile)
    verts, faces = [], []
    xs = [x0 + (x1 - x0) * k / segments for k in range(segments + 1)]
    for x in xs:
        for (y, z) in profile:
            verts.append((x, y, z))
    for s in range(segments):
        for i in range(n):
            a, b = s * n + i, s * n + (i + 1) % n
            faces.append((a, b, b + n, a + n))
    faces.append(tuple(range(n))[::-1])
    faces.append(tuple(range(segments * n, segments * n + n)))
    return add_mesh(name, verts, faces, mat)


def airfoil(chord, thick, n=14):
    """Cambered blade profile (y forward = -), closed loop."""
    top, bot = [], []
    for i in range(n + 1):
        t = i / n
        x = (1 - math.cos(t * math.pi)) / 2
        yt = 5 * thick * (0.2969 * math.sqrt(x) - 0.126 * x - 0.3516 * x * x + 0.2843 * x ** 3 - 0.1036 * x ** 4)
        camber = 0.06 * chord * math.sin(x * math.pi)
        top.append((-chord / 2 + x * chord, camber + yt * chord))
        bot.append((-chord / 2 + x * chord, camber - yt * chord))
    return top + bot[::-1][1:-1]


def main():
    bpy.ops.wm.open_mainfile(filepath=STAGE1)
    body = bpy.data.objects["VX01_Body"]
    col = bpy.data.collections.new("Details")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Details"]

    # Materials
    hc = textured("VX_Grille", image("vx_honeycomb", 256, honeycomb), 0.45, 0.4)
    cf = textured("VX_Carbon", image("vx_carbon", 256, carbon), 0.22, 0.0, coat=1.0)
    gloss_black = bpy.data.materials["VX_GlossBlack"]
    led = emissive("VX_Headlight", (0.85, 0.93, 1.0), 25.0)
    led_housing = flat("VX_LightHousing", (0.015, 0.016, 0.02), 0.08, 0.6)
    tail = emissive("VX_Taillight", (1.0, 0.02, 0.01), 18.0)
    tail_lens = flat("VX_TailLens", (0.12, 0.0, 0.0), 0.05)
    titanium = flat("VX_Titanium", (0.25, 0.24, 0.23), 0.3, 1.0)
    paint = bpy.data.materials["VX_Paint_RacingYellow"]

    # Two-tone: carbon lower body (cage faces along the rocker)
    if "VX_Carbon" not in [m.name for m in body.data.materials]:
        body.data.materials.append(cf)
    ci = [m.name for m in body.data.materials].index("VX_Carbon")
    RING = 15
    for poly in body.data.polygons:
        ks = sorted({v % RING for v in poly.vertices})
        if len(poly.vertices) == 4 and ks and ks[0] in (2, 3) and poly.material_index == 0:
            poly.material_index = ci

    # ---------------- front
    # Big lower intake (centre) and two side intakes
    conformed("FrontIntakeCentre", [(-0.42, Y_NOSE, 0.14), (0.42, Y_NOSE, 0.14), (0.36, Y_NOSE, 0.33), (-0.36, Y_NOSE, 0.33)],
              (0, -1, 0), hc, mirror=False, body=body)
    conformed("FrontIntakeSide", [(0.50, Y_NOSE, 0.13), (0.86, Y_NOSE + 0.12, 0.15), (0.86, Y_NOSE + 0.14, 0.36), (0.55, Y_NOSE, 0.31)],
              (0, -1, 0), hc, body=body)
    # Headlights: slim angled LED blades in a black housing
    # Headlights sit on the front of the raised fenders: slim, swept-back blades
    conformed("HeadlightHousing", [(0.46, Y_NOSE + 0.10, 0.50), (0.86, Y_NOSE + 0.42, 0.62), (0.84, Y_NOSE + 0.50, 0.70), (0.48, Y_NOSE + 0.17, 0.56)],
              (0, -1, 0.35), led_housing, offset=0.003, body=body)
    conformed("HeadlightLED", [(0.52, Y_NOSE + 0.13, 0.53), (0.84, Y_NOSE + 0.44, 0.645), (0.835, Y_NOSE + 0.46, 0.66), (0.52, Y_NOSE + 0.15, 0.545)],
              (0, -1, 0.35), led, offset=0.009, thick=0.002, res=(24, 2), body=body)
    # Carbon splitter
    sp = airfoil(0.32, 0.05)
    splitter = extrude_profile("Splitter", [(Y_NOSE + 0.12 + y, 0.075 + z * 0.4) for (y, z) in sp], -0.92, 0.92, cf, 8)
    # Hood vents
    conformed("HoodVent", [(0.20, Y_NOSE + 0.45, 0.52), (0.40, Y_NOSE + 0.45, 0.52), (0.38, Y_NOSE + 0.80, 0.56), (0.22, Y_NOSE + 0.80, 0.56)],
              (0, 0, 1), hc, body=body)

    # ---------------- side
    # Side intake in the door scoop, just ahead of the rear wheel
    conformed("SideIntake", [(W / 2, Y_RA - 1.15, 0.26), (W / 2, Y_RA - 0.50, 0.26), (W / 2, Y_RA - 0.50, 0.66), (W / 2, Y_RA - 0.80, 0.68)],
              (1, 0, 0), hc, offset=0.002, body=body)
    conformed("SideSill", [(W / 2, Y_FA + 0.45, 0.13), (W / 2, Y_RA - 0.5, 0.13), (W / 2, Y_RA - 0.5, 0.20), (W / 2, Y_FA + 0.45, 0.21)],
              (1, 0, 0), cf, offset=0.004, body=body)
    # Door shut lines (thin dark strips)
    for (y0, y1, z0, z1) in ((Y_FA + 0.50, Y_FA + 0.42, 0.22, 0.70), (Y_RA - 1.20, Y_RA - 1.24, 0.24, 0.66)):
        conformed("ShutLine", [(W / 2, y0, z0), (W / 2, y0 + 0.006, z0), (W / 2, y1 + 0.006, z1), (W / 2, y1, z1)],
                  (1, 0, 0), gloss_black, offset=0.0015, thick=0.0, res=(1, 12), body=body)

    # Mirrors on stalks
    for side in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1, location=(side * 1.0, Y_FA + 0.50, 0.84))
        pod = bpy.context.active_object
        pod.name = "MirrorPod"
        pod.scale = (0.11, 0.075, 0.055)
        pod.rotation_euler = (0, 0, side * math.radians(8))
        pod.data.materials.append(paint)
        bpy.ops.object.shade_smooth()
        bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=0.012, depth=0.2, location=(side * 0.92, Y_FA + 0.52, 0.79),
                                            rotation=(0, math.radians(90 + side * 35), 0))
        stalk = bpy.context.active_object
        stalk.name = "MirrorStalk"
        stalk.data.materials.append(cf)
        bpy.ops.mesh.primitive_plane_add(size=1, location=(side * 1.0, Y_FA + 0.57, 0.84), rotation=(math.radians(90), 0, 0))
        glass = bpy.context.active_object
        glass.name = "MirrorGlass"
        glass.scale = (0.17, 0.08, 1)
        glass.data.materials.append(titanium)

    # ---------------- rear
    conformed("TaillightBar", [(-0.94, Y_TAIL, 0.80), (0.94, Y_TAIL, 0.80), (0.94, Y_TAIL, 0.845), (-0.94, Y_TAIL, 0.845)],
              (0, 1, 0), tail, offset=0.007, thick=0.003, res=(40, 2), mirror=False, body=body)
    conformed("TaillightLens", [(-0.97, Y_TAIL, 0.77), (0.97, Y_TAIL, 0.77), (0.97, Y_TAIL, 0.875), (-0.97, Y_TAIL, 0.875)],
              (0, 1, 0), tail_lens, offset=0.004, res=(40, 4), mirror=False, body=body)
    conformed("RearGrille", [(-0.82, Y_TAIL, 0.32), (0.82, Y_TAIL, 0.32), (0.86, Y_TAIL, 0.70), (-0.86, Y_TAIL, 0.70)],
              (0, 1, 0), hc, mirror=False, body=body)
    # Diffuser: base plate and fins
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, Y_TAIL - 0.35, 0.16))
    dif = bpy.context.active_object
    dif.name = "Diffuser"
    dif.scale = (1.7, 0.75, 0.03)
    dif.rotation_euler = (math.radians(-14), 0, 0)
    dif.data.materials.append(cf)
    for k in range(-3, 4):
        bpy.ops.mesh.primitive_cube_add(size=1, location=(k * 0.24, Y_TAIL - 0.22, 0.17))
        fin = bpy.context.active_object
        fin.name = "DiffuserFin"
        fin.scale = (0.012, 0.5, 0.16)
        fin.rotation_euler = (math.radians(-14), 0, 0)
        fin.data.materials.append(cf)
    # Exhausts: two large titanium tips, centre
    for side in (-1, 1):
        bpy.ops.mesh.primitive_cylinder_add(vertices=32, radius=0.06, depth=0.22, location=(side * 0.14, Y_TAIL - 0.02, 0.42),
                                            rotation=(math.radians(90), 0, 0))
        ex = bpy.context.active_object
        ex.name = "ExhaustTip"
        ex.data.materials.append(titanium)
        so = ex.modifiers.new("Wall", 'SOLIDIFY'); so.thickness = 0.008
        bpy.ops.object.shade_smooth()
    # Active rear wing: carbon main plane on two swan-neck struts, with end plates
    WING_Y, WING_Z = Y_TAIL - 0.22, 1.10
    prof = [(WING_Y + y, WING_Z + z) for (y, z) in airfoil(0.36, 0.07)]
    extrude_profile("Spoiler", prof, -0.90, 0.90, cf, 12)
    for side in (-1, 1):
        # End plate
        plate = [(WING_Y - 0.21, WING_Z - 0.09), (WING_Y + 0.19, WING_Z - 0.06), (WING_Y + 0.21, WING_Z + 0.08), (WING_Y - 0.16, WING_Z + 0.05)]
        x0 = side * 0.90
        extrude_profile("WingEndPlate", plate, x0 - 0.006, x0 + 0.006, cf, 1)
        # Swan-neck strut: rises from the deck behind the wing and hooks over onto its top surface
        pts = []
        for t in [i / 10 for i in range(11)]:
            y = WING_Y + 0.10 + 0.08 * math.sin(t * math.pi) - 0.05 * t
            z = 0.86 + (WING_Z + 0.04 - 0.86) * t
            pts.append((y, z))
        prof_s = [(y - 0.022, z) for (y, z) in pts] + [(y + 0.022, z) for (y, z) in reversed(pts)]
        extrude_profile("WingStrut", prof_s, side * 0.36 - 0.008, side * 0.36 + 0.008, gloss_black, 1)

    for ob in col.objects:
        ob.select_set(False)

    out = os.path.join(OUT, "VX01_Phantom_stage2.blend")
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("[VX] saved", out)

    # Re-render reference views
    import importlib.util
    spec = importlib.util.spec_from_file_location("s1", os.path.join(os.path.dirname(__file__), "vx01_stage1_body.py"))
    sc = bpy.context.scene
    views = {
        "three_quarter_front": ((-4.9, -5.6, 1.5), (0, -0.4, 0.5), 50),
        "front": ((0, -8.5, 0.7), (0, 0, 0.5), 50),
        "side": ((-9.5, 0, 0.8), (0, 0, 0.6), 50),
        "three_quarter_rear": ((4.9, 5.6, 1.5), (0, 0.4, 0.55), 50),
        "rear": ((0, 8.5, 0.8), (0, 0, 0.55), 50),
    }
    for name, (loc, tgt, lens) in views.items():
        cd = bpy.data.cameras.new("S2_" + name); cd.lens = lens
        cam = bpy.data.objects.new("S2_" + name, cd)
        sc.collection.objects.link(cam)
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, "renders", f"stage2_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("[VX] rendered", sc.render.filepath)


if __name__ == "__main__":   # importable as a library by other car scripts
    main()
