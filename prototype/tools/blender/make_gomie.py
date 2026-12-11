#!/usr/bin/env python3
# ============================================================
# GOMIES — make_gomie.py (v0.2) : gomie.glb + accessoires.
#
# Usage (Blender headless, voir README.md) :
#   /Volumes/Blender/Blender.app/Contents/MacOS/Blender -b \
#     --factory-startup -P make_gomie.py
#
# FIDÉLITÉ RÉFÉRENCE (Images/Personnage/image.jpeg) :
#   capsule gummy haute, gros yeux blancs + pupilles + reflets,
#   grande bouche ouverte, 2 BRAS BOUDINÉS visibles sur les côtés,
#   2 JAMBES/PIEDS en bas, paillettes (rendu côté shader).
#   Le corps reste BLANC + transmission : la couleur bonbon et le
#   rendu gummy sont appliqués par js/gomie.js.
#
# Export VERBATIM (export_yup=False) : coordonnées three.js
# (Y vers le haut, +Z = face). Bornes y ∈ [-1, +1] — le runtime
# applique TIERS[p].r comme échelle.
#
# Noms d'objets = contrat avec js/gomie.js + js/assets.js :
#   Body, EyeL/EyeR, PupilL/PupilR, GlintL/GlintR, MouthIn,
#   ArmL/ArmR (pivots, + ArmLMesh/ArmRMesh),
#   FootL/FootR (pivots, + FootLMesh/FootRMesh)
#   (+ accessoires : AntennaRod/Ball, HatCone/Pom, GlassL/R/Bridge,
#    CrownBand/Spike*, HaloRing/HaloSpark*)
# ============================================================
import bpy
import os
import math

OUT = os.environ.get('GOMIES_ASSETS') or os.path.join(
    os.path.dirname(os.path.abspath(__file__)), '..', '..', 'assets')
os.makedirs(OUT, exist_ok=True)

RXn = (-math.pi / 2, 0, 0)   # +Z local → +Y (dressé)


# ---------------- helpers ----------------
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for coll, rm in ((bpy.data.meshes, bpy.data.meshes.remove),
                     (bpy.data.materials, bpy.data.materials.remove),
                     (bpy.data.curves, bpy.data.curves.remove)):
        for item in list(coll):
            if item.users == 0:
                rm(item)


def srgb(hexcol):
    h = hexcol.lstrip('#')
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def mat(name, color, roughness=0.45, metallic=0.0, transmission=0.0, ior=1.35):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*srgb(color), 1.0)
    bsdf.inputs['Roughness'].default_value = roughness
    for key in ('Metallic', 'Metallic Weight'):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = metallic
            break
    if transmission > 0:
        for key in ('Transmission', 'Transmission Weight'):
            if key in bsdf.inputs:
                bsdf.inputs[key].default_value = transmission
                break
        for key in ('IOR', 'Base IOR'):
            if key in bsdf.inputs:
                bsdf.inputs[key].default_value = ior
                break
    return m


def assign(obj, m):
    if obj.data.materials:
        obj.data.materials[0] = m
    else:
        obj.data.materials.append(m)


def shade_smooth(obj):
    if obj.type != 'MESH':
        return
    bpy.context.view_layer.objects.active = obj
    try:
        bpy.ops.object.shade_smooth()
    except Exception:
        pass


