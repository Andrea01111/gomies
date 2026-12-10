#!/usr/bin/env python3
# ============================================================
# GOMIES — make_obstacles.py (v0.2) : obstacles ORGANIQUES du tube.
#
# FIDÉLITÉ RÉFÉRENCE (Images/jeu/tube2.jpeg) :
#   · branches de CORAIL RAMIFIÉES fixées aux parois : 2-4 bras,
#     extrémités BULBEUSES rondes, rose / jaune / violet / orange ;
#   · grandes plateformes ROCHEUSES irrégulières ;
#   · cristaux GEMMES (polyédrales, rose / menthe / jaune) ;
#   · cônes suspendus (rose), disque de LANCEMENT suspendu par
#     des câbles.
#
# Export VERBATIM (export_yup=False) : coordonnées three.js.
#
# Convention locale corail (repère three.js Y-up) :
#   origine = point d'ancrage sur la PAROI du tube, branches vers
#   -X (vers le centre du tube), sous-branches vers ±Z, léger
#   tombant -Y. tube.js pose le cluster à
#   (cos a·(R-0.2), y, sin a·(R-0.2)) avec rotation.y = -a.
#   Colliders (sphères, espace LOCAL) : voir js/assets.js
#   CORAL_COLLIDERS.
# Cône : axe -X (pointe vers le centre du tube), base à l'origine.
# ============================================================
import bpy
import os
import math

OUT = os.environ.get('GOMIES_ASSETS') or os.path.join(
    os.path.dirname(os.path.abspath(__file__)), '..', '..', 'assets')
os.makedirs(OUT, exist_ok=True)

RX = (math.pi / 2, 0, 0)


# ---------------- helpers ----------------
def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)


def srgb(hexcol):
    h = hexcol.lstrip('#')
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def mat(name, color, roughness=0.45, metallic=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Base Color'].default_value = (*srgb(color), 1.0)
    bsdf.inputs['Roughness'].default_value = roughness
    for key in ('Metallic', 'Metallic Weight'):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = metallic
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
        export_yup=False,
        export_texcoords=False,
        export_normals=True,
        export_materials='EXPORT',
        export_animations=False,
    )
    print('GOMIES_EXPORT', filename, os.path.getsize(path), 'bytes')


def add_sphere(name, r, loc, m=None, segs=16, rings=12, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, segments=segs, ring_count=rings, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


def add_cyl(name, r_bot, r_top, depth, loc, m=None, rot=(0, 0, 0), segs=12):
    bpy.ops.mesh.primitive_cone_add(radius1=r_bot, radius2=r_top, depth=depth,
                                    vertices=segs, location=loc, rotation=rot,
                                    end_fill_type='NGON')
    ob = bpy.context.active_object
    ob.name = name
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


def add_flat_torus(name, R, r, loc, m=None, major=40, minor=10):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r,
                                     major_segments=major, minor_segments=minor,
                                     location=loc, rotation=RX)
    ob = bpy.context.active_object
    ob.name = name
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


# ---------------- tube effilé le long d'une courbe ----------------
def vsub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def vadd(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def vmul(a, s):
    return (a[0] * s, a[1] * s, a[2] * s)


def vcross(a, b):
    return (a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0])


def vnorm(a):
    l = math.sqrt(a[0] ** 2 + a[1] ** 2 + a[2] ** 2) or 1.0
    return (a[0] / l, a[1] / l, a[2] / l)


def bezier(p0, p1, p2, n=10):
    out = []
    for i in range(n + 1):
        t = i / n
        mt = 1 - t
        out.append((
            mt * mt * p0[0] + 2 * mt * t * p1[0] + t * t * p2[0],
            mt * mt * p0[1] + 2 * mt * t * p1[1] + t * t * p2[1],
            mt * mt * p0[2] + 2 * mt * t * p1[2] + t * t * p2[2],
        ))
    return out


