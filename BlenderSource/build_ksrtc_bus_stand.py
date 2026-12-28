"""
Kozhikode KSRTC Bus Terminal Complex (KTDFC Twin Towers, Mavoor Road)
====================================================================
Recreated directly from the 5 user reference photos:
  - Twin 10-story square KTDFC towers (white protruding spandrel bands + royal-blue window bands)
  - White ribbed 4-sided pyramid roofs, rectangular skylights, hip ridge ribs & square peak cupolas
  - Vertical blue-tinted glass stairwell/elevator shafts climbing both outer tower sides
  - Signature curved white concrete barrel-arch bridge connecting the two towers above the podium
  - Spacious ground-level drive-through bus terminal concourse (5.6 m clear ceiling for KSRTC buses)
    with 2 rows of iconic MAGENTA fluted columns with flared circular capitals & white ceiling beams
  - Street-level Mavoor Rd grand entrance staircase (dark granite + steel rails), central & flanking
    white pitched-gable canopies sheltering shops, ticket counters, and waiting benches
  - Elevated concrete podium deck with twin sweeping vehicular side ramps, magenta rectangular
    stair towers, and golden-yellow rounded semicircular cylinder towers
  - Crisp Malayalam + English KSRTC / KTDFC signboards, front apron curb & planters.

Coordinates: -Y = Front (facing Mavoor Rd), +Y = Rear, +Z = Up, 1 unit = 1 meter, ground Z = 0.0.
Export: bake_space_transform=False, axis_forward="-Z", axis_up="Y", embedded textures.
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector

PROJECT_ROOT = r"D:\UnityHub\Projects\KozhikodeOpenworld"
TEX_DIR = os.path.join(PROJECT_ROOT, "Assets", "Art", "Buildings", "KSRTCBusStand", "Textures")
BLEND_OUT = os.path.join(PROJECT_ROOT, "BlenderSource", "Kozhikode_KSRTC_Bus_Stand.blend")
FBX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Art", "Buildings", "KSRTCBusStand", "Kozhikode_KSRTC_Bus_Stand.fbx")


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
    bpy.context.scene.unit_settings.system = "METRIC"
    bpy.context.scene.unit_settings.scale_length = 1.0


def make_mat(name, rgba, metallic=0.0, roughness=0.55, coat=0.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = coat
        if len(rgba) > 3 and rgba[3] < 0.99 and "Alpha" in bsdf.inputs:
            bsdf.inputs["Alpha"].default_value = rgba[3]
            if "Transmission Weight" in bsdf.inputs:
                bsdf.inputs["Transmission Weight"].default_value = 0.65
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emission
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_textured_mat(name, png_name, roughness=0.40, metallic=0.05, emission_strength=0.0):
    mat = make_mat(name, (1, 1, 1, 1), metallic=metallic, roughness=roughness)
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
    if emission_strength > 0.0 and "Emission Color" in bsdf.inputs:
        nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Emission Color"])
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def link_obj(obj, parent=None):
    if obj.name not in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def make_mesh(name, bm, mat=None, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), smooth=False):
    for f in bm.faces:
        f.smooth = smooth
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
    if smooth:
        mod = obj.modifiers.new("EdgeSplit", "EDGE_SPLIT")
        mod.split_angle = math.radians(48.0)
        mod.use_edge_angle = True
    return obj


def add_box(name, loc, size, rot=(0, 0, 0), mat=None, parent=None, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, loc, rot, smooth=False)


def add_cyl(name, loc, r1, r2, depth, rot=(0, 0, 0), mat=None, parent=None, segs=24):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, loc, rot, smooth=True)


def add_sign_quad(name, loc, w, h, facing_minus_y, mat, parent, rot_x=0.0, rot_z=0.0):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    hw, hh = w * 0.5, h * 0.5
    if facing_minus_y:
        vs = [bm.verts.new((-hw, 0, -hh)), bm.verts.new((hw, 0, -hh)), bm.verts.new((hw, 0, hh)), bm.verts.new((-hw, 0, hh))]
    else:
        vs = [bm.verts.new((hw, 0, -hh)), bm.verts.new((-hw, 0, -hh)), bm.verts.new((-hw, 0, hh)), bm.verts.new((hw, 0, hh))]
    f = bm.faces.new(vs)
    for loop, coord in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop[uv].uv = coord
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, loc, (rot_x, 0, rot_z), smooth=False)


def add_waiting_bench(name, x, y, z_floor, face_plus_y, mats, parent):
    """3-seater stainless-steel terminal waiting bench (matches Kerala KSRTC platforms)."""
    sgn = 1.0 if face_plus_y else -1.0
    # Seat pan & backrest
    add_box(f"{name}_Seat", (x, y, z_floor + 0.44), (2.15, 0.52, 0.06), mat=mats["chrome"], parent=parent)
    add_box(f"{name}_Back", (x, y - sgn * 0.24, z_floor + 0.74), (2.15, 0.06, 0.44), (sgn * math.radians(-10), 0, 0), mats["chrome"], parent)
    # Center support bar & 2 dark steel pedestal legs
    add_box(f"{name}_Rail", (x, y, z_floor + 0.34), (1.95, 0.12, 0.08), mat=mats["dark_grey"], parent=parent)
    for lx in (-0.82, 0.82):
        add_box(f"{name}_Leg_{lx:.2f}", (x + lx, y, z_floor + 0.20), (0.08, 0.46, 0.40), mat=mats["dark_grey"], parent=parent)
    # Armrests
    for ax in (-1.04, 0.0, 1.04):
        add_box(f"{name}_Arm_{ax:.2f}", (x + ax, y + sgn * 0.02, z_floor + 0.59), (0.05, 0.44, 0.05), mat=mats["dark_grey"], parent=parent)


def add_waste_bin(name, x, y, z_floor, mat_body, mats, parent):
    add_cyl(f"{name}_Body", (x, y, z_floor + 0.42), 0.24, 0.28, 0.84, mat=mat_body, parent=parent, segs=14)
    add_cyl(f"{name}_Rim", (x, y, z_floor + 0.86), 0.29, 0.27, 0.08, mat=mats["dark_grey"], parent=parent, segs=14)


def add_half_cyl_front(name, cx, cy, z_center, r, height, y_back_clip, mat, parent, segs=24):
    """Exterior cylindrical shaft whose rear is cleanly flattened at y_back_clip so it never pokes inside."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=height)
    for v in bm.verts:
        world_y = cy + v.co.y
        if world_y > y_back_clip:
            v.co.y = y_back_clip - cy
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, (cx, cy, z_center), (0, 0, 0), smooth=True)


def add_interior_plant(name, x, y, z_floor, mats, parent):
    add_cyl(f"{name}_Pot", (x, y, z_floor + 0.28), 0.24, 0.31, 0.56, mat=mats["white_band"], parent=parent, segs=14)
    add_cyl(f"{name}_Soil", (x, y, z_floor + 0.55), 0.28, 0.28, 0.04, mat=mats["dark_earth"], parent=parent, segs=12)
    add_cyl(f"{name}_Stem", (x, y, z_floor + 0.88), 0.045, 0.03, 0.68, mat=mats["dark_earth"], parent=parent, segs=8)
    for ang_deg in range(0, 360, 60):
        ang = math.radians(ang_deg)
        fx = x + math.cos(ang) * 0.26
        fy = y + math.sin(ang) * 0.26
        add_box(f"{name}_Frond_{ang_deg}", (fx, fy, z_floor + 1.24), (0.58, 0.16, 0.05), (0, math.radians(-28), ang), mats["foliage_green"], parent)


