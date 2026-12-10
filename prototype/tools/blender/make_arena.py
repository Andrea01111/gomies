#!/usr/bin/env python3
# ============================================================
# GOMIES — make_arena.py (v0.2) : kit du diorama château.
#
# FIDÉLITÉ RÉFÉRENCE (Images/jeu/Arène.jpeg) :
#   · rempart pêche à créneaux + herbe (1/18 de tour) ;
#   · tours à toits coniques ROUGES à écailles + drapeaux jaunes +
#     cristaux ;
#   · estrade centrale à escalier, plateformes latérales avec PADS
#     lumineux (bleu / rose), BARRIÈRES rayées ;
#   · montgolfière, îles flottantes avec arbres.
#
# Export VERBATIM (export_yup=False) : coordonnées three.js
# (Y vers le haut). Le segment de rempart est construit pour un
# anneau de rayon médian 20.75, arc de 360°/18 centré sur l'axe
# local +X, ORIGINE AU CENTRE de l'arène, base y=0 :
# js/arena.js le pose avec rotation.y = -angle et position 0.
# Les pads/bannières sont recolorés au runtime (js/assets.js).
# ============================================================
import bpy
import os
import math

OUT = os.environ.get('GOMIES_ASSETS') or os.path.join(
    os.path.dirname(os.path.abspath(__file__)), '..', '..', 'assets')
os.makedirs(OUT, exist_ok=True)

SEG_COUNT = 18
WALL_R = 20.75
SPAN = 2 * math.pi / SEG_COUNT

# palette limitée : moins de matériaux = moins de draw calls fusionnés
C = {
    'cream': '#FFF6E9',
    'peach': '#FFCBA4',
    'peach_d': '#F2A87C',
    'red': '#E8503F',
    'red_d': '#C63B32',
    'gold': '#FFC93C',
    'yellow': '#FFD400',
    'cyan': '#2FD3FF',
    'pink': '#FF6FB5',
    'ink': '#2B2140',
    'grass': '#7FD96F',
    'grass_d': '#5BC24C',
    'rock': '#A9744F',
    'rock_d': '#8B5C3E',
    'sky': '#8FD0F5',
    'white': '#FFFFFF',
}
M_ = {}


def mats():
    for k, v in C.items():
        m = bpy.data.materials.new('Mat_' + k)
        m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        h = v.lstrip('#')
        bsdf.inputs['Base Color'].default_value = (
            int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0, 1.0)
        bsdf.inputs['Roughness'].default_value = 0.5
        M_[k] = m


def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for coll, rm in ((bpy.data.meshes, bpy.data.meshes.remove),
                     (bpy.data.materials, bpy.data.materials.remove)):
        for item in list(coll):
            if item.users == 0:
                rm(item)
    mats()


def assign(obj, key):
    m = M_[key]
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


def add_cyl(name, r_bot, r_top, depth, loc, key, segs=16, rot=(-math.pi / 2, 0, 0)):
    """Cylindre effilé, axe +Y (rot -90° sur X)."""
    bpy.ops.mesh.primitive_cone_add(radius1=r_bot, radius2=r_top, depth=depth,
                                    vertices=segs, location=loc, rotation=rot,
                                    end_fill_type='NGON')
    ob = bpy.context.active_object
    ob.name = name
    assign(ob, key)
    shade_smooth(ob)
    return ob


def add_sphere(name, r, loc, key, segs=14, rings=10, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, segments=segs, ring_count=rings, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    assign(ob, key)
    shade_smooth(ob)
    return ob


def add_cube(name, size, loc, key, scale=(1, 1, 1), rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=size, location=loc, rotation=rot)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    assign(ob, key)
    return ob


def add_torus(name, R, r, loc, key, rot=(math.pi / 2, 0, 0), major=32, minor=10):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r,
                                     major_segments=major, minor_segments=minor,
                                     location=loc, rotation=rot)
    ob = bpy.context.active_object
    ob.name = name
    assign(ob, key)
    shade_smooth(ob)
    return ob


