"""
VELOCITY X - VX-01 Phantom, Stage 4: game-ready export for Unity.

Opens the Stage 3 file and writes Assets/_Project/Art/Cars/VX01_Phantom/VX01_Phantom.fbx:
  * Body_LOD0 / Body_LOD1 / Body_LOD2 - body, details, wheel wells and interior merged into one
    mesh per LOD (Unity builds an LODGroup from the _LODn suffixes automatically).
  * Wheel_FL/FR/RL/RR - origin on the hub, the game spins them around their local X axis.
  * Caliper_FL/FR/RL/RR - steer with the wheel but do not spin.
  * WheelLow_FL/FR/RL/RR - ~12% versions of the wheels for distant cars; VXCarImport puts each one in
    an LODGroup together with its Wheel_XX.
Optimisation: look-alike materials are merged (fewer draw calls per car), the far body LOD has no
interior or wheel wells, calipers are halved.
Textures (carbon, honeycomb) are copied next to the FBX.

Coordinates: metres, Y up / -Z forward in the FBX, which Unity imports as a car whose nose points
along +Z, the game's forward direction.

Run:
  /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup \
      --python Blender/scripts/vx01_stage4_export.py
"""
import os
import shutil
import bpy

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "VX01_Phantom")
UNITY_DIR = os.path.abspath(os.path.join(ROOT, "..", "Assets", "_Project", "Art", "Cars", "VX01_Phantom"))
# Triangle budgets (mobile): LOD0 ~34k, LOD1 ~13k, LOD2 ~5.5k body; wheels ~4k near / ~0.9k far.
LOD0_RATIO, LOD1_RATIO, LOD2_RATIO = 0.55, 0.21, 0.10
WHEEL_RATIO, WHEEL_LOW_RATIO, CALIPER_RATIO = 0.35, 0.08, 0.35

# Materials that look the same in the game are merged into one draw call.
# Names CarBuilder swaps at runtime (paint, glass, headlight, taillight, caliper, rim) are untouched.
MERGE = {
    "VX_LightHousing": "VX_GlossBlack",
    "VX_Alcantara": "VX_MatteBlack",
    "VX_Leather": "VX_MatteBlack",
    "VX_Screen": "VX_MatteBlack",
    "VX_WheelWell": "VX_MatteBlack",
    "VX_Titanium": "VX_Chrome",
}

BODY_PARTS = lambda o: (o.type == 'MESH' and not o.hide_render and
                        (o.name == "VX01_Body" or o.name.startswith("WheelWell") or o.name == "Interior" or
                         any(c.name == "Details" for c in o.users_collection)))


def baked_copy(objs, name):
    """One new object holding the evaluated (modifiers applied) world-space geometry of objs."""
    dg = bpy.context.evaluated_depsgraph_get()
    import bmesh
    bm = bmesh.new()
    mats, slot_of = [], {}

    def merged(m):
        target = MERGE.get(m.name)
        if target is None:
            return m
        t = bpy.data.materials.get(target)
        if t is None:
            t = m.copy(); t.name = target
        return t

    for o in objs:
        ev = o.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
        me.transform(o.matrix_world)
        if o.matrix_world.determinant() < 0:
            me.flip_normals()
        # Remap material indices into the merged slot list
        remap = []
        for m in me.materials:
            if m is None:
                remap.append(0); continue
            m = merged(m)
            if m.name not in slot_of:
                slot_of[m.name] = len(mats); mats.append(m)
            remap.append(slot_of[m.name])
        for p in me.polygons:
            p.material_index = remap[p.material_index] if remap else 0
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    out = bpy.data.meshes.new(name)
    bm.to_mesh(out)
    bm.free()
    for m in mats:
        out.materials.append(m)
    ob = bpy.data.objects.new(name, out)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def decimated(src, ratio, name):
    ob = src.copy()
    ob.data = src.data.copy()
    ob.name = ob.data.name = name
    bpy.context.scene.collection.objects.link(ob)
    if ratio < 1.0:
        dm = ob.modifiers.new("Decimate", 'DECIMATE')
        dm.ratio = ratio
        dm.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.modifier_apply(modifier=dm.name)
    return ob


def tris(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def main():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "VX01_Phantom_stage3.blend"))
    os.makedirs(UNITY_DIR, exist_ok=True)

    body_src = [o for o in bpy.data.objects if BODY_PARTS(o)]
    full = baked_copy(body_src, "Body_full")
    lod0 = decimated(full, LOD0_RATIO, "Body_LOD0")
    lod1 = decimated(full, LOD1_RATIO, "Body_LOD1")
    bpy.data.objects.remove(full, do_unlink=True)
    # Far away nobody sees the cabin or the inside of the arches: leave them out of LOD2.
    outer = [o for o in body_src if o.name != "Interior" and not o.name.startswith("WheelWell")]
    far = baked_copy(outer, "Body_LOD2_src")
    lod2 = decimated(far, LOD2_RATIO, "Body_LOD2")
    bpy.data.objects.remove(far, do_unlink=True)
    lods = [lod0, lod1, lod2]
    for ob in lods:
        for p in ob.data.polygons:
            p.use_smooth = True

    export = list(lods)
    for tag in ("FL", "FR", "RL", "RR"):
        for prefix in ("Wheel_", "Caliper_"):
            src = bpy.data.objects[prefix + tag]
            src.name = prefix + tag + "_src"
            # Bake modifiers but keep the hub-centred origin.
            cp = baked_copy([src], prefix + tag + "_tmp")
            cp.data.transform(src.matrix_world.inverted())
            cp.location = src.location
            cp.name = cp.data.name = prefix + tag
            if prefix == "Wheel_":
                # Low version for distant cars, same hub origin
                low = decimated(cp, WHEEL_LOW_RATIO, "WheelLow_" + tag)
                low.location = cp.location
                export.append(low)
            ratio = WHEEL_RATIO if prefix == "Wheel_" else CALIPER_RATIO
            bpy.context.view_layer.objects.active = cp
            dm = cp.modifiers.new("Decimate", 'DECIMATE'); dm.ratio = ratio
            bpy.ops.object.modifier_apply(modifier=dm.name)
            export.append(cp)

    bpy.ops.object.select_all(action='DESELECT')
    for ob in export:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = export[0]
    fbx = os.path.join(UNITY_DIR, "VX01_Phantom.fbx")
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'},
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type='FACE',
                             use_tspace=True, path_mode='STRIP', add_leaf_bones=False, bake_anim=False)
    for f in ("vx_carbon.png", "vx_honeycomb.png"):
        shutil.copy(os.path.join(OUT, "textures", f), os.path.join(UNITY_DIR, f))

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "VX01_Phantom_final.blend"))
    for ob in export:
        print(f"[VX] {ob.name:13s} {tris(ob):7d} tris  {len(ob.data.materials):2d} materials: {[m.name for m in ob.data.materials]}")
    near = sum(tris(o) for o in export if o.name in ("Body_LOD0",) or o.name.startswith(("Wheel_", "Caliper_")))
    distant = sum(tris(o) for o in export if o.name == "Body_LOD2" or o.name.startswith("WheelLow_"))
    print(f"[VX] whole car: {near} tris up close, {distant} tris far away")
    print("[VX] exported", fbx, os.path.getsize(fbx) // 1024, "KB")


if __name__ == "__main__":   # importable as a library by other car scripts
    main()