def add_tea_bakery_stall(name, cx, back_y, z_floor, mats, parent):
    """Compact Malabar Chaya & Bakery kiosk tucked along the interior boarding platform facing +Y."""
    # Rear/side tiled booth walls
    add_box(f"{name}_BackWall", (cx, back_y + 0.12, z_floor + 1.55), (5.2, 0.24, 3.1), mat=mats["cream_tile"], parent=parent)
    for sx in (-2.50, 2.50):
        add_box(f"{name}_SideWall_{sx:.1f}", (cx + sx, back_y + 0.90, z_floor + 1.55), (0.20, 1.80, 3.1), mat=mats["stall_maroon"], parent=parent)
    # Top canopy & fascia signboard
    add_box(f"{name}_Header", (cx, back_y + 1.10, z_floor + 2.86), (5.24, 1.90, 0.68), mat=mats["stall_maroon"], parent=parent)
    add_sign_quad(f"{name}_SignDecal", (cx, back_y + 2.07, z_floor + 2.86), 4.70, 1.10, False, mats["tex_stall_sign"], parent)
    # Front tiled serving counter & stainless top
    add_box(f"{name}_CounterBase", (cx, back_y + 1.55, z_floor + 0.50), (4.80, 0.62, 1.00), mat=mats["cream_tile"], parent=parent)
    add_box(f"{name}_CounterStripe", (cx, back_y + 1.87, z_floor + 0.52), (4.82, 0.04, 0.20), mat=mats["stall_maroon"], parent=parent)
    add_box(f"{name}_CounterTop", (cx, back_y + 1.55, z_floor + 1.03), (4.92, 0.72, 0.06), mat=mats["chrome"], parent=parent)
    # Glass snack display case with glowing warm interior shelf (classic Kerala bakery!)
    add_box(f"{name}_CaseFrame", (cx - 1.05, back_y + 1.55, z_floor + 1.38), (1.75, 0.50, 0.64), mat=mats["chrome"], parent=parent)
    add_box(f"{name}_StallGlass", (cx - 1.05, back_y + 1.56, z_floor + 1.38), (1.66, 0.52, 0.56), mat=mats["display_glass"], parent=parent)
    add_box(f"{name}_SnackShelf", (cx - 1.05, back_y + 1.55, z_floor + 1.24), (1.58, 0.42, 0.06), mat=mats["tray_gold"], parent=parent)
    add_box(f"{name}_SnackGlow", (cx - 1.05, back_y + 1.55, z_floor + 1.63), (1.50, 0.14, 0.04), mat=mats["warm_light"], parent=parent)
    # Tea samovar / brass urn on right counter side + back shelf
    add_cyl(f"{name}_TeaUrn", (cx + 1.20, back_y + 1.50, z_floor + 1.36), 0.20, 0.18, 0.58, mat=mats["tray_gold"], parent=parent, segs=16)
    add_box(f"{name}_BackShelf", (cx, back_y + 0.40, z_floor + 1.45), (4.50, 0.42, 0.06), mat=mats["chrome"], parent=parent)
    add_box(f"{name}_StallGlow", (cx, back_y + 1.15, z_floor + 2.48), (3.80, 0.18, 0.06), mat=mats["warm_light"], parent=parent)
    # Two small stainless stools outside stall
    for stx in (cx - 1.4, cx + 1.4):
        add_cyl(f"{name}_StoolTop_{stx:.1f}", (stx, back_y + 2.35, z_floor + 0.52), 0.19, 0.19, 0.05, mat=mats["chrome"], parent=parent, segs=12)
        add_cyl(f"{name}_StoolLeg_{stx:.1f}", (stx, back_y + 2.35, z_floor + 0.25), 0.04, 0.04, 0.50, mat=mats["dark_grey"], parent=parent, segs=8)


def add_pitched_canopy(name, cx, cy, z_eave, width, depth, ridge_h, mat_roof, mat_trim, parent):
    """Crisp triangular white pitched-gable entrance canopy facing -Y (matches photo #2 & #5!)."""
    hw = width * 0.5
    hd = depth * 0.5
    t = 0.22
    bm = bmesh.new()
    # Left slope slab
    for sx in (-1, 1):
        v0 = bm.verts.new((cx, cy - hd, z_eave + ridge_h))
        v1 = bm.verts.new((cx, cy + hd, z_eave + ridge_h))
        v2 = bm.verts.new((cx + sx * hw, cy + hd, z_eave))
        v3 = bm.verts.new((cx + sx * hw, cy - hd, z_eave))
        v4 = bm.verts.new((cx, cy - hd, z_eave + ridge_h + t))
        v5 = bm.verts.new((cx, cy + hd, z_eave + ridge_h + t))
        v6 = bm.verts.new((cx + sx * hw, cy + hd, z_eave + t))
        v7 = bm.verts.new((cx + sx * hw, cy - hd, z_eave + t))
        if sx < 0:
            bm.faces.new((v0, v1, v2, v3))
            bm.faces.new((v7, v6, v5, v4))
            bm.faces.new((v0, v3, v7, v4))
            bm.faces.new((v2, v1, v5, v6))
            bm.faces.new((v3, v2, v6, v7))
        else:
            bm.faces.new((v3, v2, v1, v0))
            bm.faces.new((v4, v5, v6, v7))
            bm.faces.new((v4, v7, v3, v0))
            bm.faces.new((v6, v5, v1, v2))
            bm.faces.new((v7, v6, v2, v3))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    make_mesh(name, bm, mat_roof, parent, smooth=False)
    # Recessed dark steel gable fascia triangle + support posts
    bm_g = bmesh.new()
    gv = [
        bm_g.verts.new((cx - hw + 0.35, cy - hd + 0.15, z_eave)),
        bm_g.verts.new((cx + hw - 0.35, cy - hd + 0.15, z_eave)),
        bm_g.verts.new((cx, cy - hd + 0.15, z_eave + ridge_h - 0.08)),
    ]
    bm_g.faces.new(gv)
    bmesh.ops.recalc_face_normals(bm_g, faces=bm_g.faces)
    make_mesh(f"{name}_GableTrim", bm_g, mat_trim, parent, smooth=False)