# ---------------- rempart ----------------
def arc_wall(name, r_in, r_out, y0, height, key, steps=6):
    """Arc de mur dans le plan XZ (autour de +X), extrudé de y0 à y0+height."""
    mesh = bpy.data.meshes.new(name)
    ob = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(ob)
    verts = []
    faces = []
    for k in range(steps + 1):
        a = -SPAN / 2 + (k / steps) * SPAN
        ca, sa = math.cos(a), math.sin(a)
        verts.append((r_in * ca, y0, r_in * sa))
        verts.append((r_out * ca, y0, r_out * sa))
    base = len(verts)
    for k in range(steps + 1):
        a = -SPAN / 2 + (k / steps) * SPAN
        ca, sa = math.cos(a), math.sin(a)
        verts.append((r_in * ca, y0 + height, r_in * sa))
        verts.append((r_out * ca, y0 + height, r_out * sa))
    for k in range(steps):
        i0, i1 = 2 * k, 2 * k + 1
        j0, j1 = base + i0, base + i1
        i0n, i1n = 2 * k + 2, 2 * k + 3
        j0n, j1n = base + i0n, base + i1n
        faces.append((i0, j0, j1, i1))          # face intérieure
        faces.append((i1n, j1n, j0n, i0n))      # face extérieure
        faces.append((i1, j1, j1n, i1n))        # flanc k→k+1
        faces.append((j0n, j0, i0, i0n))        # dessus
    faces.append((1, 0, base + 0, base + 1))
    last = 2 * steps + 1
    faces.append((last + 2, last + 3, base + last + 3, base + last + 2))
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    assign(ob, key)
    return ob


def build_wall_segment():
    clear_scene()
    objs = []
    objs.append(arc_wall('WallBody', 20.30, 21.20, 0.0, 1.55, 'peach'))
    objs.append(arc_wall('WallGrass', 20.22, 21.28, 1.55, 0.22, 'grass'))
    # créneaux sur le bord extérieur (2 blocs par segment)
    for k in (-1, 1):
        a = k * SPAN * 0.24
        x, z = math.cos(a) * 20.95, math.sin(a) * 20.95
        objs.append(add_cube('WallCrenel%d' % (k + 1), 1.0, (x, 1.95, z), 'peach',
                             scale=(0.55, 0.45, 0.55), rot=(0, -a, 0)))
    # liseré pêche plus foncé au pied du mur
    objs.append(arc_wall('WallSkirt', 20.10, 21.35, 0.0, 0.28, 'peach_d'))
    export('wall_segment.glb', objs)


# ---------------- tour ----------------
def build_tower():
    clear_scene()
    objs = []
    objs.append(add_cyl('TowerBase', 1.55, 1.42, 0.55, (0, 0.27, 0), 'peach_d', segs=20))
    objs.append(add_cyl('TowerBody', 1.34, 1.20, 4.8, (0, 2.85, 0), 'cream', segs=20))
    objs.append(add_torus('TowerRing0', 1.32, 0.10, (0, 1.1, 0), 'gold', major=26, minor=8))
    objs.append(add_torus('TowerRing1', 1.24, 0.10, (0, 3.55, 0), 'gold', major=26, minor=8))
    # porte + fenêtres
    objs.append(add_cube('TowerDoor', 1.0, (0, 0.95, 1.30), 'ink', scale=(0.42, 0.55, 0.12)))
    objs.append(add_cube('TowerWin0', 1.0, (0, 3.1, 1.20), 'ink', scale=(0.20, 0.28, 0.10)))
    # toit conique rouge à écailles
    objs.append(add_cyl('TowerRoof', 1.95, 0.06, 2.35, (0, 6.35, 0), 'red', segs=26))
    for row, (rr, yy, sc) in enumerate(((1.62, 5.55, 0.30), (1.20, 6.25, 0.26), (0.72, 6.95, 0.22))):
        n = 10 - row * 2
        for i in range(n):
            a = (i / n) * math.pi * 2 + row * 0.25
            objs.append(add_sphere('TowerScale%d_%d' % (row, i), sc,
                                   (math.cos(a) * rr, yy, math.sin(a) * rr),
                                   'red_d', segs=8, rings=6, scale=(1.0, 0.55, 1.0)))
    objs.append(add_sphere('TowerFinial', 0.22, (0, 7.62, 0), 'gold', segs=12, rings=10))
    # mât + drapeau jaune
    objs.append(add_cyl('TowerPole', 0.05, 0.05, 1.5, (0, 8.35, 0), 'gold', segs=6))
    objs.append(add_cube('TowerFlag', 1.0, (0.32, 8.85, 0), 'yellow',
                         scale=(0.34, 0.22, 0.02)))
    # cristal sur le fût
    bpy.ops.mesh.primitive_cone_add(radius1=0.30, radius2=0.0, depth=0.9,
                                    vertices=6, location=(1.15, 4.5, 0.75),
                                    rotation=(0.5, 0.0, 0.6))
    cry = bpy.context.active_object
    cry.name = 'TowerCrystal'
    assign(cry, 'cyan')
    objs.append(cry)
    export('tower.glb', objs)


