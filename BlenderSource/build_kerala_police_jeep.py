"""
Kerala Police Mahindra Commander / CL 550 MDI Jeep (Modular Breakable Parts)
===========================================================================
Exact real-world specs:
  - Length: 3.94 m (4.06 m incl. spare tire & front bumper board)
  - Width: 1.66 m body (1.86 m incl. mirrors/flares)
  - Height: 1.93 m canvas roof (2.08 m incl. center blue beacon)
  - Wheelbase: 2.31 m (Wheel_FL/FR Y=+1.18, Wheel_RL/RR Y=-1.13, Z=0.365)
  - Track: 1.34 m (X=+-0.67), 6.00-16 tires (D=0.73 m, W=0.19 m)

Matches all 3 user reference photos:
  - Dark Kerala Police navy blue tub, hood, 7-slot grille & windshield frame
  - Matte charcoal canvas soft-top with clear vinyl rear window & rolled side curtains
  - White bumper board ("പോലീസ് | KER 112 | POLICE"), tubular bull-bar,
    center yellow fog lamp + twin chrome auxiliary spots + roof blue beacon & twin yellow roof lamps
  - Rear swing tailgate with CL 550 MDI badge, full-size spare wheel, 3-segment taillights,
    yellow STOP plate, KL 11 P 112 plate, CLASSIC mudflaps & exposed solid axle differentials
  - Separable Wheel_XX (Tire_XX + Rim_XX) + modular breakable lights/glass/panels/mirrors.

Coordinates: +Y = Forward, -Y = Rear, +Z = Up, +X = Right, -X = Left.
Export: bake_space_transform=False, axis_forward="-Z", axis_up="Y" (Unity preserveHierarchy=1).
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector

PROJECT_ROOT = r"D:\UnityHub\Projects\KozhikodeOpenworld"
TEX_DIR = os.path.join(PROJECT_ROOT, "Assets", "Art", "Vehicles", "KeralaPoliceJeep", "Textures")
BLEND_OUT = os.path.join(PROJECT_ROOT, "BlenderSource", "Kozhikode_Kerala_Police_Jeep.blend")
FBX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Art", "Vehicles", "KeralaPoliceJeep", "Kozhikode_Kerala_Police_Jeep.fbx")


def clear_scene():
    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for col in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.cameras, bpy.data.lights):
        for block in list(col):
            if block.users == 0:
                col.remove(block)


def setup_units():
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def make_mat(name, rgba, metallic=0.0, roughness=0.45, coat=0.0, alpha=1.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = coat
        if "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = alpha
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emission
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_textured_mat(name, png_name, roughness=0.35, metallic=0.05):
    mat = make_mat(name, (1.0, 1.0, 1.0, 1.0), metallic=metallic, roughness=roughness)
    path = os.path.join(TEX_DIR, png_name)
    if not os.path.exists(path):
        print(f"[WARN] Missing texture: {path}")
        return mat
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex_node = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(path, check_existing=True)
    img.pack()
    tex_node.image = img
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def link_obj(obj, parent=None):
    if obj.name not in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def to_local(wx, wy, wz, parent):
    if parent is None:
        return (wx, wy, wz)
    return tuple(Vector((wx, wy, wz)) - parent.location)


def add_box_w(name, wloc, size, rot=(0, 0, 0), mat=None, parent=None, bevel=0.0, subsurf=0):
    return add_box(name, to_local(*wloc, parent), size, rot, mat, parent, bevel, subsurf)


def add_cyl_w(name, wloc, r1, r2, depth, rot=(0, 0, 0), mat=None, parent=None, segs=24, bevel_caps=0.0):
    return add_cyl(name, to_local(*wloc, parent), r1, r2, depth, rot, mat, parent, segs, bevel_caps)


def add_decal_w(name, wloc, width, height, facing_y_pos, mat, parent, rot_x=0.0):
    return add_decal_quad(name, to_local(*wloc, parent), width, height, facing_y_pos, mat, parent, rot_x)


def add_tube_w(name, wpoints, radius, mat, parent, segs=12):
    return add_tube(name, [to_local(*p, parent) for p in wpoints], radius, mat, parent, segs)


def create_mesh_obj(name, bm, mat=None, parent=None, split_angle=44.0, loc=(0, 0, 0), rot=(0, 0, 0), subsurf=0):
    for f in bm.faces:
        f.smooth = True
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    link_obj(obj, parent)
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    if mat is not None:
        obj.data.materials.append(mat)
    if subsurf > 0:
        sub = obj.modifiers.new("Subsurf", "SUBSURF")
        sub.levels = subsurf
        sub.render_levels = subsurf
    elif split_angle is not None:
        mod = obj.modifiers.new("EdgeSplit", "EDGE_SPLIT")
        mod.split_angle = math.radians(split_angle)
        mod.use_edge_angle = True
    return obj


def add_box(name, loc, size, rot=(0, 0, 0), mat=None, parent=None, bevel=0.0, subsurf=0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=44.0 if subsurf == 0 else None, loc=loc, rot=rot, subsurf=subsurf)


def add_cyl(name, loc, r1, r2, depth, rot=(0, 0, 0), mat=None, parent=None, segs=24, bevel_caps=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    if bevel_caps > 0.0:
        edges = [e for e in bm.edges if len(e.link_faces) == 2 and abs(e.link_faces[0].normal.dot(e.link_faces[1].normal)) < 0.5]
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=bevel_caps, segments=2, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=52.0, loc=loc, rot=rot)


def add_sphere(name, loc, r, mat=None, parent=None, segs=20, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(8, segs // 2), radius=r)
    if scale != (1, 1, 1):
        bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=None, loc=loc)


def add_tube(name, points, radius, mat, parent, segs=12):
    bm = bmesh.new()
    rings = []
    for idx, pt in enumerate(points):
        p = Vector(pt)
        if idx == 0:
            t = (Vector(points[1]) - p).normalized()
        elif idx == len(points) - 1:
            t = (p - Vector(points[-2])).normalized()
        else:
            t = (Vector(points[idx + 1]) - Vector(points[idx - 1])).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
        right = t.cross(up).normalized()
        norm = right.cross(t).normalized()
        rings.append([bm.verts.new(p + (right * math.cos(s / segs * math.tau) + norm * math.sin(s / segs * math.tau)) * radius) for s in range(segs)])
    for i in range(len(rings) - 1):
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rings[i][s], rings[i][ns], rings[i + 1][ns], rings[i + 1][s]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=None)


def add_decal_quad(name, loc, width, height, facing_y_pos, mat, parent, rot_x=0.0):
    """Flat UV-mapped quad facing +Y (front) or -Y (rear) so text textures never mirror or stretch."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    hw, hh = width * 0.5, height * 0.5
    if facing_y_pos:
        # Viewer stands at +Y looking toward -Y: left on screen is +X, right on screen is -X!
        verts = [
            bm.verts.new((hw, 0, -hh)),
            bm.verts.new((-hw, 0, -hh)),
            bm.verts.new((-hw, 0, hh)),
            bm.verts.new((hw, 0, hh)),
        ]
    else:
        # Viewer stands at -Y looking toward +Y: left on screen is -X, right on screen is +X!
        verts = [
            bm.verts.new((-hw, 0, -hh)),
            bm.verts.new((hw, 0, -hh)),
            bm.verts.new((hw, 0, hh)),
            bm.verts.new((-hw, 0, hh)),
        ]
    face = bm.faces.new(verts)
    uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=None, loc=loc, rot=(rot_x, 0, 0))