# capsule lissée : rayon r, longueur cylindrique L, axe +Z (à tourner RXn)
def make_capsule(name, r, L, radial=26, matseg=10):
    mesh = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(ob)
    verts = []
    faces = []
    profile = []
    for i in range(matseg + 1):
        a = -math.pi / 2 + (i / matseg) * (math.pi / 2)
        profile.append((r * math.cos(a), -L / 2 + r * math.sin(a)))
    profile.append((r, L / 2))
    for i in range(matseg + 1):
        a = (i / matseg) * (math.pi / 2)
        profile.append((r * math.cos(a), L / 2 + r * math.sin(a)))
    for p in profile:
        for j in range(radial):
            th = (j / radial) * math.pi * 2
            verts.append((p[0] * math.cos(th), p[0] * math.sin(th), p[1]))
    for i in range(len(profile) - 1):
        for j in range(radial):
            j2 = (j + 1) % radial
            a = i * radial + j
            b = i * radial + j2
            c = (i + 1) * radial + j2
            d = (i + 1) * radial + j
            faces.append((a, b, c, d))
    for (idx, up) in ((0, False), (len(profile) - 1, True)):
        for j in range(radial):
            j2 = (j + 1) % radial
            if up:
                faces.append((idx * radial + j, idx * radial + j2, len(verts)))
            else:
                faces.append((len(verts), idx * radial + j, idx * radial + j2))
        verts.append((0, 0, profile[idx][1]))
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    return ob


# surface de révolution autour de l'axe local Z (rôti ensuite par RXn).
# profile = [(rayon, z), ...] du pôle BAS au pôle HAUT ; rayon 0 aux pôles.
def make_revolve(name, profile, radial=34):
    mesh = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(ob)
    verts = []
    faces = []
    rows = []
    for (r, z) in profile:
        if r <= 1e-6:
            rows.append([len(verts)])
            verts.append((0.0, 0.0, z))
        else:
            idx = []
            for j in range(radial):
                th = (j / radial) * math.pi * 2
                idx.append(len(verts))
                verts.append((r * math.cos(th), r * math.sin(th), z))
            rows.append(idx)
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        if len(a) == 1 and len(b) > 1:
            for j in range(radial):
                faces.append((a[0], b[j], b[(j + 1) % radial]))
        elif len(a) > 1 and len(b) == 1:
            for j in range(radial):
                faces.append((a[j], a[(j + 1) % radial], b[0]))
        elif len(a) > 1 and len(b) > 1:
            for j in range(radial):
                j2 = (j + 1) % radial
                faces.append((a[j], a[j2], b[j2], b[j]))
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    recalc_normals(ob)
    return ob


def recalc_normals(ob):
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    try:
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode='OBJECT')
    except Exception:
        try:
            bpy.ops.object.mode_set(mode='OBJECT')
        except Exception:
            pass


def add_sphere(name, r, loc, scale=(1, 1, 1), m=None, segs=20, rings=14):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, segments=segs, ring_count=rings, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


def add_torus(name, R, r, loc, scale=(1, 1, 1), m=None, rot=(0, 0, 0), major=32, minor=12):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r,
                                     major_segments=major, minor_segments=minor,
                                     location=loc, rotation=rot)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


def add_cube(name, size, loc, scale=(1, 1, 1), m=None, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=size, location=loc, rotation=rot)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    if m:
        assign(ob, m)
    return ob


def add_cyl(name, r_bot, r_top, depth, loc, m=None, rot=RXn, segs=16):
    """Cylindre éventuellement effilé, axe +Y (rot RXn par défaut)."""
    bpy.ops.mesh.primitive_cone_add(radius1=r_bot, radius2=r_top, depth=depth,
                                    vertices=segs, location=loc, rotation=rot,
                                    end_fill_type='NGON')
    ob = bpy.context.active_object
    ob.name = name
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