# ---------------- estrade centrale ----------------
# v0.2 : MÉDAILLON PLAT (≤ 0.16 u) — les Gomies roulent dessus sans
# s'enterrer (aucun collider dédié : c'est du décor au sol).
def build_podium():
    clear_scene()
    objs = []
    objs.append(add_cyl('PodiumBase', 3.05, 3.05, 0.10, (0, 0.05, 0), 'peach_d', segs=40))
    objs.append(add_cyl('PodiumTop', 2.30, 2.30, 0.06, (0, 0.13, 0), 'peach', segs=40))
    objs.append(add_torus('PodiumRing', 2.45, 0.06, (0, 0.16, 0), 'gold', major=48, minor=8))
    for i in range(3):
        a = (i / 3) * math.pi * 2
        objs.append(add_sphere('PodiumGem%d' % i, 0.16,
                               (math.cos(a) * 2.45, 0.20, math.sin(a) * 2.45),
                               'cyan', segs=10, rings=8))
    export('podium.glb', objs)


# ---------------- escalier du château (arrière de l'arène) ----------------
def build_stairs():
    clear_scene()
    objs = []
    for i in range(4):
        y = 0.14 + i * 0.28
        z = -i * 0.55
        objs.append(add_cube('StairStep%d' % i, 1.0, (0, y, z), 'peach',
                             scale=(3.2 - i * 0.18, 0.14, 0.30)))
    objs.append(add_cube('StairLanding', 1.0, (0, 1.12, -2.6), 'cream',
                         scale=(2.2, 0.12, 0.7)))
    for sx in (-1, 1):
        objs.append(add_cyl('StairPost%d' % (sx + 1), 0.10, 0.10, 0.9,
                            (2.5 * sx, 1.55, -0.4), 'gold', segs=8))
        objs.append(add_sphere('StairBall%d' % (sx + 1), 0.14, (2.5 * sx, 2.05, -0.4),
                               'yellow', segs=10, rings=8))
    export('stairs.glb', objs)


