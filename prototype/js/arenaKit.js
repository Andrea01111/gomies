// ============================================================
// GOMIES — arenaKit.js : géométrie procédurale de l'arène v0.4,
// fidèle à Images/jeu/Arène.jpeg (et Arène2) :
//   · fosse de sable en DALLES de grès (pas de motif tourbillon) ;
//   · GRADINS en terrasses : faces en pierre corail (blocs appareillés),
//     dessus en grès doré avec margelle arrondie, 2 niveaux à l'arrière ;
//   · ESCALIER central qui monte au château ;
//   · bumpers et barrières RAYÉS (rayures bonbon) ;
//   · ruisseau + pont, chevrons holographiques au-dessus des pads.
// Les pièces texturées sont fusionnées ICI (mergeGeometries garde les
// UV, contrairement à Assets.mergeStatic) : ~1 draw call par matériau.
// ============================================================
import * as THREE from 'three';
import * as BufferGeometryUtils from 'three/addons/utils/BufferGeometryUtils.js';
import { gradientMap } from './visuals.js';
import { Rng } from './utils.js';

// ---------- textures canvas ----------
function canvasTex(S, draw, repeat = true) {
  const c = document.createElement('canvas');
  c.width = c.height = S;
  draw(c.getContext('2d'), S);
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 4;
  if (repeat) t.wrapS = t.wrapT = THREE.RepeatWrapping;
  return t;
}

// dalles de grès irrégulières (Voronoï périodique : la texture se répète)
export function flagstoneTexture() {
  return canvasTex(256, (x, S) => {
    const rng = new Rng(17);
    const N = 34;
    const seeds = [];
    for (let i = 0; i < N; i++) {
      const tone = rng.range(-1, 1);
      seeds.push({ x: rng.range(0, S), y: rng.range(0, S),
        c: [248 + tone * 7, 206 + tone * 12, 150 + tone * 14] });
    }
    const img = x.createImageData(S, S);
    const d = img.data;
    for (let py = 0; py < S; py++) {
      for (let px = 0; px < S; px++) {
        let b1 = 1e9, b2 = 1e9, best = 0;
        for (let i = 0; i < N; i++) {
          let dx = Math.abs(px - seeds[i].x); if (dx > S / 2) dx = S - dx;
          let dy = Math.abs(py - seeds[i].y); if (dy > S / 2) dy = S - dy;
          const dd = dx * dx + dy * dy;
          if (dd < b1) { b2 = b1; b1 = dd; best = i; } else if (dd < b2) b2 = dd;
        }
        const edge = Math.sqrt(b2) - Math.sqrt(b1);   // distance au joint
        const s = seeds[best].c;
        const grain = (Math.sin(px * 12.9898 + py * 78.233) * 43758.5453) % 1 * 6;
        let r = s[0] + grain, g = s[1] + grain, b = s[2] + grain;
        if (edge < 1.8) { r -= 22; g -= 30; b -= 32; }        // joint
        else if (edge < 4.0) { r += 5; g += 6; b += 8; }      // arête claire
        const k = (py * S + px) * 4;
        d[k] = r; d[k + 1] = g; d[k + 2] = b; d[k + 3] = 255;
      }
    }
    x.putImageData(img, 0, 0);
  });
}

// pierre corail en blocs appareillés (faces des gradins)
export function stoneTexture() {
  return canvasTex(256, (x, S) => {
    const rng = new Rng(29);
    x.fillStyle = '#D9806E';
    x.fillRect(0, 0, S, S);
    const rows = 3, h = S / rows;
    const tones = ['#F6A893', '#F29C88', '#F9B6A2', '#EF9480', '#F4A58F'];
    for (let r = 0; r < rows; r++) {
      let cx = r % 2 ? -rng.range(20, 50) : 0;
      while (cx < S) {
        const w = rng.range(70, 130);
        const col = tones[rng.int(0, tones.length - 1)];
        // bloc arrondi + reflet en haut, ombre en bas (volume)
        const bx = cx + 3, by = r * h + 3, bw = w - 6, bh = h - 6;
        for (const off of [0, S, -S]) {
          x.fillStyle = col;
          x.beginPath();
          x.roundRect(bx + off, by, bw, bh, 16);
          x.fill();
          x.fillStyle = 'rgba(255,235,220,0.35)';
          x.fillRect(bx + off + 6, by + 3, bw - 12, 5);
          x.fillStyle = 'rgba(160,70,60,0.18)';
          x.fillRect(bx + off + 4, by + bh - 7, bw - 8, 5);
        }
        cx += w;
      }
    }
  });
}