def tapered_tube(name, pts, r0, r1, radial=12, m=None):
    """Tube effilé (r0 → r1) le long d'une polyligne de points."""
    mesh = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(ob)
    n = len(pts)
    verts = []
    faces = []
    for i in range(n):
        if i == 0:
            t = vsub(pts[1], pts[0])
        elif i == n - 1:
            t = vsub(pts[-1], pts[-2])
        else:
            t = vsub(pts[i + 1], pts[i - 1])
        t = vnorm(t)
        ref = (0.0, 1.0, 0.0) if abs(t[1]) < 0.85 else (1.0, 0.0, 0.0)
        u = vnorm(vcross(t, ref))
        v = vnorm(vcross(t, u))
        r = r0 + (r1 - r0) * (i / (n - 1))
        # renflement bulbeux à mi-parcours (corail organique)
        r *= 1.0 + 0.16 * math.sin(math.pi * (i / (n - 1)))
        for j in range(radial):
            a = 2 * math.pi * j / radial
            verts.append((
                pts[i][0] + (u[0] * math.cos(a) + v[0] * math.sin(a)) * r,
                pts[i][1] + (u[1] * math.cos(a) + v[1] * math.sin(a)) * r,
                pts[i][2] + (u[2] * math.cos(a) + v[2] * math.sin(a)) * r,
            ))
    for i in range(n - 1):
        for j in range(radial):
            j2 = (j + 1) % radial
            a = i * radial + j
            b = i * radial + j2
            c = (i + 1) * radial + j2
            d = (i + 1) * radial + j
            faces.append((a, b, c, d))
    # bouchons (le bout est de toute façon couvert par une sphère bulbeuse)
    for (idx, flip) in ((0, True), (n - 1, False)):
        ring = [idx * radial + j for j in range(radial)]
        if flip:
            ring = list(reversed(ring))
        faces.append(tuple(ring))
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    if m:
        assign(ob, m)
    shade_smooth(ob)
    return ob


# ---------------- corail ----------------
# palette limitée (5 couleurs) → moins de matériaux donc moins de draws
C = {
    'rose': '#FF5F8E',
    'jaune': '#FFD400',
    'violet': '#9B5BFF',
    'orange': '#FF8A1F',
    'menthe': '#6BE3A5',
    'blanc': '#FFF6E9',
    'or': '#FFC93C',
    'roche': '#C9A27E',
    'cyan': '#2FD3FF',
}

M_ = {k: mat('Mat_' + k, v, roughness=0.48) for k, v in C.items()}

# (couleur principale, couleur des bouts/bulbes)
CORAL_VARIANTS = [
    ('rose', 'jaune'),
    ('jaune', 'orange'),
    ('violet', 'rose'),
    ('orange', 'menthe'),
]

# géométrie en coordonnées three.js (Y-up)
MAIN = ((0.0, 0.0, 0.0), (-1.30, 0.16, 0.10), (-2.55, -0.22, 0.02))


def build_coral(idx):
    clear_scene()
    c_main, c_bulb = CORAL_VARIANTS[idx]
    m_main = M_[c_main]
    m_bulb = M_[c_bulb]
    objs = []
    # collier d'ancrage dans la paroi
    objs.append(add_sphere('CoralRoot', 0.52, (0.03, 0.02, 0.04), m=m_main, segs=16, rings=12))

    # branche principale (2-4 bras au total selon la variante)
    pts = bezier(*MAIN, n=12)
    objs.append(tapered_tube('CoralBranch', pts, 0.46, 0.20, radial=12, m=m_main))
    objs.append(add_sphere('CoralTip', 0.34, MAIN[2], m=m_bulb, segs=16, rings=12))

    # sous-branches : (départ, contrôle, bout)
    subs = [
        ((-1.15, 0.06, 0.08), (-1.55, -0.10, 0.35), (-1.95, -0.34, 0.62)),
        ((-1.75, -0.06, -0.06), (-2.05, -0.16, -0.35), (-2.30, -0.30, -0.58)),
    ]
    if idx % 2 == 0:
        subs.append(((-0.70, 0.10, 0.02), (-0.95, 0.55, -0.05), (-1.18, 0.92, -0.12)))
    if idx == 1:
        subs.append(((-2.05, -0.12, 0.0), (-2.35, -0.05, 0.30), (-2.60, 0.02, 0.55)))

    for k, (p0, p1, p2) in enumerate(subs):
        sp = bezier(p0, p1, p2, n=8)
        objs.append(tapered_tube('CoralSub%d' % k, sp, 0.23, 0.11, radial=10, m=m_main))
        objs.append(add_sphere('CoralSubTip%d' % k, 0.20, p2, m=m_bulb, segs=12, rings=10))

    # boutons bulbeux le long de la branche principale
    for k, (t, r) in enumerate(((0.30, 0.16), (0.58, 0.14), (0.82, 0.15))):
        i = min(len(pts) - 1, int(t * (len(pts) - 1)))
        b = pts[i]
        objs.append(add_sphere('CoralBud%d' % k, r,
                               (b[0], b[1] + 0.30, b[2] + 0.06),
                               m=m_bulb, segs=12, rings=10))

    export('coral%d.glb' % (idx + 1), objs)