# ---------------- plateforme latérale ----------------
def build_side_platform():
    clear_scene()
    objs = []
    objs.append(add_cube('PlatBody', 1.0, (0, 0.35, 0), 'peach',
                         scale=(2.4, 0.35, 2.0)))
    objs.append(add_cube('PlatTop', 1.0, (0, 0.72, 0), 'cream',
                         scale=(2.2, 0.12, 1.8)))
    # marches côté intérieur
    for i in range(3):
        objs.append(add_cube('PlatStep%d' % i, 1.0, (0, 0.12 + i * 0.2, -1.85 - i * 0.3), 'peach_d',
                             scale=(1.6, 0.10, 0.22)))
    # pad lumineux (recoloré par instance via le nom PlatPad)
    objs.append(add_cyl('PlatPad', 1.05, 1.05, 0.10, (0, 0.80, 0), 'gold', segs=28))
    objs.append(add_torus('PlatPadRing', 1.12, 0.07, (0, 0.83, 0), 'cream', major=32, minor=8))
    # poteaux dorés
    for sx in (-1, 1):
        objs.append(add_cyl('PlatPost%d' % (sx + 1), 0.09, 0.09, 0.9,
                            (1.9 * sx, 1.25, 1.5), 'gold', segs=8))
        objs.append(add_sphere('PlatPostBall%d' % (sx + 1), 0.13, (1.9 * sx, 1.72, 1.5),
                               'yellow', segs=10, rings=8))
    export('side_platform.glb', objs)


# ---------------- pad bonus (dans l'arène) ----------------
def build_pad():
    clear_scene()
    objs = []
    objs.append(add_cyl('PadBase', 1.85, 1.85, 0.14, (0, 0.07, 0), 'ink', segs=32))
    objs.append(add_cyl('PadGlow', 1.55, 1.55, 0.10, (0, 0.19, 0), 'cyan', segs=32))
    objs.append(add_torus('PadLight', 1.72, 0.09, (0, 0.22, 0), 'cream', major=36, minor=8))
    # 3 chevrons au-dessus du pad (flèches « bonus »)
    for i in range(3):
        y = 0.62 + i * 0.34
        objs.append(add_cube('PadChevron%d' % i, 1.0, (0, y, 0), 'white',
                             scale=(0.62 - i * 0.06, 0.09, 0.12),
                             rot=(0, 0, 0.0)))
        objs.append(add_cube('PadChevronA%d' % i, 1.0, (-0.24, y + 0.02, 0), 'white',
                             scale=(0.30, 0.08, 0.12), rot=(0, 0.7, 0)))
        objs.append(add_cube('PadChevronB%d' % i, 1.0, (0.24, y + 0.02, 0), 'white',
                             scale=(0.30, 0.08, 0.12), rot=(0, -0.7, 0)))
    export('pad.glb', objs)


# ---------------- barrière rayée ----------------
# v0.2 : rayures VERTICALES (sucre d'orge), base + chapeau bombé.
def build_barrier():
    clear_scene()
    objs = []
    objs.append(add_cyl('BarrierBase', 1.42, 1.34, 0.22, (0, 0.11, 0), 'peach_d', segs=26))
    objs.append(add_cyl('BarrierShaft', 1.20, 1.20, 1.10, (0, 0.77, 0), 'white', segs=26))
    # rayures verticales : 8 secteurs alternés, légèrement en saillie
    for i in range(8):
        a = (i / 8) * math.pi * 2
        key = 'pink' if i % 2 == 0 else 'cyan'
        objs.append(add_cube('BarrierStripe%d' % i, 1.0, (math.cos(a) * 1.16, 0.77, math.sin(a) * 1.16),
                             key, scale=(0.42, 1.10, 0.16), rot=(0, -a, 0)))
    objs.append(add_sphere('BarrierTop', 1.20, (0, 1.38, 0), 'pink', segs=26, rings=14,
                           scale=(1, 0.46, 1)))
    objs.append(add_cyl('BarrierCap', 1.22, 1.22, 0.16, (0, 1.30, 0), 'white', segs=26))
    export('barrier.glb', objs)


# ---------------- bannière ----------------
def build_banner():
    clear_scene()
    objs = []
    objs.append(add_cyl('BannerPole', 0.06, 0.06, 2.3, (0, 1.15, 0), 'cream', segs=8))
    objs.append(add_sphere('BannerTip', 0.11, (0, 2.32, 0), 'gold', segs=10, rings=8))
    objs.append(add_cube('BannerFlag', 1.0, (0.46, 1.85, 0), 'yellow',
                         scale=(0.42, 0.30, 0.02)))
    export('banner.glb', objs)


