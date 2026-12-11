// ============================================================
// GOMIES — assets.js : chargement des GLB (pipeline Blender),
// conversion des matériaux en toon/candy, cache + clones,
// fusion des géométries statiques (draw calls), teinte bonbon,
// accessoires de palier. 100 % local (zéro CDN).
// ============================================================
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import * as BufferGeometryUtils from 'three/addons/utils/BufferGeometryUtils.js';
import { COLORS, TIERS } from './config.js';
import { gradientMap, toonMat } from './visuals.js';

// matériau d'un GLB converti : MeshToonMaterial à la couleur de base
// du matériau Blender (cache par couleur hex → beaucoup de meshes
// partagent un matériau, donc une seule draw après fusion)
function toonFromGLTF(srcMat) {
  const c = (srcMat && srcMat.color) ? srcMat.color.getHex() : 0xF5E1C0;
  return toonMat(c);
}

// matériaux basic partagés (cache) : sans ça, chaque mesh crée son
// propre matériau et la fusion par matériau ne fait plus rien.
const _basicCache = new Map();
function basicMat(color, opts = null) {
  const key = color + (opts ? JSON.stringify(opts) : '');
  if (!_basicCache.has(key)) _basicCache.set(key, new THREE.MeshBasicMaterial({ color, ...(opts || {}) }));
  return _basicCache.get(key);
}

// ---------- conversion des matériaux d'un GLB chargé ----------
// Noms d'objets = contrat avec les scripts tools/blender/*.py.
// Le corps du gomie garde son matériau gummy propre (js/gomie.js).
function convertMaterials(root) {
  root.traverse((o) => {
    if (!o.isMesh) return;
    o.castShadow = true;
    o.raycast = () => {};   // le picking passe par des raycasts explicites
    const n = o.name;
    if (n === 'Body') return;                     // géré par gomie.js
    if (n.startsWith('Eye') || n.startsWith('Glint') || n === 'Tooth') {
      o.material = basicMat(0xffffff);
    } else if (n.startsWith('Glass')) {
      o.material = basicMat(0x2A1C3E);
    } else if (n.startsWith('Pupil')) {
      o.material = basicMat(0x141B2E);            // pupilles bleu-noir (référence)
    } else if (n === 'MouthIn') {
      o.material = basicMat(0x123346);            // intérieur bleu nuit (référence)
    } else if (n === 'MouthIn2') {
      o.material = basicMat(0x4A2A56);            // intérieur plus clair
    } else if (n.startsWith('Cheek')) {
      o.material = basicMat(0xFF9FB8, { transparent: true, opacity: 0.9 });
    } else if (n === 'MouthLip') {
      o.material = toonMat(0xD9418B);
    } else if (n === 'PlatPad') {
      o.material = toonMat(COLORS.gold);          // recoloré par arena.js
    } else if (n === 'BannerFlag' || n === 'BannerTip') {
      o.material = basicMat(COLORS.you, { side: THREE.DoubleSide });
    } else if (n === 'Crystal' || n === 'CrystalDeco') {
      o.material = toonMat(0x2FD3FF);             // recoloré par instance
    } else if (n === 'PadGlow' || n === 'PadChevron') {
      o.material = basicMat(0xBFF4FF);            // recoloré par instance
    } else if (n.startsWith('Arm') || n.startsWith('Foot')) {
      o.material = toonMat(COLORS.you);           // teinté par instance
    } else {
      o.material = toonFromGLTF(o.material);
    }
  });
}

// ---------- fusion de groupes du gomie (perf draw calls) ----------
// EyeL+EyeR+GlintL+GlintR → Eyes (blanc) · PupilL+PupilR → Pupils.
// Les deux yeux clignent ensemble (même échelle), les pupilles
// partagent le même offset de regard : 2 draws au lieu de 6.
// La géométrie est cuite avec le scale de base SANS l'élongation Y
// des yeux (le mesh fusionné porte scale.y=1.12, le clignement anime
// ce scale).
function mergeGomieGroups(root) {
  const groups = [
    ['Eyes', ['EyeL', 'EyeR', 'GlintL', 'GlintR'],
      (o) => { o.scale.y = 1; },                  // l'élongation vit sur le mesh fusionné
      (m) => { m.scale.set(1, 1.12, 1); }],
    ['Pupils', ['PupilL', 'PupilR'], null, (m) => { m.position.set(0, 0, 0); }],
  ];
  for (const [name, sources, pre, post] of groups) {
    const byMat = new Map();
    const found = [];
    root.traverse((o) => { if (sources.includes(o.name)) found.push(o); });
    if (!found.length) continue;
    for (const o of found) {
      if (pre) pre(o);
      const g = bake(o);
      if (!byMat.has(o.material)) byMat.set(o.material, []);
      byMat.get(o.material).push(g);
      o.parent.remove(o);
    }
    for (const [material, geos] of byMat) {
      const merged = geos.length === 1 ? geos[0] : BufferGeometryUtils.mergeGeometries(geos, false);
      const m = new THREE.Mesh(merged, material);
      m.name = name;
      m.raycast = () => {};
      if (post) post(m);
      root.add(m);
    }
  }
}

