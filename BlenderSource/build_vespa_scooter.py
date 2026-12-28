"""
2-Stroke Vespa Scooter - Pixel-Matched Proportion Rebuild (Modular Breakable Parts)
====================================================================================
Rebuilt directly from the side-profile Vespa reference ratios (L = 1.80m, 10" wheels D = 0.44m):
  - Wheelbase: 1.26m (Wheel_F at Y=+0.68, Wheel_R at Y=-0.58, Z=0.22)
  - Tall bulbous clamshell Front_Fender (crown Z=0.525) meeting curved legshield nose
  - Deep low floorboard (Y=+0.34 -> -0.11, Z=0.165) with clean circular U-shaped step-through
  - Raked legshield (Y=+0.45 mid -> +0.38 top) with headset directly over rear half of front wheel
  - Sleek piped two-up seat (Y=-0.01 -> -0.68, Z=0.65..0.76) with authentic gap to grips (Y=+0.23)
  - Full-depth curved side cowls sweeping down to Z=0.21 level with the rear apron
  - Exposed 2-stroke flywheel fan shroud, cylinder fins, kickstarter & muffler box, NO mirrors.

Coordinates: +Y = Forward, -Y = Rear, +Z = Up, +X = Right, -X = Left.
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix


PROJECT_ROOT = r"D:\UnityHub\Projects\KozhikodeOpenworld"
BLEND_OUT = os.path.join(PROJECT_ROOT, "BlenderSource", "Kozhikode_Vespa_Scooter.blend")
FBX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Art", "Vehicles", "Kozhikode_Vespa_Scooter.fbx")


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


def make_mat(name, rgba, metallic=0.0, roughness=0.45, coat=0.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = coat
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.05
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emission
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def link_obj(obj, parent=None):
    if obj.name not in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_subsurf_or_smooth(obj, subsurf_levels=0, split_angle_deg=None):
    if subsurf_levels > 0:
        sub = obj.modifiers.new(name="Subsurf", type="SUBSURF")
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels
    if split_angle_deg is not None:
        mod = obj.modifiers.new(name="EdgeSplit", type="EDGE_SPLIT")
        mod.split_angle = math.radians(split_angle_deg)
        mod.use_edge_angle = True


def create_mesh_obj(name, bm, mat=None, parent=None, subsurf_levels=0, split_angle=None, location=(0.0, 0.0, 0.0), rotation=(0.0, 0.0, 0.0)):
    for f in bm.faces:
        f.smooth = True
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    link_obj(obj, parent)
    obj.location = Vector(location)
    obj.rotation_euler = rotation
    if mat is not None:
        obj.data.materials.append(mat)
    add_subsurf_or_smooth(obj, subsurf_levels=subsurf_levels, split_angle_deg=split_angle)
    return obj


def build_lofted_loop_mesh(name, cross_sections, closed_ends=True, mat=None, parent=None, subsurf_levels=0, split_angle=None, location=(0.0, 0.0, 0.0)):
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
    return create_mesh_obj(name, bm, mat, parent, subsurf_levels=subsurf_levels, split_angle=split_angle, location=location)


def add_box(name, loc, size, rot_euler, mat, parent, bevel_width=0.0, subsurf=0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel_width > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel_width, segments=2, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, subsurf_levels=subsurf, split_angle=45.0 if subsurf == 0 else None, location=loc, rotation=rot_euler)


def add_cylinder(name, loc, r1, r2, depth, rot_euler, mat, parent, segs=28, bevel_caps=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segs,
        radius1=r1,
        radius2=r2,
        depth=depth,
    )
    if bevel_caps > 0.0:
        cap_edges = [e for e in bm.edges if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.5]
        if cap_edges:
            bmesh.ops.bevel(bm, geom=cap_edges, offset=bevel_caps, segments=2, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, subsurf_levels=0, split_angle=52.0, location=loc, rotation=rot_euler)


def add_sphere(name, loc, radius, mat, parent, segs=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(8, segs // 2), radius=radius)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, subsurf_levels=0, split_angle=None, location=loc)


def add_tube_along_points(name, points, radius, mat, parent, segs=12, closed_caps=True, radius_profile=None):
    bm = bmesh.new()
    rings = []
    for idx, pt in enumerate(points):
        p = Vector(pt)
        if idx == 0:
            tangent = (Vector(points[1]) - p).normalized()
        elif idx == len(points) - 1:
            tangent = (p - Vector(points[-2])).normalized()
        else:
            tangent = (Vector(points[idx + 1]) - Vector(points[idx - 1])).normalized()

        up = Vector((0.0, 0.0, 1.0)) if abs(tangent.z) < 0.92 else Vector((1.0, 0.0, 0.0))
        right = tangent.cross(up).normalized()
        normal = right.cross(tangent).normalized()

        r = radius_profile[idx] if radius_profile is not None else radius
        ring = []
        for s in range(segs):
            ang = (s / segs) * math.tau
            offset = (right * math.cos(ang) + normal * math.sin(ang)) * r
            ring.append(bm.verts.new(p + offset))
        rings.append(ring)

    for r_idx in range(len(rings) - 1):
        r0 = rings[r_idx]
        r1 = rings[r_idx + 1]
        for i in range(segs):
            ni = (i + 1) % segs
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    if closed_caps:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, subsurf_levels=0, split_angle=None)


def build_monocoque_frame(parent, mats):
    """Exact photo-matched pressed-steel Vespa frame (L=1.80m, wheelbase=1.26m)."""
    def shield_ring(y_center, z_center, half_w, thickness=0.022, curve_back=0.064, steps=15):
        front_pts = []
        back_pts = []
        for i in range(steps):
            t = (i / (steps - 1)) * 2.0 - 1.0
            x = t * half_w
            y_sweep = y_center - (t * t) * curve_back
            front_pts.append((x, y_sweep + thickness * 0.5, z_center))
            back_pts.append((x, y_sweep - thickness * 0.5, z_center))
        return front_pts + list(reversed(back_pts))

    # Sweeping curved legshield: bottom bends into floorboard at Y=0.33, swells to Y=0.455 behind fender, rakes up to Y=0.375!
    shield_levels = [
        # (y_center, z, half_w, curve_back)
        (0.325, 0.165, 0.172, 0.022),
        (0.395, 0.235, 0.190, 0.038),
        (0.440, 0.345, 0.210, 0.054),
        (0.455, 0.480, 0.224, 0.066),  # meets upper rear curve of tall front fender!
        (0.436, 0.625, 0.222, 0.066),
        (0.412, 0.760, 0.202, 0.056),
        (0.390, 0.860, 0.170, 0.042),
        (0.376, 0.910, 0.116, 0.022),
        (0.368, 0.925, 0.064, 0.008),
    ]
    shield_rings = [shield_ring(y, z, hw, 0.022, cb) for (y, z, hw, cb) in shield_levels]
    build_lofted_loop_mesh("Chassis_Legshield", shield_rings, True, mats["paint"], parent, subsurf_levels=1)

    # Chrome legshield perimeter beading hugging the curved edge tightly
    trim_pts = []
    for (y, z, hw, cb) in shield_levels[:-2]:
        trim_pts.append((-hw * 0.94, y - cb * 0.95 + 0.008, z))
    for i in range(1, 12):
        t = i / 12.0
        ang = math.pi * (1.0 - t)
        x = math.cos(ang) * 0.158
        z = 0.860 + math.sin(ang) * 0.062
        y = 0.376 - ((x / 0.158) ** 2) * 0.018
        trim_pts.append((x, y, z))
    for (y, z, hw, cb) in reversed(shield_levels[:-2]):
        trim_pts.append((hw * 0.94, y - cb * 0.95 + 0.008, z))
    add_tube_along_points("Legshield_ChromeTrim", trim_pts, 0.0085, mats["chrome"], parent, segs=10)

    # Low flat floorboard (+0.34 -> -0.10) -> wide circular U-shaped step-through -> sleek wide rear body (-0.18 -> -0.87)
    body_flow = [
        # (y, hw_bot, hw_flank, hw_deck, z_bot, z_flank_lo, z_flank_hi, z_deck, z_spine)
        (0.34, 0.128, 0.174, 0.048, 0.156, 0.172, 0.180, 0.180, 0.218),
        (0.20, 0.132, 0.184, 0.046, 0.154, 0.168, 0.176, 0.176, 0.214),
        (0.04, 0.132, 0.182, 0.048, 0.154, 0.168, 0.176, 0.176, 0.218),
        (-0.09, 0.128, 0.174, 0.068, 0.168, 0.188, 0.220, 0.232, 0.268),  # bottom rear bend of U-cutout
        (-0.18, 0.122, 0.168, 0.112, 0.205, 0.265, 0.420, 0.495, 0.515),  # crisp vertical-ish curve up
        (-0.20, 0.125, 0.174, 0.130, 0.220, 0.340, 0.555, 0.635, 0.648),  # under seat front neck (photo 56%!)
        (-0.32, 0.136, 0.194, 0.138, 0.222, 0.365, 0.568, 0.652, 0.662),
        (-0.48, 0.144, 0.206, 0.142, 0.222, 0.370, 0.572, 0.655, 0.665),  # widest wasp-body haunch
        (-0.66, 0.134, 0.188, 0.132, 0.225, 0.360, 0.552, 0.635, 0.645),
        (-0.79, 0.114, 0.148, 0.106, 0.232, 0.345, 0.505, 0.580, 0.590),
        (-0.87, 0.096, 0.110, 0.082, 0.240, 0.335, 0.470, 0.530, 0.540),  # rear apron tip
    ]
    flow_rings = []
    for (y, hwb, hwf, hwd, zb, zfl, zfh, zd, zsp) in body_flow:
        flow_rings.append([
            (-hwb, y, zb),
            (0.0, y, zb - 0.004),
            (hwb, y, zb),
            (hwf, y, zfl),
            (hwf * 0.92, y, zfh),
            (hwd, y, zd),
            (0.0, y, zsp),
            (-hwd, y, zd),
            (-hwf * 0.92, y, zfh),
            (-hwf, y, zfl),
        ])
    build_lofted_loop_mesh("Chassis_MainFrame", flow_rings, True, mats["paint"], parent, subsurf_levels=1)

    # Vertical rubber seam trim embedded flush along rear apron corners
    for side, sx in (("L", -1.0), ("R", 1.0)):
        seam_pts = [
            (sx * 0.110, -0.735, 0.575),
            (sx * 0.102, -0.790, 0.518),
            (sx * 0.092, -0.832, 0.448),
            (sx * 0.086, -0.852, 0.358),
            (sx * 0.082, -0.858, 0.265),
        ]
        add_tube_along_points(f"Rear_SeamTrim_{side}", seam_pts, 0.0062, mats["rubber"], parent, segs=8)

    # Sleek low-profile rubber center mat + 3 chrome runner strips per side
    add_box("Floor_CenterMat", (0.0, 0.12, 0.214), (0.082, 0.38, 0.014), (0, 0, 0), mats["rubber"], parent, 0.004)
    for r_i in range(5):
        add_box(f"Floor_MatRib_{r_i}", (0.0, -0.01 + r_i * 0.062, 0.222), (0.074, 0.015, 0.005), (0, 0, 0), mats["dark_plastic"], parent)
    for sx in (-1.0, 1.0):
        for idx, offset in enumerate((0.084, 0.116, 0.146)):
            add_box(
                f"FloorStrip_{'L' if sx < 0 else 'R'}_{idx}",
                (sx * offset, 0.12, 0.175),
                (0.011, 0.36 - idx * 0.03, 0.008),
                (0, 0, 0),
                mats["chrome"],
                parent,
                0.002,
            )

    # Horncast ("tie") aligned cleanly to curved front of legshield
    horncast_levels = [
        (0.435, 0.482, 0.46, 0.052),
        (0.440, 0.492, 0.54, 0.048),
        (0.422, 0.466, 0.67, 0.043),
        (0.398, 0.434, 0.79, 0.038),
        (0.382, 0.408, 0.87, 0.034),
        (0.370, 0.390, 0.91, 0.030),
    ]
    hc_rings = []
    for (yb, yf, z, hw) in horncast_levels:
        hc_rings.append([
            (-hw, yb, z),
            (-hw * 0.78, (yb + yf) * 0.52, z),
            (-hw * 0.42, yf, z),
            (0.0, yf + 0.006, z),
            (hw * 0.42, yf, z),
            (hw * 0.78, (yb + yf) * 0.52, z),
            (hw, yb, z),
        ])
    build_lofted_loop_mesh("Chassis_Horncast", hc_rings, True, mats["paint"], parent, subsurf_levels=1)

    add_box("Horncast_Grille", (0.0, 0.490, 0.522), (0.062, 0.020, 0.044), (math.radians(-10), 0, 0), mats["dark_plastic"], parent, 0.005)
    for g in range(3):
        add_box(f"Horncast_GrilleBar_{g}", (0.0, 0.498, 0.511 + g * 0.011), (0.052, 0.008, 0.004), (math.radians(-10), 0, 0), mats["chrome"], parent)
    add_box("Horncast_Badge", (0.0, 0.486, 0.562), (0.022, 0.010, 0.024), (math.radians(-10), 0, 0), mats["badge_blue"], parent, 0.003)
    add_box("Horncast_TopTrim", (0.0, 0.404, 0.880), (0.058, 0.011, 0.018), (math.radians(-18), 0, 0), mats["chrome"], parent, 0.003)
    add_box("Legshield_VespaBadge", (-0.108, 0.417, 0.720), (0.070, 0.008, 0.013), (math.radians(-10), 0, math.radians(17)), mats["chrome"], parent, 0.002)
    add_box("Legshield_CrestSticker", (0.078, 0.407, 0.805), (0.032, 0.007, 0.040), (math.radians(-11), 0, math.radians(-11)), mats["white_decal"], parent, 0.003)

    # Classic Vespa glovebox hugging the inner legshield curve
    glovebox_sections = [
        [(-0.165, 0.415, 0.47), (0.0, 0.438, 0.47), (0.165, 0.415, 0.47), (0.155, 0.342, 0.48), (0.0, 0.330, 0.48), (-0.155, 0.342, 0.48)],
        [(-0.175, 0.415, 0.59), (0.0, 0.438, 0.59), (0.175, 0.415, 0.59), (0.162, 0.328, 0.59), (0.0, 0.314, 0.59), (-0.162, 0.328, 0.59)],
        [(-0.165, 0.398, 0.71), (0.0, 0.420, 0.71), (0.165, 0.398, 0.71), (0.150, 0.326, 0.71), (0.0, 0.314, 0.71), (-0.150, 0.326, 0.71)],
        [(-0.138, 0.382, 0.752), (0.0, 0.402, 0.752), (0.138, 0.382, 0.752), (0.125, 0.354, 0.752), (0.0, 0.346, 0.752), (-0.125, 0.354, 0.752)],
    ]
    build_lofted_loop_mesh("Chassis_Glovebox", glovebox_sections, True, mats["paint"], parent, subsurf_levels=1)
    add_box("Glovebox_Latch", (0.0, 0.318, 0.70), (0.022, 0.012, 0.022), (0, 0, 0), mats["chrome"], parent, 0.003)
    add_cylinder("Chassis_SteeringColumnCover", (0.0, 0.394, 0.815), 0.025, 0.025, 0.195, (math.radians(13), 0, 0), mats["paint"], parent, 16)
    add_box("Ignition_KeyBarrel", (0.0, 0.369, 0.805), (0.020, 0.016, 0.020), (math.radians(-13), 0, 0), mats["chrome"], parent, 0.003)

    # Steering column neck connecting legshield top cleanly to headset
    add_cylinder("Chassis_SteeringNeck", (0.0, 0.378, 0.906), 0.032, 0.032, 0.085, (math.radians(18), 0, 0), mats["paint"], parent, 18)

    # Bag / Helmet hook under front lip of seat (matches photo!)
    add_box("Chassis_BagHook", (0.0, -0.118, 0.585), (0.018, 0.028, 0.036), (math.radians(12), 0, 0), mats["chrome"], parent, 0.004)

    # Framed KL-11 rear license plate + mudflap
    add_box("Rear_PlateFrame", (0.0, -0.868, 0.360), (0.162, 0.012, 0.138), (math.radians(-12), 0, 0), mats["chrome"], parent, 0.005)
    add_box("Rear_Plate", (0.0, -0.872, 0.360), (0.146, 0.012, 0.122), (math.radians(-12), 0, 0), mats["plate"], parent, 0.003)
    add_box("Rear_Mudflap", (0.0, -0.854, 0.245), (0.132, 0.016, 0.120), (math.radians(-14), 0, 0), mats["rubber"], parent, 0.005)

    # Center kickstand tucked under mid floorboard
    stand_pts = [
        (-0.105, 0.00, 0.108),
        (-0.082, 0.11, 0.146),
        (0.082, 0.11, 0.146),
        (0.105, 0.00, 0.108),
    ]
    add_tube_along_points("Kickstand_Tubular", stand_pts, 0.009, mats["dark_plastic"], parent, segs=10)
    add_cylinder("Kickstand_FootL", (-0.105, -0.005, 0.105), 0.015, 0.012, 0.028, (math.radians(74), 0, 0), mats["rubber"], parent, 12)
    add_cylinder("Kickstand_FootR", (0.105, -0.005, 0.105), 0.015, 0.012, 0.028, (math.radians(74), 0, 0), mats["rubber"], parent, 12)

    # Classic Sleek Vespa Seat (photo 50% -> 88%: Y = -0.01 -> -0.68, thin ~0.11m profile, slight forward overhang!)
    seat_sections = [
        (-0.01, 0.082, 0.642, 0.728, 0.010),
        (-0.10, 0.114, 0.642, 0.742, 0.012),
        (-0.22, 0.134, 0.646, 0.752, 0.013),
        (-0.36, 0.142, 0.648, 0.758, 0.013),
        (-0.52, 0.140, 0.642, 0.762, 0.013),
        (-0.63, 0.128, 0.632, 0.758, 0.011),
        (-0.68, 0.106, 0.625, 0.738, 0.008),
    ]
    seat_rings_10 = []
    for (y, hw, zb, zt, cr) in seat_sections:
        seat_rings_10.append([
            (-hw * 0.94, y, zb),
            (0.0, y, zb),
            (hw * 0.94, y, zb),
            (hw, y, (zb + zt) * 0.45),
            (hw * 0.97, y, zt - 0.014),
            (hw * 0.85, y, zt),
            (0.0, y, zt + cr),
            (-hw * 0.85, y, zt),
            (-hw * 0.97, y, zt - 0.014),
            (-hw, y, (zb + zt) * 0.45),
        ])
    seat_obj = build_lofted_loop_mesh("Seat_Main", seat_rings_10, True, mats["seat"], parent, subsurf_levels=1)

    piping_pts = []
    for (y, hw, zb, zt, cr) in seat_sections[1:-1]:
        piping_pts.append((-hw * 0.85, y, zt - 0.009))
    piping_pts.append((-0.072, -0.662, 0.736))
    piping_pts.append((0.0, -0.670, 0.738))
    piping_pts.append((0.072, -0.662, 0.736))
    for (y, hw, zb, zt, cr) in reversed(seat_sections[1:-1]):
        piping_pts.append((hw * 0.85, y, zt - 0.009))
    piping_pts.append((0.056, -0.028, 0.726))
    piping_pts.append((0.0, -0.018, 0.724))
    piping_pts.append((-0.056, -0.028, 0.726))
    piping_pts.append(piping_pts[0])
    add_tube_along_points("Seat_PipingTrim", piping_pts, 0.0044, mats["piping"], seat_obj, segs=8, closed_caps=False)

    add_box("Seat_GrabStrap", (0.0, -0.34, 0.742), (0.278, 0.028, 0.044), (0, 0, 0), mats["seat"], seat_obj, 0.008)
    add_cylinder("Seat_StrapRivetL", (-0.137, -0.34, 0.712), 0.008, 0.008, 0.010, (0, math.radians(90), 0), mats["chrome"], seat_obj, 12)
    add_cylinder("Seat_StrapRivetR", (0.137, -0.34, 0.712), 0.008, 0.008, 0.010, (0, math.radians(90), 0), mats["chrome"], seat_obj, 12)
    add_cylinder("Seat_RearLatch", (0.0, -0.676, 0.685), 0.011, 0.011, 0.016, (math.radians(90), 0, 0), mats["chrome"], seat_obj, 14)


def build_exposed_engine_and_exhaust(parent, mats):
    """Under-cowl 2-stroke flywheel fan shroud, cylinder fins, crankcase, kickstarter & muffler."""
    eng_root = bpy.data.objects.new("Engine_2Stroke_Bay", None)
    link_obj(eng_root, parent)

    add_cylinder("Engine_FlywheelCover", (0.118, -0.495, 0.275), 0.092, 0.072, 0.046, (0, math.radians(90), 0), mats["alloy"], eng_root, 24, 0.006)
    add_cylinder("Engine_FlywheelCenter", (0.140, -0.495, 0.275), 0.028, 0.028, 0.014, (0, math.radians(90), 0), mats["chrome"], eng_root, 16)
    for i in range(4):
        add_box(f"Engine_FanSlot_{i}", (0.138, -0.495, 0.245 + i * 0.016), (0.008, 0.062 - abs(i - 1.5) * 0.012, 0.006), (0, 0, 0), mats["dark_plastic"], eng_root)

    add_box("Engine_Crankcase", (0.062, -0.505, 0.215), (0.095, 0.245, 0.092), (math.radians(-6), 0, 0), mats["alloy"], eng_root, 0.018)
    add_cylinder("Engine_RearHubHousing", (0.068, -0.580, 0.220), 0.056, 0.056, 0.044, (0, math.radians(90), 0), mats["alloy"], eng_root, 18)

    for f_i in range(5):
        add_box(f"Engine_CylinderFin_{f_i}", (0.055, -0.365 - f_i * 0.014, 0.265), (0.098, 0.006, 0.075), (math.radians(18), 0, 0), mats["alloy"], eng_root, 0.002)

    kick_pts = [
        (0.112, -0.425, 0.215),
        (0.145, -0.370, 0.205),
        (0.152, -0.315, 0.228),
        (0.165, -0.285, 0.258),
    ]
    add_tube_along_points("Engine_KickstarterArm", kick_pts, 0.0095, mats["chrome"], eng_root, segs=10)
    add_cylinder("Engine_KickstarterPedal", (0.185, -0.282, 0.260), 0.013, 0.013, 0.045, (0, math.radians(90), 0), mats["rubber"], eng_root, 12)

    add_box("Exhaust_MufflerBox", (0.042, -0.485, 0.146), (0.105, 0.210, 0.058), (math.radians(3), 0, 0), mats["exhaust"], eng_root, 0.022)
    header_pts = [
        (0.055, -0.355, 0.235),
        (0.068, -0.345, 0.180),
        (0.058, -0.395, 0.148),
    ]
    add_tube_along_points("Exhaust_Header", header_pts, 0.016, mats["exhaust"], eng_root, segs=12)

    exhaust_pts = [
        (0.070, -0.570, 0.142),
        (0.095, -0.680, 0.146),
        (0.108, -0.825, 0.142),
    ]
    add_tube_along_points("Exhaust_Pipe", exhaust_pts, 0.015, mats["exhaust"], parent, segs=14)


def build_breakable_side_cowls_and_lights(parent, mats):
    """
    Full-depth sculpted Vespa side cowls matching the photo:
    front starts low near floorboard (Y=-0.18, Z=0.20), arches smoothly over Z=0.56,
    and tapers back neatly to the tail apron (Y=-0.86, Z=0.21).
    """
    for side_name, sx in (("SideCowl_L", -1.0), ("SideCowl_R", 1.0)):
        cowl_slices = [
            (-0.18, 0.138, 0.178, 0.215, 0.430),
            (-0.28, 0.152, 0.222, 0.205, 0.540),
            (-0.44, 0.156, 0.242, 0.205, 0.568),
            (-0.62, 0.148, 0.236, 0.210, 0.558),
            (-0.76, 0.124, 0.194, 0.215, 0.515),
            (-0.84, 0.096, 0.138, 0.218, 0.468),
            (-0.87, 0.076, 0.105, 0.225, 0.428),
        ]
        cowl_rings = []
        for (y, xi, xo, zb, zt) in cowl_slices:
            xm = (xi + xo) * 0.52
            zm = (zb + zt) * 0.50
            pts = [
                (sx * xi, y, zb + 0.015),
                (sx * xm, y, zb),
                (sx * (xo - 0.014), y, zb + 0.042),
                (sx * xo, y, zm),
                (sx * (xo - 0.020), y, zt - 0.032),
                (sx * xm, y, zt),
                (sx * xi, y, zt - 0.015),
            ]
            if sx < 0:
                pts.reverse()
            cowl_rings.append(pts)
        cowl_obj = build_lofted_loop_mesh(side_name, cowl_rings, True, mats["paint"], parent, subsurf_levels=2)

        if sx > 0:
            for i in range(5):
                add_box(
                    f"SideCowl_R_Vent_{i}",
                    (0.228, -0.495, 0.345 + i * 0.020),
                    (0.014, 0.180 - i * 0.010, 0.008),
                    (0, 0, math.radians(-5)),
                    mats["dark_plastic"],
                    cowl_obj,
                    0.002,
                )
            add_box("SideCowl_R_Latch", (0.214, -0.475, 0.505), (0.016, 0.044, 0.014), (0, math.radians(18), 0), mats["chrome"], cowl_obj, 0.004)
        else:
            bead_pts = [
                (-0.204, -0.260, 0.388),
                (-0.229, -0.380, 0.386),
                (-0.234, -0.520, 0.382),
                (-0.217, -0.660, 0.374),
                (-0.180, -0.765, 0.365),
            ]
            add_tube_along_points("SideCowl_L_TrimBead", bead_pts, 0.0048, mats["chrome"], cowl_obj, segs=8)

    # Front Amber Indicators — flush into curved front face of legshield
    add_box("Indicator_FL", (-0.172, 0.415, 0.625), (0.038, 0.020, 0.084), (math.radians(-12), 0, math.radians(-20)), mats["amber_glass"], parent, 0.006)
    add_box("Indicator_FR", (0.172, 0.415, 0.625), (0.038, 0.020, 0.084), (math.radians(-12), 0, math.radians(20)), mats["amber_glass"], parent, 0.006)

    # Rear Amber Indicators tucked cleanly into rear cowl curves
    add_box("Indicator_RL", (-0.162, -0.798, 0.410), (0.034, 0.032, 0.064), (math.radians(8), 0, math.radians(22)), mats["amber_glass"], parent, 0.007)
    add_box("Indicator_RR", (0.162, -0.798, 0.410), (0.034, 0.032, 0.064), (math.radians(8), 0, math.radians(-22)), mats["amber_glass"], parent, 0.007)

    # Classic Vespa Chrome-Hooded Trapezoidal Taillight + Black Gasket Base
    add_box("Taillight_Gasket", (0.0, -0.848, 0.484), (0.106, 0.026, 0.072), (math.radians(-16), 0, 0), mats["rubber"], parent, 0.006)
    hood_sections = [
        [(-0.048, -0.828, 0.504), (0.048, -0.828, 0.504), (0.044, -0.828, 0.530), (0.0, -0.828, 0.536), (-0.044, -0.828, 0.530)],
        [(-0.050, -0.868, 0.498), (0.050, -0.868, 0.498), (0.044, -0.866, 0.528), (0.0, -0.865, 0.534), (-0.044, -0.866, 0.528)],
        [(-0.044, -0.898, 0.490), (0.044, -0.898, 0.490), (0.038, -0.894, 0.520), (0.0, -0.892, 0.526), (-0.038, -0.894, 0.520)],
    ]
    build_lofted_loop_mesh("Taillight_Housing", hood_sections, True, mats["chrome"], parent, subsurf_levels=1)

    lens_sections = [
        [(-0.042, -0.834, 0.504), (0.042, -0.834, 0.504), (0.048, -0.848, 0.444), (0.0, -0.848, 0.442), (-0.048, -0.848, 0.444)],
        [(-0.039, -0.876, 0.498), (0.039, -0.876, 0.498), (0.046, -0.890, 0.444), (0.0, -0.892, 0.442), (-0.046, -0.890, 0.444)],
        [(-0.030, -0.892, 0.492), (0.030, -0.892, 0.492), (0.036, -0.902, 0.450), (0.0, -0.904, 0.448), (-0.036, -0.902, 0.450)],
    ]
    build_lofted_loop_mesh("Taillight_Lens", lens_sections, True, mats["taillight"], parent, subsurf_levels=0, split_angle=42.0)


def build_steering_fork_and_headset(parent, mats):
    """
    True raked Steering_Fork at (0, 0.378, 0.922), tilted +21 deg X so steering axis passes straight
    down through the legshield neck toward Wheel_F (Y=+0.68, Z=0.22)!
    """
    rake_rad = math.radians(21.0)
    fork_pivot = bpy.data.objects.new("Steering_Fork", None)
    link_obj(fork_pivot, parent)
    fork_pivot.location = Vector((0.0, 0.378, 0.922))
    fork_pivot.rotation_euler = (rake_rad, 0.0, 0.0)
    inv_fork = (Matrix.Translation(fork_pivot.location) @ Matrix.Rotation(rake_rad, 4, "X")).inverted()

    def to_local(wx, wy, wz):
        return tuple(inv_fork @ Vector((wx, wy, wz)))

    # 1) Tall Bulbous Classic Vespa Clamshell Fender (crown Z=0.525, hugs Wheel_F + legshield curve with ZERO gap!)
    fender_world_slices = [
        # (wy, half_w, wz_crown, wz_skirt_L, wz_skirt_R)
        (0.910, 0.072, 0.305, 0.278, 0.278),  # front lip wrapping over tire front
        (0.865, 0.120, 0.415, 0.295, 0.305),  # tall rounded nose
        (0.775, 0.144, 0.502, 0.305, 0.335),  # front upper dome
        (0.665, 0.150, 0.528, 0.295, 0.348),  # proud tall crown over front axle (right arch cut above shock!)
        (0.545, 0.146, 0.508, 0.268, 0.320),  # sweeping back cleanly to meet horncast/legshield!
        (0.468, 0.134, 0.465, 0.244, 0.264),  # tucked right against legshield mid-front!
        (0.452, 0.116, 0.375, 0.232, 0.236),  # steep rear skirt hugging front face of legshield
        (0.432, 0.092, 0.295, 0.224, 0.226),  # bottom rear lip seated flush without clipping through!
    ]

    bm_fender = bmesh.new()
    f_rings = []
    for (wy, hw, zc, zsl, zsr) in fender_world_slices:
        zm_l = (zc + zsl) * 0.52
        zm_r = (zc + zsr) * 0.52
        world_ring = [
            (-hw, wy, zsl),
            (-hw * 0.88, wy, zm_l),
            (-hw * 0.45, wy, zc - 0.014),
            (0.0, wy, zc + 0.008),
            (hw * 0.45, wy, zc - 0.014),
            (hw * 0.88, wy, zm_r),
            (hw, wy, zsr),
            (hw * 0.82, wy, zsr + 0.012),
            (0.0, wy, zc - 0.018),
            (-hw * 0.82, wy, zsl + 0.012),
        ]
        f_rings.append([bm_fender.verts.new(Vector(to_local(*p))) for p in world_ring])

    n_f = len(f_rings[0])
    for r_idx in range(len(f_rings) - 1):
        r0 = f_rings[r_idx]
        r1 = f_rings[r_idx + 1]
        for i in range(n_f):
            ni = (i + 1) % n_f
            bm_fender.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    bm_fender.faces.new(list(reversed(f_rings[0])))
    bm_fender.faces.new(f_rings[-1])
    bmesh.ops.recalc_face_normals(bm_fender, faces=bm_fender.faces)
    fender_obj = create_mesh_obj("Front_Fender", bm_fender, mats["paint"], fork_pivot, subsurf_levels=1)

    crest_world = [
        (0.0, 0.715, 0.525),
        (0.0, 0.785, 0.506),
        (0.0, 0.838, 0.466),
        (0.0, 0.872, 0.415),
    ]
    add_tube_along_points("Front_Fender_Crest", [to_local(*p) for p in crest_world], 0.0085, mats["alloy"], fender_obj, segs=10, radius_profile=[0.005, 0.010, 0.010, 0.005])

    # 2) Lower Fork Column (tucked completely inside fender arch) + Single-Sided Shock + Trailing-Link Hub (Wheel_F at Y=0.68, Z=0.22!)
    fork_col_world = [
        (0.008, 0.460, 0.435),
        (0.024, 0.525, 0.340),
        (0.036, 0.585, 0.275),
        (0.048, 0.650, 0.225),
    ]
    add_tube_along_points("Front_Fork_Column", [to_local(*p) for p in fork_col_world], 0.021, mats["alloy"], fork_pivot, segs=14)
    add_cylinder("Front_Shock_Body", to_local(0.062, 0.688, 0.342), 0.021, 0.022, 0.112, (math.radians(2), 0, 0), mats["alloy"], fork_pivot, 18, 0.003)
    add_cylinder("Front_Shock_Piston", to_local(0.064, 0.715, 0.272), 0.013, 0.013, 0.072, (math.radians(2), 0, 0), mats["dark_plastic"], fork_pivot, 14)
    add_box("Front_TrailingLink_Cover", to_local(0.068, 0.702, 0.238), (0.024, 0.106, 0.042), (math.radians(18), 0, 0), mats["alloy"], fork_pivot, 0.014)
    add_box("Front_TrailingLink_Rib", to_local(0.077, 0.702, 0.238), (0.010, 0.080, 0.013), (math.radians(18), 0, 0), mats["chrome"], fork_pivot, 0.004)

    # 3) Swept Gull-Wing Vespa Headset & Handlebar Assembly (NO MIRRORS)
    headset_center_slices = [
        (-0.082, 0.036, 0.012, 0.074),
        (-0.040, 0.062, 0.002, 0.098),
        (0.010, 0.078, -0.012, 0.114),
        (0.065, 0.082, -0.014, 0.118),
        (0.112, 0.076, -0.006, 0.110),
    ]
    hc_rings = []
    for (ly, hw, lzb, lzt) in headset_center_slices:
        lzm = (lzb + lzt) * 0.50
        ring_w = [
            (-hw * 0.72, 0.378 + ly, 0.922 + lzb + 0.008),
            (0.0, 0.378 + ly, 0.922 + lzb),
            (hw * 0.72, 0.378 + ly, 0.922 + lzb + 0.008),
            (hw, 0.378 + ly, 0.922 + lzm),
            (hw * 0.76, 0.378 + ly, 0.922 + lzt - 0.012),
            (0.0, 0.378 + ly, 0.922 + lzt + 0.008),
            (-hw * 0.76, 0.378 + ly, 0.922 + lzt - 0.012),
            (-hw, 0.378 + ly, 0.922 + lzm),
        ]
        hc_rings.append([to_local(*p) for p in ring_w])
    build_lofted_loop_mesh("Headset_Body", hc_rings, True, mats["paint"], fork_pivot, subsurf_levels=1)

    for side, sx in (("L", -1.0), ("R", 1.0)):
        p_root = Vector((sx * 0.016, 0.378 + 0.044, 0.922 + 0.058))
        p_arm_end = Vector((sx * 0.228, 0.378 - 0.032, 0.922 + 0.038))
        arm_dir = (p_arm_end - p_root).normalized()
        arm_up = Vector((0.0, 0.0, 1.0))
        arm_fwd = arm_up.cross(arm_dir).normalized()
        arm_true_up = arm_dir.cross(arm_fwd).normalized()

        arm_rings = []
        for t, ry, rz in ((0.0, 0.042, 0.038), (0.35, 0.036, 0.032), (0.72, 0.027, 0.025), (1.02, 0.022, 0.022)):
            c = p_root.lerp(p_arm_end, t)
            pts = []
            for s in range(18):
                ang = (s / 18.0) * math.tau
                wp = c + arm_fwd * (math.cos(ang) * ry) + arm_true_up * (math.sin(ang) * rz)
                pts.append(to_local(wp.x, wp.y, wp.z))
            if sx < 0:
                pts.reverse()
            arm_rings.append(pts)
        build_lofted_loop_mesh(f"Headset_Arm_{side}", arm_rings, True, mats["paint"], fork_pivot, subsurf_levels=0)

        p_collar_start = p_arm_end - arm_dir * 0.002
        p_collar_end = p_arm_end + arm_dir * 0.016
        add_tube_along_points(f"Grip_Collar_{side}", [to_local(*p_collar_start), to_local(*p_collar_end)], 0.0225, mats["chrome"], fork_pivot, segs=18)

        p_grip_start = p_collar_end - arm_dir * 0.002
        p_grip_mid = p_collar_end + arm_dir * 0.056
        p_grip_end = p_collar_end + arm_dir * 0.112
        add_tube_along_points(f"Grip_{side}", [to_local(*p_grip_start), to_local(*p_grip_mid), to_local(*p_grip_end)], 0.021, mats["rubber"], fork_pivot, segs=18, radius_profile=[0.0215, 0.0215, 0.0195])

        lever_pts_w = [
            p_arm_end + arm_fwd * 0.022 - arm_dir * 0.015,
            p_arm_end + arm_fwd * 0.028 + arm_dir * 0.032,
            p_arm_end + arm_fwd * 0.024 + arm_dir * 0.082,
            p_arm_end + arm_fwd * 0.016 + arm_dir * 0.120,
        ]
        add_tube_along_points(f"Lever_{side}", [to_local(*p) for p in lever_pts_w], 0.0052, mats["chrome"], fork_pivot, segs=8)
        add_sphere(f"Lever_Ball_{side}", to_local(*lever_pts_w[-1]), 0.0095, mats["chrome"], fork_pivot, segs=12)

    add_box("Handlebar_SwitchPod_R", to_local(0.214, 0.378 - 0.022, 0.922 + 0.028), (0.028, 0.034, 0.024), (-rake_rad, math.radians(6), math.radians(-21)), mats["chrome"], fork_pivot, 0.005)

    add_cylinder("Speedo_Bezel", to_local(0.0, 0.390, 1.032), 0.037, 0.039, 0.014, (math.radians(18) - rake_rad, 0, 0), mats["chrome"], fork_pivot, 24)
    add_cylinder("Speedo_Face", to_local(0.0, 0.389, 1.037), 0.032, 0.032, 0.008, (math.radians(18) - rake_rad, 0, 0), mats["speedo_face"], fork_pivot, 24)
    add_box("Speedo_Needle", to_local(0.0, 0.390, 1.041), (0.004, 0.022, 0.003), (math.radians(18) - rake_rad, 0, math.radians(32)), mats["taillight"], fork_pivot)
    add_box("Headset_PiaggioBadge", to_local(0.0, 0.446, 1.036), (0.017, 0.017, 0.008), (math.radians(-6) - rake_rad, 0, 0), mats["badge_blue"], fork_pivot, 0.002)

    add_cylinder("Headlight_Bezel", to_local(0.0, 0.490, 0.970), 0.068, 0.070, 0.032, (math.radians(82) - rake_rad, 0, 0), mats["chrome"], fork_pivot, 28, 0.003)
    add_cylinder("Headlight_Glass", to_local(0.0, 0.501, 0.968), 0.061, 0.057, 0.022, (math.radians(82) - rake_rad, 0, 0), mats["headlight"], fork_pivot, 28, 0.003)


def build_separable_wheels(parent, mats):
    """
    10-inch Vespa split-rim wheels (1.26m wheelbase: Y = +0.68 front, -0.58 rear).
    Each Wheel_X holds separated Tire_X and Rim_X for GTA tire-popping!
    """
    wheel_specs = [
        ("Wheel_F", "Tire_F", "Rim_F", (0.0, 0.68, 0.22)),
        ("Wheel_R", "Tire_R", "Rim_R", (0.0, -0.58, 0.22)),
    ]

    for w_root_name, tire_name, rim_name, loc in wheel_specs:
        wheel_root = bpy.data.objects.new(w_root_name, None)
        link_obj(wheel_root, parent)
        wheel_root.location = Vector(loc)

        bm_tire = bmesh.new()
        major_segs = 36
        minor_segs = 16
        r_mid = 0.172
        r_half_z = 0.048
        r_half_x = 0.048

        rings = []
        for i in range(major_segs):
            theta = (i / major_segs) * math.tau
            cy = math.cos(theta)
            cz = math.sin(theta)
            ring = []
            for j in range(minor_segs):
                phi = (j / minor_segs) * math.tau
                rad = r_mid + math.cos(phi) * r_half_z
                x = math.sin(phi) * r_half_x
                y = cy * rad
                z = cz * rad
                ring.append(bm_tire.verts.new(Vector((x, y, z))))
            rings.append(ring)

        for i in range(major_segs):
            ni = (i + 1) % major_segs
            for j in range(minor_segs):
                nj = (j + 1) % minor_segs
                bm_tire.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))

        bmesh.ops.recalc_face_normals(bm_tire, faces=bm_tire.faces)
        create_mesh_obj(tire_name, bm_tire, mats["tire"], wheel_root, subsurf_levels=0)

        bm_rim = bmesh.new()
        rim_segs = 28
        profile = [
            (0.036, 0.132),
            (0.038, 0.125),
            (0.022, 0.114),
            (0.020, 0.088),
            (0.030, 0.082),
            (0.032, 0.045),
            (0.032, 0.0),
        ]
        full_profile = list(reversed([(-px, pr) for (px, pr) in profile[1:]])) + profile
        r_rings = []
        for (px, pr) in full_profile:
            ring = []
            for s in range(rim_segs):
                ang = (s / rim_segs) * math.tau
                ring.append(bm_rim.verts.new(Vector((px, math.cos(ang) * pr, math.sin(ang) * pr))))
            r_rings.append(ring)
        for ri in range(len(r_rings) - 1):
            r0 = r_rings[ri]
            r1 = r_rings[ri + 1]
            for s in range(rim_segs):
                ns = (s + 1) % rim_segs
                bm_rim.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
        bmesh.ops.recalc_face_normals(bm_rim, faces=bm_rim.faces)
        rim_obj = create_mesh_obj(rim_name, bm_rim, mats["rim_silver"], wheel_root, subsurf_levels=0, split_angle=45.0)

        add_cylinder(rim_name + "_Drum", (0.0, 0.0, 0.0), 0.046, 0.046, 0.072, (0, math.radians(90), 0), mats["alloy"], rim_obj, 20)
        for b in range(5):
            ang = (b / 5.0) * math.tau
            by = math.cos(ang) * 0.068
            bz = math.sin(ang) * 0.068
            add_cylinder(f"{rim_name}_Bolt_{b}", (0.0, by, bz), 0.0065, 0.0065, 0.064, (0, math.radians(90), 0), mats["chrome"], rim_obj, 8)


def export_fbx(root_obj):
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    os.makedirs(os.path.dirname(FBX_OUT), exist_ok=True)

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.context.scene.objects:
        if obj.type in {"MESH", "EMPTY"}:
            obj.select_set(True)
    bpy.context.view_layer.objects.active = root_obj

    bpy.ops.export_scene.fbx(
        filepath=FBX_OUT,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=False,
        object_types={"MESH", "EMPTY"},
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        axis_forward="-Z",
        axis_up="Y",
    )


def main():
    clear_scene()
    setup_units()

    mats = {
        "paint": make_mat("Mat_Vespa_GlossBlack", (0.020, 0.022, 0.026, 1.0), metallic=0.18, roughness=0.12, coat=1.0),
        "chrome": make_mat("Mat_Vespa_Chrome", (0.88, 0.89, 0.92, 1.0), metallic=0.96, roughness=0.10),
        "alloy": make_mat("Mat_Vespa_CastAlloy", (0.70, 0.72, 0.74, 1.0), metallic=0.72, roughness=0.28),
        "rim_silver": make_mat("Mat_Vespa_RimSilver", (0.76, 0.78, 0.80, 1.0), metallic=0.55, roughness=0.26),
        "tire": make_mat("Mat_Vespa_TireRubber", (0.055, 0.055, 0.060, 1.0), metallic=0.0, roughness=0.84),
        "rubber": make_mat("Mat_Vespa_MatteRubber", (0.075, 0.075, 0.080, 1.0), metallic=0.0, roughness=0.75),
        "seat": make_mat("Mat_Vespa_BlackVinyl", (0.050, 0.052, 0.058, 1.0), metallic=0.02, roughness=0.44),
        "piping": make_mat("Mat_Vespa_SeatPiping", (0.86, 0.87, 0.88, 1.0), metallic=0.05, roughness=0.35),
        "speedo_face": make_mat("Mat_Vespa_SpeedoFace", (0.88, 0.88, 0.85, 1.0), metallic=0.0, roughness=0.25),
        "dark_plastic": make_mat("Mat_Vespa_DarkPlastic", (0.095, 0.095, 0.105, 1.0), metallic=0.05, roughness=0.52),
        "exhaust": make_mat("Mat_Vespa_Exhaust", (0.14, 0.14, 0.15, 1.0), metallic=0.45, roughness=0.56),
        "plate": make_mat("Mat_Vespa_Plate", (0.94, 0.92, 0.84, 1.0), metallic=0.0, roughness=0.45),
        "badge_blue": make_mat("Mat_Vespa_PiaggioBlue", (0.08, 0.35, 0.80, 1.0), metallic=0.25, roughness=0.25),
        "white_decal": make_mat("Mat_Vespa_WhiteDecal", (0.92, 0.92, 0.92, 1.0), metallic=0.0, roughness=0.35),
        "headlight": make_mat("Mat_Vespa_Headlight", (1.0, 0.96, 0.86, 1.0), metallic=0.05, roughness=0.08, emission=(1.0, 0.96, 0.84, 1.0), emission_strength=0.6),
        "taillight": make_mat("Mat_Vespa_Taillight", (0.78, 0.04, 0.04, 1.0), metallic=0.05, roughness=0.12, emission=(0.85, 0.05, 0.04, 1.0), emission_strength=0.45),
        "amber_glass": make_mat("Mat_Vespa_AmberIndicator", (0.95, 0.42, 0.04, 1.0), metallic=0.0, roughness=0.16, emission=(0.95, 0.42, 0.04, 1.0), emission_strength=0.15),
    }

    root = bpy.data.objects.new("Vespa_Visuals", None)
    link_obj(root)

    build_monocoque_frame(root, mats)
    build_exposed_engine_and_exhaust(root, mats)
    build_breakable_side_cowls_and_lights(root, mats)
    build_steering_fork_and_headset(root, mats)
    build_separable_wheels(root, mats)

    light_data = bpy.data.lights.new(name="StudioKeyLight", type="AREA")
    light_data.energy = 320.0
    light_data.size = 2.5
    light_obj = bpy.data.objects.new("StudioKeyLight", light_data)
    link_obj(light_obj)
    light_obj.location = Vector((2.2, 2.4, 2.6))
    light_obj.rotation_euler = (math.radians(52), 0.0, math.radians(135))

    fill_data = bpy.data.lights.new(name="StudioFillLight", type="AREA")
    fill_data.energy = 180.0
    fill_data.size = 3.0
    fill_obj = bpy.data.objects.new("StudioFillLight", fill_data)
    link_obj(fill_obj)
    fill_obj.location = Vector((-2.4, -1.8, 1.8))
    fill_obj.rotation_euler = (math.radians(65), 0.0, math.radians(-50))

    cam_data = bpy.data.cameras.new(name="PreviewCamera")
    cam_obj = bpy.data.objects.new("PreviewCamera", cam_data)
    link_obj(cam_obj)
    cam_obj.location = Vector((-2.50, 0.0, 0.56))
    direction = Vector((0.0, 0.0, 0.50)) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam_obj

    export_fbx(root)
    return {
        "objects": len(bpy.data.objects),
        "blend": BLEND_OUT,
        "fbx": FBX_OUT,
    }


if __name__ == "__main__":
    main()