def build_ground_terminal_and_magenta_columns(parent, mats):
    """Spacious drive-through bus terminal concourse (Z=0..6.2m, clear 5.6m height for KSRTC buses!)."""
    # Main ground apron / terminal slab (Z = -0.10..0.0)
    add_box("Ground_TerminalSlab", (0.0, 0.0, -0.10), (108.0, 66.0, 0.20), mat=mats["asphalt_deck"], parent=parent)
    # Bright concrete inner bus drive-through floor (Z = 0.01)
    add_box("Ground_BusBayFloor", (0.0, 4.0, 0.01), (88.0, 34.0, 0.04), mat=mats["concrete_light"], parent=parent)
    # Wide front interior passenger boarding platform (Y = -14.6..-10.2, Z = 0.0..0.24)
    add_box("Ground_BoardingCurb", (0.0, -12.4, 0.12), (82.0, 4.4, 0.24), mat=mats["concrete_weathered"], parent=parent)
    # Tactile yellow safety edge stripe along front boarding platform curb
    add_box("Platform_SafetyLineF_L", (-23.0, -10.35, 0.245), (35.0, 0.26, 0.015), mat=mats["yellow_paint"], parent=parent)
    add_box("Platform_SafetyLineF_R", (23.0, -10.35, 0.245), (35.0, 0.26, 0.015), mat=mats["yellow_paint"], parent=parent)
    add_box("Platform_SafetyLineF_C", (0.0, -10.35, 0.245), (11.0, 0.26, 0.015), mat=mats["yellow_paint"], parent=parent)
    # Rear passenger boarding platform (Y = +17.0..+21.0, Z = 0.0..0.24)
    add_box("Ground_RearPlatform", (0.0, 19.0, 0.12), (82.0, 4.0, 0.24), mat=mats["concrete_weathered"], parent=parent)
    add_box("Platform_SafetyLineB", (0.0, 17.15, 0.245), (80.0, 0.26, 0.015), mat=mats["yellow_paint"], parent=parent)
    # Low rear protective guardrail with wide central exit opening (X = -5..+5)
    for sx_r in (-23.0, 23.0):
        add_box(f"RearPlatform_Rail_{sx_r:.0f}", (sx_r, 20.85, 0.76), (34.0, 0.18, 1.02), mat=mats["white_band"], parent=parent)
    # Front sidewalk plaza strip along Mavoor Road (extends cleanly past pushed-forward canopies)
    add_box("Ground_FrontPlaza", (0.0, -25.6, 0.06), (104.0, 12.2, 0.14), mat=mats["paving_grey"], parent=parent)
    add_box("Ground_ZebraApron", (0.0, -31.8, 0.02), (104.0, 0.6, 0.08), mat=mats["white_band"], parent=parent)

    # Painted bus bay parking lines & directional markings inside drive-through concourse
    for bx in range(-32, 34, 8):
        add_box(f"BusBay_LineF_{bx}", (bx, -6.2, 0.04), (0.18, 6.2, 0.02), mat=mats["yellow_paint"], parent=parent)
        add_box(f"BusBay_LineB_{bx}", (bx, 13.8, 0.04), (0.18, 6.2, 0.02), mat=mats["yellow_paint"], parent=parent)

    # Iconic MAGENTA/PURPLE cylindrical columns with flared tiered capitals (photo #3!)
    for row_name, ry in (("Front", -2.2), ("Rear", 8.8)):
        for i, cx in enumerate((-34, -26, -18, -10, -2, 6, 14, 22, 30, 38)):
            col_x = cx - 2.0  # centered nicely across -36..+36!
            add_cyl(f"MagentaCol_Base_{row_name}_{i}", (col_x, ry, 0.25), 0.72, 0.68, 0.50, mat=mats["dark_grey"], parent=parent, segs=18)
            add_cyl(f"MagentaCol_{row_name}_{i}", (col_x, ry, 2.75), 0.62, 0.62, 4.50, mat=mats["col_magenta"], parent=parent, segs=20)
            # Flared stepped circular capital (iconic look from photo #3!)
            add_cyl(f"MagentaCol_Cap1_{row_name}_{i}", (col_x, ry, 5.12), 0.66, 0.88, 0.34, mat=mats["col_magenta"], parent=parent, segs=20)
            add_cyl(f"MagentaCol_Cap2_{row_name}_{i}", (col_x, ry, 5.42), 0.90, 1.02, 0.28, mat=mats["col_magenta"], parent=parent, segs=20)
            add_cyl(f"MagentaCol_CapTop_{row_name}_{i}", (col_x, ry, 5.68), 0.78, 0.78, 0.26, mat=mats["white_band"], parent=parent, segs=18)

    # Crisp white structural ceiling cross-beams inside drive-through bay
    for cx in range(-36, 40, 8):
        add_box(f"BayCeilingBeam_{cx}", (cx, 3.3, 5.95), (0.68, 30.0, 0.56), mat=mats["white_ceiling"], parent=parent)
    # Recessed fluorescent tube light strips illuminating bus concourse interior!
    for lx in range(-32, 36, 8):
        for ly in (-5.5, 3.3, 12.2):
            add_box(f"BayLight_{lx}_{ly:.0f}", (lx, ly, 5.66), (2.2, 0.28, 0.08), mat=mats["bay_light"], parent=parent)

    # Continuous interior/exterior ground-floor shopfront wall wings (zero seams behind stalls!)
    for sx_sign in (-1, 1):
        add_box(f"Shop_Wall_{sx_sign}", (sx_sign * 23.25, -14.2, 2.75), (25.5, 2.2, 5.5), mat=mats["tower_blue"], parent=parent)
    for sx_block in (-30.0, -16.5, 16.5, 30.0):
        add_box(f"Shop_Glass_{sx_block:.0f}", (sx_block, -15.32, 2.0), (9.8, 0.14, 3.1), mat=mats["window_glass"], parent=parent)
        add_box(f"Shop_Mullion_{sx_block:.0f}", (sx_block, -15.36, 2.0), (0.18, 0.16, 3.2), mat=mats["white_band"], parent=parent)

    # Accessible open grand entrance foyer (ZERO blocking back wall!) linking Mavoor Rd straight to magenta columns
    add_box("Entrance_LobbyFrameL", (-6.2, -17.4, 2.8), (1.1, 8.6, 5.6), mat=mats["white_band"], parent=parent)
    add_box("Entrance_LobbyFrameR", (6.2, -17.4, 2.8), (1.1, 8.6, 5.6), mat=mats["white_band"], parent=parent)
    # Glass partition wings sealing gaps between lobby frames (+-6.75) and shopfront blocks (+-10.5)
    for sx in (-1, 1):
        add_box(f"Foyer_WingWall_{sx}", (sx * 8.62, -14.2, 2.75), (3.76, 0.36, 5.5), mat=mats["tower_blue"], parent=parent)
        add_box(f"Foyer_WingGlass_{sx}", (sx * 8.62, -14.2, 2.35), (3.10, 0.40, 2.8), mat=mats["window_glass"], parent=parent)

    # Solid polished granite lobby foyer floor (Y = -21.0..-14.6, Z = 0..1.25) & warmly lit ceiling soffit
    add_box("Foyer_Floor", (0.0, -17.8, 0.625), (11.3, 6.4, 1.25), mat=mats["granite_light"], parent=parent)
    add_box("Foyer_TileInlay", (0.0, -17.8, 1.255), (5.2, 5.6, 0.015), mat=mats["concrete_light"], parent=parent)
    add_box("Foyer_Ceiling", (0.0, -16.8, 5.50), (11.3, 8.4, 0.30), mat=mats["white_ceiling"], parent=parent)
    for lx in (-2.8, 0.0, 2.8):
        for ly in (-19.4, -17.0, -14.6):
            add_box(f"LobbyLight_{lx:.1f}_{ly:.1f}", (lx, ly, 5.33), (0.34, 1.80, 0.06), mat=mats["warm_light"], parent=parent)

    # Wide open front doorway aluminum frame + retracted sliding glass doors parked open on jambs (8.1m clear!)
    add_box("Doorway_Transom", (0.0, -20.85, 5.02), (11.3, 0.42, 1.16), mat=mats["dark_grey"], parent=parent)
    for sx in (-1, 1):
        add_box(f"Doorway_Jamb_{sx}", (sx * 5.05, -20.85, 2.85), (0.28, 0.36, 3.25), mat=mats["dark_grey"], parent=parent)
        add_box(f"Doorway_GlassDoorOpen_{sx}", (sx * 4.38, -20.68, 2.65), (1.12, 0.06, 2.78), mat=mats["shaft_glass"], parent=parent)
        add_box(f"Doorway_HandleOpen_{sx}", (sx * 3.92, -20.64, 2.35), (0.06, 0.14, 0.56), mat=mats["chrome"], parent=parent)

    # 6 wide interior granite steps descending smoothly from Foyer (Z=1.25 at Y=-14.6) to Platform (Z=0.24 at Y=-12.2)
    for s in range(6):
        z_top = 1.25 - (s + 1) * ((1.25 - 0.24) / 7.0)
        sy = -14.60 + (s + 0.5) * 0.40
        h = z_top - 0.24
        add_box(f"Interior_Step_{s}", (0.0, sy, 0.24 + h * 0.5), (9.6, 0.44, h), mat=mats["granite_dark"], parent=parent)
    # Interior step flanking handrails
    in_dy, in_dz = 2.40, -1.01
    in_len = math.hypot(in_dy, in_dz)
    in_ang = math.atan2(in_dz, in_dy)
    for sx in (-4.75, 4.75):
        add_box(f"InteriorRail_{sx:.2f}", (sx, -13.40, 1.72), (0.08, in_len, 0.08), (in_ang, 0, 0), mats["chrome"], parent)
        add_cyl(f"InteriorPostT_{sx:.2f}", (sx, -14.60, 1.78), 0.04, 0.04, 1.06, mat=mats["chrome"], parent=parent, segs=8)
        add_cyl(f"InteriorPostB_{sx:.2f}", (sx, -12.20, 0.77), 0.04, 0.04, 1.06, mat=mats["chrome"], parent=parent, segs=8)

    # === INTERIOR LOBBY: Enquiry / Ticket Counter (West) & Station Master / Info Desk (East) ===
    # West counter (X = -5.55..-3.95, Y = -19.6..-15.4)
    add_box("EnquiryCounter_Base", (-4.75, -17.5, 1.77), (1.56, 4.20, 1.04), mat=mats["tower_blue"], parent=parent)
    add_box("EnquiryCounter_Stripe", (-3.96, -17.5, 1.77), (0.04, 4.22, 0.24), mat=mats["accent_yellow"], parent=parent)
    add_box("EnquiryCounter_Top", (-4.72, -17.5, 2.33), (1.72, 4.32, 0.08), mat=mats["granite_light"], parent=parent)
    add_box("EnquiryCounter_Glass", (-4.02, -17.5, 2.98), (0.05, 3.80, 1.22), mat=mats["display_glass"], parent=parent)
    for my in (-19.4, -17.5, -15.6):
        add_box(f"EnquiryCounter_Mullion_{my:.1f}", (-4.02, my, 2.98), (0.10, 0.10, 1.26), mat=mats["chrome"], parent=parent)
    add_box("EnquiryCounter_Monitor", (-4.75, -17.2, 2.66), (0.10, 0.56, 0.36), mat=mats["dark_grey"], parent=parent)
    add_box("EnquiryCounter_Stool", (-5.20, -17.5, 1.62), (0.38, 0.38, 0.72), mat=mats["dark_grey"], parent=parent)
    # Glowing Enquiry/Ticket sign angled over the West counter facing doorway & lobby
    add_box("EnquirySign_Backing", (-4.42, -17.5, 3.92), (0.12, 3.80, 0.86), mat=mats["tower_blue"], parent=parent)
    add_sign_quad("EnquirySign_Decal", (-4.34, -17.5, 3.92), 3.68, 0.78, True, mats["tex_counter_sign"], parent, rot_z=math.radians(90))

    # East Station Master / Reservation Desk (X = +3.95..+5.55, Y = -19.6..-15.4)
    add_box("InfoDesk_Base", (4.75, -17.5, 1.77), (1.56, 4.20, 1.04), mat=mats["tower_blue"], parent=parent)
    add_box("InfoDesk_Stripe", (3.96, -17.5, 1.77), (0.04, 4.22, 0.24), mat=mats["accent_yellow"], parent=parent)
    add_box("InfoDesk_Top", (4.72, -17.5, 2.33), (1.72, 4.32, 0.08), mat=mats["granite_light"], parent=parent)
    add_box("InfoDesk_Glass", (4.02, -17.5, 2.98), (0.05, 3.80, 1.22), mat=mats["display_glass"], parent=parent)
    for my in (-19.4, -17.5, -15.6):
        add_box(f"InfoDesk_Mullion_{my:.1f}", (4.02, my, 2.98), (0.10, 0.10, 1.26), mat=mats["chrome"], parent=parent)
    add_box("InfoDesk_Monitor", (4.75, -17.8, 2.66), (0.10, 0.56, 0.36), mat=mats["dark_grey"], parent=parent)
    add_box("InfoDesk_Stool", (5.20, -17.5, 1.62), (0.38, 0.38, 0.72), mat=mats["dark_grey"], parent=parent)

    # Double-sided glowing LED Bus Departure Board centered overhead at inner doorway exit!
    add_box("DepartureBoard_Housing", (0.0, -12.35, 4.22), (5.60, 0.24, 2.32), mat=mats["dark_grey"], parent=parent)
    add_sign_quad("DepartureBoard_DecalF", (0.0, -12.49, 4.22), 5.42, 2.18, True, mats["tex_departure_board"], parent)
    add_sign_quad("DepartureBoard_DecalB", (0.0, -12.21, 4.22), 5.42, 2.18, False, mats["tex_departure_board"], parent)
    for rx in (-2.2, 2.2):
        add_cyl(f"DepartureBoard_Rod_{rx:.1f}", (rx, -12.35, 5.56), 0.05, 0.05, 0.65, mat=mats["chrome"], parent=parent, segs=8)

    # === INTERIOR CONCOURSE: Stalls, ATM Kiosk, Waiting Benches, Plants, Bins & Hanging Bay Signs ===
    add_tea_bakery_stall("ChayaStall_West", -22.2, -13.1, 0.24, mats, parent)
    add_tea_bakery_stall("ChayaStall_East", 22.2, -13.1, 0.24, mats, parent)

    # Compact blue-white ATM kiosk with recessed alcove so the ATM machine & glowing screen face outward cleanly
    add_box("ATM_Back", (-9.4, -13.00, 1.54), (1.78, 0.18, 2.60), mat=mats["white_band"], parent=parent)
    add_box("ATM_SideL", (-10.20, -12.40, 1.54), (0.18, 1.32, 2.60), mat=mats["white_band"], parent=parent)
    add_box("ATM_SideR", (-8.60, -12.40, 1.54), (0.18, 1.32, 2.60), mat=mats["white_band"], parent=parent)
    add_box("ATM_Header", (-9.4, -12.32, 2.54), (1.78, 1.42, 0.60), mat=mats["tower_blue"], parent=parent)
    add_box("ATM_Machine", (-9.4, -12.45, 1.04), (0.72, 0.68, 1.56), mat=mats["dark_grey"], parent=parent)
    add_box("ATM_Screen", (-9.4, -12.10, 1.40), (0.44, 0.04, 0.32), mat=mats["atm_glow"], parent=parent)
    add_box("ATM_Keypad", (-9.4, -12.06, 1.04), (0.44, 0.14, 0.06), (math.radians(-22), 0, 0), mats["chrome"], parent)

    # Stainless 3-seater waiting benches along front & rear passenger platforms (clear of stalls & stairs)
    for bx in (-33.0, -28.0, -14.2, 14.2, 28.0, 33.0):
        add_waiting_bench(f"Bench_F_{bx:.1f}", bx, -11.55, 0.24, True, mats, parent)
    for bx in (-26.0, -12.0, 12.0, 26.0):
        add_waiting_bench(f"Bench_B_{bx:.1f}", bx, 18.80, 0.24, False, mats, parent)

    # Waste bins & potted indoor plants flanking stairs & exits
    for bx in (-6.8, 6.8):
        add_waste_bin(f"Bin_F_{bx:.1f}", bx, -11.2, 0.24, mats["bin_green"], mats, parent)
        add_waste_bin(f"Bin_B_{bx:.1f}", bx, 18.1, 0.24, mats["tower_blue"], mats, parent)
    for px in (-5.65, 5.65):
        add_interior_plant(f"LobbyPlant_{px:.2f}", px, -13.1, 0.24, mats, parent)
    for px in (-3.15, 3.15):
        add_interior_plant(f"FoyerPlant_{px:.2f}", px, -19.8, 1.25, mats, parent)

    # Double-sided hanging platform bay signs suspended cleanly above KSRTC bus roof height (bottom Z=4.15m!)
    for sx_b, key, label in ((-16.0, "tex_bay_1_4", "West"), (16.0, "tex_bay_5_8", "East")):
        for sy_b, tag in ((-4.2, "F"), (10.2, "B")):
            s_name = f"HangingSign_{label}_{tag}"
            add_box(f"{s_name}_Body", (sx_b, sy_b, 4.70), (4.80, 0.16, 1.05), mat=mats["dark_grey"], parent=parent)
            add_sign_quad(f"{s_name}_DecalF", (sx_b, sy_b - 0.09, 4.70), 4.66, 0.96, True, mats[key], parent)
            add_sign_quad(f"{s_name}_DecalB", (sx_b, sy_b + 0.09, 4.70), 4.66, 0.96, False, mats[key], parent)
            for rx in (-1.8, 1.8):
                add_cyl(f"{s_name}_Rod_{rx:.1f}", (sx_b + rx, sy_b, 5.48), 0.04, 0.04, 0.56, mat=mats["chrome"], parent=parent, segs=8)