// bake la transformée monde d'un mesh dans sa géométrie (clone)
function bake(o) {
  let g = o.geometry.clone();
  o.updateWorldMatrix(true, false);
  const m = o.matrixWorld;
  const p = g.attributes.position;
  const v = new THREE.Vector3();
  for (let i = 0; i < p.count; i++) {
    v.fromBufferAttribute(p, i).applyMatrix4(m);
    p.setXYZ(i, v.x, v.y, v.z);
  }
  if (g.attributes.normal) {
    const nm = new THREE.Matrix3().getNormalMatrix(m);
    const n = new THREE.Vector3();
    const na = g.attributes.normal;
    for (let i = 0; i < na.count; i++) {
      n.fromBufferAttribute(na, i).applyMatrix3(nm).normalize();
      na.setXYZ(i, n.x, n.y, n.z);
    }
  }
  for (const key of Object.keys(g.attributes)) {
    if (!['position', 'normal'].includes(key)) g.deleteAttribute(key);
  }
  if (!g.index) g = BufferGeometryUtils.mergeVertices(g);
  g.attributes.position.needsUpdate = true;
  return g;
}

// fusionne TOUS les meshes d'un asset par matériau (corail : 9 → 3
// meshes — les bras rotatifs du tube restent lisibles côté perf)
function mergeAssetByMaterial(root) {
  const byMat = new Map();
  const toRemove = [];
  root.traverse((o) => {
    if (!o.isMesh) return;
    if (!byMat.has(o.material)) byMat.set(o.material, []);
    byMat.get(o.material).push(bake(o));
    toRemove.push(o);
  });
  for (const o of toRemove) o.parent.remove(o);
  for (const [material, geos] of byMat) {
    const merged = geos.length === 1 ? geos[0] : BufferGeometryUtils.mergeGeometries(geos, false);
    const m = new THREE.Mesh(merged, material);
    m.name = root.name + '_merged';
    m.raycast = () => {};
    root.add(m);
  }
}

// assets fusionnés au chargement (statiques, jamais recolorés par instance)
// NB : banner / side_platform / pad sont recolorés par instance (js/arena.js)
// → ils gardent leurs nœuds et leur géométrie d'origine.
const MERGE_ON_LOAD = [
  'coral1', 'coral2', 'coral3', 'coral4', 'antenna', 'hat', 'glasses', 'crown', 'halo',
  'tower', 'wall_segment', 'podium', 'stairs', 'launchpad',
  'balloon', 'barrier', 'island', 'tree', 'cone',
];

// ---------- lecture d'un GLB, binaire OU base64 ----------
// Les .glb du dépôt sont stockés en base64 texte (signature "Z2xU"),
// mais le pipeline Blender peut aussi produire du binaire : on détecte
// la signature "glTF" sur les 4 premiers octets et on décode seulement
// si nécessaire. Un clone frais charge donc ses assets dans les 2 cas.
const GLB_MAGIC = [0x67, 0x6C, 0x54, 0x46];   // "glTF"

export function isBinaryGlb(u8) {
  return u8.length > 4 && GLB_MAGIC.every((b, i) => u8[i] === b);
}