// grès doré du dessus des gradins
export function sandTopTexture() {
  return canvasTex(128, (x, S) => {
    const rng = new Rng(41);
    x.fillStyle = '#FFD596';
    x.fillRect(0, 0, S, S);
    for (let i = 0; i < 220; i++) {
      x.fillStyle = rng.chance(0.5) ? 'rgba(236,176,104,0.35)' : 'rgba(255,240,200,0.5)';
      x.fillRect(rng.range(0, S), rng.range(0, S), 2, 2);
    }
    x.strokeStyle = 'rgba(214,150,86,0.35)';
    x.lineWidth = 2;
    x.strokeRect(1, 1, S - 2, S - 2);
  });
}

// rayures bonbon diagonales
export function stripeTexture(color) {
  return canvasTex(128, (x, S) => {
    x.fillStyle = '#FFF8EE';
    x.fillRect(0, 0, S, S);
    x.fillStyle = color;
    for (let i = -2; i < 4; i++) {
      x.beginPath();
      x.moveTo(i * 64, S); x.lineTo(i * 64 + 32, S);
      x.lineTo(i * 64 + 32 + S, 0); x.lineTo(i * 64 + S, 0);
      x.closePath();
      x.fill();
    }
  });
}

// chevrons holographiques (au-dessus des pads des gradins)
export function chevronTexture() {
  return canvasTex(128, (x, S) => {
    x.clearRect(0, 0, S, S);
    x.lineCap = 'round';
    x.lineJoin = 'round';
    for (let i = 0; i < 3; i++) {
      const y = 22 + i * 30;
      x.strokeStyle = `rgba(150,240,255,${0.55 + i * 0.2})`;
      x.lineWidth = 14;
      x.beginPath(); x.moveTo(26, y); x.lineTo(64, y + 24); x.lineTo(102, y); x.stroke();
      x.strokeStyle = 'rgba(255,255,255,0.95)';
      x.lineWidth = 5;
      x.beginPath(); x.moveTo(26, y); x.lineTo(64, y + 24); x.lineTo(102, y); x.stroke();
    }
  }, false);
}

// ombre de contact au pied du mur de la fosse (bord sombre doux)
export function contactShadowTexture() {
  return canvasTex(256, (x, S) => {
    const g = x.createRadialGradient(S / 2, S / 2, S * 0.36, S / 2, S / 2, S / 2);
    g.addColorStop(0, 'rgba(120,60,30,0)');
    g.addColorStop(0.75, 'rgba(120,60,30,0.10)');
    g.addColorStop(1, 'rgba(120,60,30,0.42)');
    x.fillStyle = g;
    x.fillRect(0, 0, S, S);
  }, false);
}

// ---------- accumulateur de quads (géométrie avec UV + normales) ----------
export class QuadAcc {
  constructor() { this.pos = []; this.nor = []; this.uv = []; }
  // p : 4 sommets [x,y,z], n : normale(s) (1 ou 4), t : 4 UV [u,v]
  quad(p, n, t) {
    const N = n.length === 4 ? n : [n[0], n[0], n[0], n[0]];
    for (const i of [0, 1, 2, 0, 2, 3]) {
      this.pos.push(...p[i]);
      this.nor.push(...N[i]);
      this.uv.push(...t[i]);
    }
  }
  geometry() {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(this.pos, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(this.nor, 3));
    g.setAttribute('uv', new THREE.Float32BufferAttribute(this.uv, 2));
    return g;
  }
}

const P = (r, a, y) => [Math.cos(a) * r, y, Math.sin(a) * r];

