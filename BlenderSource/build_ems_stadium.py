"""
EMS Corporation Stadium, Kozhikode (E.M.S. Namboodiripad Stadium, Rajaji Rd)
==========================================================================
Built from the 3 user reference photos + real-world data:
  - Opened: 1977 (Architect: R. K. Remesh), capacity ~50,000, GPS 11.2564 N, 75.7853 E
  - FIFA natural grass pitch (105 m x 68 m) with mowed stripes, white lines, goals & nets
  - Iconic dusty reddish-brown Kerala laterite perimeter ring + faded ad-boards + red plastic chairs
  - Asymmetric rounded-end superellipse bowl (~162 m x 126 m):
      * South & East weathered open galleries with alternating moss-blackened grey & oxidized terracotta bays
      * Rhythmic exterior vertical concrete buttress fins wrapping the curved outer facade
      * Ground-level street-facing Kerala commercial shopfront arcade & 3-story weathered corner box towers
      * Iconic faded-pink Malayalam signboard: "ഇ.എം.എസ്. സ്റ്റേഡിയം • കോഴിക്കോട് കോർപ്പറേഷൻ"
      * West Covered Grandstand / Press Pavilion with dark rusted corrugated roof, rust-red gable ends,
        projecting VIP/Media Press box, steel trusses & ground-level players' tunnel
      * Raised NW 2-tier corner concrete gallery block with open colonnade
      * Faded blue mid-tier sponsor ribbon & white tubular pitch-side safety railings
      * 4 tall 42 m lattice/tubular floodlight masts with 6x4 lamp-bank arrays
  - Heavy Kozhikode monsoon weathering generated procedurally via numpy PBR textures embedded in FBX.

Coordinates: X = Pitch Long Axis (-X = West Pavilion, +X = East Curve),
             Y = Pitch Short Axis (-Y = South Street Front / Main Sign, +Y = North Open Gallery),
             Z = Up, 1 unit = 1 meter, ground Z = 0.0.
Export: bake_space_transform=False, axis_forward="-Z", axis_up="Y", embedded textures.
"""

import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector

PROJECT_ROOT = r"D:\UnityHub\Projects\KozhikodeOpenworld"
TEX_DIR = os.path.join(PROJECT_ROOT, "Assets", "Art", "Buildings", "EMSStadium", "Textures")
BLEND_OUT = os.path.join(PROJECT_ROOT, "BlenderSource", "Kozhikode_EMS_Stadium.blend")
FBX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Art", "Buildings", "EMSStadium", "Kozhikode_EMS_Stadium.fbx")

# Superellipse inner bowl around 105m x 68m pitch
A_IN = 64.5
B_IN = 44.5
SUP_P = 3.5
BOWL_SEGS = 80


def superellipse_pt(theta, a, b, p=SUP_P):
    ct = math.cos(theta)
    st = math.sin(theta)
    e = 2.0 / p
    x = a * math.copysign(abs(ct) ** e, ct)
    y = b * math.copysign(abs(st) ** e, st)
    return x, y


def superellipse_normal(theta, a, b, p=SUP_P):
    """Outward unit 2D normal on superellipse curve."""
    eps = 0.005
    x0, y0 = superellipse_pt(theta - eps, a, b, p)
    x1, y1 = superellipse_pt(theta + eps, a, b, p)
    tx, ty = x1 - x0, y1 - y0
    nx, ny = ty, -tx  # CCW curve -> outward normal
    ln = math.hypot(nx, ny) or 1.0
    return nx / ln, ny / ln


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


# ---------------------------------------------------------------------------
# Procedural weathered PBR textures (fast vectorized numpy -> PNG via Blender)
# ---------------------------------------------------------------------------
def _value_noise(h, w, gh, gw, seed):
    rng = np.random.default_rng(seed)
    grid = rng.random((gh + 1, gw + 1), dtype=np.float32)
    grid[-1, :] = grid[0, :]
    grid[:, -1] = grid[:, 0]
    ys = np.linspace(0, gh, h, endpoint=False)
    xs = np.linspace(0, gw, w, endpoint=False)
    y0 = np.floor(ys).astype(int)
    x0 = np.floor(xs).astype(int)
    fy = (ys - y0)[:, None]
    fx = (xs - x0)[None, :]
    sy = fy * fy * (3 - 2 * fy)
    sx = fx * fx * (3 - 2 * fx)
    c00 = grid[y0[:, None], x0[None, :]]
    c10 = grid[y0[:, None], x0[None, :] + 1]
    c01 = grid[y0[:, None] + 1, x0[None, :]]
    c11 = grid[y0[:, None] + 1, x0[None, :] + 1]
    top = c00 + (c10 - c00) * sx
    bot = c01 + (c11 - c01) * sx
    return top + (bot - top) * sy


def _fbm(h, w, seed=1):
    n = (
        0.50 * _value_noise(h, w, 6, 6, seed)
        + 0.28 * _value_noise(h, w, 14, 14, seed + 7)
        + 0.14 * _value_noise(h, w, 32, 32, seed + 19)
        + 0.08 * _value_noise(h, w, 72, 72, seed + 37)
    )
    return np.clip(n, 0.0, 1.0)


def _save_rgba(name, rgb):
    os.makedirs(TEX_DIR, exist_ok=True)
    path = os.path.join(TEX_DIR, name)
    h, w, _ = rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :3] = np.clip(rgb, 0.0, 1.0)
    # Flip vertically because Blender image pixels start bottom-left
    img = bpy.data.images.get(name)
    if img is not None:
        bpy.data.images.remove(img)
    img = bpy.data.images.new(name, width=w, height=h, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return path


def generate_weathered_textures():
    """Generates authentic 49-year-old monsoon-stained Kozhikode stadium textures."""
    # 1. Weathered monsoon-blackened outer concrete (vertical rain drips + algae patches!)
    h, w = 512, 512
    n1 = _fbm(h, w, seed=11)
    streaks = _value_noise(h, w, 2, 48, seed=23)
    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None]  # 0=bottom, 1=top
    top_grime = np.clip((yy - 0.18) * 1.15, 0.0, 1.0) * (0.45 + 0.85 * streaks)
    moss = np.clip((top_grime + 0.48 * n1 - 0.56) * 2.1, 0.0, 1.0)
    base = np.zeros((h, w, 3), dtype=np.float32)
    base[:, :, 0] = 0.72 - 0.14 * n1 - 0.50 * moss
    base[:, :, 1] = 0.71 - 0.13 * n1 - 0.47 * moss
    base[:, :, 2] = 0.67 - 0.12 * n1 - 0.46 * moss
    _save_rgba("ems_concrete_weathered.png", base)

    # 2. Old blackened bare-concrete gallery tiers (dark algae steps + pale worn seat tops)
    rows = 16
    row_phase = (yy * rows) % 1.0
    riser_dark = np.where(row_phase < 0.48, 0.68, 1.02)
    n2 = _fbm(h, w, seed=31)
    streak2 = _value_noise(h, w, 3, 40, seed=41)
    algae = np.clip((0.55 * n2 + 0.60 * streak2 - 0.45) * 1.9, 0.0, 1.0)
    g = np.zeros((h, w, 3), dtype=np.float32)
    g[:, :, 0] = (0.56 - 0.30 * algae - 0.08 * n2) * riser_dark
    g[:, :, 1] = (0.55 - 0.28 * algae - 0.08 * n2) * riser_dark
    g[:, :, 2] = (0.52 - 0.27 * algae - 0.07 * n2) * riser_dark
    _save_rgba("ems_gallery_grey_old.png", g)

    # 3. Faded oxidized terracotta-red concrete gallery tiers (matches photo #3!)
    r = np.zeros((h, w, 3), dtype=np.float32)
    fade = _fbm(h, w, seed=53)
    algae_r = np.clip((0.52 * fade + 0.58 * streak2 - 0.56) * 2.0, 0.0, 1.0)
    r[:, :, 0] = (0.58 - 0.12 * fade - 0.34 * algae_r) * riser_dark
    r[:, :, 1] = (0.29 - 0.06 * fade - 0.14 * algae_r) * riser_dark
    r[:, :, 2] = (0.22 - 0.05 * fade - 0.10 * algae_r) * riser_dark
    _save_rgba("ems_gallery_red_old.png", r)

    # 4. Aged dark charcoal & rust-streaked corrugated pavilion roof (matches photo #1!)
    xx = np.linspace(0, 1, w, dtype=np.float32)[None, :]
    ribs = 0.82 + 0.18 * np.sin(xx * 2 * math.pi * 64.0)
    nr = _fbm(h, w, seed=67)
    rust = np.clip((nr + 0.45 * _value_noise(h, w, 3, 28, seed=71) - 0.72) * 2.6, 0.0, 1.0)
    rf = np.zeros((h, w, 3), dtype=np.float32)
    rf[:, :, 0] = (0.17 + 0.24 * rust + 0.09 * nr) * ribs
    rf[:, :, 1] = (0.17 + 0.09 * rust + 0.09 * nr) * ribs
    rf[:, :, 2] = (0.16 + 0.02 * rust + 0.08 * nr) * ribs
    _save_rgba("ems_roof_corrugated_old.png", rf)

    # 5. Dusty Kozhikode reddish-orange laterite earth track ring (matches photo #2!)
    nl = _fbm(h, w, seed=83)
    nl2 = _value_noise(h, w, 24, 24, seed=97)
    lt = np.zeros((h, w, 3), dtype=np.float32)
    lt[:, :, 0] = 0.56 - 0.18 * nl + 0.06 * nl2
    lt[:, :, 1] = 0.30 - 0.10 * nl + 0.04 * nl2
    lt[:, :, 2] = 0.16 - 0.06 * nl + 0.02 * nl2
    _save_rgba("ems_laterite_track.png", lt)

    # 6. Lush natural grass football pitch with mowed stripes, subtle wear & crisp FIFA white lines!
    ph, pw = 512, 1024
    py = np.linspace(-34.0, 34.0, ph, dtype=np.float32)[:, None]
    px = np.linspace(-52.5, 52.5, pw, dtype=np.float32)[None, :]
    ng = _fbm(ph, pw, seed=101)
    stripes = np.where(((np.floor((px + 52.5) / 7.5)) % 2) == 0, 1.06, 0.94)
    # Slight dry wear around center & penalty spots (authentic old stadium!)
    wear = np.exp(-((px / 14.0) ** 2 + (py / 10.0) ** 2)) * 0.25
    wear += np.exp(-(((np.abs(px) - 43.0) / 8.0) ** 2 + (py / 10.0) ** 2)) * 0.30
    wear = np.clip(wear * (0.6 + 0.7 * ng), 0.0, 0.45)

    pitch = np.zeros((ph, pw, 3), dtype=np.float32)
    pitch[:, :, 0] = (0.24 + 0.10 * ng + 0.18 * wear) * stripes
    pitch[:, :, 1] = (0.46 + 0.12 * ng - 0.04 * wear) * stripes
    pitch[:, :, 2] = (0.14 + 0.04 * ng + 0.04 * wear) * stripes

    # FIFA white pitch markings (105m x 68m)
    lw = 0.34
    white = np.zeros((ph, pw), dtype=bool)
    # Touchlines & goal lines
    white |= (np.abs(np.abs(px) - 51.0) < lw) & (np.abs(py) <= 32.5 + lw)
    white |= (np.abs(np.abs(py) - 32.5) < lw) & (np.abs(px) <= 51.0 + lw)
    # Halfway line & center circle (r = 9.15m)
    white |= (np.abs(px) < lw * 0.9) & (np.abs(py) <= 32.5)
    cdist = np.hypot(px, py)
    white |= np.abs(cdist - 9.15) < lw
    white |= cdist < 0.65
    # Penalty boxes (16.5m deep x 40.3m wide) & goal boxes (5.5m x 18.3m)
    ax = np.abs(px)
    ay = np.abs(py)
    white |= (np.abs(ax - (51.0 - 16.5)) < lw) & (ay <= 20.15 + lw)
    white |= (np.abs(ay - 20.15) < lw) & (ax >= 51.0 - 16.5) & (ax <= 51.0)
    white |= (np.abs(ax - (51.0 - 5.5)) < lw) & (ay <= 9.15 + lw)
    white |= (np.abs(ay - 9.15) < lw) & (ax >= 51.0 - 5.5) & (ax <= 51.0)
    # Penalty arcs
    pdist = np.hypot(ax - (51.0 - 11.0), ay)
    white |= (np.abs(pdist - 9.15) < lw) & (ax < 51.0 - 16.5)
    white |= pdist < 0.55

    pitch[white] = np.array([0.86, 0.85, 0.80], dtype=np.float32)
    _save_rgba("ems_pitch_turf.png", pitch)