def build_loft(name, sections, mat, parent, closed_ends=True, subsurf=0):
    bm = bmesh.new()
    rings = [[bm.verts.new(Vector(p)) for p in ring] for ring in sections]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        for s in range(n):
            ns = (s + 1) % n
            bm.faces.new((rings[i][s], rings[i][ns], rings[i + 1][ns], rings[i + 1][s]))
    if closed_ends:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return create_mesh_obj(name, bm, mat, parent, split_angle=44.0 if subsurf == 0 else None, subsurf=subsurf)


def build_chassis_and_axles(parent, mats):
    # Ladder frame rails + crossmembers
    for sx in (-1, 1):
        add_box(f"FrameRail_{'L' if sx < 0 else 'R'}", (sx * 0.41, 0.04, 0.49), (0.075, 3.44, 0.11), mat=mats["dark_metal"], parent=parent, bevel=0.008)
    for y_cm in (-1.62, -1.13, -0.35, 0.55, 1.18, 1.72):
        add_box(f"CrossMember_{y_cm:.2f}", (0.0, y_cm, 0.49), (0.86, 0.07, 0.09), mat=mats["dark_metal"], parent=parent)

    # Solid axles, central pumpkin differentials, tie rods, leaf springs & shocks
    for label, ay in (("Front", 1.18), ("Rear", -1.13)):
        add_cyl(f"Axle_{label}", (0.0, ay, 0.365), 0.042, 0.042, 1.32, (0, math.radians(90), 0), mats["dark_metal"], parent, 16)
        diff_x = 0.12 if label == "Front" else 0.0
        add_sphere(f"Diff_{label}", (diff_x, ay, 0.365), 0.135, mats["dark_metal"], parent, 16, (1.05, 1.12, 1.0))
        add_cyl(f"TieRod_{label}", (0.0, ay + (0.11 if label == "Front" else -0.09), 0.335), 0.015, 0.015, 1.18, (0, math.radians(90), 0), mats["dark_metal"], parent, 10)
        for sx in (-1, 1):
            # Leaf springs
            pts = [
                (sx * 0.44, ay - 0.38, 0.47),
                (sx * 0.44, ay - 0.18, 0.405),
                (sx * 0.44, ay, 0.39),
                (sx * 0.44, ay + 0.18, 0.405),
                (sx * 0.44, ay + 0.38, 0.47),
            ]
            add_tube(f"LeafSpring_{label}_{'L' if sx < 0 else 'R'}", pts, 0.022, mats["dark_metal"], parent, 8)
            add_cyl(f"Shock_{label}_{'L' if sx < 0 else 'R'}", (sx * 0.50, ay + (-0.06 if label == "Front" else 0.06), 0.49), 0.022, 0.022, 0.28, (math.radians(14), 0, 0), mats["dark_metal"], parent, 10)

    # Rear mudflaps with CLASSIC white text
    for sx, side in ((-1, "L"), (1, "R")):
        add_box(f"Rear_Mudflap_{side}", (sx * 0.65, -1.66, 0.29), (0.28, 0.018, 0.34), mat=mats["rubber"], parent=parent, bevel=0.004)
        add_decal_quad(f"Rear_MudflapText_{side}", (sx * 0.65, -1.671, 0.29), 0.26, 0.32, False, mats["tex_mudflap"], parent)

    # Tubular steel side steps under doors (photo #2!)
    for sx, side in ((-1, "L"), (1, "R")):
        step_pts = [
            (sx * 0.72, -0.05, 0.44),
            (sx * 0.85, -0.05, 0.37),
            (sx * 0.85, 0.62, 0.37),
            (sx * 0.72, 0.62, 0.44),
        ]
        add_tube(f"SideStep_{side}", step_pts, 0.020, mats["dark_metal"], parent, 10)
        add_box(f"SideStepPad_{side}", (sx * 0.85, 0.285, 0.382), (0.08, 0.60, 0.014), mat=mats["rubber"], parent=parent, bevel=0.003)

    # Exhaust pipe exiting right rear under bumper
    ex_pts = [(0.34, 0.90, 0.44), (0.42, -0.45, 0.42), (0.48, -1.35, 0.43), (0.56, -1.70, 0.40)]
    add_tube("Exhaust_Pipe", ex_pts, 0.026, mats["exhaust"], parent, 10)


