import os
import sys
import bpy

TARGET_DIR = r"d:\UnityHub\Projects\KozhikodeOpenworld\Assets\Art\Vehicles\podkowa-98-motorcycle"
TARGET_TRIS = 35000
OUTPUT_FBX = os.path.join(TARGET_DIR, "podkowa_98_lowpoly.fbx")


def find_model_file(root_dir):
    exts = (".fbx", ".glb", ".gltf", ".obj", ".blend")
    candidates = []
    for dirpath, _, filenames in os.walk(root_dir):
        for fn in filenames:
            low = fn.lower()
            if low.endswith("_lowpoly.fbx"):
                continue
            if low.endswith(exts):
                candidates.append(os.path.join(dirpath, fn))
    # Prefer .glb / .fbx / .blend over .obj
    priority = {".fbx": 0, ".glb": 1, ".gltf": 2, ".blend": 3, ".obj": 4}
    candidates.sort(key=lambda p: priority.get(os.path.splitext(p)[1].lower(), 99))
    return candidates[0] if candidates else None


def count_tris():
    total = 0
    for obj in bpy.data.objects:
        if obj.type == "MESH" and obj.data is not None:
            for poly in obj.data.polygons:
                total += max(1, len(poly.vertices) - 2)
    return total


def main():
    model_path = find_model_file(TARGET_DIR)
    if not model_path:
        print(f"[Decimate] ERROR: No .fbx/.glb/.gltf/.obj/.blend found in {TARGET_DIR}")
        sys.exit(1)

    print(f"[Decimate] Loading: {model_path}")
    ext = os.path.splitext(model_path)[1].lower()

    if ext == ".blend":
        bpy.ops.wm.open_mainfile(filepath=model_path)
    else:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        if ext == ".fbx":
            bpy.ops.import_scene.fbx(filepath=model_path)
        elif ext in (".glb", ".gltf"):
            bpy.ops.import_scene.gltf(filepath=model_path)
        elif ext == ".obj":
            if hasattr(bpy.ops.wm, "obj_import"):
                bpy.ops.wm.obj_import(filepath=model_path)
            else:
                bpy.ops.import_scene.obj(filepath=model_path)

    before_tris = count_tris()
    print(f"[Decimate] Original triangles: {before_tris}")

    if before_tris <= 0:
        print("[Decimate] ERROR: No mesh triangles found.")
        sys.exit(1)

    ratio = min(1.0, float(TARGET_TRIS) / float(before_tris))
    if ratio < 0.98:
        bpy.ops.object.select_all(action="DESELECT")
        for obj in list(bpy.data.objects):
            if obj.type != "MESH" or obj.data is None:
                continue
            if len(obj.data.polygons) < 120:
                continue
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)
            mod = obj.modifiers.new(name="AutoDecimate", type="DECIMATE")
            mod.decimate_type = "COLLAPSE"
            mod.ratio = ratio
            mod.use_collapse_triangulate = True
            try:
                bpy.ops.object.modifier_apply(modifier=mod.name)
            except Exception as ex:
                print(f"[Decimate] Skipped {obj.name}: {ex}")
            obj.select_set(False)

    after_tris = count_tris()
    print(f"[Decimate] Reduced triangles: {before_tris} -> {after_tris}")

    bpy.ops.export_scene.fbx(
        filepath=OUTPUT_FBX,
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        path_mode="COPY",
        embed_textures=True,
    )
    print(f"[Decimate] Exported low-poly FBX: {OUTPUT_FBX}")


if __name__ == "__main__":
    main()
