import os
import sys
import bpy

TARGET_DIR = r"d:\UnityHub\Projects\KozhikodeOpenworld\Assets\Art\Vehicles\1990-ford-explorer"
TARGET_TRIS = 25000
OUTPUT_FBX = os.path.join(TARGET_DIR, "ford_explorer_1990.fbx")


def find_glb_file(root_dir):
    for dirpath, _, filenames in os.walk(root_dir):
        for fn in filenames:
            low = fn.lower()
            if low.endswith(".glb") or low.endswith(".gltf"):
                return os.path.join(dirpath, fn)
    return None


def count_tris():
    total = 0
    for obj in bpy.data.objects:
        if obj.type == "MESH" and obj.data is not None:
            for poly in obj.data.polygons:
                total += max(1, len(poly.vertices) - 2)
    return total


def main():
    model_path = find_glb_file(TARGET_DIR)
    if not model_path:
        print(f"[ConvertVehicle] ERROR: No .glb/.gltf found in {TARGET_DIR}")
        sys.exit(1)

    print(f"[ConvertVehicle] Importing: {model_path}")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=model_path)

    before_tris = count_tris()
    print(f"[ConvertVehicle] Original triangles: {before_tris}")

    if before_tris > TARGET_TRIS:
        ratio = float(TARGET_TRIS) / float(before_tris)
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
                print(f"[ConvertVehicle] Skipped {obj.name}: {ex}")
            obj.select_set(False)

    after_tris = count_tris()
    print(f"[ConvertVehicle] Final triangles: {before_tris} -> {after_tris}")

    bpy.ops.export_scene.fbx(
        filepath=OUTPUT_FBX,
        use_selection=False,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        path_mode="COPY",
        embed_textures=True,
    )
    print(f"[ConvertVehicle] Exported Unity FBX: {OUTPUT_FBX}")


if __name__ == "__main__":
    main()