def build_front_entrance_and_canopies(parent, mats):
    """Iconic street-level entrance staircase + row of 7 white pitched-gable canopies (photo #2 & #5!)."""
    # Central wide dark-granite grand staircase (8 smooth steps climbing Z=0.13 plaza -> 1.25 lobby foyer!)
    for s in range(8):
        z_top = 0.13 + (s + 1) * 0.14
        sy = -24.0 + (s + 0.5) * 0.40
        h = z_top - 0.13
        add_box(f"Entrance_Step_{s}", (0.0, sy, 0.13 + h * 0.5), (9.6, 0.44, h), mat=mats["granite_dark"], parent=parent)
    # Stainless steel handrails matching exact 0.13 -> 1.25 staircase slope
    st_dy, st_dz = 3.2, 1.12
    st_len = math.hypot(st_dy, st_dz)
    st_ang = math.atan2(st_dz, st_dy)
    for sx in (-4.75, -1.65, 1.65, 4.75):
        add_box(f"StairRail_{sx:.2f}", (sx, -22.4, 1.79), (0.08, st_len, 0.08), (st_ang, 0, 0), mats["chrome"], parent)
        add_cyl(f"StairPostB_{sx:.2f}", (sx, -24.0, 0.68), 0.04, 0.04, 1.10, mat=mats["chrome"], parent=parent, segs=8)
        add_cyl(f"StairPostT_{sx:.2f}", (sx, -20.8, 1.80), 0.04, 0.04, 1.10, mat=mats["chrome"], parent=parent, segs=8)

    # Row of 7 white pitched-gable canopies shifted forward clear of vehicular ramps (Y = -25.1 .. -19.2)
    add_pitched_canopy("Canopy_Center", 0.0, -22.2, 4.55, 10.6, 6.2, 2.45, mats["roof_white"], mats["window_glass"], parent)
    for i, cx in enumerate((-12.5, -23.0, -33.5, 12.5, 23.0, 33.5)):
        add_pitched_canopy(f"Canopy_Side_{i}", cx, -22.0, 3.85, 9.6, 5.6, 2.05, mats["roof_white"], mats["window_glass"], parent)

    # Level horizontal fascia tie-beam right along the rear eaves (zero poke through gable roofs or ramps!)
    add_box("Entrance_FasciaCenter", (0.0, -19.5, 4.55), (14.2, 0.85, 0.56), mat=mats["white_band"], parent=parent)
    add_box("Entrance_FasciaWingL", (-22.0, -19.5, 3.85), (30.8, 0.85, 0.48), mat=mats["white_band"], parent=parent)
    add_box("Entrance_FasciaWingR", (22.0, -19.5, 3.85), (30.8, 0.85, 0.48), mat=mats["white_band"], parent=parent)

    # Crisp dark-blue/gold entrance sign mounted over grand central porch
    add_box("Entrance_SignBacking", (0.0, -25.38, 4.85), (10.8, 0.24, 1.85), mat=mats["tower_blue"], parent=parent)
    add_sign_quad("Entrance_SignDecal", (0.0, -25.52, 4.85), 10.4, 1.75, True, mats["tex_entrance_sign"], parent)

    # Slender dark steel support pillars along the front canopy edge
    for px in (-37.5, -28.0, -18.0, -8.2, -5.0, 5.0, 8.2, 18.0, 28.0, 37.5):
        add_cyl(f"CanopyPost_{px:.1f}", (px, -24.5, 1.98), 0.16, 0.16, 3.96, mat=mats["dark_grey"], parent=parent, segs=12)

    # Street planter beds flanking the central entrance stairs (photo #2!)
    for sx in (-8.2, 8.2):
        add_box(f"PlanterCurb_{sx:.1f}", (sx, -25.0, 0.28), (3.4, 1.8, 0.44), mat=mats["white_band"], parent=parent)
        add_box(f"PlanterSoil_{sx:.1f}", (sx, -25.0, 0.48), (3.0, 1.4, 0.12), mat=mats["dark_earth"], parent=parent)
        for j in (-0.8, 0.0, 0.8):
            add_cyl(f"PlanterBush_{sx:.1f}_{j:.1f}", (sx + j, -25.0, 0.90), 0.55, 0.35, 0.85, mat=mats["foliage_green"], parent=parent, segs=10)


