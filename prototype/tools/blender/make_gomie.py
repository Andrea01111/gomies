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
def build_gomie():
    clear_scene()
    m_body = mat('GomieBody', '#FFFFFF', roughness=0.16, transmission=0.45, ior=1.36)
    m_eye = mat('Eye', '#FFFFFF', roughness=0.05)
    m_pupil = mat('Pupil', '#2A1C3E', roughness=0.28)
    m_glint = mat('Glint', '#FFFFFF', roughness=0.0)
    m_mouth = mat('MouthIn', '#2A1C3E', roughness=0.65)
    m_limb = mat('Limb', '#FFFFFF', roughness=0.3)

    objs = []

    # ---- corps : capsule haute (r 0.70, cylindre 0.52) → y ∈ [-0.96, +0.96]
    body = make_capsule('Body', 0.70, 0.52, radial=30, matseg=12)
    body.rotation_euler = RXn
    body.scale = (1.0, 1.0, 1.02)     # léger allongement vertical
    assign(body, m_body)
    shade_smooth(body)
    objs.append(body)

    # ---- gros yeux blancs (référence : très gros, rapprochés, BOMBÉS) ----
    # z choisi pour que l'ellipsoïde d'œil DÉPASSE de la capsule
    # (surface du corps à z≈0.70) : l'œil se lit comme une bille.
    for sx in (-1, 1):
        s = 'L' if sx < 0 else 'R'
        objs.append(add_sphere('Eye' + s, 0.255, (0.275 * sx, 0.30, 0.545),
                               scale=(1, 1.12, 0.86), m=m_eye, segs=22, rings=16))
        objs.append(add_sphere('Pupil' + s, 0.120, (0.30 * sx, 0.315, 0.70),
                               scale=(1, 1.05, 0.72), m=m_pupil, segs=16, rings=12))
        objs.append(add_sphere('Glint' + s, 0.050, (0.232 * sx, 0.385, 0.745),
                               m=m_glint, segs=12, rings=10))

    # ---- grande bouche ouverte souriante (intérieur sombre, ressort de 0.06)
    objs.append(add_sphere('MouthIn', 1.0, (0, -0.12, 0.655),
                           scale=(0.235, 0.165, 0.11), m=m_mouth, segs=22, rings=14))

    # ---- 2 bras BOUDINÉS visibles (pivots animés au runtime) ----
    # rz = sx * 1.05 : bras COURTS et ÉPAIS, sortis en biais vers le bas
    # (comme la référence), jamais à l'intérieur du corps.
    for sx, rz in ((-1, -1.05), (1, 1.05)):
        s = 'L' if sx < 0 else 'R'
        pivot = add_empty('Arm' + s, (0.58 * sx, 0.02, 0.02), rot=(0, 0, rz))
        arm = make_capsule('Arm' + s + 'Mesh', 0.185, 0.20, radial=16, matseg=6)
        arm.location = (0, -0.24, 0)   # pend le long de -Y local
        arm.rotation_euler = RXn
        assign(arm, m_limb)
        shade_smooth(arm)
        arm.parent = pivot
        objs.append(pivot)
        objs.append(arm)

    # ---- 2 JAMBES / pieds (pivots, dépassent sous le corps) ----
    for sx in (-1, 1):
        s = 'L' if sx < 0 else 'R'
        pivot = add_empty('Foot' + s, (0.30 * sx, -0.86, 0.10))
        foot = add_sphere('Foot' + s + 'Mesh', 0.235, (0, -0.02, 0),
                          m=m_limb, segs=16, rings=12)
        foot.scale = (1.0, 0.86, 1.18)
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
        add_cyl('AntennaRod', 0.026, 0.026, 0.34, (0.02, 1.12, 0), m=m_gold, segs=8),
        add_sphere('AntennaBall', 0.07, (0.06, 1.32, 0), m=m_cream, segs=12, rings=10),
    ]
    export('antenna.glb', objs)


def build_hat():
    clear_scene()
    m_grape = mat('Grape', '#9B5BFF', roughness=0.4)
    m_cream = mat('Cream', '#FFF6E9', roughness=0.4)
    objs = [
        add_cyl('HatCone', 0.27, 0.0, 0.58, (0, 1.20, 0), m=m_grape, segs=20),
        add_sphere('HatPom', 0.08, (-0.08, 1.5, 0), m=m_cream, segs=12, rings=10),
    ]
    export('hat.glb', objs)


def build_glasses():
    clear_scene()
    m_ink = mat('Ink', '#2B2140', roughness=0.25)
    objs = [
        add_cube('GlassL', 1.0, (-0.28, 0.30, 0.66), scale=(0.40, 0.30, 0.09), m=m_ink),
        add_cube('GlassR', 1.0, (0.28, 0.30, 0.66), scale=(0.40, 0.30, 0.09), m=m_ink),
        add_cube('GlassBridge', 1.0, (0, 0.30, 0.66), scale=(0.14, 0.06, 0.06), m=m_ink),
    ]
    export('glasses.glb', objs)


def build_crown():
    clear_scene()
    m_gold = mat('Gold', '#FFC93C', roughness=0.25, metallic=0.3)
    objs = [add_cyl('CrownBand', 0.29, 0.36, 0.23, (0, 1.04, 0), m=m_gold, segs=14)]
    for i in range(5):
        a = (i / 5) * math.pi * 2
        objs.append(add_cyl('CrownSpike%d' % i, 0.07, 0.0, 0.17,
                            (math.cos(a) * 0.32, 1.235, math.sin(a) * 0.32),
                            m=m_gold, segs=8))
    export('crown.glb', objs)


# halo doré de GOMYSSAH (palier final)
def build_halo():
    clear_scene()
    m_gold = mat('Gold', '#FFC93C', roughness=0.2, metallic=0.35)
    m_cream = mat('Cream', '#FFF6E9', roughness=0.3)
    objs = [add_torus('HaloRing', 0.34, 0.055, (0, 1.42, 0), m=m_gold,
                      rot=(math.pi / 2, 0, 0), major=32, minor=8)]
    for i in range(4):
        a = (i / 4) * math.pi * 2 + 0.4
        objs.append(add_sphere('HaloSpark%d' % i, 0.05,
                               (math.cos(a) * 0.34, 1.52, math.sin(a) * 0.34),
                               m=m_cream, segs=8, rings=6))
    export('halo.glb', objs)


build_gomie()
build_antenna()
build_hat()
build_glasses()
build_crown()
build_halo()
print('GOMIES_DONE gomie+accessoires')
