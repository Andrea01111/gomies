#!/usr/bin/env python3
# ============================================================
# GOMIES — make_icon.py : icône PWA (PNG, zéro dépendance).
# Génère assets/icon-192.png et assets/icon-512.png : un Gomie
# gummy capsule turquoise avec gros yeux, bouche ouverte et
# joues roses (comme Images/Personnage/image.jpeg).
# Usage : python3 tools/make_icon.py
# ============================================================
import struct
import zlib
import math
import os

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets')
os.makedirs(OUT, exist_ok=True)

# palette (cf js/config.js)
INK = (43, 33, 64)
CYAN = (53, 224, 255)
CYAN_DEEP = (24, 169, 207)
WHITE = (255, 255, 255)
MOUTH = (74, 42, 86)
CHEEK = (255, 159, 184)


def clamp01(v):
    return 0.0 if v < 0 else (1.0 if v > 1 else v)


def smooth(edge0, edge1, x):
    t = clamp01((x - edge0) / (edge1 - edge0))
    return t * t * (3 - 2 * t)


def sd_round_box(px, py, cx, cy, hw, hh, r):
    qx = abs(px - cx) - (hw - r)
    qy = abs(py - cy) - (hh - r)
    bx = max(qx, 0.0)
    by = max(qy, 0.0)
    return math.hypot(bx, by) + min(max(qx, qy), 0.0) - r


def sd_circle(px, py, cx, cy, r):
    return math.hypot(px - cx, py - cy) - r


def mix(c1, c2, t):
    return tuple(round(a + (b - a) * t) for a, b in zip(c1, c2))


def pixel(u, v):
    """u,v ∈ [-0.5, 0.5], v vers le haut. Retourne (r,g,b,a)."""
    # ---- corps capsule (gummy) ----
    d_body = sd_round_box(u, v, 0.0, -0.02, 0.30, 0.415, 0.30)
    aa = 1.5 / 512  # épaisseur d'anti-alias (norm.)
    body_in = smooth(-aa, aa, -d_body)
    if body_in <= 0.0:
        return (0, 0, 0, 0)

    # dégradé vertical gummy (haut clair → bas profond)
    g = clamp01((v + 0.30) / 0.75)
    col = mix(CYAN, CYAN_DEEP, g * g)
    # reflet spéculaire (haut gauche)
    d_gloss = sd_circle(u, v, -0.11, 0.22, 0.13)
    gloss = smooth(0.02, -0.05, d_gloss) * 0.75
    col = mix(col, WHITE, gloss)

    # joues roses
    for sx in (-1, 1):
        d = sd_circle(u, v, 0.175 * sx, -0.10, 0.052)
        cheek = smooth(aa, -aa, d) * 0.85
        if cheek > 0:
            col = mix(col, CHEEK, cheek)

    # bouche ouverte (ellipse)
    dm = math.hypot((u - 0.0) / 0.085, (v + 0.155) / 0.055) - 1.0
    mouth = smooth(aa, -aa, dm)
    if mouth > 0:
        col = mix(col, MOUTH, mouth)
        # lèvre brillante en bas de bouche
        lip = smooth(aa, -aa, dm + 0.16) * smooth(aa, -aa, -(v + 0.155) - 0.035)
        col = mix(col, mix(MOUTH, WHITE, 0.35), lip * 0.6)

    # yeux : blancs → pupilles → reflets
    eye_mask = 0.0
    for sx in (-1, 1):
        d = sd_ellipse(u, v, 0.105 * sx, 0.075, 0.088, 0.108)
        eye_mask = max(eye_mask, smooth(aa, -aa, d))
    if eye_mask > 0:
        col = mix(col, WHITE, eye_mask)
    pup_mask = 0.0
    for sx in (-1, 1):
        d = sd_ellipse(u, v, 0.100 * sx, 0.060, 0.040, 0.050)
        pup_mask = max(pup_mask, smooth(aa, -aa, d))
    if pup_mask > 0:
        col = mix(col, INK, pup_mask)
    gl_mask = 0.0
    for sx in (-1, 1):
        d = sd_circle(u, v, 0.085 * sx, 0.085, 0.016)
        gl_mask = max(gl_mask, smooth(aa, -aa, d))
    if gl_mask > 0:
        col = mix(col, WHITE, gl_mask)

    # outline encre autour du corps
    edge = smooth(-aa * 2.4, aa * 2.4, abs(d_body) - 0.010)
    col = mix(INK, col, edge)

    return (col[0], col[1], col[2], round(255 * body_in))


def sd_ellipse(px, py, cx, cy, rx, ry):
    # approx SDF ellipse (suffisant pour de l'anti-alias à ces échelles)
    nx = (px - cx) / rx
    ny = (py - cy) / ry
    return (math.hypot(nx, ny) - 1.0) * min(rx, ry)


def write_png(path, W, H, ss=2):
    rows = []
    for y in range(H):
        row = bytearray([0])
        for x in range(W):
            r = g = b = a = 0
            for sy in range(ss):
                for sx in range(ss):
                    u = (x + (sx + 0.5) / ss + 0.5) / W - 0.5
                    v = 0.5 - (y + (sy + 0.5) / ss + 0.5) / H
                    pr, pg, pb, pa = pixel(u, v)
                    r += pr
                    g += pg
                    b += pb
                    a += pa
            n = ss * ss
            row += bytes((round(r / n), round(g / n), round(b / n), round(a / n)))
        rows.append(bytes(row))
    raw = b''.join(rows)

    def chunk(typ, data):
        c = struct.pack('>I', len(data)) + typ + data
        return c + struct.pack('>I', zlib.crc32(typ + data) & 0xffffffff)

    png = b'\x89PNG\r\n\x1a\n'
    png += chunk(b'IHDR', struct.pack('>IIBBBBB', W, H, 8, 6, 0, 0, 0))
    png += chunk(b'IDAT', zlib.compress(raw, 9))
    png += chunk(b'IEND', b'')
    with open(path, 'wb') as f:
        f.write(png)
    print('ICON', path, len(png), 'bytes')


for size in (192, 512):
    write_png(os.path.join(OUT, 'icon-%d.png' % size), size, size)
print('GOMIES_DONE icônes')