# ---------------- roche ----------------
def build_rock():
    clear_scene()
    bpy.ops.mesh.primitive_ico_sphere_add(radius=1.9, subdivisions=2, location=(0, 0, 0))
    ob = bpy.context.active_object
    ob.name = 'Rock'
    assign(ob, M_['roche'])
    shade_smooth(ob)
    import random
    rng = random.Random(47)
    for v in ob.data.vertices:
        v.co.x *= 0.95 + rng.random() * 0.35
        v.co.y *= 0.36 + rng.random() * 0.14
        v.co.z *= 0.80 + rng.random() * 0.28
        # irrégularité : quelques bosses
        v.co.y += math.sin(v.co.x * 1.7) * 0.10 + math.cos(v.co.z * 2.1) * 0.08
    ob.data.update()
    export('rock.glb', [ob])


# ---------------- cristal (gemme polyédrale) ----------------
def build_crystal():
    clear_scene()
    m = M_['cyan']
    mesh = bpy.data.meshes.new('Crystal')
    ob = bpy.data.objects.new('Crystal', mesh)
    bpy.context.collection.objects.link(ob)
    ring = []
    n = 6
    for i in range(n):
        a = (i / n) * math.pi * 2
        ring.append((math.cos(a) * 0.58, 0.12, math.sin(a) * 0.58))
        ring.append((math.cos(a + math.pi / n) * 0.46, -0.42, math.sin(a + math.pi / n) * 0.46))
    verts = [(0.0, 1.05, 0.0)] + ring + [(0.0, -0.92, 0.0)]
    faces = []
    # calotte haute
    for i in range(n):
        faces.append((0, 1 + 2 * i, 1 + 2 * ((i + 1) % n)))
    # bandes
    for i in range(n):
        j = (i + 1) % n
        hi0, lo0 = 1 + 2 * i, 2 + 2 * i
        hi1, lo1 = 1 + 2 * j, 2 + 2 * j
        faces.append((hi0, hi1, lo1))
        faces.append((hi0, lo1, lo0))
    # calotte basse
    base = 1 + 2 * n
    for i in range(n):
        j = (i + 1) % n
        faces.append((base, 2 + 2 * j, 2 + 2 * i))
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    assign(ob, m)
    export('crystal.glb', [ob])


# ---------------- cône suspendu (pointe vers -X) ----------------
def build_cone():
    clear_scene()
    # primitive_cone_add : radius1 en bas (-Z), radius2 en haut (+Z).
    # rotation Y = -90° : -Z → +X  ⇒ base (large) côté paroi, pointe vers -X.
    objs = [
        add_cyl('ConeBody', 0.82, 0.05, 1.9, (-0.95, 0, 0), m=M_['rose'],
                rot=(0, -math.pi / 2, 0), segs=18),
    ]
    bpy.ops.mesh.primitive_torus_add(major_radius=0.84, minor_radius=0.10,
                                     major_segments=22, minor_segments=8,
                                     location=(0, 0, 0), rotation=(0, math.pi / 2, 0))
    rim = bpy.context.active_object
    rim.name = 'ConeRim'
    assign(rim, M_['blanc'])
    shade_smooth(rim)
    objs.append(rim)
    export('cone.glb', objs)


# ---------------- disque de lancement suspendu ----------------
def build_launchpad():
    clear_scene()
    m_gold = M_['or']
    m_cream = M_['blanc']
    m_cable = M_['violet']
    R_DISC = 3.5
    objs = []
    objs.append(add_cyl('PadDisc', R_DISC, R_DISC, 0.30, (0, -0.15, 0), m=m_cream,
                        rot=(-math.pi / 2, 0, 0), segs=44))
    objs.append(add_flat_torus('PadRing', R_DISC, 0.20, (0, 0, 0), m=m_gold, major=52, minor=10))
    objs.append(add_cyl('PadHub', 0.85, 0.55, 0.42, (0, 0.22, 0), m=m_gold,
                        rot=(-math.pi / 2, 0, 0), segs=18))
    # câbles de suspension : verticaux, ils montent vers le ciel (référence)
    for i in range(4):
        a = (i / 4) * math.pi * 2 + math.pi / 4
        x0, z0 = math.cos(a) * (R_DISC - 0.30), math.sin(a) * (R_DISC - 0.30)
        objs.append(add_cyl('PadCable%d' % i, 0.055, 0.055, 26.0,
                            (x0 * 0.55, 13.0, z0 * 0.55), m=m_cable,
                            rot=(-math.pi / 2, 0, 0), segs=6))
    # rambarde + lumières
    for i in range(10):
        a = (i / 10) * math.pi * 2
        objs.append(add_sphere('PadLight%d' % i, 0.11,
                               (math.cos(a) * (R_DISC - 0.15), 0.10, math.sin(a) * (R_DISC - 0.15)),
                               m=m_gold, segs=8, rings=6))
    export('launchpad.glb', objs)


for i in range(4):
    build_coral(i)
build_rock()
build_crystal()
build_cone()
build_launchpad()
print('GOMIES_DONE obstacles')