def build_body_tub_and_interior(parent, mats):
    # Main tub floor & engine firewall
    add_box("Tub_Floor", (0.0, -0.48, 0.565), (1.50, 2.38, 0.07), mat=mats["paint"], parent=parent, bevel=0.012)
    add_box("Tub_Firewall", (0.0, 0.72, 0.88), (1.46, 0.09, 0.60), mat=mats["paint"], parent=parent, bevel=0.016)
    add_box("Tub_CowlTop", (0.0, 0.64, 1.155), (1.48, 0.28, 0.075), mat=mats["paint"], parent=parent, bevel=0.022)
    add_box("Cowl_AirVent", (0.0, 0.69, 1.195), (0.28, 0.14, 0.032), mat=mats["dark_metal"], parent=parent, bevel=0.006)

    # Left & Right rear tub side panels (open front doorway sill Z=0.61 -> rear wall Z=1.06)
    for sx, side in ((-1, "L"), (1, "R")):
        # Door sill
        add_box(f"Tub_DoorSill_{side}", (sx * 0.73, 0.28, 0.61), (0.06, 0.80, 0.10), mat=mats["paint"], parent=parent, bevel=0.010)
        # Rear quarter panel (front of arch, top over arch, rear of arch)
        add_box(f"Tub_SideFront_{side}", (sx * 0.73, -0.42, 0.81), (0.06, 0.62, 0.50), mat=mats["paint"], parent=parent, bevel=0.012)
        add_box(f"Tub_SideTop_{side}", (sx * 0.73, -0.96, 0.94), (0.06, 1.46, 0.25), mat=mats["paint"], parent=parent, bevel=0.014)
        add_box(f"Tub_SideRear_{side}", (sx * 0.73, -1.56, 0.81), (0.06, 0.26, 0.50), mat=mats["paint"], parent=parent, bevel=0.012)
        # Black rubber rear wheel-arch flare (matches photo #2!)
        arch_pts = []
        for i in range(11):
            ang = math.pi * (i / 10.0)
            wy = -1.13 + math.cos(ang) * 0.44
            wz = 0.39 + math.sin(ang) * 0.44
            arch_pts.append((sx * 0.785, wy, wz))
        add_tube(f"WheelArch_Rear_{side}", arch_pts, 0.036, mats["rubber"], parent, 10)
        # Inner wheel well box
        add_box(f"WheelWell_Rear_{side}", (sx * 0.56, -1.13, 0.72), (0.28, 0.76, 0.28), mat=mats["dark_metal"], parent=parent, bevel=0.02)
        # Vertical rear corner strip & small red reflector (photo #3!)
        add_box(f"Rear_CornerPillar_{side}", (sx * 0.62, -1.67, 0.81), (0.24, 0.06, 0.50), mat=mats["paint"], parent=parent, bevel=0.012)
        add_box(f"Rear_Reflector_{side}", (sx * 0.62, -1.708, 0.63), (0.095, 0.016, 0.052), mat=mats["taillight_red"], parent=parent, bevel=0.004)

    # Interior: Dashboard, RHD Steering Wheel, Front Bucket Seats, Rear Jump Benches, Shifter
    add_box("Interior_Dash", (0.0, 0.55, 1.03), (1.38, 0.22, 0.22), mat=mats["dark_metal"], parent=parent, bevel=0.018)
    add_cyl("Interior_SteeringCol", (0.37, 0.43, 1.08), 0.024, 0.024, 0.30, (math.radians(58), 0, 0), mats["dark_metal"], parent, 12)
    # Steering wheel rim
    sw_pts = [(0.37 + math.cos(a) * 0.185, 0.31 + math.sin(a) * 0.085, 1.15 + math.sin(a) * 0.165) for a in [i / 20.0 * math.tau for i in range(21)]]
    add_tube("Interior_SteeringWheel", sw_pts, 0.016, mats["rubber"], parent, 8)
    add_cyl("Interior_SteeringHub", (0.37, 0.31, 1.15), 0.045, 0.045, 0.032, (math.radians(62), 0, 0), mats["dark_metal"], parent, 14)

    for sx, side in ((-1, "L"), (1, "R")):
        add_box(f"Seat_FrontBase_{side}", (sx * 0.37, 0.14, 0.72), (0.44, 0.46, 0.12), mat=mats["seat"], parent=parent, bevel=0.025)
        add_box(f"Seat_FrontBack_{side}", (sx * 0.37, -0.05, 1.02), (0.42, 0.11, 0.52), (math.radians(-10), 0, 0), mats["seat"], parent, bevel=0.025)
        add_box(f"Seat_FrontHead_{side}", (sx * 0.37, -0.09, 1.35), (0.22, 0.09, 0.16), (math.radians(-8), 0, 0), mats["seat"], parent, bevel=0.025)
        # Rear troop/police jump benches
        add_box(f"Seat_RearBench_{side}", (sx * 0.50, -1.04, 0.76), (0.36, 1.02, 0.10), mat=mats["seat"], parent=parent, bevel=0.02)
    add_cyl("Interior_GearStick", (0.04, 0.34, 0.78), 0.012, 0.010, 0.42, (math.radians(-14), 0, 0), mats["dark_metal"], parent, 10)
    add_sphere("Interior_GearKnob", (0.04, 0.29, 0.99), 0.028, mats["rubber"], parent, 12)