# ---------------- buisson ----------------
def build_bush():
    clear_scene()
    objs = []
    for i, (x, y, z, r) in enumerate(((-0.20, 0.22, 0.0, 0.34),
                                      (0.22, 0.20, 0.10, 0.30),
                                      (0.0, 0.34, -0.16, 0.32))):
        objs.append(add_sphere('BushBall%d' % i, r, (x, y, z), 'grass', segs=12, rings=10))
    objs.append(add_sphere('BushBallT', 0.22, (0.04, 0.50, 0.02), 'grass_d', segs=10, rings=8))
    export('bush.glb', objs)


# ---------------- cristal décoratif ----------------
def build_crystal_deco():
    clear_scene()
    bpy.ops.mesh.primitive_cone_add(radius1=0.26, radius2=0.0, depth=1.1,
                                    vertices=6, location=(0, 0.55, 0),
                                    rotation=(0, 0, 0))
    ob = bpy.context.active_object
    ob.name = 'CrystalDeco'
    assign(ob, 'cyan')
    ob2 = add_cyl('CrystalDecoBase', 0.34, 0.22, 0.22, (0, 0.11, 0), 'rock_d', segs=8)
    export('crystal_deco.glb', [ob, ob2])


# ---------------- montgolfière ----------------
def build_balloon():
    clear_scene()
    objs = []
    objs.append(add_sphere('BalloonEnvelope', 1.6, (0, 3.4, 0), 'pink', segs=24, rings=16,
                           scale=(1.0, 1.30, 1.0)))
    objs.append(add_torus('BalloonBand0', 1.55, 0.16, (0, 2.9, 0), 'yellow', major=26, minor=8))
    objs.append(add_torus('BalloonBand1', 1.05, 0.14, (0, 4.5, 0), 'yellow', major=22, minor=8))
    objs.append(add_cube('BalloonBasket', 1.0, (0, 0.28, 0), 'rock',
                         scale=(0.34, 0.26, 0.34)))
    for i in range(4):
        a = (i / 4) * math.pi * 2 + 0.4
        objs.append(add_cube('BalloonRope%d' % i, 1.0,
                             (math.cos(a) * 0.30, 1.05, math.sin(a) * 0.30), 'rock_d',
                             scale=(0.03, 0.55, 0.03)))
    export('balloon.glb', objs)


# ---------------- île flottante ----------------
def build_island():
    clear_scene()
    objs = []
    objs.append(add_cyl('IslandRock', 2.2, 0.35, 3.2, (0, -1.6, 0), 'rock', segs=9,
                        rot=(math.pi, 0, 0)))
    objs.append(add_cyl('IslandGrass', 2.35, 2.2, 0.42, (0, 0.10, 0), 'grass', segs=10))
    objs.append(add_sphere('IslandRock2', 0.55, (1.5, -1.1, 0.9), 'rock_d', segs=8, rings=6))
    export('island.glb', objs)


# ---------------- arbre ----------------
def build_tree():
    clear_scene()
    objs = []
    objs.append(add_cyl('TreeTrunk', 0.20, 0.14, 1.1, (0, 0.55, 0), 'rock', segs=8))
    objs.append(add_sphere('TreeLeaf0', 0.78, (0, 1.45, 0), 'grass', segs=14, rings=10))
    objs.append(add_sphere('TreeLeaf1', 0.52, (0.5, 1.15, 0.2), 'grass_d', segs=12, rings=8))
    objs.append(add_sphere('TreeLeaf2', 0.46, (-0.45, 1.25, -0.2), 'grass_d', segs=12, rings=8))
    export('tree.glb', objs)


build_wall_segment()
build_tower()
build_podium()
build_stairs()
build_side_platform()
build_pad()
build_barrier()
build_banner()
build_bush()
build_crystal_deco()
build_balloon()
build_island()
build_tree()
print('GOMIES_DONE arena')