# ---------------------------------------------------------------------------
# Material & Mesh Helpers
# ---------------------------------------------------------------------------
def make_mat(name, rgba, metallic=0.0, roughness=0.72, coat=0.0, emission=None, emission_strength=0.0):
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
                bsdf.inputs["Transmission Weight"].default_value = 0.55
        if emission is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emission
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def make_tex_mat(name, png_name, roughness=0.78, metallic=0.0, emission_strength=0.0):
    mat = make_mat(name, (1, 1, 1, 1), metallic=metallic, roughness=roughness)
    path = os.path.join(TEX_DIR, png_name)
    if not os.path.exists(path):
        print(f"[WARN] Missing texture: {path}")
        return mat
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(path, check_existing=True)
    img.pack()
    tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if emission_strength > 0.0 and "Emission Color" in bsdf.inputs:
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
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
    return obj


def add_box(name, loc, size, rot=(0, 0, 0), mat=None, parent=None, uv_scale=None):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv = bm.loops.layers.uv.new("UVMap")
    sx, sy, sz = size
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if uv_scale is not None:
                u_sc, v_sc = uv_scale
                if ax >= ay and ax >= az:
                    u = (co.y + sy * 0.5) / u_sc
                    v = (co.z + sz * 0.5) / v_sc
                elif ay >= ax and ay >= az:
                    u = (co.x + sx * 0.5) / u_sc
                    v = (co.z + sz * 0.5) / v_sc
                else:
                    u = (co.x + sx * 0.5) / u_sc
                    v = (co.y + sy * 0.5) / v_sc
            else:
                if ax >= ay and ax >= az:
                    u = (co.y + sy * 0.5) / max(sy, 0.01)
                    v = (co.z + sz * 0.5) / max(sz, 0.01)
                elif ay >= ax and ay >= az:
                    u = (co.x + sx * 0.5) / max(sx, 0.01)
                    v = (co.z + sz * 0.5) / max(sz, 0.01)
                else:
                    u = (co.x + sx * 0.5) / max(sx, 0.01)
                    v = (co.y + sy * 0.5) / max(sy, 0.01)
            loop[uv].uv = (u, v)
    return make_mesh(name, bm, mat, parent, loc, rot, smooth=False)


def add_cyl(name, loc, r1, r2, depth, rot=(0, 0, 0), mat=None, parent=None, segs=12):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, loc, rot, smooth=False)


def add_uv_quad(name, verts4, uvs4, mat, parent):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new(v) for v in verts4]
    f = bm.faces.new(vs)
    for loop, coord in zip(f.loops, uvs4):
        loop[uv].uv = coord
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return make_mesh(name, bm, mat, parent, smooth=False)


def _add_strip_quad(bm, uv, p0, p1, p2, p3, u0, u1, v0, v1):
    vs = [bm.verts.new(p0), bm.verts.new(p1), bm.verts.new(p2), bm.verts.new(p3)]
    f = bm.faces.new(vs)
    for loop, coord in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
        loop[uv].uv = coord