def build_front_grille_hood_fenders(parent, mats):
    # Classic Mahindra 7-slot vertical slatted grille (Y=+1.70, X=+-0.50, Z=0.60..1.14)
    add_box("Grille_Backing", (0.0, 1.63, 0.86), (0.94, 0.08, 0.52), mat=mats["grille_dark"], parent=parent)
    # Top/bottom horizontal rails + outer vertical pillars
    add_box("Grille_TopBar", (0.0, 1.70, 1.11), (0.98, 0.065, 0.095), mat=mats["paint"], parent=parent, bevel=0.016)
    add_box("Grille_BotBar", (0.0, 1.70, 0.61), (0.98, 0.065, 0.075), mat=mats["paint"], parent=parent, bevel=0.012)
    for sx in (-1, 1):
        add_box(f"Grille_Side_{'L' if sx < 0 else 'R'}", (sx * 0.43, 1.70, 0.87), (0.16, 0.065, 0.52), mat=mats["paint"], parent=parent, bevel=0.016)
    # 6 vertical dividers forming the 7 classic deep slots!
    for i in range(6):
        gx = -0.225 + i * 0.090
        add_box(f"Grille_Slat_{i}", (gx, 1.70, 0.86), (0.032, 0.055, 0.46), mat=mats["paint"], parent=parent, bevel=0.008)
    # Twin chrome horn discs peeking subtly behind the slots (photo #2!)
    for sx in (-1, 1):
        add_cyl(f"Grille_Horn_{'L' if sx < 0 else 'R'}", (sx * 0.135, 1.645, 0.85), 0.062, 0.062, 0.03, (math.radians(90), 0, 0), mats["chrome"], parent, 18)
    # Mahindra badge centered above slots
    add_decal_quad("Grille_MahindraBadge", (0.0, 1.736, 1.10), 0.24, 0.058, True, mats["tex_mahindra"], parent)

    # Detachable rounded-top Mahindra Hood
    hood_slices = [
        (0.71, 0.62, 1.15, 1.21),
        (1.05, 0.58, 1.14, 1.20),
        (1.42, 0.52, 1.13, 1.19),
        (1.70, 0.49, 1.12, 1.175),
    ]
    h_rings = []
    for (y, hw, zb, zt) in hood_slices:
        h_rings.append([
            (-hw, y, zb - 0.05),
            (-hw, y, zb + 0.015),
            (-hw * 0.82, y, zt),
            (0.0, y, zt + 0.016),
            (hw * 0.82, y, zt),
            (hw, y, zb + 0.015),
            (hw, y, zb - 0.05),
        ])
    hood_obj = build_loft("Hood", h_rings, mats["paint"], parent, closed_ends=True, subsurf=1)
    # Hood side T-latches (photo #2!)
    for sx, side in ((-1, "L"), (1, "R")):
        add_box_w(f"Hood_Latch_{side}", (sx * 0.53, 1.28, 1.07), (0.035, 0.045, 0.095), mat=mats["rubber"], parent=hood_obj, bevel=0.006)
        add_box(f"Hood_SidePanel_{side}", (sx * 0.51, 1.20, 0.90), (0.04, 0.98, 0.42), (0, 0, math.radians(sx * -4)), mats["paint"], parent, bevel=0.012)

    # Iconic flat-top angled Mahindra front fenders + black rubber edge flare & front mudflap
    for sx, side in ((-1, "L"), (1, "R")):
        f_pts = [
            (sx * 0.46, 0.72, 0.90), (sx * 0.83, 0.72, 0.90), (sx * 0.83, 1.54, 0.88), (sx * 0.48, 1.66, 0.88),
            (sx * 0.46, 0.72, 0.85), (sx * 0.83, 0.72, 0.85), (sx * 0.83, 1.54, 0.83), (sx * 0.48, 1.66, 0.83),
        ]
        # Top deck & sloped front apron
        add_box(f"Fender_FL" if sx < 0 else "Fender_FR", (sx * 0.65, 1.18, 0.875), (0.37, 0.92, 0.055), mat=mats["paint"], parent=parent, bevel=0.012)
        add_box(f"Fender_Apron_{side}", (sx * 0.65, 1.61, 0.79), (0.36, 0.08, 0.16), (math.radians(-18), 0, 0), mats["paint"], parent, bevel=0.010)
        add_box(f"Fender_Slope_{side}", (sx * 0.65, 0.74, 0.69), (0.36, 0.07, 0.34), (math.radians(16), 0, 0), mats["paint"], parent, bevel=0.010)
        add_box(f"Fender_Flare_{side}", (sx * 0.84, 1.18, 0.845), (0.04, 0.90, 0.065), mat=mats["rubber"], parent=parent, bevel=0.008)
        # Side reflector on fender flare (photo #2!)
        add_box(f"Fender_SideMarker_{side}", (sx * 0.862, 1.24, 0.845), (0.014, 0.095, 0.040), mat=mats["amber_glass"], parent=parent, bevel=0.004)
        # Front rear-edge mudflap
        add_box(f"Front_Mudflap_{side}", (sx * 0.67, 0.70, 0.38), (0.24, 0.018, 0.28), mat=mats["rubber"], parent=parent, bevel=0.004)

    # Recessed twin round headlights + split rectangular amber/clear front indicators
    for sx, side in ((-1, "L"), (1, "R")):
        add_cyl(f"Headlight_Bezel_{side}", (sx * 0.385, 1.715, 0.985), 0.112, 0.112, 0.055, (math.radians(90), 0, 0), mats["dark_metal"], parent, 28, 0.008)
        add_cyl(f"Headlight_{side}", (sx * 0.385, 1.732, 0.985), 0.095, 0.090, 0.032, (math.radians(90), 0, 0), mats["headlight"], parent, 28, 0.005)
        # Rectangular dual indicator (clear inner + amber outer) matching photo #1 & #2!
        ind_obj = add_box(f"Indicator_F{side}", (sx * 0.66, 1.655, 0.805), (0.165, 0.048, 0.072), mat=mats["amber_glass"], parent=parent, bevel=0.008)
        add_box_w(f"Indicator_FClear_{side}", (sx * 0.618, 1.674, 0.805), (0.078, 0.018, 0.060), mat=mats["clear_lamp"], parent=ind_obj, bevel=0.004)