def build_podium_ramps_and_colored_towers(parent, mats):
    """Elevated concrete podium deck + twin sweeping vehicular ramps + magenta & yellow stair towers!"""
    # Main podium slab above drive-through bus bays (Z = 6.2..6.8m)
    add_box("Podium_MainDeck", (0.0, 4.0, 6.45), (86.0, 36.0, 0.90), mat=mats["concrete_weathered"], parent=parent)
    # Podium front & side blue-white gridded apron wings with WIDE 14m drive-through bus portals (Y=-3..+11, Z=0..5.65m)!
    for sx, side in ((-1, "L"), (1, "R")):
        # Front pier (Y = -13.0..-3.0) & Rear pier (Y = +11.0..+21.0)
        add_box(f"Podium_CornerWingFront_{side}", (sx * 41.2, -8.0, 3.4), (5.8, 10.0, 6.6), mat=mats["tower_blue"], parent=parent)
        add_box(f"Podium_CornerWingRear_{side}", (sx * 41.2, 16.0, 3.4), (5.8, 10.0, 6.6), mat=mats["tower_blue"], parent=parent)
        # Overhead lintel beam spanning the 14m open drive-through bus bay portal
        add_box(f"Podium_PortalLintel_{side}", (sx * 41.2, 4.0, 6.20), (5.8, 14.0, 1.15), mat=mats["tower_blue"], parent=parent)
        # White framing bands on piers and portal top (nothing blocking the bus portal!)
        add_box(f"WingHGridTop_{side}", (sx * 44.15, 4.0, 6.45), (0.35, 34.4, 0.55), mat=mats["white_band"], parent=parent)
        for gz in (0.4, 3.4):
            add_box(f"WingHGridF_{side}_{gz:.1f}", (sx * 44.15, -8.0, gz), (0.35, 10.2, 0.55), mat=mats["white_band"], parent=parent)
            add_box(f"WingHGridR_{side}_{gz:.1f}", (sx * 44.15, 16.0, gz), (0.35, 10.2, 0.55), mat=mats["white_band"], parent=parent)
        for gy in (-12.7, -3.2, 11.2, 20.7):
            add_box(f"WingVGrid_{side}_{gy:.1f}", (sx * 44.15, gy, 3.4), (0.35, 0.55, 6.6), mat=mats["white_band"], parent=parent)

    # White parapet railing posts along upper podium edge
    add_box("Podium_ParapetFront", (0.0, -13.9, 7.35), (86.0, 0.45, 0.95), mat=mats["white_band"], parent=parent)
    add_box("Podium_ParapetSideL", (-42.9, 4.0, 7.35), (0.45, 36.0, 0.95), mat=mats["white_band"], parent=parent)
    add_box("Podium_ParapetSideR", (42.9, 4.0, 7.35), (0.45, 36.0, 0.95), mat=mats["white_band"], parent=parent)

    # Twin sweeping vehicular ramps cleanly positioned BETWEEN colored towers (front ~ -15.0) and canopies (back ~ -19.2)!
    for sx, side in ((-1, "L"), (1, "R")):
        dx = 30.0
        dz = 6.35
        ramp_len = math.hypot(dx, dz)
        pitch = math.atan2(dz, dx)
        rx = sx * 29.0
        rz = dz * 0.5 + 0.15
        ry = -17.0
        rot_y = sx * pitch
        add_box(f"Podium_Ramp_{side}", (rx, ry, rz), (ramp_len, 3.8, 0.48), (0, rot_y, 0), mats["concrete_weathered"], parent)
        # Concrete ramp parapet guardrails
        add_box(f"Ramp_GuardFront_{side}", (rx, ry - 1.75, rz + 0.60), (ramp_len, 0.30, 0.90), (0, rot_y, 0), mats["white_band"], parent)
        add_box(f"Ramp_GuardBack_{side}", (rx, ry + 1.75, rz + 0.60), (ramp_len, 0.30, 0.90), (0, rot_y, 0), mats["white_band"], parent)
        # Top landing bridge tying each ramp seamlessly onto the podium deck
        add_box(f"Ramp_TopLanding_{side}", (sx * 12.2, -15.9, 6.45), (4.6, 6.0, 0.85), mat=mats["concrete_weathered"], parent=parent)
        # Bottom ground apron transition at outer ends
        add_box(f"Ramp_BottomApron_{side}", (sx * 45.2, ry, 0.12), (3.2, 3.8, 0.24), mat=mats["concrete_weathered"], parent=parent)
        # Vertical concrete support piers under ramp
        for frac in (0.35, 0.68):
            px = sx * (44.0 - frac * dx)
            pz_top = frac * dz
            add_box(f"RampPier_{side}_{frac:.2f}", (px, ry, pz_top * 0.5), (0.85, 3.2, pz_top), mat=mats["white_band"], parent=parent)

    # Signature bold colored stair & elevator towers (rear clipped at Y=-13.28, safely 18cm behind interior wall Y=-13.10!)
    for sx, side in ((-1, "L"), (1, "R")):
        # Magenta/rose-pink rectangular stair shaft (Y = -15.0 .. -13.28)
        add_box(f"Tower_PinkStair_{side}", (sx * 28.5, -14.14, 7.6), (5.8, 1.72, 15.2), mat=mats["accent_pink"], parent=parent)
        add_box(f"Tower_PinkCap_{side}", (sx * 28.5, -14.14, 15.35), (6.1, 2.02, 0.45), mat=mats["white_band"], parent=parent)
        # Golden-yellow semicircular rounded elevator/stair cylinder flattened safely behind interior wall (Y <= -13.28)!
        add_half_cyl_front(f"Tower_YellowCyl_{side}", sx * 36.2, -12.8, 6.4, 2.60, 12.8, -13.28, mats["accent_yellow"], parent, segs=24)
        add_half_cyl_front(f"Tower_YellowCap_{side}", sx * 36.2, -12.8, 12.95, 2.80, 0.42, -13.28, mats["white_band"], parent, segs=24)
        # Small dark stair window slits on yellow tower
        for wz in (3.8, 6.8, 9.8):
            add_box(f"YellowWin_{side}_{wz:.0f}", (sx * 36.2, -15.36, wz), (1.05, 0.16, 1.35), mat=mats["window_glass"], parent=parent)
        # Inner smaller golden-yellow corner shaft flattened safely behind interior wall (Y <= -13.28)!
        add_half_cyl_front(f"Tower_InnerYellow_{side}", sx * 16.5, -12.8, 5.2, 2.05, 10.4, -13.28, mats["accent_yellow"], parent, segs=20)
        add_half_cyl_front(f"Tower_InnerYellowCap_{side}", sx * 16.5, -12.8, 10.55, 2.25, 0.36, -13.28, mats["white_band"], parent, segs=20)

    # Iconic Malayalam + English KSRTC main signboard sized cleanly BETWEEN InnerYellow_R (max 18.55) & PinkStair_R (min 25.60)!
    add_box("MainSign_Backing", (22.1, -14.15, 11.4), (6.6, 0.36, 2.75), mat=mats["white_band"], parent=parent)
    add_sign_quad("MainSign_Decal", (22.1, -14.36, 11.4), 6.35, 2.50, True, mats["tex_main_sign"], parent)