def _add_strut(bm, p0, p1, radius, segs=6):
    """Adds a solid cylinder strut connecting exact 3D points p0 -> p1 into bmesh bm."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    diff = v1 - v0
    ln = diff.length
    if ln < 1e-4:
        return
    g = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=radius, radius2=radius, depth=ln)
    rot_m = diff.normalized().to_track_quat('Z', 'X').to_matrix()
    bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=rot_m, verts=g["verts"])
    bmesh.ops.translate(bm, vec=(v0 + v1) * 0.5, verts=g["verts"])


def _add_bmesh_box(bm, loc, size, rot_euler=None):
    g = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=g["verts"])
    if rot_euler is not None:
        from mathutils import Euler
        bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Euler(rot_euler).to_matrix(), verts=g["verts"])
    bmesh.ops.translate(bm, vec=Vector(loc), verts=g["verts"])


def _add_uv_quad_world(bm, uv, p0, p1, p2, p3, u0=0, u1=1, v0=0, v1=1):
    _add_strip_quad(bm, uv, p0, p1, p2, p3, u0, u1, v0, v1)


def _in_ang(deg, lo, hi):
    d = deg % 360.0
    lo_m = lo % 360.0
    hi_m = hi % 360.0
    if lo_m <= hi_m:
        return lo_m <= d <= hi_m
    return d >= lo_m or d <= hi_m


# ---------------------------------------------------------------------------
# Stadium Sections
# ---------------------------------------------------------------------------
def build_pitch_and_laterite_apron(parent, mats):
    """Natural grass FIFA pitch (105m x 68m) + dusty Kerala laterite dirt ring + goals + ad boards."""
    # Wide flat ground base under entire stadium complex
    add_box("Stadium_GroundBase", (0.0, 0.0, -0.18), (190.0, 148.0, 0.36), mat=mats["asphalt_old"], parent=parent)

    # Dusty reddish-orange laterite oval ring inside bowl
    bm_l = bmesh.new()
    uv_l = bm_l.loops.layers.uv.new("UVMap")
    ring_vs = []
    for i in range(BOWL_SEGS):
        th = 2.0 * math.pi * i / BOWL_SEGS
        x, y = superellipse_pt(th, A_IN + 0.5, B_IN + 0.5)
        ring_vs.append(bm_l.verts.new((x, y, 0.015)))
    f = bm_l.faces.new(ring_vs)
    for loop in f.loops:
        co = loop.vert.co
        loop[uv_l].uv = ((co.x + A_IN) / 42.0, (co.y + B_IN) / 42.0)
    bmesh.ops.recalc_face_normals(bm_l, faces=bm_l.faces)
    make_mesh("Stadium_LateriteApron", bm_l, mats["tex_laterite"], parent, smooth=False)

    # Lush natural grass pitch (105m x 68m) slightly raised at Z=0.04, normal UP (+Z)
    add_uv_quad(
        "Stadium_PitchTurf",
        [(-52.5, -34.0, 0.04), (52.5, -34.0, 0.04), (52.5, 34.0, 0.04), (-52.5, 34.0, 0.04)],
        [(0, 0), (1, 0), (1, 1), (0, 1)],
        mats["tex_pitch"],
        parent,
    )

    # Football goalposts + semi-transparent nets at West (-51.0) and East (+51.0) goal lines
    for sgn, label in ((-1, "West"), (1, "East")):
        gx = sgn * 51.0
        bx = sgn * 53.0
        # Posts & crossbar (FIFA 7.32m wide x 2.44m tall)
        add_cyl(f"GoalPostL_{label}", (gx, -3.66, 1.26), 0.08, 0.08, 2.48, mat=mats["goal_white"], parent=parent, segs=10)
        add_cyl(f"GoalPostR_{label}", (gx,  3.66, 1.26), 0.08, 0.08, 2.48, mat=mats["goal_white"], parent=parent, segs=10)
        add_cyl(f"GoalCrossbar_{label}", (gx, 0.0, 2.48), 0.08, 0.08, 7.46, (math.radians(90), 0, 0), mats["goal_white"], parent, segs=10)
        # Rear net stanchions
        for sy in (-3.66, 3.66):
            add_cyl(f"GoalBackP_{label}_{sy:.1f}", (bx, sy, 1.26), 0.05, 0.05, 2.48, mat=mats["goal_white"], parent=parent, segs=8)
            add_cyl(f"GoalTopBar_{label}_{sy:.1f}", (gx + sgn * 1.0, sy, 2.48), 0.05, 0.05, 2.05, (0, math.radians(90), 0), mats["goal_white"], parent, segs=8)
        # Goal net panels (semi-transparent white)
        add_uv_quad(f"GoalNetBack_{label}", [(bx, -3.66, 0.06), (bx, 3.66, 0.06), (bx, 3.66, 2.48), (bx, -3.66, 2.48)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["net_white"], parent)
        add_uv_quad(f"GoalNetTop_{label}", [(gx, -3.66, 2.48), (bx, -3.66, 2.48), (bx, 3.66, 2.48), (gx, 3.66, 2.48)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["net_white"], parent)

    # Low weathered advertising boards wrapping pitch margin (matches photo #2!)
    bm_ad = bmesh.new()
    uv_ad = bm_ad.loops.layers.uv.new("UVMap")
    # South & North touchline runs (leave tunnel gap on West & East ends)
    for sy, flip in ((-35.6, False), (35.6, True)):
        for i in range(10):
            x0 = -50.0 + i * 10.0
            x1 = x0 + 9.8
            if flip:
                _add_strip_quad(bm_ad, uv_ad, (x1, sy, 0.04), (x0, sy, 0.04), (x0, sy, 0.98), (x1, sy, 0.98), 0, 1, 0, 1)
            else:
                _add_strip_quad(bm_ad, uv_ad, (x0, sy, 0.04), (x1, sy, 0.04), (x1, sy, 0.98), (x0, sy, 0.98), 0, 1, 0, 1)
    for sx, flip in ((-53.2, True), (53.2, False)):
        for i in range(6):
            y0 = -30.0 + i * 10.0
            y1 = y0 + 9.8
            if flip:
                _add_strip_quad(bm_ad, uv_ad, (sx, y0, 0.04), (sx, y1, 0.04), (sx, y1, 0.98), (sx, y0, 0.98), 0, 1, 0, 1)
            else:
                _add_strip_quad(bm_ad, uv_ad, (sx, y1, 0.04), (sx, y0, 0.04), (sx, y0, 0.98), (sx, y1, 0.98), 0, 1, 0, 1)
    bmesh.ops.recalc_face_normals(bm_ad, faces=bm_ad.faces)
    make_mesh("Stadium_AdBoards", bm_ad, mats["tex_ad_board"], parent, smooth=False)

    # Corner flags
    for fx in (-51.0, 51.0):
        for fy in (-32.5, 32.5):
            add_cyl(f"CornerFlag_{fx:.0f}_{fy:.0f}", (fx, fy, 0.78), 0.025, 0.025, 1.50, mat=mats["goal_white"], parent=parent, segs=6)
            add_box(f"CornerPennant_{fx:.0f}_{fy:.0f}", (fx + (0.22 if fx < 0 else -0.22), fy, 1.38), (0.42, 0.02, 0.28), mat=mats["chair_red"], parent=parent)

    # Two team dugout benches on North touchline (classic blue/weathered white canopies)
    for dx in (-12.0, 12.0):
        add_box(f"Dugout_Back_{dx:.0f}", (dx, 38.2, 1.05), (6.4, 0.14, 2.0), mat=mats["concrete_old_mat"], parent=parent)
        add_box(f"Dugout_Roof_{dx:.0f}", (dx, 37.5, 2.08), (6.6, 1.75, 0.12), (math.radians(-10), 0, 0), mats["roof_rust"], parent)
        add_box(f"Dugout_Seat_{dx:.0f}", (dx, 37.7, 0.48), (5.8, 0.48, 0.10), mat=mats["chair_red"], parent=parent)

    # Iconic temporary red plastic chair rows on the South laterite apron (matches photo #2!)
    for row_idx, ry in enumerate((-38.2, -39.6, -41.0)):
        add_box(f"TempChairDeck_{row_idx}", (0.0, ry, 0.06 + row_idx * 0.10), (42.0, 1.10, 0.12 + row_idx * 0.18), mat=mats["corrugated_deck"], parent=parent)
        bm_ch = bmesh.new()
        for cx in range(-19, 20, 2):
            mat_x = float(cx) + (0.4 if row_idx % 2 else -0.2)
            cz = 0.34 + row_idx * 0.19
            # Seat + backrest batched into one lightweight mesh per row
            g1 = bmesh.ops.create_cube(bm_ch, size=1.0)
            bmesh.ops.scale(bm_ch, vec=Vector((0.46, 0.44, 0.08)), verts=g1["verts"])
            bmesh.ops.translate(bm_ch, vec=Vector((mat_x, ry, cz)), verts=g1["verts"])
            g2 = bmesh.ops.create_cube(bm_ch, size=1.0)
            bmesh.ops.scale(bm_ch, vec=Vector((0.46, 0.07, 0.46)), verts=g2["verts"])
            bmesh.ops.translate(bm_ch, vec=Vector((mat_x, ry - 0.19, cz + 0.25)), verts=g2["verts"])
        bmesh.ops.recalc_face_normals(bm_ch, faces=bm_ch.faces)
        make_mesh(f"TempChairs_Row_{row_idx}", bm_ch, mats["chair_red"], parent, smooth=False)


def build_gallery_bowl_and_fins(parent, mats):
    """
    Asymmetric weathered concrete stadium bowl around the pitch:
      - Lower & upper stepped concrete seating tiers (alternating weathered grey & terracotta-red bays!)
      - Faded blue mid-tier sponsor ribbon + white tubular pitch-side safety railings
      - Signature rhythmic ring of curved outer concrete buttress fins (photo #1 & #3!)
      - Ground-level street-facing Kerala commercial shopfront arcade wrapping South/East sides
      - Walkable open gate gaps at South Entrance & West Tunnel.
    """
    bm_grey = bmesh.new(); uv_grey = bm_grey.loops.layers.uv.new("UVMap")
    bm_red = bmesh.new(); uv_red = bm_red.loops.layers.uv.new("UVMap")
    bm_conc = bmesh.new(); uv_conc = bm_conc.loops.layers.uv.new("UVMap")
    bm_rib = bmesh.new(); uv_rib = bm_rib.loops.layers.uv.new("UVMap")
    bm_shop = bmesh.new(); uv_shop = bm_shop.loops.layers.uv.new("UVMap")
    bm_rail = bmesh.new()

    d_low = 8.4
    d_walk = 10.0
    d_up = 18.6
    z_front = 1.40
    z_mid = 5.60
    z_up_base = 6.20
    z_top = 10.90

    for i in range(BOWL_SEGS):
        th0 = 2.0 * math.pi * i / BOWL_SEGS
        th1 = 2.0 * math.pi * (i + 1) / BOWL_SEGS
        deg = math.degrees(0.5 * (th0 + th1)) % 360.0

        # Open pitch-level players' tunnel bay on West center (segments 39 & 40), South gate (265..275)
        is_west_pav = _in_ang(deg, 150, 210)
        is_west_tunnel = i in (39, 40)
        is_nw_raised = _in_ang(deg, 114, 145)
        is_south_gate = _in_ang(deg, 265, 275)

        x0, y0 = superellipse_pt(th0, A_IN, B_IN)
        x1, y1 = superellipse_pt(th1, A_IN, B_IN)
        n0 = superellipse_normal(th0, A_IN, B_IN)
        n1 = superellipse_normal(th1, A_IN, B_IN)

        def pt(base_xy, norm, off, z):
            return (base_xy[0] + norm[0] * off, base_xy[1] + norm[1] * off, z)

        p_f0_b = pt((x0, y0), n0, 0.0, 0.0)
        p_f1_b = pt((x1, y1), n1, 0.0, 0.0)
        p_f0_t = pt((x0, y0), n0, 0.0, z_front)
        p_f1_t = pt((x1, y1), n1, 0.0, z_front)

        # Low pitch-side weathered concrete wall + white tubular railing (matches photo #2!)
        if not is_south_gate and not is_west_tunnel:
            _add_strip_quad(bm_conc, uv_conc, p_f1_b, p_f0_b, p_f0_t, p_f1_t, 0, 1, 0, 0.35)
            # Top coping + horizontal rail tube
            g_top = bmesh.ops.create_cube(bm_rail, size=1.0)
            seg_len = math.hypot(x1 - x0, y1 - y0)
            mid_x, mid_y = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
            ang = math.atan2(y1 - y0, x1 - x0)
            bmesh.ops.scale(bm_rail, vec=Vector((seg_len + 0.06, 0.09, 0.09)), verts=g_top["verts"])
            bmesh.ops.rotate(bm_rail, cent=(0, 0, 0), matrix=Vector((1, 0, 0)).to_track_quat('X', 'Z').to_matrix(), verts=g_top["verts"])
            rot_m = __import__("mathutils").Matrix.Rotation(ang, 3, 'Z')
            bmesh.ops.rotate(bm_rail, cent=(0, 0, 0), matrix=rot_m, verts=g_top["verts"])
            bmesh.ops.translate(bm_rail, vec=Vector((mid_x, mid_y, z_front + 0.62)), verts=g_top["verts"])
            g_mid = bmesh.ops.create_cube(bm_rail, size=1.0)
            bmesh.ops.scale(bm_rail, vec=Vector((seg_len + 0.06, 0.07, 0.07)), verts=g_mid["verts"])
            bmesh.ops.rotate(bm_rail, cent=(0, 0, 0), matrix=rot_m, verts=g_mid["verts"])
            bmesh.ops.translate(bm_rail, vec=Vector((mid_x, mid_y, z_front + 0.34)), verts=g_mid["verts"])
            g_post = bmesh.ops.create_cube(bm_rail, size=1.0)
            bmesh.ops.scale(bm_rail, vec=Vector((0.10, 0.10, 0.70)), verts=g_post["verts"])
            bmesh.ops.translate(bm_rail, vec=Vector((x0, y0, z_front + 0.34)), verts=g_post["verts"])

        # Choose alternating weathered terracotta-red & blackened-grey seating blocks (matches photo #3!)
        block_idx = i // 5
        use_red = (not is_west_pav) and (not is_nw_raised) and (block_idx % 2 == 1) and _in_ang(deg, 320, 110)
        bm_t, uv_t = (bm_red, uv_red) if use_red else (bm_grey, uv_grey)

        # Lower gallery tier (skip South Gate & West Players' Tunnel / Dressing Room complex bay!)
        l0_t = pt((x0, y0), n0, d_low, z_mid)
        l1_t = pt((x1, y1), n1, d_low, z_mid)
        if not is_south_gate and not is_west_tunnel:
            _add_strip_quad(bm_t, uv_t, p_f1_t, p_f0_t, l0_t, l1_t, 0, 1, 0, 1)

        # Mid-tier walkway (UP) + faded blue sponsor ribbon (INWARD toward pitch!)
        w0 = pt((x0, y0), n0, d_walk, z_mid)
        w1 = pt((x1, y1), n1, d_walk, z_mid)
        u0_b = pt((x0, y0), n0, d_walk, z_up_base + 0.32)
        u1_b = pt((x1, y1), n1, d_walk, z_up_base + 0.32)
        _add_strip_quad(bm_conc, uv_conc, l1_t, l0_t, w0, w1, 0, 1, 0, 0.25)
        if not is_west_pav:
            _add_strip_quad(bm_rib, uv_rib, w1, w0, u0_b, u1_b, 0, 0.5, 0, 1)

        # Upper gallery tier (UP + INWARD toward pitch; taller on NW 2-tier block from photo #1!)
        z_crest = z_top + (2.6 if is_nw_raised else 0.0)
        u0_t = pt((x0, y0), n0, d_up, z_crest)
        u1_t = pt((x1, y1), n1, d_up, z_crest)
        _add_strip_quad(bm_t, uv_t, u1_b, u0_b, u0_t, u1_t, 0, 1, 0, 1)

        # Outer crest blackened concrete wall (Z = 5.4..z_crest+1.25)
        ow0_b = pt((x0, y0), n0, d_up, 0.0 if (is_nw_raised or is_west_pav) else 5.2)
        ow1_b = pt((x1, y1), n1, d_up, 0.0 if (is_nw_raised or is_west_pav) else 5.2)
        ow0_t = pt((x0, y0), n0, d_up, z_crest + 1.25)
        ow1_t = pt((x1, y1), n1, d_up, z_crest + 1.25)
        _add_strip_quad(bm_conc, uv_conc, ow0_b, ow1_b, ow1_t, ow0_t, 0, 1, 0, 1)
        # Inner crest parapet thickness cap
        ic0 = pt((x0, y0), n0, d_up - 0.55, z_crest + 1.25)
        ic1 = pt((x1, y1), n1, d_up - 0.55, z_crest + 1.25)
        _add_strip_quad(bm_conc, uv_conc, ow0_t, ow1_t, ic1, ic0, 0, 1, 0.85, 1.0)
        _add_strip_quad(bm_conc, uv_conc, ic0, ic1, u1_t, u0_t, 0, 1, 0.70, 0.95)

        # Street-level commercial shopfront arcade wrapping South, East & North-East perimeter (photo #1 & #3!)
        if not is_west_pav and not is_nw_raised and not is_south_gate:
            sh0_b = pt((x0, y0), n0, d_up + 0.15, 0.0)
            sh1_b = pt((x1, y1), n1, d_up + 0.15, 0.0)
            sh0_t = pt((x0, y0), n0, d_up + 0.15, 5.20)
            sh1_t = pt((x1, y1), n1, d_up + 0.15, 5.20)
            _add_strip_quad(bm_shop, uv_shop, sh0_b, sh1_b, sh1_t, sh0_t, 0, 0.5, 0, 1)
            # Continuous projecting concrete arcade cornice ledge separating shops from fins above (Z=5.20..5.60)
            c0_b = pt((x0, y0), n0, d_up + 0.15, 5.20)
            c1_b = pt((x1, y1), n1, d_up + 0.15, 5.20)
            c0_o = pt((x0, y0), n0, d_up + 1.05, 5.20)
            c1_o = pt((x1, y1), n1, d_up + 1.05, 5.20)
            c0_ot = pt((x0, y0), n0, d_up + 1.05, 5.58)
            c1_ot = pt((x1, y1), n1, d_up + 1.05, 5.58)
            _add_strip_quad(bm_conc, uv_conc, c0_o, c1_o, c1_ot, c0_ot, 0, 0.4, 0.7, 1.0)
            _add_strip_quad(bm_conc, uv_conc, c0_ot, c1_ot, c1_b, c0_b, 0, 0.4, 0.6, 0.85)

        # Signature rhythmic exterior vertical concrete BUTTRESS FIN RIBS sitting cleanly ABOVE shop cornice (Z=5.55..12.6!)
        if ((not is_west_pav) and _in_ang(deg, 215, 360) and not is_south_gate) or (i % 2 == 0 and _in_ang(deg, 0, 115)):
            fin_x, fin_y = pt((x0, y0), n0, d_up + 0.95, 0.0)[:2]
            ang_f = math.atan2(n0[1], n0[0])
            rot_f = (0.0, 0.0, ang_f)
            add_box(f"OuterFin_{i}", (fin_x, fin_y, 9.05), (1.95, 0.42, 7.0), rot_f, mats["tex_concrete"], parent)
            add_box(f"OuterFinCap_{i}", (fin_x, fin_y, 12.65), (2.20, 0.48, 0.48), (0.0, math.radians(-14), ang_f), mats["tex_concrete"], parent)

    for bm_cur, nm, mat in (
        (bm_grey, "Stadium_Gallery_GreyWeathered", mats["tex_gallery_grey"]),
        (bm_red, "Stadium_Gallery_RedWeathered", mats["tex_gallery_red"]),
        (bm_conc, "Stadium_OuterWalls_Weathered", mats["tex_concrete"]),
        (bm_rib, "Stadium_SponsorRibbon_Blue", mats["tex_blue_ribbon"]),
        (bm_shop, "Stadium_StreetShops_Arcade", mats["tex_shops"]),
    ):
        # Preserve exact verified face normals (pitch-inward / sky-upward / street-outward) without flipping open shells!
        bm_cur.normal_update()
        make_mesh(nm, bm_cur, mat, parent, smooth=False)

    bmesh.ops.recalc_face_normals(bm_rail, faces=bm_rail.faces)
    make_mesh("Stadium_PitchRailings_White", bm_rail, mats["rail_white"], parent, smooth=False)


def build_west_covered_pavilion(parent, mats):
    """
    Iconic 1977 West Covered Grandstand (photo #1 upper-left!):
      - Massive dark charcoal/rust-streaked corrugated roof overhanging the upper tiers
      - Rusted brick-red gable end walls
      - Projecting weathered white VIP / Media Broadcast Press Box
      - Steel roof support columns & open pitch-level players' tunnel!
    """
    cx = -74.5
    # Massive sloping dark charcoal/rusted corrugated roof overhanging pitch (+X higher at Z=17.0, rear -X lower at Z=14.1)
    add_box("WestPav_Roof", (cx - 0.8, 0.0, 15.6), (20.6, 62.0, 0.45), (0.0, math.radians(-8.5), 0.0), mats["tex_roof_old"], parent, uv_scale=(20.6, 20.6))
    # Corrugated roof underside dark fascia & steel truss purlins
    for py in range(-28, 30, 7):
        add_box(f"WestPav_Truss_{py}", (cx - 0.8, py, 14.98), (20.0, 0.45, 0.62), (0.0, math.radians(-8.5), 0.0), mats["steel_rusted"], parent)
        # Rear steel/concrete support columns
        add_box(f"WestPav_ColRear_{py}", (cx - 9.4, py, 7.1), (0.65, 0.65, 14.2), mat=mats["tex_concrete"], parent=parent)
        # Slender pitch-facing roof overhang columns (outside view obstruction)
        if abs(py) > 6:
            add_cyl(f"WestPav_ColFront_{py}", (cx + 7.0, py, 9.8), 0.22, 0.22, 12.4, mat=mats["steel_rusted"], parent=parent, segs=8)

    # Sloped rusted brick-red trapezoid gable end walls aligned cleanly under the roof slope!
    for sy in (-30.6, 30.6):
        bm_g = bmesh.new()
        uv_g = bm_g.loops.layers.uv.new("UVMap")
        v0 = bm_g.verts.new((cx - 10.6, sy - 0.30, 10.6))
        v1 = bm_g.verts.new((cx + 9.1,  sy - 0.30, 10.6))
        v2 = bm_g.verts.new((cx + 9.1,  sy - 0.30, 17.0))
        v3 = bm_g.verts.new((cx - 10.6, sy - 0.30, 14.1))
        v4 = bm_g.verts.new((cx - 10.6, sy + 0.30, 10.6))
        v5 = bm_g.verts.new((cx + 9.1,  sy + 0.30, 10.6))
        v6 = bm_g.verts.new((cx + 9.1,  sy + 0.30, 17.0))
        v7 = bm_g.verts.new((cx - 10.6, sy + 0.30, 14.1))
        for verts in ((v0, v1, v2, v3), (v7, v6, v5, v4), (v3, v2, v6, v7), (v4, v5, v1, v0), (v4, v0, v3, v7), (v1, v5, v6, v2)):
            f = bm_g.faces.new(verts)
            for l, c in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
                l[uv_g].uv = c
        bmesh.ops.recalc_face_normals(bm_g, faces=bm_g.faces)
        make_mesh(f"WestPav_GableWall_{sy:.0f}", bm_g, mats["rust_gable"], parent, smooth=False)

    # Projecting weathered white VIP / Broadcast Press Box tucked under upper roof (photo #1!)
    add_box("WestPav_PressBox", (cx + 1.8, -1.5, 11.4), (5.8, 12.5, 3.3), mat=mats["tex_concrete"], parent=parent)
    add_box("WestPav_PressWindows", (cx + 4.74, -1.5, 11.6), (0.14, 10.6, 1.55), mat=mats["glass_dark"], parent=parent)
    add_box("WestPav_PressRoofTrim", (cx + 2.0, -1.5, 13.15), (6.4, 13.1, 0.32), mat=mats["tex_concrete"], parent=parent)

    # Players' tunnel frame now leads into the full Dressing Room Complex (built in build_players_tunnel_and_dressing_rooms!)


def _build_dressing_room(tag, y_dir, mats, parent):
    """
    One realistic vintage 1977 Kerala stadium dressing room (Home: y_dir=-1, Away: y_dir=+1):
      X = -82.4..-72.0 (10.4 m deep), Y = 2.6..11.6 (9.0 m wide), Z = 0.03..3.68.
    """
    y_inner = y_dir * 2.6
    y_outer = y_dir * 11.6
    y_mid = y_dir * 7.1
    dado_mat = mats["dr_dado_home"] if y_dir < 0 else mats["dr_dado_away"]
    jersey_mats = (mats["jersey_yellow"], mats["jersey_green"], mats["jersey_red"]) if y_dir < 0 else (mats["jersey_blue"], mats["jersey_white"], mats["jersey_red"])
    door_mat = mats["tex_door_home"] if y_dir < 0 else mats["tex_door_away"]

    # Outer side & far walls (two-tone Kerala plaster: painted dado 0..1.35m + cream upper 1.35..3.68m)
    add_box(f"DR_{tag}_WallOuterD", (-77.2, y_outer, 0.70), (10.6, 0.24, 1.36), mat=dado_mat, parent=parent)
    add_box(f"DR_{tag}_WallOuterU", (-77.2, y_outer, 2.52), (10.6, 0.24, 2.32), mat=mats["dr_plaster"], parent=parent)
    add_box(f"DR_{tag}_WallBackD", (-82.4, y_mid, 0.70), (0.26, 9.2, 1.36), mat=dado_mat, parent=parent)
    add_box(f"DR_{tag}_WallBackU", (-82.4, y_mid, 2.52), (0.26, 9.2, 2.32), mat=mats["dr_plaster"], parent=parent)
    # Front wall facing pitch side (X = -72.0)
    add_box(f"DR_{tag}_WallFrontD", (-72.0, y_mid, 0.70), (0.26, 9.2, 1.36), mat=dado_mat, parent=parent)
    add_box(f"DR_{tag}_WallFrontU", (-72.0, y_mid, 2.52), (0.26, 9.2, 2.32), mat=mats["dr_plaster"], parent=parent)

    # Inner partition wall along tunnel lobby with wide 2.2m OPEN doorway (X = -78.3..-76.1)!
    add_box(f"DR_{tag}_PartL_D", (-80.35, y_inner, 0.70), (4.1, 0.22, 1.36), mat=dado_mat, parent=parent)
    add_box(f"DR_{tag}_PartL_U", (-80.35, y_inner, 2.52), (4.1, 0.22, 2.32), mat=mats["dr_plaster"], parent=parent)
    add_box(f"DR_{tag}_PartR_D", (-74.05, y_inner, 0.70), (4.1, 0.22, 1.36), mat=dado_mat, parent=parent)
    add_box(f"DR_{tag}_PartR_U", (-74.05, y_inner, 2.52), (4.1, 0.22, 2.32), mat=mats["dr_plaster"], parent=parent)
    add_box(f"DR_{tag}_DoorHeader", (-77.2, y_inner, 3.04), (2.2, 0.24, 1.28), mat=mats["dr_plaster"], parent=parent)
    # Dark teak door frame + propped-open wooden door leaf + nameplate above door facing lobby!
    for dx in (-78.26, -76.14):
        add_box(f"DR_{tag}_DoorJamb_{dx:.1f}", (dx, y_inner, 1.22), (0.10, 0.28, 2.40), mat=mats["wood_dark"], parent=parent)
    add_box(f"DR_{tag}_DoorOpen", (-76.22, y_inner + y_dir * 0.52, 1.20), (0.07, 1.02, 2.34), mat=mats["wood_mid"], parent=parent)
    sign_y = y_inner - y_dir * 0.14
    if y_dir < 0:
        # Facing +Y into central lobby
        add_uv_quad(f"DR_{tag}_Sign", [(-76.35, sign_y, 2.52), (-78.05, sign_y, 2.52), (-78.05, sign_y, 3.05), (-76.35, sign_y, 3.05)], [(0, 0), (1, 0), (1, 1), (0, 1)], door_mat, parent)
    else:
        # Facing -Y into central lobby
        add_uv_quad(f"DR_{tag}_Sign", [(-78.05, sign_y, 2.52), (-76.35, sign_y, 2.52), (-76.35, sign_y, 3.05), (-78.05, sign_y, 3.05)], [(0, 0), (1, 0), (1, 1), (0, 1)], door_mat, parent)

    # Built-in wooden locker cubbies & long timber bench along far West wall (X=-81.7)
    add_box(f"DR_{tag}_BenchBack", (-81.45, y_mid, 0.45), (0.72, 8.2, 0.08), mat=mats["wood_mid"], parent=parent)
    add_box(f"DR_{tag}_LockerBacking", (-82.22, y_mid, 1.15), (0.08, 8.2, 2.25), mat=mats["wood_dark"], parent=parent)
    add_box(f"DR_{tag}_LockerTop", (-81.90, y_mid, 2.22), (0.68, 8.2, 0.08), mat=mats["wood_dark"], parent=parent)
    add_box(f"DR_{tag}_LockerShelf", (-81.92, y_mid, 1.86), (0.62, 8.2, 0.06), mat=mats["wood_mid"], parent=parent)

    bm_div = bmesh.new()
    bm_bag = bmesh.new()
    bm_towel = bmesh.new()
    bm_boot = bmesh.new()
    j_bms = [bmesh.new(), bmesh.new(), bmesh.new()]

    for k in range(9):
        ky = y_dir * (3.1 + k * 0.92)
        _add_bmesh_box(bm_div, (-81.90, ky, 1.15), (0.64, 0.05, 2.20))
        if k < 8:
            cy = ky + y_dir * 0.46
            # Bench leg
            if k % 2 == 0:
                _add_bmesh_box(bm_div, (-81.20, cy, 0.22), (0.08, 0.08, 0.44))
            # Hanging football jersey on wooden hanger inside cubby
            jm = j_bms[k % 3]
            _add_bmesh_box(jm, (-82.06, cy, 1.38), (0.07, 0.44, 0.62))
            _add_bmesh_box(jm, (-82.06, cy - 0.25, 1.54), (0.07, 0.16, 0.24), (math.radians(22), 0, 0))
            _add_bmesh_box(jm, (-82.06, cy + 0.25, 1.54), (0.07, 0.16, 0.24), (math.radians(-22), 0, 0))
            # Kit bag on bench (alternating)
            if k % 2 == 0:
                _add_bmesh_box(bm_bag, (-81.48, cy, 0.62), (0.34, 0.50, 0.26))
            else:
                _add_bmesh_box(bm_towel, (-81.48, cy, 0.53), (0.28, 0.34, 0.08))
            # Pair of football boots under bench
            if k % 3 != 1:
                _add_bmesh_box(bm_boot, (-81.42, cy - 0.09, 0.09), (0.26, 0.10, 0.11))
                _add_bmesh_box(bm_boot, (-81.42, cy + 0.09, 0.09), (0.26, 0.10, 0.11))

    # Secondary bench along outer side wall (X=-80.5..-76.5)
    add_box(f"DR_{tag}_BenchSide", (-78.2, y_outer - y_dir * 0.65, 0.45), (5.0, 0.62, 0.08), mat=mats["wood_mid"], parent=parent)
    for lx in (-80.2, -78.2, -76.2):
        _add_bmesh_box(bm_div, (lx, y_outer - y_dir * 0.65, 0.22), (0.08, 0.52, 0.44))

    for b_cur, nm, m_cur in (
        (bm_div, f"DR_{tag}_LockerDivs", mats["wood_dark"]),
        (bm_bag, f"DR_{tag}_KitBags", mats["kit_bag"]),
        (bm_towel, f"DR_{tag}_Towels", mats["goal_white"]),
        (bm_boot, f"DR_{tag}_Boots", mats["dark_void"]),
    ):
        bmesh.ops.recalc_face_normals(b_cur, faces=b_cur.faces)
        make_mesh(nm, b_cur, m_cur, parent, smooth=False)
    for idx, jb in enumerate(j_bms):
        bmesh.ops.recalc_face_normals(jb, faces=jb.faces)
        make_mesh(f"DR_{tag}_Jerseys_{idx}", jb, jersey_mats[idx], parent, smooth=False)

    # Large framed Tactics Whiteboard mounted on front inner wall (X=-72.25 facing -X into room!)
    add_box(f"DR_{tag}_TacticsFrame", (-72.18, y_dir * 6.2, 1.92), (0.10, 2.95, 1.68), mat=mats["wood_dark"], parent=parent)
    add_uv_quad(
        f"DR_{tag}_TacticsBoard",
        [(-72.25, y_dir * 6.2 + 1.40, 1.15), (-72.25, y_dir * 6.2 - 1.40, 1.15), (-72.25, y_dir * 6.2 - 1.40, 2.69), (-72.25, y_dir * 6.2 + 1.40, 2.69)],
        [(0, 0), (1, 0), (1, 1), (0, 1)],
        mats["tex_tactics"],
        parent,
    )

    # Physio / First-Aid Massage Table near center of room + red medical kit box
    pt_x, pt_y = -76.5, y_dir * 6.8
    add_box(f"DR_{tag}_PhysioTop", (pt_x, pt_y, 0.78), (2.05, 0.82, 0.14), mat=mats["physio_vinyl"], parent=parent)
    add_box(f"DR_{tag}_PhysioTowel", (pt_x - 0.55, pt_y, 0.87), (0.68, 0.62, 0.04), mat=mats["goal_white"], parent=parent)
    add_box(f"DR_{tag}_FirstAid", (pt_x + 0.68, pt_y + y_dir * 0.15, 0.94), (0.36, 0.24, 0.18), mat=mats["chair_red"], parent=parent)
    for lx in (-0.88, 0.88):
        for ly in (-0.32, 0.32):
            add_box(f"DR_{tag}_PhysioLeg_{lx:.1f}_{ly:.1f}", (pt_x + lx, pt_y + ly, 0.37), (0.07, 0.07, 0.72), mat=mats["steel_rusted"], parent=parent)

    # Hydration wooden side table + 4 legs + blue water cooler drum + water bottles
    wt_x, wt_y = -73.0, y_dir * 3.7
    add_box(f"DR_{tag}_WaterTable", (wt_x, wt_y, 0.74), (0.78, 1.30, 0.06), mat=mats["wood_mid"], parent=parent)
    for lx in (-0.32, 0.32):
        for ly in (-0.56, 0.56):
            add_box(f"DR_{tag}_WaterLeg_{lx:.2f}_{ly:.2f}", (wt_x + lx, wt_y + ly, 0.36), (0.06, 0.06, 0.72), mat=mats["wood_dark"], parent=parent)
    add_cyl(f"DR_{tag}_Cooler", (wt_x, wt_y - y_dir * 0.25, 1.04), 0.22, 0.22, 0.56, mat=mats["cooler_blue"], parent=parent, segs=14)
    add_cyl(f"DR_{tag}_CoolerLid", (wt_x, wt_y - y_dir * 0.25, 1.34), 0.23, 0.23, 0.06, mat=mats["goal_white"], parent=parent, segs=14)
    for bi in (-0.12, 0.06, 0.24):
        add_cyl(f"DR_{tag}_Bottle_{bi:.2f}", (wt_x + bi * 0.4, wt_y + y_dir * (0.28 + bi * 0.5), 0.90), 0.045, 0.04, 0.24, mat=mats["bottle_cyan"], parent=parent, segs=8)

    # Tiled washroom & shower partition alcove (X=-74.6..-72.1, Y=y_dir*(9.0..11.5)) + cabinet base under sink
    sh_y = y_dir * 8.9
    add_box(f"DR_{tag}_ShowerWall", (-73.5, sh_y, 1.05), (2.8, 0.16, 2.10), mat=mats["wash_tile"], parent=parent)
    add_box(f"DR_{tag}_SinkCounter", (-72.55, y_dir * 10.2, 0.82), (0.65, 1.85, 0.12), mat=mats["wash_tile"], parent=parent)
    add_box(f"DR_{tag}_SinkBase", (-72.55, y_dir * 10.2, 0.40), (0.58, 1.75, 0.76), mat=mats["dr_plaster"], parent=parent)
    add_box(f"DR_{tag}_Mirror", (-72.18, y_dir * 10.2, 1.56), (0.04, 1.45, 0.92), mat=mats["mirror_mat"], parent=parent)
    add_cyl(f"DR_{tag}_ShowerPipe", (-74.6, y_outer - y_dir * 0.22, 1.75), 0.03, 0.03, 1.30, mat=mats["rail_white"], parent=parent, segs=8)

    # 2 vintage dark-brown 3-blade ceiling fans + recessed fluorescent tube lights
    for fx in (-79.5, -75.0):
        add_cyl(f"DR_{tag}_FanRod_{fx:.1f}", (fx, y_mid, 3.38), 0.025, 0.025, 0.56, mat=mats["wood_dark"], parent=parent, segs=8)
        add_cyl(f"DR_{tag}_FanHub_{fx:.1f}", (fx, y_mid, 3.06), 0.16, 0.16, 0.10, mat=mats["wood_dark"], parent=parent, segs=12)
        for ang_d in (0, 120, 240):
            ang = math.radians(ang_d)
            bx_f = fx + math.cos(ang) * 0.48
            by_f = y_mid + math.sin(ang) * 0.48
            add_box(f"DR_{tag}_FanBlade_{fx:.1f}_{ang_d}", (bx_f, by_f, 3.06), (0.72, 0.16, 0.02), (0, 0, ang), mats["wood_dark"], parent)
        add_box(f"DR_{tag}_TubeLight_{fx:.1f}", (fx, y_dir * 4.4, 3.60), (1.35, 0.18, 0.07), mat=mats["tube_glow"], parent=parent)
        add_box(f"DR_{tag}_TubeLightB_{fx:.1f}", (fx, y_dir * 9.5, 3.60), (1.35, 0.18, 0.07), mat=mats["tube_glow"], parent=parent)


def build_players_tunnel_and_dressing_rooms(parent, mats):
    """
    Full walkable underground/pitch-level Players' Tunnel & Dressing Room Complex tucked cleanly
    inside the West Covered Grandstand (X = -58.5..-82.4, Y = -11.8..+11.8, Z = 0.03..3.68)!
    """
    # Solid lower-stand closing wall flanking the open 5.6m archway (replaces skipped bowl segments 39 & 40)
    for sy_w in (-7.4, 7.4):
        add_box(f"WestTunnel_FrontWall_{sy_w:.1f}", (-64.6, sy_w, 2.80), (0.65, 9.2, 5.60), mat=mats["tex_concrete"], parent=parent)
    add_box("WestTunnel_ArchHeader", (-64.6, 0.0, 4.45), (0.72, 5.8, 2.30), mat=mats["tex_concrete"], parent=parent)
    # Concrete terrace deck bridging cleanly over the tunnel & dressing rooms (supports upper stand)
    add_box("WestTunnel_RoofDeck", (-73.5, 0.0, 4.70), (18.4, 24.4, 1.90), mat=mats["tex_concrete"], parent=parent)

    # Crisp Players' Tunnel header sign facing +X onto the football pitch!
    add_box("WestTunnel_SignBacking", (-64.15, 0.0, 3.92), (0.14, 4.80, 1.12), mat=mats["wood_dark"], parent=parent)
    add_uv_quad("WestTunnel_SignDecal", [(-64.05, -2.30, 3.42), (-64.05, 2.30, 3.42), (-64.05, 2.30, 4.42), (-64.05, -2.30, 4.42)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["tex_tunnel_sign"], parent)

    # Extendable weathered navy/maroon accordion canvas Players' Tunnel canopy (X=-58.6..-64.4)
    bm_can = bmesh.new()
    segs_c = 12
    hw = 2.35
    h_side = 1.95
    h_arch = 0.72
    x0, x1 = -58.6, -64.4
    for i in range(segs_c):
        a0 = math.pi * i / segs_c
        a1 = math.pi * (i + 1) / segs_c
        y0, z0 = math.cos(a0) * hw, h_side + math.sin(a0) * h_arch
        y1, z1 = math.cos(a1) * hw, h_side + math.sin(a1) * h_arch
        vs = [bm_can.verts.new((x0, y0, z0)), bm_can.verts.new((x1, y0, z0)), bm_can.verts.new((x1, y1, z1)), bm_can.verts.new((x0, y1, z1))]
        bm_can.faces.new(vs)
    for sy_c in (-hw, hw):
        vs = [bm_can.verts.new((x0, sy_c, 0.04)), bm_can.verts.new((x1, sy_c, 0.04)), bm_can.verts.new((x1, sy_c, h_side)), bm_can.verts.new((x0, sy_c, h_side))]
        bm_can.faces.new(vs)
    bmesh.ops.recalc_face_normals(bm_can, faces=bm_can.faces)
    make_mesh("TunnelCanopy_Cloth", bm_can, mats["tunnel_canvas"], parent, smooth=False)
    for rx in (-58.7, -60.1, -61.5, -62.9, -64.3):
        add_cyl(f"TunnelCanopy_RibL_{rx:.1f}", (rx, -hw, h_side * 0.5), 0.035, 0.035, h_side, mat=mats["rail_white"], parent=parent, segs=6)
        add_cyl(f"TunnelCanopy_RibR_{rx:.1f}", (rx,  hw, h_side * 0.5), 0.035, 0.035, h_side, mat=mats["rail_white"], parent=parent, segs=6)

    # Tiled concrete floor spanning ENTIRE tunnel canopy entry + corridor + central lobby + both dressing rooms!
    add_box("DressingComplex_Floor", (-70.6, 0.0, 0.015), (24.4, 24.0, 0.05), mat=mats["dr_floor_tile"], parent=parent)
    # Worn dark-green rubber stud-runner mat running from pitch edge straight into the central lobby!
    add_box("Tunnel_RubberRunner", (-67.6, 0.0, 0.045), (18.4, 2.40, 0.02), mat=mats["rubber_runner"], parent=parent)

    # Tunnel Corridor Walls (X = -64.6..-72.0, Y = -2.6..+2.6)
    for sy in (-2.6, 2.6):
        add_box(f"Tunnel_WallD_{sy:.1f}", (-68.3, sy, 0.70), (7.6, 0.24, 1.36), mat=mats["dr_dado_home"], parent=parent)
        add_box(f"Tunnel_WallU_{sy:.1f}", (-68.3, sy, 2.52), (7.6, 0.24, 2.32), mat=mats["dr_plaster"], parent=parent)
    # Framed vintage Kozhikode football heritage posters inside tunnel corridor (correct left-to-right UV orientation!)
    add_uv_quad("Tunnel_Poster_N", [(-67.6, 2.45, 1.50), (-69.1, 2.45, 1.50), (-69.1, 2.45, 2.75), (-67.6, 2.45, 2.75)], [(1, 0), (0, 0), (0, 1), (1, 1)], mats["tex_heritage"], parent)
    add_uv_quad("Tunnel_Poster_S", [(-69.1, -2.45, 1.50), (-67.6, -2.45, 1.50), (-67.6, -2.45, 2.75), (-69.1, -2.45, 2.75)], [(1, 0), (0, 0), (0, 1), (1, 1)], mats["tex_heritage"], parent)
    # Ceiling fluorescent tubes along tunnel & central lobby
    for lx in (-66.5, -69.5, -74.0, -78.5):
        add_box(f"Tunnel_TubeLight_{lx:.1f}", (lx, 0.0, 3.60), (1.35, 0.20, 0.08), mat=mats["tube_glow"], parent=parent)

    # Central Lobby rear wall (X=-82.4) with heavy steel double exit door + match ball rack + stretcher!
    add_box("Lobby_BackWallD", (-82.4, 0.0, 0.70), (0.26, 5.4, 1.36), mat=mats["dr_dado_home"], parent=parent)
    add_box("Lobby_BackWallU", (-82.4, 0.0, 2.52), (0.26, 5.4, 2.32), mat=mats["dr_plaster"], parent=parent)
    add_box("Lobby_RearSteelDoor", (-82.22, 0.0, 1.15), (0.10, 1.75, 2.28), mat=mats["steel_rusted"], parent=parent)
    add_uv_quad("Lobby_HeritagePlaque", [(-82.22, -1.95, 1.52), (-82.22, -1.05, 1.52), (-82.22, -1.05, 2.68), (-82.22, -1.95, 2.68)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["tex_heritage"], parent)
    # Match ball rack with 5 footballs!
    add_box("Lobby_BallRack", (-74.8, -2.15, 0.56), (1.45, 0.42, 0.06), mat=mats["steel_rusted"], parent=parent)
    for lx in (-75.45, -74.15):
        add_box(f"Lobby_RackLeg_{lx:.2f}", (lx, -2.15, 0.28), (0.06, 0.38, 0.56), mat=mats["steel_rusted"], parent=parent)
    for bi in range(5):
        bm_sp = bmesh.new()
        bmesh.ops.create_uvsphere(bm_sp, u_segments=10, v_segments=6, radius=0.115)
        bmesh.ops.recalc_face_normals(bm_sp, faces=bm_sp.faces)
        make_mesh(f"Lobby_Football_{bi}", bm_sp, mats["goal_white"], parent, (-75.32 + bi * 0.26, -2.15, 0.70), smooth=True)
    # Medical stretcher folded cleanly on floor against North lobby wall (with wall hooks)
    add_box("Lobby_Stretcher", (-74.8, 2.22, 0.72), (1.95, 0.14, 0.62), mat=mats["chair_red"], parent=parent)
    add_box("Lobby_StretcherPoleT", (-74.8, 2.22, 1.04), (2.25, 0.06, 0.06), mat=mats["rail_white"], parent=parent)
    add_box("Lobby_StretcherPoleB", (-74.8, 2.22, 0.40), (2.25, 0.06, 0.06), mat=mats["rail_white"], parent=parent)
    for sx_st in (-75.55, -74.05):
        add_box(f"Lobby_StretcherLeg_{sx_st:.2f}", (sx_st, 2.22, 0.20), (0.06, 0.12, 0.40), mat=mats["steel_rusted"], parent=parent)

    # Home (South, y_dir=-1) and Away (North, y_dir=+1) Dressing Rooms!
    _build_dressing_room("Home", -1, mats, parent)
    _build_dressing_room("Away",  1, mats, parent)


def build_south_entrance_and_corner_towers(parent, mats):
    """
    Signature South Street-Facing Commercial Box Towers & Malayalam EMS Signboard (photo #1 & #3!):
      - Main Entrance 3-story weathered box tower housing the open ground gate + iconic pink EMS sign
      - Two flanking corner 3-story weathered stairwell box towers (SW & SE) with balconies
    """
    # 1. Iconic South Main Entrance Tower (centered at X=0, Y=-66.0, open ground gate straight onto pitch!)
    # Left & right piers leaving a wide 7.2 m open pedestrian entrance gate at ground level (Z=0..4.2m)!
    add_box("SouthGate_PierL", (-6.2, -66.0, 5.8), (5.0, 7.6, 11.6), mat=mats["tex_concrete"], parent=parent)
    add_box("SouthGate_PierR", ( 6.2, -66.0, 5.8), (5.0, 7.6, 11.6), mat=mats["tex_concrete"], parent=parent)
    add_box("SouthGate_Upper", (0.0, -66.0, 8.2), (17.4, 7.8, 6.8), mat=mats["tex_concrete"], parent=parent)
    # Recessed weathered balcony corridor bands + deeper dark openings
    for bz in (6.2, 9.2):
        add_box(f"SouthGate_Balcony_{bz:.1f}", (0.0, -70.05, bz), (16.4, 0.50, 0.95), mat=mats["tex_concrete"], parent=parent)
        add_box(f"SouthGate_Void_{bz:.1f}", (0.0, -69.75, bz + 1.15), (14.4, 0.30, 1.55), mat=mats["dark_void"], parent=parent)
    # Inner tunnel walls sealing cleanly into the lower bowl so entering through the South Gate feels real!
    add_box("SouthGate_TunnelWallL", (-5.1, -55.0, 2.4), (2.2, 15.0, 4.8), mat=mats["tex_concrete"], parent=parent)
    add_box("SouthGate_TunnelWallR", ( 5.1, -55.0, 2.4), (2.2, 15.0, 4.8), mat=mats["tex_concrete"], parent=parent)
    # Ground-floor dark steel gate header & faded shops on piers
    add_box("SouthGate_Header", (0.0, -69.75, 4.45), (8.2, 0.45, 0.65), mat=mats["steel_rusted"], parent=parent)
    add_uv_quad("SouthGate_ShopL", [(-8.6, -69.86, 0.0), (-3.8, -69.86, 0.0), (-3.8, -69.86, 4.0), (-8.6, -69.86, 4.0)], [(0, 0), (0.5, 0), (0.5, 1), (0, 1)], mats["tex_shops"], parent)
    add_uv_quad("SouthGate_ShopR", [(3.8, -69.86, 0.0), (8.6, -69.86, 0.0), (8.6, -69.86, 4.0), (3.8, -69.86, 4.0)], [(0.5, 0), (1, 0), (1, 1), (0.5, 1)], mats["tex_shops"], parent)

    # ICONIC FADED-PINK MALAYALAM SIGNBOARD perched on top of South Main Entrance Tower (photo #3!)
    add_box("EMS_MainSign_Backing", (0.0, -68.9, 14.2), (13.4, 0.55, 5.1), mat=mats["tex_concrete"], parent=parent)
    for sx_st in (-4.8, 0.0, 4.8):
        add_box(f"EMS_MainSign_Strut_{sx_st:.1f}", (sx_st, -67.8, 12.6), (0.28, 2.2, 0.28), (math.radians(-35), 0, 0), mats["steel_rusted"], parent)
    add_uv_quad("EMS_MainSign_Front", [(-6.5, -69.20, 11.75), (6.5, -69.20, 11.75), (6.5, -69.20, 16.65), (-6.5, -69.20, 16.65)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["tex_main_sign"], parent)
    add_uv_quad("EMS_MainSign_Back", [(6.5, -68.60, 11.75), (-6.5, -68.60, 11.75), (-6.5, -68.60, 16.65), (6.5, -68.60, 16.65)], [(0, 0), (1, 0), (1, 1), (0, 1)], mats["tex_main_sign"], parent)

    # 2. Classic 3-story weathered corner stair/commercial towers positioned cleanly OUTSIDE the stadium bowl!
    for tx, ty, rot_z, tag in ((-60.0, -62.0, 0.42, "SW"), (57.5, -63.0, -0.42, "SE")):
        ox, oy = math.sin(rot_z) * 5.35, -math.cos(rot_z) * 5.35
        wx, wy = math.sin(rot_z) * 5.10, -math.cos(rot_z) * 5.10
        sx, sy = math.sin(rot_z) * 5.42, -math.cos(rot_z) * 5.42
        add_box(f"CornerTower_{tag}", (tx, ty, 6.9), (12.8, 10.6, 13.8), (0, 0, rot_z), mats["tex_concrete"], parent)
        for tz in (4.5, 8.0, 11.2):
            add_box(f"CornerBalc_{tag}_{tz:.0f}", (tx + ox, ty + oy, tz), (11.6, 0.65, 0.85), (0, 0, rot_z), mats["tex_concrete"], parent)
            add_box(f"CornerWin_{tag}_{tz:.0f}", (tx + wx, ty + wy, tz + 1.0), (10.2, 0.40, 1.45), (0, 0, rot_z), mats["dark_void"], parent)
        # Ground-floor shopfront band facing street
        add_box(f"CornerShops_{tag}", (tx + sx, ty + sy, 2.0), (12.2, 0.32, 3.9), (0, 0, rot_z), mats["tex_shops"], parent)

    # 3. NW Upper Gallery colonnade pillars under the raised 2-tier corner (photo #1 top-center!)
    for th_deg in range(116, 146, 6):
        th = math.radians(th_deg)
        x, y = superellipse_pt(th, A_IN, B_IN)
        nx, ny = superellipse_normal(th, A_IN, B_IN)
        add_box(f"NW_Col_{th_deg}", (x + nx * 16.5, y + ny * 16.5, 3.2), (0.85, 0.85, 6.4), mat=mats["tex_concrete"], parent=parent)


def build_floodlight_towers(parent, mats):
    """
    4 realistic 44 m galvanized-steel lattice high-mast floodlight towers (photo #2!):
      - Bolted concrete foundation plinth + flange baseplate
      - 12-bay tapered 4-chord X-braced steel lattice mast + internal ladder & safety hoops
      - Twin flared diagonal head arms + 2-tier grated maintenance catwalks with guardrails
      - Open skeletal steel frame carrying 24 individual luminaire housings, glare visors & tilted HID lenses
        (real gaps between every fixture so sunset/sky shines right through!)
      - Top red aviation warning beacons & lightning arrestor spire.
    """
    towers = [
        ("NW", -68.0,  58.0, math.radians(-40)),
        ("NE",  68.0,  58.0, math.radians(-140)),
        ("SW", -68.0, -58.0, math.radians(40)),
        ("SE",  68.0, -58.0, math.radians(140)),
    ]
    for tag, tx, ty, yaw in towers:
        # Concrete plinth & bolted steel anchor baseplate
        add_box(f"FloodPlinth_{tag}", (tx, ty, 0.80), (3.8, 3.8, 1.60), mat=mats["tex_concrete"], parent=parent)
        add_box(f"FloodBasePlate_{tag}", (tx, ty, 1.68), (2.95, 2.95, 0.16), mat=mats["steel_galv"], parent=parent)

        # Build entire 12-bay tapered 4-chord lattice mast + ladder + safety hoops in one lean batched mesh!
        bm_lat = bmesh.new()
        bays = 12
        z0, z1 = 1.72, 38.0
        hw0, hw1 = 1.24, 0.50

        def corners(z):
            t = (z - z0) / (z1 - z0)
            hw = hw0 + (hw1 - hw0) * t
            return [(-hw, -hw, z), (hw, -hw, z), (hw, hw, z), (-hw, hw, z)]

        for b in range(bays):
            za = z0 + (z1 - z0) * (b / bays)
            zb = z0 + (z1 - z0) * ((b + 1) / bays)
            ca = corners(za)
            cb = corners(zb)
            r_leg = 0.105 - 0.025 * (b / bays)
            for k in range(4):
                kn = (k + 1) % 4
                # Main corner chord leg
                _add_strut(bm_lat, ca[k], cb[k], r_leg, segs=6)
                # Horizontal girt ring
                _add_strut(bm_lat, cb[k], cb[kn], 0.048, segs=5)
                # Crisp X-cross diagonal bracing on all 4 faces
                _add_strut(bm_lat, ca[k], cb[kn], 0.036, segs=4)
                _add_strut(bm_lat, ca[kn], cb[k], 0.036, segs=4)

        # Vertical maintenance ladder rails & rungs running up inside center of mast
        for lx in (-0.22, 0.22):
            _add_strut(bm_lat, (lx, 0.0, z0), (lx, 0.0, z1), 0.026, segs=5)
        for rz in range(3, 38, 2):
            _add_strut(bm_lat, (-0.22, 0.0, rz), (0.22, 0.0, rz), 0.018, segs=4)

        bmesh.ops.recalc_face_normals(bm_lat, faces=bm_lat.faces)
        make_mesh(f"FloodLattice_{tag}", bm_lat, mats["steel_galv"], parent, (tx, ty, 0.0), (0, 0, yaw), smooth=False)

        # Upper cantilevered head assembly rotated toward pitch center!
        head_root = bpy.data.objects.new(f"FloodHead_{tag}", None)
        link_obj(head_root, parent)
        head_root.location = Vector((tx, ty, 38.0))
        head_root.rotation_euler = (0.0, 0.0, yaw)

        bm_frame = bmesh.new()
        bm_house = bmesh.new()
        bm_lens = bmesh.new()

        # Flared twin steel knee-struts supporting wide head bank from top mast corners
        for sy in (-1, 1):
            _add_strut(bm_frame, (0.0, sy * 0.50, -2.0), (0.25, sy * 3.85, 0.20), 0.095, segs=6)
            _add_strut(bm_frame, (-0.45, sy * 0.50, -2.0), (-0.85, sy * 3.85, 0.20), 0.080, segs=6)
            _add_strut(bm_frame, (0.0, sy * 0.50, 0.0), (0.25, sy * 4.45, 0.20), 0.075, segs=6)

        # Two grated maintenance catwalk decks behind lamp banks with perimeter handrails!
        for cz in (0.20, 2.78):
            _add_bmesh_box(bm_frame, (-0.75, 0.0, cz), (1.45, 9.20, 0.10))
            _add_strut(bm_frame, (-1.45, -4.55, cz + 1.05), (-1.45, 4.55, cz + 1.05), 0.032, segs=5)
            _add_strut(bm_frame, (-1.45, -4.55, cz + 0.55), (-1.45, 4.55, cz + 0.55), 0.025, segs=4)
            for ry in (-4.55, -2.25, 0.0, 2.25, 4.55):
                _add_strut(bm_frame, (-1.45, ry, cz), (-1.45, ry, cz + 1.05), 0.028, segs=4)
        # Side access ladder linking lower -> upper catwalk
        for ly in (-4.35, -3.90):
            _add_strut(bm_frame, (-1.20, ly, 0.25), (-1.20, ly, 5.20), 0.026, segs=4)

        # Open skeletal luminaire frame (4 horizontal mounting bars x 7 vertical uprights, real gaps between lamps!)
        tilt = math.radians(17.0)
        row_zs = (0.95, 2.25, 3.55, 4.85)
        col_ys = (-3.65, -2.19, -0.73, 0.73, 2.19, 3.65)
        for rz in row_zs:
            _add_strut(bm_frame, (0.35, -4.50, rz), (0.35, 4.50, rz), 0.055, segs=6)
        for uy in (-4.42, -2.92, -1.46, 0.0, 1.46, 2.92, 4.42):
            _add_strut(bm_frame, (0.35, uy, 0.20), (0.35, uy, 5.35), 0.055, segs=6)

        # 24 individual stadium floodlight luminaires (housing + cooling fin + glare visor + angled glowing lens!)
        for rz in row_zs:
            for cy in col_ys:
                # U-yoke mount
                _add_strut(bm_frame, (0.35, cy, rz - 0.16), (0.62, cy, rz - 0.08), 0.030, segs=4)
                # Dark anodized aluminum housing tilted downward toward pitch center
                _add_bmesh_box(bm_house, (0.72, cy, rz), (0.48, 0.90, 0.62), (0.0, tilt, 0.0))
                # Rear cooling heatsink rib block
                _add_bmesh_box(bm_house, (0.44, cy, rz + 0.06), (0.14, 0.72, 0.42), (0.0, tilt, 0.0))
                # Top projecting glare visor hood
                _add_bmesh_box(bm_house, (1.02, cy, rz + 0.26), (0.34, 0.92, 0.05), (0.0, tilt, 0.0))
                # Warm-white HID glowing lens glass recessed inside front bezel!
                _add_bmesh_box(bm_lens, (0.96, cy, rz - 0.04), (0.07, 0.78, 0.48), (0.0, tilt, 0.0))

        # Lightning arrestor spire crowning each tower
        _add_strut(bm_frame, (0.35, 0.0, 5.35), (0.35, 0.0, 8.20), 0.035, segs=6)

        bmesh.ops.recalc_face_normals(bm_frame, faces=bm_frame.faces)
        bmesh.ops.recalc_face_normals(bm_house, faces=bm_house.faces)
        bmesh.ops.recalc_face_normals(bm_lens, faces=bm_lens.faces)
        make_mesh(f"FloodHeadFrame_{tag}", bm_frame, mats["steel_galv"], head_root, smooth=False)
        make_mesh(f"FloodHousings_{tag}", bm_house, mats["lamp_housing"], head_root, smooth=False)
        make_mesh(f"FloodLenses_{tag}", bm_lens, mats["flood_glow"], head_root, smooth=False)

        # Twin red aviation warning beacons atop the frame corners
        for by in (-4.42, 4.42):
            add_cyl(f"FloodBeacon_{tag}_{by:.1f}", (0.35, by, 5.56), 0.13, 0.11, 0.28, mat=mats["beacon_red"], parent=head_root, segs=10)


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
    generate_weathered_textures()
    clear_scene()
    setup_units()

    mats = {
        "tex_pitch": make_tex_mat("Mat_EMS_PitchTurf", "ems_pitch_turf.png", roughness=0.90),
        "tex_laterite": make_tex_mat("Mat_EMS_Laterite", "ems_laterite_track.png", roughness=0.96),
        "tex_concrete": make_tex_mat("Mat_EMS_ConcreteOld", "ems_concrete_weathered.png", roughness=0.88),
        "tex_gallery_grey": make_tex_mat("Mat_EMS_GalleryGreyOld", "ems_gallery_grey_old.png", roughness=0.92),
        "tex_gallery_red": make_tex_mat("Mat_EMS_GalleryRedOld", "ems_gallery_red_old.png", roughness=0.90),
        "tex_roof_old": make_tex_mat("Mat_EMS_RoofCorrugatedOld", "ems_roof_corrugated_old.png", roughness=0.78, metallic=0.22),
        "tex_shops": make_tex_mat("Mat_EMS_StreetShops", "ems_shopfront_arcade.png", roughness=0.86),
        "tex_main_sign": make_tex_mat("Mat_EMS_MainSign", "ems_main_sign.png", roughness=0.68),
        "tex_ad_board": make_tex_mat("Mat_EMS_AdBoard", "ems_ad_board.png", roughness=0.72),
        "tex_blue_ribbon": make_tex_mat("Mat_EMS_BlueRibbon", "ems_blue_ribbon.png", roughness=0.74),
        "asphalt_old": make_mat("Mat_EMS_AsphaltOld", (0.20, 0.19, 0.18, 1.0), roughness=0.92),
        "concrete_old_mat": make_mat("Mat_EMS_ConcreteTrim", (0.48, 0.47, 0.44, 1.0), roughness=0.86),
        "steel_rusted": make_mat("Mat_EMS_SteelRusted", (0.24, 0.21, 0.19, 1.0), metallic=0.55, roughness=0.68),
        "rust_gable": make_mat("Mat_EMS_RustGable", (0.34, 0.16, 0.13, 1.0), metallic=0.18, roughness=0.80),
        "roof_rust": make_mat("Mat_EMS_DugoutRoof", (0.26, 0.25, 0.23, 1.0), metallic=0.30, roughness=0.72),
        "rail_white": make_mat("Mat_EMS_RailWhiteOld", (0.76, 0.75, 0.72, 1.0), metallic=0.22, roughness=0.58),
        "goal_white": make_mat("Mat_EMS_GoalWhite", (0.86, 0.85, 0.82, 1.0), metallic=0.15, roughness=0.45),
        "net_white": make_mat("Mat_EMS_GoalNet", (0.90, 0.90, 0.88, 0.32), roughness=0.85),
        "glass_dark": make_mat("Mat_EMS_PressGlass", (0.09, 0.13, 0.18, 1.0), metallic=0.62, roughness=0.16, coat=0.7),
        "dark_void": make_mat("Mat_EMS_DarkVoid", (0.06, 0.06, 0.06, 1.0), roughness=0.95),
        "chair_red": make_mat("Mat_EMS_ChairRed", (0.62, 0.14, 0.13, 1.0), roughness=0.55),
        "corrugated_deck": make_mat("Mat_EMS_TempDeck", (0.44, 0.43, 0.40, 1.0), metallic=0.25, roughness=0.78),
        "flood_glow": make_mat("Mat_EMS_FloodGlow", (1.0, 0.95, 0.80, 1.0), emission=(1.0, 0.92, 0.72, 1.0), emission_strength=6.5),
        "steel_galv": make_mat("Mat_EMS_SteelGalv", (0.34, 0.35, 0.36, 1.0), metallic=0.72, roughness=0.52),
        "lamp_housing": make_mat("Mat_EMS_LampHousing", (0.14, 0.14, 0.15, 1.0), metallic=0.65, roughness=0.45),
        "beacon_red": make_mat("Mat_EMS_BeaconRed", (0.95, 0.12, 0.08, 1.0), emission=(1.0, 0.14, 0.08, 1.0), emission_strength=4.5),
        "tex_tunnel_sign": make_tex_mat("Mat_EMS_TunnelSign", "ems_tunnel_sign.png", roughness=0.55),
        "tex_tactics": make_tex_mat("Mat_EMS_TacticsBoard", "ems_tactics_board.png", roughness=0.45),
        "tex_heritage": make_tex_mat("Mat_EMS_HeritagePoster", "ems_heritage_poster.png", roughness=0.60),
        "tex_door_home": make_tex_mat("Mat_EMS_DoorHome", "ems_door_home.png", roughness=0.50),
        "tex_door_away": make_tex_mat("Mat_EMS_DoorAway", "ems_door_away.png", roughness=0.50),
        "tunnel_canvas": make_mat("Mat_EMS_TunnelCanvas", (0.16, 0.22, 0.32, 1.0), roughness=0.88),
        "dr_floor_tile": make_mat("Mat_EMS_DRFloor", (0.58, 0.57, 0.53, 1.0), roughness=0.46),
        "rubber_runner": make_mat("Mat_EMS_RubberRunner", (0.14, 0.22, 0.16, 1.0), roughness=0.92),
        "dr_plaster": make_mat("Mat_EMS_DRPlaster", (0.78, 0.75, 0.67, 1.0), roughness=0.86),
        "dr_dado_home": make_mat("Mat_EMS_DRDadoHome", (0.20, 0.34, 0.24, 1.0), roughness=0.72),
        "dr_dado_away": make_mat("Mat_EMS_DRDadoAway", (0.20, 0.27, 0.38, 1.0), roughness=0.72),
        "wood_dark": make_mat("Mat_EMS_WoodDark", (0.20, 0.13, 0.09, 1.0), roughness=0.72),
        "wood_mid": make_mat("Mat_EMS_WoodMid", (0.40, 0.26, 0.15, 1.0), roughness=0.64),
        "kit_bag": make_mat("Mat_EMS_KitBag", (0.16, 0.18, 0.22, 1.0), roughness=0.82),
        "physio_vinyl": make_mat("Mat_EMS_PhysioVinyl", (0.14, 0.28, 0.38, 1.0), roughness=0.38),
        "cooler_blue": make_mat("Mat_EMS_CoolerBlue", (0.14, 0.38, 0.70, 1.0), roughness=0.42),
        "bottle_cyan": make_mat("Mat_EMS_BottleCyan", (0.36, 0.74, 0.88, 1.0), roughness=0.22),
        "wash_tile": make_mat("Mat_EMS_WashTile", (0.76, 0.80, 0.79, 1.0), roughness=0.28),
        "mirror_mat": make_mat("Mat_EMS_Mirror", (0.86, 0.89, 0.90, 1.0), metallic=0.96, roughness=0.06),
        "jersey_yellow": make_mat("Mat_EMS_JerseyYellow", (0.86, 0.68, 0.14, 1.0), roughness=0.82),
        "jersey_green": make_mat("Mat_EMS_JerseyGreen", (0.14, 0.44, 0.22, 1.0), roughness=0.82),
        "jersey_red": make_mat("Mat_EMS_JerseyRed", (0.64, 0.14, 0.14, 1.0), roughness=0.82),
        "jersey_blue": make_mat("Mat_EMS_JerseyBlue", (0.14, 0.30, 0.62, 1.0), roughness=0.82),
        "jersey_white": make_mat("Mat_EMS_JerseyWhite", (0.86, 0.85, 0.80, 1.0), roughness=0.82),
        "tube_glow": make_mat("Mat_EMS_TubeGlow", (1.0, 0.97, 0.90, 1.0), emission=(1.0, 0.96, 0.86, 1.0), emission_strength=3.6),
    }

    root = bpy.data.objects.new("EMS_Stadium_Visuals", None)
    link_obj(root)

    build_pitch_and_laterite_apron(root, mats)
    build_gallery_bowl_and_fins(root, mats)
    build_west_covered_pavilion(root, mats)
    build_players_tunnel_and_dressing_rooms(root, mats)
    build_south_entrance_and_corner_towers(root, mats)
    build_floodlight_towers(root, mats)

    # Golden late-afternoon Malabar sun matching photo #2 warmth & aerial clarity
    sun = bpy.data.lights.new("SunKey", "SUN")
    sun.energy = 3.4
    sun.color = (1.0, 0.96, 0.90)
    sun_obj = bpy.data.objects.new("SunKey", sun)
    link_obj(sun_obj)
    sun_obj.rotation_euler = (math.radians(58), math.radians(-16), math.radians(-32))

    if bpy.context.scene.world is None:
        bpy.context.scene.world = bpy.data.worlds.new("SkyWorld")
    bpy.context.scene.world.use_nodes = True
    bg = bpy.context.scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.60, 0.67, 0.76, 1.0)
        bg.inputs[1].default_value = 0.78

    export_fbx(root)
    return len(bpy.data.objects)


if __name__ == "__main__":
    total = main()
    print(f"[EMSStadium] Built {total} objects -> {FBX_OUT}")