def build_bumpers_and_aux_lights(parent, mats):
    # Rugged front steel bumper beam + iconic white Kerala Police front board ("പോലീസ് | KER 112 | POLICE")
    fb = add_box("Front_Bumper", (0.0, 1.855, 0.505), (1.72, 0.11, 0.155), mat=mats["dark_metal"], parent=parent, bevel=0.014)
    add_box_w("Front_BumperBoard", (0.0, 1.912, 0.508), (1.72, 0.022, 0.165), mat=mats["white_board"], parent=fb, bevel=0.004)
    add_decal_w("Front_BumperDecal", (0.0, 1.926, 0.508), 1.68, 0.16, True, mats["tex_front_bumper"], fb)

    # Low chrome tubular bull-bar arch above front bumper (photo #1!)
    bull_pts = [
        (-0.34, 1.84, 0.57),
        (-0.32, 1.84, 0.69),
        (-0.24, 1.84, 0.72),
        (0.24, 1.84, 0.72),
        (0.32, 1.84, 0.69),
        (0.34, 1.84, 0.57),
    ]
    add_tube_w("Front_BullBar", bull_pts, 0.020, mats["chrome"], fb, 12)

    # Iconic center YELLOW fog lamp + 2 round CHROME auxiliary lamps right in front of grille (photo #1!)
    add_cyl_w("FogLamp_Stalk", (0.0, 1.82, 0.70), 0.014, 0.014, 0.18, mat=mats["chrome"], parent=fb, segs=10)
    add_cyl_w("FogLamp_Housing", (0.0, 1.815, 0.825), 0.082, 0.072, 0.075, (math.radians(90), 0, 0), mats["chrome"], parent=fb, segs=22, bevel_caps=0.006)
    add_cyl_w("FogLamp_Center", (0.0, 1.855, 0.825), 0.070, 0.066, 0.024, (math.radians(90), 0, 0), mats["amber_fog"], parent=fb, segs=22, bevel_caps=0.004)

    for sx, side in ((-1, "L"), (1, "R")):
        add_cyl_w(f"AuxLamp_Housing_{side}", (sx * 0.255, 1.815, 0.70), 0.070, 0.060, 0.064, (math.radians(90), 0, 0), mats["chrome"], parent=fb, segs=20, bevel_caps=0.005)
        add_cyl_w(f"AuxLamp_{side}", (sx * 0.255, 1.850, 0.70), 0.058, 0.054, 0.022, (math.radians(90), 0, 0), mats["clear_lamp"], parent=fb, segs=20, bevel_caps=0.004)

    # Rear rugged steel bumper with center step bracket, yellow STOP plate & KL 11 P 112 plate (photo #3!)
    rb = add_box("Rear_Bumper", (0.0, -1.735, 0.49), (1.66, 0.11, 0.135), mat=mats["dark_metal"], parent=parent, bevel=0.012)
    # Center step cutout bracket
    add_box_w("Rear_StepPlate", (0.0, -1.795, 0.415), (0.34, 0.11, 0.025), mat=mats["dark_metal"], parent=rb, bevel=0.005)
    add_box_w("Rear_StepArmL", (-0.15, -1.77, 0.455), (0.026, 0.08, 0.08), mat=mats["dark_metal"], parent=rb)
    add_box_w("Rear_StepArmR", (0.15, -1.77, 0.455), (0.026, 0.08, 0.08), mat=mats["dark_metal"], parent=rb)
    # Yellow STOP plate (left) & White KL 11 P 112 plate (right)
    add_box_w("Rear_StopPlate", (-0.54, -1.795, 0.495), (0.24, 0.018, 0.12), mat=mats["white_board"], parent=rb, bevel=0.003)
    add_decal_w("Rear_StopDecal", (-0.54, -1.807, 0.495), 0.23, 0.115, False, mats["tex_stop"], rb)
    add_box_w("Rear_NumberPlate", (0.52, -1.795, 0.455), (0.36, 0.018, 0.20), mat=mats["white_board"], parent=rb, bevel=0.004)
    add_decal_w("Rear_PlateDecal", (0.52, -1.807, 0.455), 0.35, 0.19, False, mats["tex_rear_plate"], rb)


def build_windshield_mirrors_and_decals(parent, mats):
    rake = math.radians(15.0)  # positive X rotation tilts +Z backward (-Y) toward cabin!
    # Solid windshield frame surround (bottom apron + top header + left/right pillars)
    ws_pivot = bpy.data.objects.new("Windshield_Frame", None)
    link_obj(ws_pivot, parent)
    ws_pivot.location = Vector((0.0, 0.69, 1.18))
    ws_pivot.rotation_euler = (rake, 0.0, 0.0)

    add_box("WS_Bottom", (0.0, 0.0, 0.095), (1.44, 0.065, 0.19), mat=mats["paint"], parent=ws_pivot, bevel=0.012)
    add_box("WS_Top", (0.0, 0.0, 0.56), (1.44, 0.065, 0.075), mat=mats["paint"], parent=ws_pivot, bevel=0.012)
    add_box("WS_PillarL", (-0.68, 0.0, 0.33), (0.085, 0.065, 0.48), mat=mats["paint"], parent=ws_pivot, bevel=0.010)
    add_box("WS_PillarR", (0.68, 0.0, 0.33), (0.085, 0.065, 0.48), mat=mats["paint"], parent=ws_pivot, bevel=0.010)
    add_box("WS_RubberGasket", (0.0, 0.008, 0.365), (1.28, 0.056, 0.365), mat=mats["rubber"], parent=ws_pivot, bevel=0.008)

    # Breakable flat glass pane
    add_box("Windshield_Glass", (0.0, 0.012, 0.365), (1.23, 0.014, 0.32), mat=mats["glass"], parent=ws_pivot, bevel=0.002)

    # Authentic white/red windshield decals from photo #1!
    add_decal_quad("Decal_WS_TopPolice", (0.0, 0.044, 0.495), 0.34, 0.072, True, mats["tex_police_top"], ws_pivot)
    add_decal_quad("Decal_WS_LowerML", (0.42, 0.044, 0.125), 0.32, 0.072, True, mats["tex_police_ml"], ws_pivot)
    add_decal_quad("Decal_WS_LowerEN", (-0.42, 0.044, 0.125), 0.32, 0.072, True, mats["tex_police_top"], ws_pivot)

    # Dual windshield wiper arms & blades
    for wx in (-0.28, 0.24):
        add_cyl(f"WiperPivot_{wx:.2f}", (wx, 0.042, 0.185), 0.014, 0.014, 0.03, (math.radians(90), 0, 0), mats["dark_metal"], ws_pivot, 10)
        add_box(f"WiperArm_{wx:.2f}", (wx - 0.10, 0.042, 0.28), (0.012, 0.012, 0.22), (0, math.radians(-38), 0), mats["dark_metal"], ws_pivot)
        add_box(f"WiperBlade_{wx:.2f}", (wx - 0.16, 0.044, 0.33), (0.014, 0.016, 0.34), (0, math.radians(-42), 0), mats["rubber"], ws_pivot)

    # Classic rectangular side mirrors on bent steel arms (photo #1 & #2!)
    for sx, side in ((-1, "L"), (1, "R")):
        arm_pts = [(sx * 0.72, 0.02, 0.18), (sx * 0.87, 0.02, 0.18), (sx * 0.87, 0.02, 0.34)]
        add_tube(f"Mirror_Arm_{side}", arm_pts, 0.012, mats["dark_metal"], ws_pivot, 8)
        m_obj = add_box(f"Mirror_{side}", (sx * 0.88, 0.02, 0.34), (0.145, 0.068, 0.215), mat=mats["dark_metal"], parent=ws_pivot, bevel=0.014)
        add_box(f"Mirror_Glass_{side}", (0.0, -0.036, 0.0), (0.125, 0.010, 0.195), mat=mats["chrome"], parent=m_obj)