export function decodeBase64ToBytes(text) {
  const clean = text.replace(/[^A-Za-z0-9+/=]/g, '');
  const bin = atob(clean);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

export async function fetchAssetBytes(url) {
  const res = await fetch(url, { cache: 'force-cache' });
  if (!res.ok) throw new Error(`Asset introuvable : ${url} (${res.status})`);
  const u8 = new Uint8Array(await res.arrayBuffer());
  return isBinaryGlb(u8) ? u8 : decodeBase64ToBytes(new TextDecoder().decode(u8));
}

// ---------- Assets : cache + helpers ----------
export class Assets {
  constructor() {
    this.loader = new GLTFLoader();
    this.scenes = new Map();   // nom → THREE.Group (modèle converti, partagé)
    this.ready = false;
  }

  // charge tous les GLB une fois au boot (avant le premier rendu)
  async loadAll(onProgress) {
    const names = [
      'gomie', 'antenna', 'hat', 'glasses', 'crown', 'halo',
      'coral1', 'coral2', 'coral3', 'coral4',
      'rock', 'crystal', 'cone', 'launchpad',
      'wall_segment', 'tower', 'podium', 'stairs', 'side_platform', 'pad', 'barrier',
      'bush', 'crystal_deco', 'banner', 'balloon', 'island', 'tree',
    ];
    let done = 0;
    await Promise.all(names.map(async (name) => {
      const bytes = await fetchAssetBytes(`./assets/${name}.glb`);
      const gltf = await this.loader.parseAsync(bytes.buffer, './assets/');
      const scene = gltf.scene;
      scene.name = name;
      convertMaterials(scene);
      if (name === 'gomie') mergeGomieGroups(scene);
      if (MERGE_ON_LOAD.includes(name)) mergeAssetByMaterial(scene);
      this.scenes.set(name, scene);
      done++;
      if (onProgress) onProgress(done, names.length);
    }));
    this.ready = true;
  }

  // clone d'instance (géométries partagées, matériaux partagés)
  get(name) {
    const src = this.scenes.get(name);
    if (!src) throw new Error('Asset non chargé : ' + name);
    const c = src.clone(true);
    c.traverse((o) => { o.raycast = () => {}; });
    return c;
  }

  // ---------- teinte bonbon des membres (bras/pieds) ----------
  static tintLimbs(clone, candyHex) {
    const m = toonMat(candyHex);
    // langue : même teinte que le corps, en plus clair (référence)
    const tongue = toonMat(new THREE.Color(candyHex).lerp(new THREE.Color(0xFFFFFF), 0.22).getHex());
    clone.traverse((o) => {
      if (!o.isMesh) return;
      if (o.name.startsWith('Arm') || o.name.startsWith('Foot')) o.material = m;
      else if (o.name === 'Tongue') o.material = tongue;
    });
  }

  // recolore un mesh de kit par nom (retourne le matériau toon caché)
  static recolor(mesh, hex) {
    mesh.material = toonMat(hex);
    return mesh.material;
  }

  // ---------- fusion de géométries statiques ----------
  // Bakes les world matrices et fusionne par matériau : N meshes →
  // quelques draws.
  static mergeStatic(root, { exclude = () => false, deep = true } = {}) {
    const byMat = new Map();
    root.updateMatrixWorld(true);
    const toRemove = [];
    root.traverse((o) => {
      if (!o.isMesh || exclude(o)) return;
      let g = o.geometry.clone();
      const v = new THREE.Vector3();
      const applyM = (m) => {
        const p = g.attributes.position;
        for (let i = 0; i < p.count; i++) {
          v.fromBufferAttribute(p, i).applyMatrix4(m);
          p.setXYZ(i, v.x, v.y, v.z);
        }
        if (g.attributes.normal) {
          const nm = new THREE.Matrix3().getNormalMatrix(m);
          const n = new THREE.Vector3();
          const na = g.attributes.normal;
          for (let i = 0; i < na.count; i++) {
            n.fromBufferAttribute(na, i).applyMatrix3(nm).normalize();
            na.setXYZ(i, n.x, n.y, n.z);
          }
        }
        if (g.index) g.index.needsUpdate = true;
        g.attributes.position.needsUpdate = true;
        if (g.attributes.normal) g.attributes.normal.needsUpdate = true;
      };
      applyM(o.matrixWorld);
      if (!g.index) {
        g = BufferGeometryUtils.mergeVertices(g);
      }
      // retirer les attributs inutiles pour la fusion
      for (const key of Object.keys(g.attributes)) {
        if (!['position', 'normal'].includes(key)) g.deleteAttribute(key);
      }
      const matKey = o.material.uuid;
      if (!byMat.has(matKey)) byMat.set(matKey, { material: o.material, geos: [] });
      byMat.get(matKey).geos.push(g);
      toRemove.push(o);
    });
    const out = new THREE.Group();
    for (const { material, geos } of byMat.values()) {
      const merged = geos.length === 1 ? geos[0] : BufferGeometryUtils.mergeGeometries(geos, false);
      const m = new THREE.Mesh(merged, material);
      m.castShadow = true;
      m.receiveShadow = false;
      m.raycast = () => {};
      out.add(m);
    }
    for (const o of toRemove) o.parent.remove(o);
    if (deep) out.name = 'merged';
    return out;
  }
}

// ---------- métadonnées colliders (contrat tools/blender) ----------
// Corail : origine à la paroi, branches vers -X (voir make_obstacles.py).
// Une sphère par segment de branche : approximation du collider visuel.
export const CORAL_COLLIDERS = [
  { p: [-0.55, 0.02, 0.02], r: 0.55 },
  { p: [-1.45, -0.06, 0.02], r: 0.48 },
  { p: [-2.25, -0.16, -0.02], r: 0.42 },
  { p: [-1.85, -0.30, 0.22], r: 0.32 },
];

// nom d'accessoire par palier (7 paliers)
export const TIER_ACCESSORY = [null, 'antenna', 'hat', 'glasses', 'crown', 'crown', 'halo'];