def build_curved_arch_bridge(parent, mats):
    """Huge white curved concrete barrel-arch bridge linking West & East towers (photo #1 & #2!)."""
    span_half = 11.4
    depth = 16.0
    cy = 1.5
    z_spring = 6.6
    arch_r = 6.2
    segs = 20

    bm = bmesh.new()
    for i in range(segs):
        a0 = math.pi * (i / segs)
        a1 = math.pi * ((i + 1) / segs)
        x0_in = math.cos(a0) * span_half
        z0_in = z_spring + math.sin(a0) * arch_r
        x1_in = math.cos(a1) * span_half
        z1_in = z_spring + math.sin(a1) * arch_r
        x0_out = math.cos(a0) * (span_half + 1.05)
        z0_out = z_spring + math.sin(a0) * (arch_r + 1.25)
        x1_out = math.cos(a1) * (span_half + 1.05)
        z1_out = z_spring + math.sin(a1) * (arch_r + 1.25)

        yf, yb = cy - depth * 0.5, cy + depth * 0.5
        v = [
            bm.verts.new((x0_in, yf, z0_in)),
            bm.verts.new((x1_in, yf, z1_in)),
            bm.verts.new((x1_out, yf, z1_out)),
            bm.verts.new((x0_out, yf, z0_out)),
            bm.verts.new((x0_in, yb, z0_in)),
            bm.verts.new((x1_in, yb, z1_in)),
            bm.verts.new((x1_out, yb, z1_out)),
            bm.verts.new((x0_out, yb, z0_out)),
        ]
        # Front fascia, rear fascia, top shell, soffit underside
        bm.faces.new((v[0], v[3], v[2], v[1]))
        bm.faces.new((v[4], v[5], v[6], v[7]))
        bm.faces.new((v[3], v[7], v[6], v[2]))
        bm.faces.new((v[0], v[1], v[5], v[4]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    make_mesh("Center_ArchBridge", bm, mats["white_band"], parent, smooth=True)


def build_ktdfc_twin_tower(name, cx, cy, is_west, parent, mats):
    """One iconic 10-story square KTDFC tower with white bands, blue glass bays & pyramid roof!"""
    t_root = bpy.data.objects.new(name, None)
    link_obj(t_root, parent)
    t_root.location = Vector((cx, cy, 0.0))

    floors = 10
    z_base = 6.9
    fh = 3.25
    w_blue = 22.8
    w_white = 24.6

    # Solid inner blue core (keeps zero light leaks)
    total_h = floors * fh
    add_box(f"{name}_BlueCore", (0, 0, z_base + total_h * 0.5), (w_blue, w_blue, total_h), mat=mats["tower_blue"], parent=t_root)

    # 10 alternating crisp horizontal white protruding balcony/spandrel bands + recessed window grids!
    for f in range(floors + 1):
        zf = z_base + f * fh
        add_box(f"{name}_WhiteBand_{f}", (0, 0, zf + 0.72), (w_white, w_white, 1.48), mat=mats["white_band"], parent=t_root, bevel=0.06)
        if f < floors:
            zw = zf + 2.34
            # Window panes around all 4 facades (6 bays per side = clean crisp rhythm matching photos!)
            for b in range(6):
                offset = -8.75 + b * 3.5
                add_box(f"{name}_WinF_{f}_{b}", (offset, -w_blue * 0.5 - 0.06, zw), (1.75, 0.14, 1.55), mat=mats["window_glass"], parent=t_root)
                add_box(f"{name}_WinB_{f}_{b}", (offset,  w_blue * 0.5 + 0.06, zw), (1.75, 0.14, 1.55), mat=mats["window_glass"], parent=t_root)
                add_box(f"{name}_WinL_{f}_{b}", (-w_blue * 0.5 - 0.06, offset, zw), (0.14, 1.75, 1.55), mat=mats["window_glass"], parent=t_root)
                add_box(f"{name}_WinR_{f}_{b}", ( w_blue * 0.5 + 0.06, offset, zw), (0.14, 1.75, 1.55), mat=mats["window_glass"], parent=t_root)

    # Vertical blue-tinted glass elevator/stair shaft on outer flank (exact match to photo #1 & #4!)
    sx = -1 if is_west else 1
    shaft_x = sx * (w_white * 0.5 + 0.45)
    add_box(f"{name}_GlassShaft", (shaft_x, 2.2, z_base + total_h * 0.5), (2.2, 5.2, total_h + 0.4), mat=mats["shaft_glass"], parent=t_root)
    for f in range(floors + 1):
        add_box(f"{name}_ShaftMullion_{f}", (shaft_x + sx * 0.95, 2.2, z_base + f * fh + 0.7), (0.42, 5.35, 0.24), mat=mats["dark_grey"], parent=t_root)

    # Iconic white ribbed 4-sided pyramid roof + skylights + hip ridges + square peak cupola (photo #1!)
    z_eave = z_base + total_h + 0.85
    z_peak = z_eave + 7.2
    hw_eave = 13.4
    hw_top = 1.9

    bm_r = bmesh.new()
    b0 = bm_r.verts.new((-hw_eave, -hw_eave, z_eave))
    b1 = bm_r.verts.new(( hw_eave, -hw_eave, z_eave))
    b2 = bm_r.verts.new(( hw_eave,  hw_eave, z_eave))
    b3 = bm_r.verts.new((-hw_eave,  hw_eave, z_eave))
    t0 = bm_r.verts.new((-hw_top, -hw_top, z_peak))
    t1 = bm_r.verts.new(( hw_top, -hw_top, z_peak))
    t2 = bm_r.verts.new(( hw_top,  hw_top, z_peak))
    t3 = bm_r.verts.new((-hw_top,  hw_top, z_peak))
    bm_r.faces.new((b0, b1, t1, t0))
    bm_r.faces.new((b1, b2, t2, t1))
    bm_r.faces.new((b2, b3, t3, t2))
    bm_r.faces.new((b3, b0, t0, t3))
    bm_r.faces.new((t0, t1, t2, t3))
    bm_r.faces.new((b3, b2, b1, b0))
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)
    make_mesh(f"{name}_PyramidRoof", bm_r, mats["roof_white"], t_root, smooth=False)

    # 4 corner hip ridge ribs & flush dark skylight strips seated directly on each roof slope (photo #1!)
    slope_ang = math.atan2(z_peak - z_eave, hw_eave - hw_top)
    mid_r = (hw_eave + hw_top) * 0.5
    mid_z = (z_eave + z_peak) * 0.5 + 0.04
    # Front/back flush louvered skylights
    add_box(f"{name}_SkylightF", (0, -mid_r, mid_z), (2.9, 6.2, 0.09), (slope_ang, 0, 0), mats["roof_skylight"], t_root)
    add_box(f"{name}_SkylightB", (0,  mid_r, mid_z), (2.9, 6.2, 0.09), (-slope_ang, 0, 0), mats["roof_skylight"], t_root)
    # Left/right flush louvered skylights
    add_box(f"{name}_SkylightL", (-mid_r, 0, mid_z), (6.2, 2.9, 0.09), (0, -slope_ang, 0), mats["roof_skylight"], t_root)
    add_box(f"{name}_SkylightR", ( mid_r, 0, mid_z), (6.2, 2.9, 0.09), (0,  slope_ang, 0), mats["roof_skylight"], t_root)
    # Crisp corner hip ridges running from eave corners up to cupola corners
    for cx_s in (-1, 1):
        for cy_s in (-1, 1):
            p0 = Vector((cx_s * hw_eave, cy_s * hw_eave, z_eave + 0.03))
            p1 = Vector((cx_s * hw_top, cy_s * hw_top, z_peak + 0.03))
            vec = p1 - p0
            mid = (p0 + p1) * 0.5
            quat = vec.to_track_quat('X', 'Z')
            add_box(f"{name}_HipRidge_{cx_s}_{cy_s}", mid, (vec.length, 0.22, 0.14), quat.to_euler(), mats["white_band"], t_root)

    # Square cupola turret + mini pyramid cap + finial spire perched at roof peak!
    add_box(f"{name}_CupolaNeck", (0, 0, z_peak + 0.55), (3.2, 3.2, 1.1), mat=mats["white_band"], parent=t_root)
    bm_c = bmesh.new()
    cb = [bm_c.verts.new((-2.25, -2.25, z_peak + 1.08)), bm_c.verts.new((2.25, -2.25, z_peak + 1.08)),
          bm_c.verts.new((2.25, 2.25, z_peak + 1.08)), bm_c.verts.new((-2.25, 2.25, z_peak + 1.08))]
    apex = bm_c.verts.new((0, 0, z_peak + 2.55))
    for i in range(4):
        bm_c.faces.new((cb[i], cb[(i + 1) % 4], apex))
    bm_c.faces.new(list(reversed(cb)))
    bmesh.ops.recalc_face_normals(bm_c, faces=bm_c.faces)
    make_mesh(f"{name}_CupolaCap", bm_c, mats["roof_white"], t_root, smooth=False)
    add_cyl(f"{name}_Spire", (0, 0, z_peak + 3.15), 0.12, 0.04, 1.3, mat=mats["chrome"], parent=t_root, segs=10)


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
        "white_band": make_mat("Mat_KSRTC_WhiteBand", (0.84, 0.85, 0.87, 1.0), metallic=0.0, roughness=0.62),
        "white_ceiling": make_mat("Mat_KSRTC_BayCeiling", (0.90, 0.91, 0.92, 1.0), metallic=0.0, roughness=0.65),
        "roof_white": make_mat("Mat_KSRTC_RoofWhite", (0.91, 0.92, 0.93, 1.0), metallic=0.12, roughness=0.45),
        "roof_skylight": make_mat("Mat_KSRTC_Skylight", (0.22, 0.24, 0.18, 1.0), metallic=0.30, roughness=0.32),
        "tower_blue": make_mat("Mat_KSRTC_TowerBlue", (0.09, 0.19, 0.42, 1.0), metallic=0.12, roughness=0.42),
        "window_glass": make_mat("Mat_KSRTC_WindowGlass", (0.10, 0.16, 0.26, 1.0), metallic=0.55, roughness=0.12, coat=0.8),
        "shaft_glass": make_mat("Mat_KSRTC_ShaftGlass", (0.14, 0.28, 0.44, 1.0), metallic=0.48, roughness=0.16, coat=0.85),
        "accent_pink": make_mat("Mat_KSRTC_AccentPink", (0.64, 0.17, 0.28, 1.0), metallic=0.05, roughness=0.56),
        "accent_yellow": make_mat("Mat_KSRTC_AccentYellow", (0.78, 0.59, 0.10, 1.0), metallic=0.05, roughness=0.50),
        "col_magenta": make_mat("Mat_KSRTC_ColMagenta", (0.58, 0.21, 0.52, 1.0), metallic=0.04, roughness=0.52),
        "concrete_weathered": make_mat("Mat_KSRTC_Concrete", (0.52, 0.53, 0.54, 1.0), metallic=0.0, roughness=0.82),
        "concrete_light": make_mat("Mat_KSRTC_BayFloor", (0.62, 0.63, 0.64, 1.0), metallic=0.0, roughness=0.76),
        "paving_grey": make_mat("Mat_KSRTC_Paving", (0.46, 0.47, 0.48, 1.0), metallic=0.0, roughness=0.85),
        "asphalt_deck": make_mat("Mat_KSRTC_Asphalt", (0.20, 0.21, 0.23, 1.0), metallic=0.0, roughness=0.88),
        "granite_dark": make_mat("Mat_KSRTC_Stairs", (0.16, 0.17, 0.19, 1.0), metallic=0.10, roughness=0.42),
        "granite_light": make_mat("Mat_KSRTC_LobbyFloor", (0.72, 0.71, 0.68, 1.0), metallic=0.08, roughness=0.30, coat=0.25),
        "cream_tile": make_mat("Mat_KSRTC_CreamTile", (0.88, 0.84, 0.75, 1.0), metallic=0.02, roughness=0.42),
        "stall_maroon": make_mat("Mat_KSRTC_StallMaroon", (0.36, 0.10, 0.17, 1.0), metallic=0.05, roughness=0.48),
        "tray_gold": make_mat("Mat_KSRTC_TrayGold", (0.80, 0.62, 0.22, 1.0), metallic=0.68, roughness=0.26),
        "display_glass": make_mat("Mat_KSRTC_DisplayGlass", (0.62, 0.80, 0.90, 0.18), metallic=0.05, roughness=0.06, coat=0.9),
        "bin_green": make_mat("Mat_KSRTC_BinGreen", (0.14, 0.44, 0.22, 1.0), metallic=0.05, roughness=0.52),
        "dark_grey": make_mat("Mat_KSRTC_DarkTrim", (0.22, 0.23, 0.25, 1.0), metallic=0.35, roughness=0.55),
        "dark_lobby": make_mat("Mat_KSRTC_DarkLobby", (0.06, 0.07, 0.09, 1.0), metallic=0.0, roughness=0.90),
        "chrome": make_mat("Mat_KSRTC_Steel", (0.82, 0.84, 0.86, 1.0), metallic=0.90, roughness=0.20),
        "yellow_paint": make_mat("Mat_KSRTC_BayLine", (0.88, 0.72, 0.12, 1.0), metallic=0.0, roughness=0.72),
        "foliage_green": make_mat("Mat_KSRTC_Foliage", (0.14, 0.34, 0.14, 1.0), metallic=0.0, roughness=0.82),
        "dark_earth": make_mat("Mat_KSRTC_Earth", (0.20, 0.14, 0.09, 1.0), metallic=0.0, roughness=0.95),
        "bay_light": make_mat("Mat_KSRTC_BayLight", (1.0, 0.98, 0.92, 1.0), emission=(1.0, 0.97, 0.88, 1.0), emission_strength=3.2),
        "warm_light": make_mat("Mat_KSRTC_WarmLight", (1.0, 0.93, 0.78, 1.0), emission=(1.0, 0.90, 0.70, 1.0), emission_strength=2.8),
        "atm_glow": make_mat("Mat_KSRTC_AtmGlow", (0.35, 0.75, 1.0, 1.0), emission=(0.35, 0.75, 1.0, 1.0), emission_strength=2.2),
        "tex_main_sign": make_textured_mat("Mat_KSRTC_MainSign", "ksrtc_main_sign.png"),
        "tex_entrance_sign": make_textured_mat("Mat_KSRTC_EntranceSign", "ksrtc_entrance_sign.png"),
        "tex_departure_board": make_textured_mat("Mat_KSRTC_DepartureBoard", "ksrtc_departure_board.png", roughness=0.25, emission_strength=0.95),
        "tex_counter_sign": make_textured_mat("Mat_KSRTC_CounterSign", "ksrtc_counter_sign.png", roughness=0.30, emission_strength=0.35),
        "tex_stall_sign": make_textured_mat("Mat_KSRTC_StallSign", "ksrtc_stall_sign.png", roughness=0.32, emission_strength=0.30),
        "tex_bay_1_4": make_textured_mat("Mat_KSRTC_Bay1_4", "ksrtc_bay_1_4.png", roughness=0.32, emission_strength=0.35),
        "tex_bay_5_8": make_textured_mat("Mat_KSRTC_Bay5_8", "ksrtc_bay_5_8.png", roughness=0.32, emission_strength=0.35),
    }

    root = bpy.data.objects.new("KSRTC_BusStand_Visuals", None)
    link_obj(root)

    build_ground_terminal_and_magenta_columns(root, mats)
    build_front_entrance_and_canopies(root, mats)
    build_podium_ramps_and_colored_towers(root, mats)
    build_curved_arch_bridge(root, mats)
    build_ktdfc_twin_tower("Tower_West", -22.5, 4.0, is_west=True, parent=root, mats=mats)
    build_ktdfc_twin_tower("Tower_East",  22.5, 4.0, is_west=False, parent=root, mats=mats)

    # Daylight sun + sky fill for architectural renders
    sun = bpy.data.lights.new("SunKey", "SUN")
    sun.energy = 3.2
    sun_obj = bpy.data.objects.new("SunKey", sun)
    link_obj(sun_obj)
    sun_obj.rotation_euler = (math.radians(52), math.radians(-18), math.radians(-38))

    if bpy.context.scene.world is None:
        bpy.context.scene.world = bpy.data.worlds.new("SkyWorld")
    bpy.context.scene.world.use_nodes = True
    bg = bpy.context.scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.62, 0.72, 0.86, 1.0)
        bg.inputs[1].default_value = 0.85

    export_fbx(root)
    return len(bpy.data.objects)


if __name__ == "__main__":
    total = main()
    print(f"[KSRTCBusStand] Built {total} objects -> {FBX_OUT}")