def build_soft_top_and_police_beacons(parent, mats):
    # Matte charcoal canvas soft-top canopy draped squarely over windshield header, side curtains & rear flap!
    roof_slices = [
        (0.62, 0.74, 1.72, 1.85),   # front brow seated flush on tilted windshield header
        (0.42, 0.78, 1.69, 1.92),
        (-0.35, 0.78, 1.69, 1.935),
        (-1.15, 0.78, 1.69, 1.935),
        (-1.72, 0.77, 1.69, 1.915),  # rear overhang flush over back flap!
    ]
    r_rings = []
    for (y, hw, zb, zt) in roof_slices:
        r_rings.append([
            (-hw, y, zb),
            (-hw, y, zt - 0.045),
            (-hw * 0.88, y, zt),
            (-hw * 0.42, y, zt + 0.024),
            (0.0, y, zt + 0.032),
            (hw * 0.42, y, zt + 0.024),
            (hw * 0.88, y, zt),
            (hw, y, zt - 0.045),
            (hw, y, zb),
        ])
    build_loft("SoftTop_Canopy", r_rings, mats["canvas"], parent, closed_ends=True, subsurf=0)

    # Rear corner canvas side curtains & rolled-up open door curtains (matches photo #2 & #3!)
    for sx, side in ((-1, "L"), (1, "R")):
        add_box(f"SoftTop_RearSide_{side}", (sx * 0.752, -1.03, 1.385), (0.046, 1.36, 0.67), mat=mats["canvas"], parent=parent, bevel=0.012)
        add_box(f"SoftTop_SideWindow_{side}", (sx * 0.768, -1.24, 1.44), (0.020, 0.44, 0.30), mat=mats["vinyl_window"], parent=parent, bevel=0.005)
        # Rolled-up canvas door curtains strapped neatly along tilted A-pillar & vertical B-pillar!
        add_cyl(f"SoftTop_RolledCurtainF_{side}", (sx * 0.735, 0.61, 1.44), 0.042, 0.040, 0.56, (math.radians(15), 0, 0), mats["canvas"], parent, 12)
        add_cyl(f"SoftTop_RolledCurtainB_{side}", (sx * 0.745, -0.34, 1.38), 0.048, 0.044, 0.68, (0, 0, 0), mats["canvas"], parent, 12)
        add_cyl(f"RollCage_Pillar_{side}", (sx * 0.70, -0.40, 1.38), 0.018, 0.018, 0.70, mat=mats["dark_metal"], parent=parent, segs=10)

    # Rear canvas back flap (tucked cleanly under roof overhang, notched around spare tire, matches photo #3!)
    add_box("SoftTop_RearFlapTop", (0.0, -1.690, 1.39), (1.50, 0.044, 0.68), mat=mats["canvas"], parent=parent, bevel=0.010)
    add_box("SoftTop_RearFlapLeft", (-0.56, -1.690, 1.00), (0.36, 0.040, 0.24), mat=mats["canvas"], parent=parent, bevel=0.008)
    add_box("SoftTop_RearFlapRight", (0.56, -1.690, 1.00), (0.36, 0.040, 0.24), mat=mats["canvas"], parent=parent, bevel=0.008)
    add_box("RearCanvas_WindowHem", (0.0, -1.711, 1.45), (0.86, 0.016, 0.48), mat=mats["hem_tan"], parent=parent, bevel=0.005)
    add_box("RearCanvas_Window", (0.0, -1.719, 1.45), (0.78, 0.012, 0.41), mat=mats["vinyl_window"], parent=parent, bevel=0.003)

    # Police roof beacons (PolicePatrolAI automatically finds Visuals/BeaconRed & Visuals/BeaconBlue!)
    add_cyl("BeaconBlue_Base", (0.0, 0.40, 1.945), 0.072, 0.072, 0.045, mat=mats["dark_metal"], parent=parent, segs=20)
    add_cyl("BeaconBlue", (0.0, 0.40, 2.015), 0.062, 0.052, 0.115, mat=mats["beacon_blue"], parent=parent, segs=20, bevel_caps=0.025)
    add_cyl("BeaconRed_Base", (0.0, 0.22, 1.940), 0.060, 0.060, 0.036, mat=mats["dark_metal"], parent=parent, segs=18)
    add_cyl("BeaconRed", (0.0, 0.22, 2.00), 0.050, 0.042, 0.095, mat=mats["beacon_red"], parent=parent, segs=18, bevel_caps=0.020)

    # Twin iconic round YELLOW front roof warning lamps (photo #1!)
    for sx, side in ((-1, "L"), (1, "R")):
        add_cyl(f"RoofLamp_Housing_{side}", (sx * 0.49, 0.49, 1.935), 0.056, 0.048, 0.062, (math.radians(90), 0, 0), mats["dark_metal"], parent=parent, segs=18, bevel_caps=0.005)
        add_cyl(f"RoofLamp_{side}", (sx * 0.49, 0.525, 1.935), 0.048, 0.044, 0.020, (math.radians(90), 0, 0), mats["amber_fog"], parent=parent, segs=18, bevel_caps=0.004)


