"""
VELOCITY X - VX-01 Phantom, Stage 3: forged wheels, tyres, brakes, interior, final paint.

Opens the Stage 2 file, removes the placeholder wheels and builds:
  * Tyres: real tyre cross-section (bead, bulging sidewall, shoulder, tread with grooves)
    revolved around the axle.
  * Forged rims: barrel + lip + five twin spokes with a concave dish, hub, centre cap
    and five lug nuts. Gloss gunmetal / black like the reference.
  * Brakes: carbon-ceramic discs and yellow 6-piston-style calipers.
  * Interior: two carbon bucket seats, dashboard, steering wheel, centre tunnel.
  * Paint is tuned to a deeper racing yellow, the glass becomes tinted see-through glass.

Object names follow the Unity convention: Wheel_FL, Wheel_FR, Wheel_RL, Wheel_RR
(origin at the hub centre, spinning around X), Caliper_FL... (do not spin).

Run:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      --python Blender/scripts/vx01_stage3_wheels_interior.py
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "VX01_Phantom")
L, W, WB, FRONT_OVERHANG, WHEEL_R, TRACK_HALF = 4.70, 2.06, 2.74, 0.98, 0.355, 0.865
Y_FA = -L / 2 + FRONT_OVERHANG
Y_RA = Y_FA + WB
RIM_R = 0.254  # 20 inch


# ----------------------------------------------------------------------------- materials
def principled(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    return m, m.node_tree.nodes["Principled BSDF"]


def flat(name, color, rough, metal=0.0, coat=0.0):
    m, b = principled(name)
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    return m


def tune_paint_and_glass():
    _, b = principled("VX_Paint_RacingYellow")
    b.inputs["Base Color"].default_value = (1.0, 0.52, 0.0, 1)   # deep racing yellow (linear)
    b.inputs["Metallic"].default_value = 0.35
    b.inputs["Roughness"].default_value = 0.28
    b.inputs["Coat Weight"].default_value = 1.0
    b.inputs["Coat Roughness"].default_value = 0.02
    g, gb = principled("VX_Glass")
    gb.inputs["Base Color"].default_value = (0.05, 0.06, 0.065, 1)
    gb.inputs["Roughness"].default_value = 0.0
    gb.inputs["Alpha"].default_value = 0.35   # tinted, you can see the cabin through it
    try:
        g.surface_render_method = 'BLENDED'
    except Exception:
        pass


# ----------------------------------------------------------------------------- helpers
def lathe(name, profile, segments, mat):
    """Revolves a list of (radius, x) points around the X axis. Profile goes outside-in."""
    bm = bmesh.new()
    rings = []
    for s in range(segments):
        a = 2 * math.pi * s / segments
        ca, sa = math.cos(a), math.sin(a)
        rings.append([bm.verts.new((x, r * ca, r * sa)) for (r, x) in profile])
    n = len(profile)
    for s in range(segments):
        r0, r1 = rings[s], rings[(s + 1) % segments]
        for i in range(n - 1):
            bm.faces.new((r0[i], r1[i], r1[i + 1], r0[i + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = True
    return ob


def box_mesh(name, verts8, mat):
    """Hexahedron from 8 corner points: 0-3 one end, 4-7 the other end."""
    faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts8, [], faces)
    me.update()
    me.validate()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    return ob


def join(objs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    # Apply modifiers first so joined parts keep their shape.
    for o in objs:
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object
    ob.name = name
    ob.data.name = name
    return ob


def bevel_sub(ob, width=0.004, sub=1):
    bv = ob.modifiers.new("Bevel", 'BEVEL'); bv.width = width; bv.segments = 2
    if sub:
        ss = ob.modifiers.new("Sub", 'SUBSURF'); ss.levels = sub; ss.render_levels = sub


# ----------------------------------------------------------------------------- wheel
def build_wheel(width, mats):
    """Builds one wheel at the origin, outer face towards +X. Returns the joined object."""
    tyre_m, rim_m, nut_m, disc_m = mats
    hw = width / 2
    # Tyre cross-section from the outer bead, over the tread, to the inner bead.
    sec = []
    outer = [(RIM_R + 0.008, hw - 0.02), (RIM_R + 0.03, hw + 0.004), (0.30, hw + 0.012), (0.33, hw + 0.006),
             (0.347, hw - 0.012), (WHEEL_R - 0.002, hw - 0.03)]
    sec += outer
    # Tread with 4 circumferential grooves
    xs = [hw - 0.04 - k * (width - 0.08) / 14 for k in range(15)]
    for k, x in enumerate(xs):
        groove = k in (3, 6, 8, 11)
        sec.append((WHEEL_R - (0.009 if groove else 0.0), x))
    sec += [(r, -x) for (r, x) in reversed(outer)]
    parts = [lathe("Tyre", sec, 96, tyre_m)]

    # Rim barrel (inside of the tyre) with the outer lip
    barrel = [(RIM_R + 0.012, hw + 0.002), (RIM_R + 0.012, hw - 0.012), (RIM_R - 0.005, hw - 0.018),
              (RIM_R - 0.012, hw - 0.03), (RIM_R - 0.012, -hw + 0.02), (RIM_R + 0.008, -hw + 0.01)]
    parts.append(lathe("Barrel", barrel, 96, rim_m))

    # Five twin spokes: concave dish (hub sits deeper than the lip)
    face_x_lip, face_x_hub = hw - 0.012, hw - 0.075
    t = 0.022
    for k in range(5):
        for twin in (-1, 1):
            ang = 2 * math.pi * k / 5 + twin * math.radians(7.5)
            spread = twin * math.radians(3.0)
            pts = []
            for (r, x, half, a_off) in ((0.07, face_x_hub, 0.018, 0.0), (RIM_R - 0.01, face_x_lip, 0.014, spread)):
                a = ang + a_off
                d = Vector((0, math.cos(a), math.sin(a)))
                side = Vector((0, -math.sin(a), math.cos(a)))
                c = Vector((x, 0, 0)) + d * r
                pts.append([c + side * half + Vector((0.0, 0, 0)), c - side * half,
                            c - side * half - Vector((t, 0, 0)), c + side * half - Vector((t, 0, 0))])
            sp = box_mesh("Spoke", pts[0] + pts[1], rim_m)
            bevel_sub(sp, 0.003, 1)
            parts.append(sp)
    # Hub disc, centre cap, lug nuts
    hub = lathe("Hub", [(0.0, face_x_hub + 0.004), (0.075, face_x_hub + 0.002), (0.08, face_x_hub - 0.03), (0.0, face_x_hub - 0.03)], 48, rim_m)
    parts.append(hub)
    cap = lathe("Cap", [(0.0, face_x_hub + 0.016), (0.022, face_x_hub + 0.013), (0.03, face_x_hub + 0.004), (0.0, face_x_hub + 0.004)], 32, nut_m)
    parts.append(cap)
    for k in range(5):
        a = 2 * math.pi * (k + 0.5) / 5
        nut = lathe("Nut", [(0.0, face_x_hub + 0.018), (0.009, face_x_hub + 0.016), (0.011, face_x_hub + 0.004), (0.0, face_x_hub + 0.004)], 6, nut_m)
        nut.location = (0, 0.05 * math.cos(a), 0.05 * math.sin(a))
        parts.append(nut)
    # Brake disc (spins with the wheel) with a hat
    disc = lathe("Disc", [(0.12, hw - 0.115), (0.195, hw - 0.115), (0.195, hw - 0.15), (0.12, hw - 0.15), (0.12, hw - 0.115)], 72, disc_m)
    parts.append(disc)
    for o in parts:
        o.select_set(False)
    return join(parts, "Wheel")


def build_caliper(width, mat):
    """Brake caliper: a curved block hugging the top-rear of the disc."""
    hw = width / 2
    bm = bmesh.new()
    segs = 10
    a0, a1 = math.radians(20), math.radians(95)
    rings = []
    for i in range(segs + 1):
        a = a0 + (a1 - a0) * i / segs
        ca, sa = math.cos(a), math.sin(a)
        ring = []
        for (r, x) in ((0.17, hw - 0.095), (0.225, hw - 0.095), (0.225, hw - 0.17), (0.17, hw - 0.17)):
            ring.append(bm.verts.new((x, r * ca, r * sa)))
        rings.append(ring)
    for i in range(segs):
        for j in range(4):
            bm.faces.new((rings[i][j], rings[i][(j + 1) % 4], rings[i + 1][(j + 1) % 4], rings[i + 1][j]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Caliper")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Caliper", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    bevel_sub(ob, 0.006, 1)
    for p in me.polygons:
        p.use_smooth = True
    return ob


# ----------------------------------------------------------------------------- interior
def rounded_block(name, loc, size, mat, bevel=0.03):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = size
    bpy.ops.object.transform_apply(scale=True)
    ob.data.materials.append(mat)
    bv = ob.modifiers.new("Bevel", 'BEVEL'); bv.width = bevel; bv.segments = 4
    bpy.ops.object.shade_smooth()
    return ob


def build_interior(carbon, leather, alcantara, metal):
    parts = []
    for side in (-1, 1):
        x = side * 0.38
        y = 0.38
        parts.append(rounded_block("SeatBase", (x, y, 0.30), (0.50, 0.52, 0.12), carbon, 0.04))
        back = rounded_block("SeatBack", (x, y + 0.24, 0.60), (0.50, 0.10, 0.62), carbon, 0.04)
        back.rotation_euler = (math.radians(-18), 0, 0)
        parts.append(back)
        cush = rounded_block("SeatCushion", (x, y + 0.17, 0.60), (0.36, 0.06, 0.52), alcantara, 0.025)
        cush.rotation_euler = (math.radians(-18), 0, 0)
        parts.append(cush)
        parts.append(rounded_block("SeatPad", (x, y - 0.02, 0.37), (0.36, 0.42, 0.05), alcantara, 0.02))
    parts.append(rounded_block("Dash", (0, -0.30, 0.64), (1.16, 0.34, 0.10), leather, 0.04))
    parts.append(rounded_block("Tunnel", (0, 0.05, 0.32), (0.22, 0.95, 0.16), carbon, 0.03))
    parts.append(rounded_block("Screen", (0, -0.16, 0.72), (0.30, 0.015, 0.14), metal, 0.008))
    # Steering wheel: flat-bottom rim + column (driver on the +X side)
    bpy.ops.mesh.primitive_torus_add(major_radius=0.17, minor_radius=0.018, major_segments=48, minor_segments=12,
                                     location=(0.38, -0.12, 0.72), rotation=(math.radians(90 - 22), 0, 0))
    sw = bpy.context.active_object; sw.name = "SteeringRim"; sw.data.materials.append(alcantara)
    bpy.ops.object.shade_smooth()
    parts.append(sw)
    parts.append(rounded_block("SteeringHub", (0.38, -0.10, 0.72), (0.12, 0.05, 0.10), carbon, 0.02))
    return parts


def main():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "VX01_Phantom_stage2.blend"))
    # Remove the placeholder wheels from Stage 1
    pw = bpy.data.collections.get("PreviewWheels")
    if pw:
        for o in list(pw.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.collections.remove(pw)

    tune_paint_and_glass()
    tyre = flat("VX_Tyre", (0.018, 0.018, 0.019), 0.82)
    rim = flat("VX_Rim_Gunmetal", (0.045, 0.047, 0.05), 0.22, 1.0, coat=0.6)
    nut = flat("VX_Chrome", (0.9, 0.9, 0.9), 0.06, 1.0)
    disc = flat("VX_BrakeDisc", (0.16, 0.16, 0.16), 0.45, 0.6)
    caliper = flat("VX_Caliper_Yellow", (1.0, 0.52, 0.0), 0.3, 0.0, coat=0.6)
    leather = flat("VX_Leather", (0.02, 0.02, 0.021), 0.55)
    alcantara = flat("VX_Alcantara", (0.03, 0.03, 0.032), 0.9)
    metal = flat("VX_Screen", (0.01, 0.012, 0.02), 0.05, 0.0)
    carbon = bpy.data.materials["VX_Carbon"]

    col = bpy.data.collections.new("Wheels")
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Wheels"]
    for tag, y, width in (("FL", Y_FA, 0.29), ("FR", Y_FA, 0.29), ("RL", Y_RA, 0.34), ("RR", Y_RA, 0.34)):
        left = tag[1] == "L"
        x = TRACK_HALF if left else -TRACK_HALF  # nose is -Y: the driver's left is +X
        wheel = build_wheel(width, (tyre, rim, nut, disc))
        cal = build_caliper(width, caliper)
        cal = join([cal], "Caliper")
        for ob in (wheel, cal):
            if not left:  # mirror so the outer face points outward
                ob.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
                ob.data.flip_normals()
            # Rear calipers sit forward of the axle, front ones behind it
            if ob is cal and tag[0] == "F":
                ob.data.transform(Matrix.Scale(-1, 4, (0, 1, 0)))
                ob.data.flip_normals()
            ob.location = (x, y, WHEEL_R)
        wheel.name = wheel.data.name = "Wheel_" + tag
        cal.name = cal.data.name = "Caliper_" + tag

    icol = bpy.data.collections.new("Interior")
    bpy.context.scene.collection.children.link(icol)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Interior"]
    inter = join(build_interior(carbon, leather, alcantara, metal), "Interior")

    out = os.path.join(OUT, "VX01_Phantom_stage3.blend")
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("[VX] saved", out)
    tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH' and o.name.startswith(("Wheel_", "Caliper_", "Interior")))
    print("[VX] wheel+interior faces:", tris)

    sc = bpy.context.scene
    # Keep saturated paint colours saturated (AgX washes bright yellow out towards cream).
    try:
        sc.view_settings.view_transform = 'Khronos PBR Neutral'
        sc.view_settings.look = 'None'
    except Exception:
        pass
    views = {
        "three_quarter_front": ((-4.9, -5.6, 1.5), (0, -0.4, 0.5), 50),
        "wheel_closeup": ((-2.6, -2.9, 0.55), (-0.85, -1.37, 0.36), 60),
        "side": ((-9.5, 0, 0.8), (0, 0, 0.6), 50),
        "three_quarter_rear": ((4.9, 5.6, 1.5), (0, 0.4, 0.55), 50),
        "cabin": ((1.6, -1.9, 1.9), (0, 0.1, 0.6), 40),
    }
    for name, (loc, tgt, lens) in views.items():
        cd = bpy.data.cameras.new("S3_" + name); cd.lens = lens
        cam = bpy.data.objects.new("S3_" + name, cd)
        sc.collection.objects.link(cam)
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, "renders", f"stage3_{name}.png")
        bpy.ops.render.render(write_still=True)
        print("[VX] rendered", sc.render.filepath)


if __name__ == "__main__":   # importable as a library by other car scripts
    main()
