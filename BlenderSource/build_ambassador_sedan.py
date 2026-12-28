"""
Hindustan Ambassador (Classic Indian Sedan) - Blender 4.x Generator Script
===========================================================================
How to use in Blender:
1. Open Blender -> click the "Scripting" tab at the top.
2. Click "Open" and select this file:
   D:/UnityHub/Projects/KozhikodeOpenworld/BlenderSource/build_ambassador_sedan.py
3. Click "Run Script" (Play icon at top of text editor, or Alt+P).
4. Switch back to "Layout" tab to inspect/edit your Ambassador car!
5. It automatically saves the .blend file AND exports:
   D:/UnityHub/Projects/KozhikodeOpenworld/Assets/Art/Vehicles/Kozhikode_Ambassador_Sedan.fbx
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix


PROJECT_ROOT = r"D:\UnityHub\Projects\KozhikodeOpenworld"
BLEND_OUT = os.path.join(PROJECT_ROOT, "BlenderSource", "Kozhikode_Ambassador_Sedan.blend")
FBX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Art", "Vehicles", "Kozhikode_Ambassador_Sedan.fbx")


def clear_scene():
    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for block in list(bpy.data.meshes) + list(bpy.data.materials):
        if block.users == 0:
            if isinstance(block, bpy.types.Mesh):
                bpy.data.meshes.remove(block)
            else:
                bpy.data.materials.remove(block)


def setup_units():
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def make_mat(name, rgba, metallic=0.0, roughness=0.45):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
    return mat


def link_obj(obj, parent=None):
    if obj.name not in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_sharp_smooth(obj, angle_deg=38.0):
    mod = obj.modifiers.new(name="EdgeSplit", type="EDGE_SPLIT")
    mod.split_angle = math.radians(angle_deg)
    mod.use_edge_angle = True


def create_mesh_obj(name, bm, mat=None, parent=None, smooth_angle=40.0):
    for f in bm.faces:
        f.smooth = True
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    link_obj(obj, parent)
    if mat is not None:
        obj.data.materials.append(mat)
    add_sharp_smooth(obj, smooth_angle)
    return obj


def build_lofted_loop_mesh(name, cross_sections, closed_ends=True, mat=None, parent=None, smooth_angle=42.0):
    """
    cross_sections: list of ring vertex lists [(x,y,z), ...], all with equal vertex count.
    Each ring traces around the cross-section loop.
    """
    bm = bmesh.new()
    rings = []
    for ring_pts in cross_sections:
        ring = [bm.verts.new(Vector(pt)) for pt in ring_pts]
        rings.append(ring)

    n = len(rings[0])
    for r_idx in range(len(rings) - 1):
        r0 = rings[r_idx]
        r1 = rings[r_idx + 1]
        for i in range(n):
            ni = (i + 1) % n
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    if closed_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, smooth_angle)


def rounded_rect_ring(y, half_w, z_bot, z_top, crown=0.04, top_taper=0.08, side_bow=0.04, steps_top=5):
    """Generates a clean closed cross-section ring at longitudinal position y."""
    pts = []
    w_top = half_w - top_taper
    # Bottom left -> bottom right
    pts.append((-half_w + 0.04, y, z_bot))
    pts.append((0.0, y, z_bot))
    pts.append((half_w - 0.04, y, z_bot))
    # Right side curved mid
    z_mid = (z_bot + z_top) * 0.52
    pts.append((half_w + side_bow, y, z_mid))
    # Top right across arched crown to top left
    for i in range(steps_top):
        t = i / (steps_top - 1)
        x = w_top - 2.0 * w_top * t
        arch = math.sin(t * math.pi) * crown
        pts.append((x, y, z_top + arch))
    # Left side curved mid
    pts.append((-half_w - side_bow, y, z_mid))
    return pts


def build_ambassador_body(parent, mats):
    # Main rounded lower body + domed Ambassador bonnet + swept rear boot.
    # Y coordinates: +2.06 (front) to -2.06 (rear). Matches 4.15m Unity BoxCollider.
    body_sections = [
        rounded_rect_ring(-2.04, 0.72, 0.30, 0.72, crown=0.04, top_taper=0.10, side_bow=0.02),
        rounded_rect_ring(-1.75, 0.80, 0.28, 0.84, crown=0.05, top_taper=0.10, side_bow=0.04),
        rounded_rect_ring(-1.28, 0.83, 0.28, 0.90, crown=0.05, top_taper=0.09, side_bow=0.05),
        rounded_rect_ring(-0.85, 0.84, 0.26, 0.92, crown=0.04, top_taper=0.08, side_bow=0.05),
        rounded_rect_ring(0.65, 0.84, 0.26, 0.93, crown=0.04, top_taper=0.08, side_bow=0.05),
        rounded_rect_ring(0.95, 0.82, 0.28, 0.96, crown=0.07, top_taper=0.12, side_bow=0.04),
        rounded_rect_ring(1.45, 0.78, 0.29, 0.93, crown=0.09, top_taper=0.16, side_bow=0.04),
        rounded_rect_ring(1.88, 0.70, 0.31, 0.85, crown=0.09, top_taper=0.18, side_bow=0.03),
        rounded_rect_ring(2.04, 0.56, 0.33, 0.74, crown=0.07, top_taper=0.16, side_bow=0.02),
    ]
    build_lofted_loop_mesh("Ambassador_Body", body_sections, True, mats["paint"], parent, 45.0)

    # Signature Ambassador rounded center bonnet bulge.
    bonnet_sections = [
        rounded_rect_ring(0.75, 0.42, 0.86, 0.98, crown=0.05, top_taper=0.06, side_bow=0.02),
        rounded_rect_ring(1.32, 0.39, 0.84, 0.99, crown=0.07, top_taper=0.07, side_bow=0.02),
        rounded_rect_ring(1.85, 0.32, 0.76, 0.92, crown=0.07, top_taper=0.07, side_bow=0.02),
        rounded_rect_ring(2.05, 0.24, 0.64, 0.82, crown=0.05, top_taper=0.06, side_bow=0.01),
    ]
    build_lofted_loop_mesh("Ambassador_BonnetBulge", bonnet_sections, True, mats["paint"], parent, 48.0)

    # Four prominent curved fender pods (classic 1950s Morris Oxford / Ambassador look).
    fender_specs = [
        ("Fender_FL", -0.68, 1.32, 0.92, 0.21, 0.58),
        ("Fender_FR", 0.68, 1.32, 0.92, 0.21, 0.58),
        ("Fender_RL", -0.69, -1.28, 0.88, 0.20, 0.66),
        ("Fender_RR", 0.69, -1.28, 0.88, 0.20, 0.66),
    ]
    for fname, fx, fy, f_len, fw, fz_mid in fender_specs:
        f_rings = [
            rounded_rect_ring(fy - f_len * 0.65, fw * 0.82, fz_mid - 0.12, fz_mid + 0.24, crown=0.06, top_taper=0.05, side_bow=0.02),
            rounded_rect_ring(fy - f_len * 0.15, fw, fz_mid - 0.04, fz_mid + 0.32, crown=0.08, top_taper=0.05, side_bow=0.03),
            rounded_rect_ring(fy + f_len * 0.35, fw, fz_mid - 0.04, fz_mid + 0.31, crown=0.08, top_taper=0.05, side_bow=0.03),
            rounded_rect_ring(fy + f_len * 0.72, fw * 0.78, fz_mid - 0.10, fz_mid + 0.22, crown=0.05, top_taper=0.05, side_bow=0.02),
        ]
        build_lofted_loop_mesh(fname, f_rings, True, mats["paint"], parent, 50.0)

    # Rounded "Jellybean" Ambassador Cabin Roof + Pillars Shell.
    cabin_sections = [
        rounded_rect_ring(-1.26, 0.69, 0.88, 1.00, crown=0.05, top_taper=0.08, side_bow=0.02),
        rounded_rect_ring(-0.82, 0.70, 0.90, 1.38, crown=0.09, top_taper=0.11, side_bow=0.03),
        rounded_rect_ring(-0.15, 0.72, 0.90, 1.44, crown=0.10, top_taper=0.12, side_bow=0.03),
        rounded_rect_ring(0.38, 0.70, 0.90, 1.40, crown=0.09, top_taper=0.11, side_bow=0.03),
        rounded_rect_ring(0.76, 0.68, 0.90, 1.02, crown=0.05, top_taper=0.08, side_bow=0.02),
    ]
    build_lofted_loop_mesh("Ambassador_CabinRoof", cabin_sections, True, mats["paint"], parent, 45.0)

    # Tinted Glass Greenhouse (slightly inset/proud on sides & front/rear slope).
    glass_sections = [
        rounded_rect_ring(-1.14, 0.64, 0.93, 1.02, crown=0.04, top_taper=0.06, side_bow=0.01),
        rounded_rect_ring(-0.76, 0.69, 0.93, 1.33, crown=0.06, top_taper=0.09, side_bow=0.02),
        rounded_rect_ring(-0.15, 0.71, 0.93, 1.38, crown=0.07, top_taper=0.10, side_bow=0.02),
        rounded_rect_ring(0.35, 0.69, 0.93, 1.34, crown=0.06, top_taper=0.09, side_bow=0.02),
        rounded_rect_ring(0.68, 0.64, 0.93, 1.04, crown=0.04, top_taper=0.06, side_bow=0.01),
    ]
    build_lofted_loop_mesh("Ambassador_Windows", glass_sections, True, mats["glass"], parent, 35.0)

    # A/B/C Door Pillars & Windshield Divider (iconic Ambassador look).
    pillar_specs = [
        ("Pillar_AL", (-0.64, 0.54, 1.15), (0.07, 0.08, 0.45), (math.radians(32), 0, 0)),
        ("Pillar_AR", (0.64, 0.54, 1.15), (0.07, 0.08, 0.45), (math.radians(32), 0, 0)),
        ("Pillar_BL", (-0.70, -0.15, 1.17), (0.06, 0.09, 0.46), (0, 0, math.radians(-8))),
        ("Pillar_BR", (0.70, -0.15, 1.17), (0.06, 0.09, 0.46), (0, 0, math.radians(8))),
        ("Pillar_CL", (-0.64, -0.92, 1.15), (0.08, 0.14, 0.45), (math.radians(-30), 0, 0)),
        ("Pillar_CR", (0.64, -0.92, 1.15), (0.08, 0.14, 0.45), (math.radians(-30), 0, 0)),
    ]
    for pname, loc, scale, rot in pillar_specs:
        add_primitive_box(pname, loc, scale, rot, mats["paint"], parent)


def add_primitive_box(name, loc, size, rot_euler, mat, parent, bevel_width=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel_width > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel_width, segments=2, affect="EDGES", clamp_overlap=True)
    obj = create_mesh_obj(name, bm, mat, parent, 38.0)
    obj.location = Vector(loc)
    obj.rotation_euler = rot_euler
    return obj


def add_cylinder_part(name, loc, radius, depth, rot_euler, mat, parent, segs=24):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=radius,
        radius2=radius,
        depth=depth,
    )
    obj = create_mesh_obj(name, bm, mat, parent, 45.0)
    obj.location = Vector(loc)
    obj.rotation_euler = rot_euler
    return obj


def build_chrome_details_and_lights(parent, mats):
    # Tall classic chrome radiator grille + 5 horizontal slats.
    add_primitive_box("ChromeGrilleFrame", (0.0, 2.04, 0.56), (0.56, 0.08, 0.34), (math.radians(6), 0, 0), mats["chrome"], parent, 0.02)
    add_primitive_box("GrilleBacking", (0.0, 2.055, 0.56), (0.48, 0.06, 0.28), (math.radians(6), 0, 0), mats["dark"], parent)
    for i in range(4):
        z_bar = 0.46 + i * 0.065
        add_primitive_box(f"GrilleSlat_{i}", (0.0, 2.075, z_bar), (0.46, 0.03, 0.02), (0, 0, 0), mats["chrome"], parent)

    # Classic rounded chrome front & rear bumpers + rubber overriders.
    add_primitive_box("FrontBumper", (0.0, 2.13, 0.35), (1.72, 0.14, 0.12), (0, 0, 0), mats["chrome"], parent, 0.03)
    add_primitive_box("FrontOverriderL", (-0.42, 2.16, 0.37), (0.08, 0.10, 0.20), (0, 0, 0), mats["chrome"], parent, 0.015)
    add_primitive_box("FrontOverriderR", (0.42, 2.16, 0.37), (0.08, 0.10, 0.20), (0, 0, 0), mats["chrome"], parent, 0.015)

    add_primitive_box("RearBumper", (0.0, -2.12, 0.35), (1.72, 0.14, 0.12), (0, 0, 0), mats["chrome"], parent, 0.03)
    add_primitive_box("RearOverriderL", (-0.42, -2.15, 0.37), (0.08, 0.10, 0.20), (0, 0, 0), mats["chrome"], parent, 0.015)
    add_primitive_box("RearOverriderR", (0.42, -2.15, 0.37), (0.08, 0.10, 0.20), (0, 0, 0), mats["chrome"], parent, 0.015)

    # Side chrome trim strips + door handles + round mirrors.
    add_primitive_box("SideTrimL", (-0.87, -0.05, 0.72), (0.03, 3.25, 0.04), (0, 0, 0), mats["chrome"], parent)
    add_primitive_box("SideTrimR", (0.87, -0.05, 0.72), (0.03, 3.25, 0.04), (0, 0, 0), mats["chrome"], parent)
    add_primitive_box("HandleFL", (-0.87, 0.15, 0.80), (0.04, 0.14, 0.035), (0, 0, 0), mats["chrome"], parent)
    add_primitive_box("HandleFR", (0.87, 0.15, 0.80), (0.04, 0.14, 0.035), (0, 0, 0), mats["chrome"], parent)
    add_primitive_box("HandleRL", (-0.87, -0.55, 0.80), (0.04, 0.14, 0.035), (0, 0, 0), mats["chrome"], parent)
    add_primitive_box("HandleRR", (0.87, -0.55, 0.80), (0.04, 0.14, 0.035), (0, 0, 0), mats["chrome"], parent)

    add_cylinder_part("MirrorL", (-0.94, 0.56, 0.96), 0.065, 0.04, (math.radians(90), 0, 0), mats["chrome"], parent, 16)
    add_cylinder_part("MirrorR", (0.94, 0.56, 0.96), 0.065, 0.04, (math.radians(90), 0, 0), mats["chrome"], parent, 16)

    # KL-11 Kozhikode License Plates.
    add_primitive_box("FrontPlate", (0.0, 2.19, 0.35), (0.40, 0.03, 0.11), (0, 0, 0), mats["plate"], parent)
    add_primitive_box("RearPlate", (0.0, -2.07, 0.58), (0.40, 0.03, 0.11), (0, 0, 0), mats["plate"], parent)

    # Iconic Round Chrome-Bezel Headlights (named HeadlightL / HeadlightR for KeralaVehiclePolish!).
    add_cylinder_part("HeadlightBezelL", (-0.68, 1.98, 0.68), 0.135, 0.06, (math.radians(90), 0, 0), mats["chrome"], parent, 20)
    add_cylinder_part("HeadlightBezelR", (0.68, 1.98, 0.68), 0.135, 0.06, (math.radians(90), 0, 0), mats["chrome"], parent, 20)
    add_cylinder_part("HeadlightL", (-0.68, 2.00, 0.68), 0.11, 0.05, (math.radians(90), 0, 0), mats["headlight"], parent, 20)
    add_cylinder_part("HeadlightR", (0.68, 2.00, 0.68), 0.11, 0.05, (math.radians(90), 0, 0), mats["headlight"], parent, 20)

    # Vertical Pill Taillights on Rear Fenders (named TaillightL / TaillightR for KeralaVehiclePolish!).
    add_primitive_box("TaillightL", (-0.69, -2.03, 0.68), (0.11, 0.07, 0.24), (0, 0, 0), mats["taillight"], parent, 0.025)
    add_primitive_box("TaillightR", (0.69, -2.03, 0.68), (0.11, 0.07, 0.24), (0, 0, 0), mats["taillight"], parent, 0.025)


def build_wheels(parent, mats):
    # Matches Kozhikode_Sedan_Car WheelCollider coordinates:
    # Unity (x, y, z) -> Blender (x, z, y).
    wheel_specs = [
        ("Wheel_FL", (-0.80, 1.32, 0.38)),
        ("Wheel_FR", (0.80, 1.32, 0.38)),
        ("Wheel_RL", (-0.80, -1.28, 0.38)),
        ("Wheel_RR", (0.80, -1.28, 0.38)),
    ]

    for wname, wloc in wheel_specs:
        bm = bmesh.new()

        # Rubber tire cylinder centered at origin, axis along X.
        bmesh.ops.create_cone(
            bm,
            cap_ends=True,
            cap_tris=False,
            segments=28,
            radius1=0.34,
            radius2=0.34,
            depth=0.22,
            matrix=Matrix.Rotation(math.radians(90), 4, "Y"),
        )
        tire_obj = create_mesh_obj(wname, bm, mats["tire"], parent, 45.0)
        tire_obj.location = Vector(wloc)

        # Vintage painted rim + chrome Ambassador center hubcap (child of wheel so it spins together).
        rim = add_cylinder_part(wname + "_Rim", (0.0, 0.0, 0.0), 0.22, 0.228, (0, math.radians(90), 0), mats["paint"], tire_obj, 22)
        hub_dir = -0.02 if wloc[0] < 0 else 0.02
        add_cylinder_part(wname + "_Hubcap", (hub_dir, 0.0, 0.0), 0.13, 0.23, (0, math.radians(90), 0), mats["chrome"], rim, 20)


def export_fbx(root_obj):
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    os.makedirs(os.path.dirname(FBX_OUT), exist_ok=True)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    for obj in bpy.context.scene.objects:
        obj.select_set(obj.type == "MESH" or obj == root_obj)

    bpy.ops.export_scene.fbx(
        filepath=FBX_OUT,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True,
        object_types={"MESH", "EMPTY"},
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        axis_forward="-Z",
        axis_up="Y",
    )
    print(f"[KozhikodeBlender] Saved .blend -> {BLEND_OUT}")
    print(f"[KozhikodeBlender] Exported .fbx -> {FBX_OUT}")


def main():
    clear_scene()
    setup_units()

    mats = {
        "paint": make_mat("Mat_Ambassador_Cream", (0.91, 0.89, 0.82, 1.0), metallic=0.12, roughness=0.28),
        "chrome": make_mat("Mat_Ambassador_Chrome", (0.85, 0.86, 0.88, 1.0), metallic=0.92, roughness=0.14),
        "glass": make_mat("Mat_Vehicle_Glass", (0.14, 0.22, 0.29, 1.0), metallic=0.10, roughness=0.08),
        "tire": make_mat("Mat_Vehicle_Tire", (0.07, 0.07, 0.08, 1.0), metallic=0.0, roughness=0.82),
        "dark": make_mat("Mat_Ambassador_Black", (0.10, 0.10, 0.11, 1.0), metallic=0.20, roughness=0.50),
        "plate": make_mat("Mat_Vehicle_Plate", (0.95, 0.93, 0.85, 1.0), metallic=0.0, roughness=0.45),
        "headlight": make_mat("Mat_Vehicle_Headlight", (1.0, 0.96, 0.82, 1.0), metallic=0.0, roughness=0.10),
        "taillight": make_mat("Mat_Vehicle_Taillight", (0.88, 0.12, 0.12, 1.0), metallic=0.0, roughness=0.20),
    }

    root = bpy.data.objects.new("Ambassador_Visuals", None)
    link_obj(root)

    build_ambassador_body(root, mats)
    build_chrome_details_and_lights(root, mats)
    build_wheels(root, mats)
    export_fbx(root)


if __name__ == "__main__":
    main()