def build_tailgate_and_rear_lights(parent, mats):
    # Swing-out rear tailgate with right hinges, left black latch handle & CL 550 MDI badge (photo #3!)
    tg = add_box("Rear_Tailgate", (0.0, -1.685, 0.81), (0.94, 0.065, 0.47), mat=mats["paint"], parent=parent, bevel=0.012)
    add_box_w("Tailgate_Latch", (-0.40, -1.725, 0.90), (0.11, 0.028, 0.032), mat=mats["rubber"], parent=tg, bevel=0.006)
    for hz in (0.69, 0.91):
        add_box_w(f"Tailgate_Hinge_{hz:.2f}", (0.45, -1.722, hz), (0.09, 0.032, 0.055), mat=mats["paint"], parent=tg, bevel=0.006)
    add_decal_w("Tailgate_CL550Badge", (-0.36, -1.722, 0.645), 0.20, 0.036, False, mats["tex_cl550"], tg)

    # Full-size rear-mounted spare tire & black steel dish rim (photo #3!)
    add_tire_and_rim("SpareWheel", "SpareTire", "SpareRim", to_local(0.0, -1.805, 0.92, tg), (0, 0, math.radians(90)), mats, tg, is_black_rim=True)

    # Classic vertical 3-segment taillights (amber top, red middle, clear bottom!)
    for sx, side in ((-1, "L"), (1, "R")):
        tl_root = add_box(f"Taillight_{side}", (sx * 0.64, -1.718, 0.82), (0.115, 0.048, 0.215), mat=mats["taillight_red"], parent=parent, bevel=0.008)
        add_box_w(f"Taillight_Amber_{side}", (sx * 0.64, -1.738, 0.895), (0.105, 0.016, 0.062), mat=mats["amber_glass"], parent=tl_root, bevel=0.004)
        add_box_w(f"Taillight_Clear_{side}", (sx * 0.64, -1.738, 0.745), (0.105, 0.016, 0.056), mat=mats["clear_lamp"], parent=tl_root, bevel=0.004)


def add_tire_and_rim(root_name, tire_name, rim_name, loc, rot, mats, parent, is_black_rim=False):
    w_root = bpy.data.objects.new(root_name, None)
    link_obj(w_root, parent)
    w_root.location = Vector(loc)
    w_root.rotation_euler = rot

    # 6.00-16 tall off-road jeep tire: outer radius = 0.365 m, width = 0.19 m
    bm = bmesh.new()
    major, minor = 32, 14
    r_mid, r_rad, r_half_w = 0.285, 0.080, 0.095
    rings = []
    for i in range(major):
        th = (i / major) * math.tau
        cy, cz = math.cos(th), math.sin(th)
        ring = []
        for j in range(minor):
            ph = (j / minor) * math.tau
            rad = r_mid + math.cos(ph) * r_rad
            # Flatten outer tread slightly for rugged off-road block look
            if math.cos(ph) > 0.55:
                rad = min(rad, 0.365)
            x = math.sin(ph) * r_half_w
            ring.append(bm.verts.new(Vector((x, cy * rad, cz * rad))))
        rings.append(ring)
    for i in range(major):
        ni = (i + 1) % major
        for j in range(minor):
            nj = (j + 1) % minor
            bm.faces.new((rings[i][j], rings[ni][j], rings[ni][nj], rings[i][nj]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    create_mesh_obj(tire_name, bm, mats["tire"], w_root, split_angle=52.0)

    # Steel 5-lug dish rim
    rim_mat = mats["dark_metal"] if is_black_rim else mats["rim_silver"]
    bm_r = bmesh.new()
    segs = 24
    prof = [(0.082, 0.220), (0.086, 0.205), (0.055, 0.185), (0.048, 0.130), (0.072, 0.112), (0.075, 0.040), (0.075, 0.0)]
    full = list(reversed([(-px, pr) for px, pr in prof[1:]])) + prof
    r_rings = [[bm_r.verts.new(Vector((px, math.cos(s / segs * math.tau) * pr, math.sin(s / segs * math.tau) * pr))) for s in range(segs)] for px, pr in full]
    for ri in range(len(r_rings) - 1):
        for s in range(segs):
            ns = (s + 1) % segs
            bm_r.faces.new((r_rings[ri][s], r_rings[ri][ns], r_rings[ri + 1][ns], r_rings[ri + 1][s]))
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)
    rim_obj = create_mesh_obj(rim_name, bm_r, rim_mat, w_root, split_angle=45.0)
    add_cyl(f"{rim_name}_Hub", (0.0, 0.0, 0.0), 0.055, 0.055, 0.175, (0, math.radians(90), 0), mats["dark_metal"], rim_obj, 16)
    for b in range(5):
        ang = (b / 5.0) * math.tau
        add_cyl(f"{rim_name}_Lug_{b}", (0.0, math.cos(ang) * 0.088, math.sin(ang) * 0.088), 0.012, 0.012, 0.175, (0, math.radians(90), 0), mats["chrome"], rim_obj, 6)


def build_four_wheels(parent, mats):
    specs = [
        ("Wheel_FL", "Tire_FL", "Rim_FL", (-0.67, 1.18, 0.365)),
        ("Wheel_FR", "Tire_FR", "Rim_FR", (0.67, 1.18, 0.365)),
        ("Wheel_RL", "Tire_RL", "Rim_RL", (-0.67, -1.13, 0.365)),
        ("Wheel_RR", "Tire_RR", "Rim_RR", (0.67, -1.13, 0.365)),
    ]
    for wr, tr, rm, loc in specs:
        add_tire_and_rim(wr, tr, rm, loc, (0, 0, 0), mats, parent, is_black_rim=False)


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
        path_mode="COPY",
        embed_textures=True,
    )