def add_empty(name, loc, rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(e)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = 0.3
    e.location = loc
    e.rotation_euler = rot
    return e


def select_all_of(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


def export(filename, objs):
    select_all_of(objs)
    path = os.path.join(OUT, filename)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format='GLB',
        use_selection=True,
        export_apply=True,
        export_yup=False,      # VERBATIM : coordonnées three.js telles quelles
        export_texcoords=False,
        export_normals=True,
        export_materials='EXPORT',
        export_animations=False,
    )
    print('GOMIES_EXPORT', filename, os.path.getsize(path), 'bytes')


# ---------------- 1) gomie.glb ----------------
# Dimensions de référence mesurées sur Images/Personnage/image.jpeg :
#   corps : pilule MONO-VOLUME, hauteur 2.0 (y ∈ [-1, +1]) pour une
#           demi-largeur de 0.405 → ratio hauteur/largeur ≈ 2.5
#   yeux  : r 0.12 à ±0.25, tiers supérieur, écartés d'environ un
#           diamètre d'œil, bombés (le centre dépasse la surface)
#   bouche: ouverture 0.44 x 0.30 juste sous les yeux + LANGUE rose
#   bras  : capsules r 0.075 sorties LATÉRALEMENT à mi-corps, pointe
#           à ±0.70 (≈ 1.7 × la largeur du corps)
#   pieds : 2 ergots r 0.13 à ±0.20 séparés par une fente en V
BODY_R = 0.405

BODY_PROFILE = [   # (rayon, z) du pôle bas au pôle haut
    (0.000, -1.000),
    (0.100, -0.985),
    (0.190, -0.945),
    (0.270, -0.870),
    (0.330, -0.760),
    (0.370, -0.620),
    (0.395, -0.440),
    (0.405, -0.220),
    (0.405, 0.000),
    (0.400, 0.220),
    (0.390, 0.400),
    (0.368, 0.560),
    (0.330, 0.700),
    (0.275, 0.820),
    (0.195, 0.920),
    (0.100, 0.985),
    (0.000, 1.000),
]


def build_gomie():
    clear_scene()
    m_body = mat('GomieBody', '#FFFFFF', roughness=0.16, transmission=0.45, ior=1.36)
    m_eye = mat('Eye', '#FFFFFF', roughness=0.05)
    m_pupil = mat('Pupil', '#2A1C3E', roughness=0.28)
    m_glint = mat('Glint', '#FFFFFF', roughness=0.0)
    m_mouth = mat('MouthIn', '#2A1C3E', roughness=0.65)
    m_tongue = mat('Tongue', '#FF8FA8', roughness=0.35)
    m_limb = mat('Limb', '#FFFFFF', roughness=0.3)

    objs = []

    # ---- corps : surface de révolution (une seule mesh) ----
    body = make_revolve('Body', BODY_PROFILE, radial=34)
    body.rotation_euler = RXn
    assign(body, m_body)
    shade_smooth(body)
    objs.append(body)

    # ---- gros yeux blancs BOMBÉS + pupille + reflet ----
    EYE_R, EYE_X, EYE_Y, EYE_Z = 0.122, 0.252, 0.350, 0.330
    for sx in (-1, 1):
        s = 'L' if sx < 0 else 'R'
        objs.append(add_sphere('Eye' + s, EYE_R, (EYE_X * sx, EYE_Y, EYE_Z),
                               scale=(1.0, 1.0, 0.90), m=m_eye, segs=24, rings=18))
        objs.append(add_sphere('Pupil' + s, 0.062, (EYE_X * sx, EYE_Y, EYE_Z + 0.070),
                               scale=(1.0, 1.0, 0.60), m=m_pupil, segs=18, rings=14))
        objs.append(add_sphere('Glint' + s, 0.026,
                               (EYE_X * sx + 0.030 * sx, EYE_Y + 0.038, EYE_Z + 0.098),
                               m=m_glint, segs=10, rings=8))

    # ---- GRANDE bouche ouverte + langue rose ----
    objs.append(add_sphere('MouthIn', 1.0, (0, 0.055, 0.348),
                           scale=(0.205, 0.135, 0.105), m=m_mouth, segs=24, rings=16))
    objs.append(add_sphere('Tongue', 1.0, (0, -0.012, 0.400),
                           scale=(0.105, 0.048, 0.055), m=m_tongue, segs=18, rings=12))

    # ---- bras COURTS et BOUDINÉS sortis LATÉRALEMENT ----
    ARM_R, ARM_Y = 0.075, 0.010
    for sx, rz in ((1, -0.14), (-1, 0.14)):
        s = 'L' if sx < 0 else 'R'
        pivot = add_empty('Arm' + s, (0.375 * sx, ARM_Y, 0), rot=(0, 0, rz))
        arm = make_capsule('Arm' + s + 'Mesh', ARM_R, 0.185, radial=18, matseg=8)
        arm.rotation_euler = (0, sx * math.pi / 2, 0)   # +Z local → ±X
        assign(arm, m_limb)
        shade_smooth(arm)
        arm.parent = pivot
        arm.location = (0.155 * sx, 0.0, 0.0)
        objs.append(pivot)
        objs.append(arm)

    # ---- 2 pieds ergotés, séparés par une fente en V ----
    for sx in (-1, 1):
        s = 'L' if sx < 0 else 'R'
        pivot = add_empty('Foot' + s, (0.200 * sx, -0.960, 0.015))
        foot = add_sphere('Foot' + s + 'Mesh', 0.130, (0, 0, 0), m=m_limb, segs=18, rings=14)
        foot.scale = (1.0, 0.86, 1.10)
        foot.parent = pivot
        objs.append(pivot)
        objs.append(foot)

    export('gomie.glb', objs)


# ---------------- 2) accessoires ----------------
def build_antenna():
    clear_scene()
    m_gold = mat('Gold', '#FFC93C', roughness=0.3)
    m_cream = mat('Cream', '#FFF6E9', roughness=0.4)
    objs = [
        add_cyl('AntennaRod', 0.024, 0.024, 0.30, (0.012, 1.14, 0), m=m_gold, segs=8),
        add_sphere('AntennaBall', 0.062, (0.035, 1.31, 0), m=m_cream, segs=12, rings=10),
    ]
    export('antenna.glb', objs)


def build_hat():
    clear_scene()
    m_grape = mat('Grape', '#9B5BFF', roughness=0.4)
    m_cream = mat('Cream', '#FFF6E9', roughness=0.4)
    objs = [
        add_cyl('HatCone', 0.215, 0.0, 0.52, (0, 1.16, 0), m=m_grape, segs=20),
        add_sphere('HatPom', 0.068, (-0.05, 1.42, 0), m=m_cream, segs=12, rings=10),
    ]
    export('hat.glb', objs)


def build_glasses():
    clear_scene()
    m_ink = mat('Ink', '#2B2140', roughness=0.25)
    objs = [
        add_cube('GlassL', 1.0, (-0.250, 0.350, 0.430), scale=(0.245, 0.220, 0.075), m=m_ink),
        add_cube('GlassR', 1.0, (0.250, 0.350, 0.430), scale=(0.245, 0.220, 0.075), m=m_ink),
        add_cube('GlassBridge', 1.0, (0, 0.350, 0.430), scale=(0.075, 0.045, 0.045), m=m_ink),
    ]
    export('glasses.glb', objs)


def build_crown():
    clear_scene()
    m_gold = mat('Gold', '#FFC93C', roughness=0.25, metallic=0.3)
    objs = [add_cyl('CrownBand', 0.235, 0.285, 0.19, (0, 0.995, 0), m=m_gold, segs=14)]
    for i in range(5):
        a = (i / 5) * math.pi * 2
        objs.append(add_cyl('CrownSpike%d' % i, 0.058, 0.0, 0.145,
                            (math.cos(a) * 0.255, 1.155, math.sin(a) * 0.255),
                            m=m_gold, segs=8))
    export('crown.glb', objs)


# halo doré de GOMYSSAH (palier final)
def build_halo():
    clear_scene()
    m_gold = mat('Gold', '#FFC93C', roughness=0.2, metallic=0.35)
    m_cream = mat('Cream', '#FFF6E9', roughness=0.3)
    objs = [add_torus('HaloRing', 0.255, 0.045, (0, 1.30, 0), m=m_gold,
                      rot=(math.pi / 2, 0, 0), major=32, minor=8)]
    for i in range(4):
        a = (i / 4) * math.pi * 2 + 0.4
        objs.append(add_sphere('HaloSpark%d' % i, 0.042,
                               (math.cos(a) * 0.255, 1.375, math.sin(a) * 0.255),
                               m=m_cream, segs=8, rings=6))
    export('halo.glb', objs)


build_gomie()
build_antenna()
build_hat()
build_glasses()
build_crown()
build_halo()
print('GOMIES_DONE gomie+accessoires')