// Bloc de gradin en secteur d'anneau : face intérieure (pierre), dessus
// (grès) avec MARGELLE qui déborde, et flancs aux extrémités.
export function terraceSector(face, top, { r0, r1, y0 = 0, y1, a0, a1, seg = 24, lip = 0.24, capEnds = true }) {
  const n = Math.max(2, Math.ceil(seg * (a1 - a0) / (Math.PI * 2) * 4));
  const SU = 4.2;   // échelle UV de la pierre (gros blocs arrondis)
  const yl = y1 - 0.2;
  for (let i = 0; i < n; i++) {
    const aA = a0 + (a1 - a0) * (i / n), aB = a0 + (a1 - a0) * ((i + 1) / n);
    const nA = [-Math.cos(aA), 0, -Math.sin(aA)], nB = [-Math.cos(aB), 0, -Math.sin(aB)];
    // face intérieure (vers le centre) : pierre corail, sous la margelle
    face.quad([P(r0, aA, y0), P(r0, aB, y0), P(r0, aB, yl), P(r0, aA, yl)],
      [nA, nB, nB, nA],
      [[r0 * aA / SU, y0 / SU], [r0 * aB / SU, y0 / SU], [r0 * aB / SU, yl / SU], [r0 * aA / SU, yl / SU]]);
    // margelle : bandeau vertical + dessous + dessus
    const rl = r0 - lip;
    top.quad([P(rl, aA, yl), P(rl, aB, yl), P(rl, aB, y1), P(rl, aA, y1)],
      [nA, nB, nB, nA], [[aA * 4, 0], [aB * 4, 0], [aB * 4, 0.1], [aA * 4, 0.1]]);
    top.quad([P(r0, aA, yl), P(r0, aB, yl), P(rl, aB, yl), P(rl, aA, yl)],
      [[0, -1, 0]], [[0, 0], [0.1, 0], [0.1, 0.1], [0, 0.1]]);
    const pa = P(rl, aA, y1), pb = P(rl, aB, y1), pc = P(r1, aB, y1), pd = P(r1, aA, y1);
    const uvT = (p) => [p[0] / 5, p[2] / 5];
    top.quad([pa, pd, pc, pb], [[0, 1, 0]], [uvT(pa), uvT(pd), uvT(pc), uvT(pb)]);
  }
  // face extérieure (visible depuis la caméra sur les côtés)
  for (let i = 0; i < n; i++) {
    const aA = a0 + (a1 - a0) * (i / n), aB = a0 + (a1 - a0) * ((i + 1) / n);
    const nA = [Math.cos(aA), 0, Math.sin(aA)], nB = [Math.cos(aB), 0, Math.sin(aB)];
    face.quad([P(r1, aA, y0), P(r1, aB, y0), P(r1, aB, y1), P(r1, aA, y1)], [nA, nB, nB, nA],
      [[r1 * aA / SU, y0 / SU], [r1 * aB / SU, y0 / SU], [r1 * aB / SU, y1 / SU], [r1 * aA / SU, y1 / SU]]);
  }
  if (capEnds) {
    for (const [a, s] of [[a0, -1], [a1, 1]]) {
      const tn = [-Math.sin(a) * s, 0, Math.cos(a) * s];
      face.quad([P(r0, a, y0), P(r1, a, y0), P(r1, a, y1 - 0.2), P(r0, a, y1 - 0.2)], [tn],
        [[r0 / SU, y0 / SU], [r1 / SU, y0 / SU], [r1 / SU, yl / SU], [r0 / SU, yl / SU]]);
    }
  }
}

// marches droites d'un escalier radial (centre à l'angle a, de r0 vers r1)
export function radialStairs(face, top, { a, r0, r1, y1, steps, width }) {
  const dir = [Math.cos(a), 0, Math.sin(a)];
  const side = [-Math.sin(a), 0, Math.cos(a)];
  const depth = (r1 - r0) / steps, rise = y1 / steps;
  const at = (r, s, y) => [dir[0] * r + side[0] * s, y, dir[2] * r + side[2] * s];
  const w = width / 2;
  for (let i = 0; i < steps; i++) {
    const ra = r0 + i * depth, rb = ra + depth, y = (i + 1) * rise, yb = i * rise;
    const nIn = [-dir[0], 0, -dir[2]];
    // contremarche (pierre) + giron (grès)
    face.quad([at(ra, -w, yb), at(ra, w, yb), at(ra, w, y), at(ra, -w, y)], [nIn],
      [[0, yb / 2.6], [width / 2.6, yb / 2.6], [width / 2.6, y / 2.6], [0, y / 2.6]]);
    top.quad([at(ra, -w, y), at(ra, w, y), at(rb, w, y), at(rb, -w, y)], [[0, 1, 0]],
      [[0, 0], [1, 0], [1, 0.3], [0, 0.3]]);
    // joues latérales
    for (const s of [-1, 1]) {
      const n = [side[0] * s, 0, side[2] * s];
      face.quad([at(ra, w * s, 0), at(rb, w * s, 0), at(rb, w * s, y), at(ra, w * s, y)], [n],
        [[ra / 2.6, 0], [rb / 2.6, 0], [rb / 2.6, y / 2.6], [ra / 2.6, y / 2.6]]);
    }
  }
}

// fusion avec UV conservés + mesh toon
export function texturedMesh(geos, map, opts = {}) {
  const g = BufferGeometryUtils.mergeGeometries(geos.map(x => (x.index ? x.toNonIndexed() : x)), false);
  const mat = new THREE.MeshToonMaterial({ map, gradientMap, side: opts.side || THREE.DoubleSide, color: opts.color || 0xFFFFFF });
  const m = new THREE.Mesh(g, mat);
  m.receiveShadow = true;
  m.castShadow = !!opts.cast;
  m.raycast = () => {};
  return m;
}

// géométrie placée (copie transformée) pour les fusions texturées
export function placed(geo, { x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0, s = 1, sx, sy, sz } = {}) {
  const g = geo.clone();
  const m = new THREE.Matrix4().compose(
    new THREE.Vector3(x, y, z),
    new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)),
    new THREE.Vector3(sx ?? s, sy ?? s, sz ?? s));
  g.applyMatrix4(m);
  return g.index ? g.toNonIndexed() : g;
}