def main():
    clear_scene()
    setup_units()

    mats = {
        "paint": make_mat("Mat_PoliceJeep_NavyBlue", (0.025, 0.058, 0.155, 1.0), metallic=0.16, roughness=0.26, coat=0.80),
        "canvas": make_mat("Mat_PoliceJeep_Canvas", (0.095, 0.102, 0.108, 1.0), metallic=0.0, roughness=0.88),
        "hem_tan": make_mat("Mat_PoliceJeep_HemTan", (0.62, 0.56, 0.44, 1.0), metallic=0.0, roughness=0.85),
        "dark_metal": make_mat("Mat_PoliceJeep_DarkSteel", (0.065, 0.068, 0.075, 1.0), metallic=0.55, roughness=0.46),
        "grille_dark": make_mat("Mat_PoliceJeep_Radiator", (0.025, 0.026, 0.028, 1.0), metallic=0.25, roughness=0.75),
        "chrome": make_mat("Mat_PoliceJeep_Chrome", (0.88, 0.89, 0.92, 1.0), metallic=0.95, roughness=0.12),
        "rim_silver": make_mat("Mat_PoliceJeep_RimSilver", (0.76, 0.78, 0.80, 1.0), metallic=0.62, roughness=0.30),
        "tire": make_mat("Mat_PoliceJeep_Tire", (0.048, 0.048, 0.052, 1.0), metallic=0.0, roughness=0.86),
        "rubber": make_mat("Mat_PoliceJeep_Rubber", (0.070, 0.072, 0.076, 1.0), metallic=0.0, roughness=0.78),
        "seat": make_mat("Mat_PoliceJeep_SeatVinyl", (0.085, 0.105, 0.088, 1.0), metallic=0.0, roughness=0.58),
        "exhaust": make_mat("Mat_PoliceJeep_Exhaust", (0.14, 0.13, 0.12, 1.0), metallic=0.45, roughness=0.62),
        "white_board": make_mat("Mat_PoliceJeep_WhiteBoard", (0.93, 0.92, 0.88, 1.0), metallic=0.0, roughness=0.40),
        "glass": make_mat("Mat_PoliceJeep_Glass", (0.16, 0.24, 0.28, 1.0), metallic=0.12, roughness=0.06, alpha=0.42),
        "vinyl_window": make_mat("Mat_PoliceJeep_VinylWindow", (0.52, 0.56, 0.58, 1.0), metallic=0.05, roughness=0.22, alpha=0.48),
        "headlight": make_mat("Mat_PoliceJeep_Headlight", (1.0, 0.96, 0.84, 1.0), metallic=0.05, roughness=0.08, emission=(1.0, 0.95, 0.80, 1.0), emission_strength=0.75),
        "clear_lamp": make_mat("Mat_PoliceJeep_ClearLamp", (0.94, 0.96, 0.98, 1.0), metallic=0.10, roughness=0.12, emission=(0.95, 0.95, 0.88, 1.0), emission_strength=0.25),
        "amber_fog": make_mat("Mat_PoliceJeep_AmberFog", (1.0, 0.68, 0.04, 1.0), metallic=0.05, roughness=0.14, emission=(1.0, 0.66, 0.05, 1.0), emission_strength=0.65),
        "amber_glass": make_mat("Mat_PoliceJeep_AmberGlass", (0.95, 0.42, 0.04, 1.0), metallic=0.0, roughness=0.16, emission=(0.95, 0.42, 0.04, 1.0), emission_strength=0.20),
        "taillight_red": make_mat("Mat_PoliceJeep_Taillight", (0.82, 0.05, 0.05, 1.0), metallic=0.05, roughness=0.14, emission=(0.88, 0.05, 0.05, 1.0), emission_strength=0.45),
        "beacon_blue": make_mat("Mat_PoliceJeep_BeaconBlue", (0.08, 0.35, 1.0, 1.0), metallic=0.05, roughness=0.12, emission=(0.10, 0.42, 1.0, 1.0), emission_strength=1.2),
        "beacon_red": make_mat("Mat_PoliceJeep_BeaconRed", (0.95, 0.08, 0.08, 1.0), metallic=0.05, roughness=0.12, emission=(1.0, 0.08, 0.08, 1.0), emission_strength=1.2),
        "tex_front_bumper": make_textured_mat("Mat_Decal_FrontBumper", "police_front_bumper.png"),
        "tex_police_top": make_textured_mat("Mat_Decal_PoliceTop", "police_windshield_top.png"),
        "tex_police_ml": make_textured_mat("Mat_Decal_PoliceML", "police_decal_ml.png"),
        "tex_rear_plate": make_textured_mat("Mat_Decal_RearPlate", "police_rear_plate.png"),
        "tex_stop": make_textured_mat("Mat_Decal_Stop", "police_stop_plate.png"),
        "tex_mudflap": make_textured_mat("Mat_Decal_Mudflap", "police_mudflap.png", roughness=0.80, metallic=0.0),
        "tex_mahindra": make_textured_mat("Mat_Decal_Mahindra", "mahindra_badge.png", roughness=0.25, metallic=0.45),
        "tex_cl550": make_textured_mat("Mat_Decal_CL550", "cl550_badge.png", roughness=0.30, metallic=0.35),
    }

    root = bpy.data.objects.new("PoliceJeep_Visuals", None)
    link_obj(root)

    build_chassis_and_axles(root, mats)
    build_body_tub_and_interior(root, mats)
    build_front_grille_hood_fenders(root, mats)
    build_bumpers_and_aux_lights(root, mats)
    build_windshield_mirrors_and_decals(root, mats)
    build_soft_top_and_police_beacons(root, mats)
    build_tailgate_and_rear_lights(root, mats)
    build_four_wheels(root, mats)

    # Studio lighting for preview renders
    k_data = bpy.data.lights.new("KeyLight", "AREA")
    k_data.energy = 800.0
    k_data.size = 4.0
    k_obj = bpy.data.objects.new("KeyLight", k_data)
    link_obj(k_obj)
    k_obj.location = Vector((4.2, 5.2, 4.8))
    k_obj.rotation_euler = (Vector((0, 0, 0.9)) - k_obj.location).to_track_quat("-Z", "Y").to_euler()

    f_data = bpy.data.lights.new("FillLight", "AREA")
    f_data.energy = 450.0
    f_data.size = 5.0
    f_obj = bpy.data.objects.new("FillLight", f_data)
    link_obj(f_obj)
    f_obj.location = Vector((-4.5, -4.0, 3.6))
    f_obj.rotation_euler = (Vector((0, 0, 0.9)) - f_obj.location).to_track_quat("-Z", "Y").to_euler()

    # World soft sky light so navy blue shows crisply
    if bpy.context.scene.world is None:
        bpy.context.scene.world = bpy.data.worlds.new("StudioWorld")
    bpy.context.scene.world.use_nodes = True
    bg = bpy.context.scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.48, 0.52, 0.58, 1.0)
        bg.inputs[1].default_value = 0.75

    export_fbx(root)
    return len(bpy.data.objects)


if __name__ == "__main__":
    n = main()
    print(f"[KeralaPoliceJeep] Built {n} objects -> {FBX_OUT}")
