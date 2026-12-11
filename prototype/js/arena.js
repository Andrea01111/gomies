// ============================================================
// GOMIES — arena.js : diorama de château (kit Blender .glb).
// v0.2 — fidèle à Arène.jpeg :
//   · rempart pêche à créneaux + herbe, 6 tours à toits coniques
//     ROUGES à écailles, drapeaux jaunes, cristaux sur les tours ;
//   · escalier central (podium.glb), plateformes latérales avec
//     PADS lumineux bleu/rose ;
//   · PADS BONUS dans l'arène (zones de score : this.pads) ;
//   · BARRIÈRES rayées rebondissantes (this.barriers) ;
//   · cascades animées sur les bords de l'île, montgolfières,
//     îles flottantes avec arbres, bannières qui flottent.
// Le mur de jeu reste un clamp mathématique (arenaSim) ; le sol est
// un collider Rapier.
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS } from './config.js';
import { Rng, clamp } from './utils.js';
import { toonMat, glowMat, gradientMap, wavePatch } from './visuals.js';
import { Assets } from './assets.js';

function makeFloorTexture() {
  const S = 512;
  const c = document.createElement('canvas');
  c.width = c.height = S;
  const x = c.getContext('2d');
  const rng = new Rng(7);

  // base sable chaud (référence : sable clair doré)
  x.fillStyle = '#FFD08A';
  x.fillRect(0, 0, S, S);
  for (let i = 0; i < 260; i++) {
    x.fillStyle = rng.chance(0.5) ? 'rgba(240,186,110,0.45)' : 'rgba(255,232,176,0.45)';
    x.fillRect(rng.range(0, S), rng.range(0, S), 2, 2);
  }

  // anneaux concentriques vifs
  const rings = [
    { r: 0.97, w: 12, col: 'rgba(53,224,255,0.40)' },
    { r: 0.80, w: 9, col: 'rgba(255,111,181,0.36)' },
    { r: 0.62, w: 7, col: 'rgba(53,224,255,0.34)' },
    { r: 0.45, w: 10, col: 'rgba(255,201,60,0.44)' },
    { r: 0.28, w: 7, col: 'rgba(255,111,181,0.34)' },
    { r: 0.10, w: 8, col: 'rgba(107,227,165,0.46)' },
  ];
  for (const rg of rings) {
    x.beginPath();
    x.arc(S / 2, S / 2, (S / 2 - 8) * rg.r, 0, Math.PI * 2);
    x.lineWidth = rg.w;
    x.strokeStyle = rg.col;
    x.stroke();
  }

  // médaillon central doré
  x.beginPath();
  x.arc(S / 2, S / 2, 30, 0, Math.PI * 2);
  x.fillStyle = 'rgba(255,201,60,0.95)';
  x.fill();
  x.beginPath();
  x.arc(S / 2, S / 2, 17, 0, Math.PI * 2);
  x.fillStyle = '#FFF3DC';
  x.fill();

  // confettins bonbon éparpillés
  const cols = ['#35E0FF', '#FF6FB5', '#FFC93C', '#6BE3A5', '#A78BFA', '#FF8A1F'];
  for (let i = 0; i < 90; i++) {
    const a = rng.angle();
    const r = rng.range(0.14, 0.96) * (S / 2 - 12);
    x.beginPath();
    x.arc(S / 2 + Math.cos(a) * r, S / 2 + Math.sin(a) * r, rng.range(2.5, 6), 0, Math.PI * 2);
    x.fillStyle = cols[rng.int(0, cols.length - 1)] + '66';
    x.fill();
  }

  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
}

// texture de cascade : stries verticales claires (défilement vertical)
function makeWaterTexture() {
  const W = 64, H = 256;
  const c = document.createElement('canvas');
  c.width = W; c.height = H;
  const x = c.getContext('2d');
  x.clearRect(0, 0, W, H);
  const rng = new Rng(91);
  for (let i = 0; i < 46; i++) {
    const w = rng.range(1.5, 5);
    const x0 = rng.range(0, W);
    const g = x.createLinearGradient(0, 0, 0, H);
    g.addColorStop(0, 'rgba(255,255,255,0.95)');
    g.addColorStop(0.55, 'rgba(210,244,255,0.75)');
    g.addColorStop(1, 'rgba(150,220,255,0.15)');
    x.fillStyle = g;
    x.fillRect(x0, 0, w, H);
  }
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  return tex;
}

export class Arena {
  constructor(scene, phys, assets) {
    this.scene = scene;
    this.assets = assets;
    this.phys = phys;
    const R = CFG.arena.radius;
    const rng = new Rng(1234);
    this._geos = [];
    this._meshes = [];
    this._mergePool = new THREE.Group();   // kit statique → fusion (perf)
    this._animated = [];                   // objets animés (non fusionnés)
    this.pads = [];                        // zones bonus (gameplay)
    this.barriers = [];                    // obstacles rebondissants (gameplay)
    this._t = 0;

    // ---- sol de l'arène (sable chaud) ----
    const Rf = R * CFG.arena.bowlFlatFrac;   // fond plat de la cuvette
    const floorGeo = new THREE.CircleGeometry(Rf, 72);
    this._geos.push(floorGeo);
    this.floorMesh = new THREE.Mesh(floorGeo, new THREE.MeshToonMaterial({
      map: makeFloorTexture(), gradientMap,
    }));
    this.floorMesh.rotation.x = -Math.PI / 2;
    this.floorMesh.receiveShadow = true;
    this.floorMesh.raycast = () => {};
    scene.add(this.floorMesh);

    // ---- CUVETTE : remontée des bords autour du fond plat ----
    // Rapier 0.14 n'expose pas de collider conique simple : la pente est
    // VISUELLE (cône) et son effet est une force de rappel vers le centre
    // dans arenaSim (CFG.arena.bowlPull). Les parois du haut bloquent.
    const bowlGeo = new THREE.CylinderGeometry(R, Rf, CFG.arena.bowlDepth, 72, 1, true);
    this._geos.push(bowlGeo);
    const bowlMat = new THREE.MeshToonMaterial({
      map: makeFloorTexture(), gradientMap, side: THREE.DoubleSide,
    });
    this.bowlMesh = new THREE.Mesh(bowlGeo, bowlMat);
    this.bowlMesh.position.y = CFG.arena.bowlDepth / 2;
    this.bowlMesh.receiveShadow = true;
    this.bowlMesh.raycast = () => {};
    scene.add(this.bowlMesh);

    // ---- rempart : 18 segments GLB (arc + créneau + herbe) ----
    const SEG = 18;
    for (let i = 0; i < SEG; i++) {
      const a = (i / SEG) * Math.PI * 2;
      const seg = assets.get('wall_segment');
      seg.rotation.y = -a;
      this._add(seg);
    }

    // liseré lumineux cyan au sommet du rempart
    const wallR = R + 0.75;
    const rim = new THREE.Mesh(
      new THREE.TorusGeometry(wallR + 0.2, 0.07, 8, 72), glowMat(0x2FD3FF, 0.55));
    this._geos.push(rim.geometry);
    rim.rotation.x = Math.PI / 2;
    rim.position.y = 1.95;
    rim.renderOrder = 9;
    rim.raycast = () => {};
    scene.add(rim);

    // ---- 7 tours à toits coniques rouges (drapeaux + cristaux dans le GLB) ----
    for (let i = 0; i < 7; i++) {
      const a = (i / 7) * Math.PI * 2 + 0.35;
      const t = assets.get('tower');
      t.position.set(Math.cos(a) * (R + 2.9), 0, Math.sin(a) * (R + 2.9));
      t.rotation.y = -a + Math.PI / 2;
      t.scale.setScalar(i % 2 === 0 ? 1.32 : 1.08);
      this._add(t);
    }

    // ---- bannières qui flottent sur le rempart (shader de vague) ----
    this.flagMat = new THREE.MeshToonMaterial({
      color: 0xFFD400, gradientMap, side: THREE.DoubleSide,
    });
    wavePatch(this.flagMat);
    for (let i = 0; i < 7; i++) {
      const a = (i / 7) * Math.PI * 2 + 0.22;
      const b = assets.get('banner');
      b.position.set(Math.cos(a) * (R + 0.9), 1.0, Math.sin(a) * (R + 0.9));
      b.rotation.y = -a;
      b.traverse((o) => {
        if (o.isMesh && (o.name === 'BannerFlag' || o.name === 'BannerTip')) {
          o.material = this.flagMat;
        }
      });
      this._add(b);
    }

    // ---- escalier du château (derrière le rempart, référence) ----
    const stairs = assets.get('stairs');
    stairs.position.set(0, 0, -21.4);
    stairs.scale.setScalar(1.35);
    this._add(stairs);

    // ---- podium central (GLB) + halo ----
    const podium = assets.get('podium');
    this._add(podium);
    const podiumGlow = new THREE.Mesh(
      new THREE.TorusGeometry(2.55, 0.06, 6, 40), glowMat(COLORS.gold, 0.5));
    this._geos.push(podiumGlow.geometry);
    podiumGlow.rotation.x = Math.PI / 2;
    podiumGlow.position.y = 0.34;
    podiumGlow.renderOrder = 9;
    podiumGlow.raycast = () => {};
    scene.add(podiumGlow);

    // ---- 3 plateformes latérales avec pads colorés ----
    const platCols = [COLORS.you, COLORS.ai, COLORS.gold];
    for (let i = 0; i < 3; i++) {
      const a = (i / 3) * Math.PI * 2 + 0.9;
      const px = Math.cos(a) * (R + 5.6), pz = Math.sin(a) * (R + 5.6);
      const plat = assets.get('side_platform');
      plat.position.set(px, 0, pz);
      plat.rotation.y = -a;
      plat.traverse((o) => {
        if (o.isMesh && o.name === 'PlatPad') o.material = toonMat(platCols[i]);
      });
      this._add(plat);
    }

    this._buildPads(rng);
    this._buildBarriers(rng);
    this._buildWaterfalls(rng);
    this._buildBalloons(rng);
    this._buildDecor(rng);

    // ---- ÎLE FLOTTANTE : plateau d'herbe + falaise rocheuse (référence) ----
    const outerGeo = new THREE.CircleGeometry(30, 48);
    this._geos.push(outerGeo);
    const outer = new THREE.Mesh(outerGeo, toonMat(0x7FD96F));
    outer.rotation.x = -Math.PI / 2;
    outer.position.y = -0.05;
    outer.raycast = () => {};
    scene.add(outer);
    this.outerMesh = outer;

    // dessous de l'île : cône rocheux inversé (elle FLOTTE dans le ciel)
    const cliffGeo = new THREE.ConeGeometry(30, 30, 26, 1, true);
    this._geos.push(cliffGeo);
    const cliff = new THREE.Mesh(cliffGeo, toonMat(0xA9744F));
    cliff.position.y = -15.1;
    cliff.rotation.x = Math.PI;          // pointe vers le bas
    cliff.raycast = () => {};
    scene.add(cliff);
    this._meshes.push(cliff);

    // ceinture de rochers sous le plateau (bord de falaise)
    const rimGeo = new THREE.TorusGeometry(29.2, 1.1, 8, 48);
    this._geos.push(rimGeo);
    const rimRock = new THREE.Mesh(rimGeo, toonMat(0x8B5C3E));
    rimRock.rotation.x = Math.PI / 2;
    rimRock.position.y = -0.9;
    rimRock.raycast = () => {};
    scene.add(rimRock);
    this._meshes.push(rimRock);

    // ---- collider du sol (Rapier) : grand cuboid, surface y=0 ----
    this.floorCollider = phys.staticFloor({ type: 'floor' });
  }

  // ---------- PADS BONUS (dans l'arène) ----------
  _buildPads(rng) {
    const R = CFG.arena.radius;
    const n = 4;
    const box = new THREE.Group();
    const chevMat = new THREE.MeshBasicMaterial({ color: 0xFFFFFF });
    for (let i = 0; i < n; i++) {
      const a = (i / n) * Math.PI * 2 + 0.55;
      const x = Math.cos(a) * (R - 3.4);
      const z = Math.sin(a) * (R - 3.4);
      const color = i % 2 === 0 ? COLORS.you : COLORS.ai;
      const pad = this.assets.get('pad');
      pad.position.set(x, 0.02, z);
      pad.rotation.y = -a;
      pad.traverse((o) => {
        if (!o.isMesh) return;
        // jeton SOLIDE coloré (lisible) + chevrons blancs + halo additif à part
        if (o.name === 'PadGlow') o.material = toonMat(color);
        else if (o.name.startsWith('PadChevron')) o.material = chevMat;
      });
      box.add(pad);
      this.pads.push({ x, z, r: CFG.pads.radius, color });
    }
    const merged = Assets.mergeStatic(box);
    merged.traverse((o) => { o.raycast = () => {}; });
    this.scene.add(merged);
    this._meshes.push(merged);
    for (const c of merged.children) this._geos.push(c.geometry);

    // halo pulsé par couleur de pad (2 draws : un par couleur)
    this._padHalos = [];
    for (let k = 0; k < 2; k++) {
      const color = k === 0 ? COLORS.you : COLORS.ai;
      const geo = new THREE.TorusGeometry(CFG.pads.radius * 0.98, 0.055, 6, 40);
      this._geos.push(geo);
      const m = new THREE.Mesh(geo, glowMat(color, 0.42));
      m.rotation.x = Math.PI / 2;
      m.renderOrder = 8;
      m.raycast = () => {};
      this.scene.add(m);
      this._meshes.push(m);
      this._padHalos.push({ mesh: m, color: k });
    }
  }

  // ---------- BARRIÈRES rayées ----------
  _buildBarriers(rng) {
    const R = CFG.arena.radius;
    const n = CFG.barriers.count;
    const box = new THREE.Group();
    for (let i = 0; i < n; i++) {
      const a = (i / n) * Math.PI * 2 + 1.35;
      const x = Math.cos(a) * (R - 5.8);
      const z = Math.sin(a) * (R - 5.8);
      const bar = this.assets.get('barrier');
      bar.position.set(x, 0, z);
      bar.rotation.y = -a + rng.range(-0.25, 0.25);
      box.add(bar);
      this.barriers.push({ x, z, r: CFG.barriers.radius });
    }
    const merged = Assets.mergeStatic(box);
    merged.traverse((o) => { o.raycast = () => {}; });
    merged.castShadow = true;
    this.scene.add(merged);
    this._meshes.push(merged);
    for (const c of merged.children) this._geos.push(c.geometry);
  }

  // ---------- CASCADES sur les bords de l'île ----------
  _buildWaterfalls(rng) {
    const R = CFG.arena.radius + 1.9;
    this.waterMat = new THREE.MeshBasicMaterial({
      map: makeWaterTexture(), transparent: true, opacity: 0.92,
      side: THREE.DoubleSide, depthWrite: false, fog: false,
    });
    // NB : PAS de fusion ici — la fusion jette les UV et la cascade
    // texturée en a besoin (4 plans partagent le même matériau).
    for (let i = 0; i < 4; i++) {
      const a = (i / 4) * Math.PI * 2 + 0.42;
      const geo = new THREE.PlaneGeometry(2.6, 26, 1, 8);
      this._geos.push(geo);
      const m = new THREE.Mesh(geo, this.waterMat);
      m.position.set(Math.cos(a) * R, -11, Math.sin(a) * R);
      m.rotation.y = -a + Math.PI / 2;
      m.rotation.x = 0.04;
      m.renderOrder = 4;
      m.raycast = () => {};
      this.scene.add(m);
      this._meshes.push(m);
    }
  }

  // ---------- MONTGOLFIÈRES ----------
  _buildBalloons(rng) {
    this._balloons = [];
    for (let i = 0; i < 2; i++) {
      const a = rng.angle();
      const d = rng.range(30, 42);
      const b = this.assets.get('balloon');
      b.position.set(Math.cos(a) * d, 22 + i * 9, Math.sin(a) * d);
      b.rotation.y = rng.angle();
      b.scale.setScalar(1.5 + i * 0.4);
      b.raycast = () => {};
      b.traverse((o) => { o.raycast = () => {}; });
      this.scene.add(b);
      this._meshes.push(b);
      this._balloons.push({ obj: b, y0: b.position.y, ph: rng.range(0, 6), sp: rng.range(0.35, 0.6) });
    }
  }

  // ---------- décor : îles flottantes, cristaux, buissons ----------
  _buildDecor(rng) {
    const R = CFG.arena.radius;
    // îles flottantes autour du château (avec arbres)
    for (let i = 0; i < 4; i++) {
      const a = rng.angle();
      const d = rng.range(R + 16, R + 34);
      const isl = this.assets.get('island');
      isl.position.set(Math.cos(a) * d, rng.range(-6, 10), Math.sin(a) * d);
      isl.rotation.y = rng.angle();
      isl.scale.setScalar(rng.range(0.8, 1.5));
      this._add(isl);
      const tr = this.assets.get('tree');
      tr.position.set(isl.position.x + rng.range(-1.5, 1.5), isl.position.y + 1.1,
        isl.position.z + rng.range(-1.5, 1.5));
      tr.scale.setScalar(rng.range(0.8, 1.2));
      this._add(tr);
    }
    // cristaux décoratifs sur le pourtour
    const cryCols = [COLORS.you, COLORS.ai, COLORS.gold, 0x2FD3FF, COLORS.mint, COLORS.grape];
    for (let i = 0; i < 6; i++) {
      const a = rng.angle();
      const rr = rng.range(R + 2.2, R + 4.6);
      const cry = this.assets.get('crystal_deco');
      cry.position.set(Math.cos(a) * rr, 0.55, Math.sin(a) * rr);
      cry.scale.set(1, rng.range(1.3, 2.1), 1);
      cry.rotation.y = rng.angle();
      cry.traverse((o) => { if (o.isMesh) o.material = toonMat(cryCols[i]); });
      this._add(cry);
    }
    // buissons
    for (let i = 0; i < 6; i++) {
      const a = rng.angle();
      const rr = rng.range(R + 1.6, R + 3.4);
      const b = this.assets.get('bush');
      b.position.set(Math.cos(a) * rr, 0.35, Math.sin(a) * rr);
      b.scale.set(1, rng.range(0.7, 1.0), 1);
      b.rotation.y = rng.angle();
      this._add(b);
    }
  }

  _add(m) {
    m.raycast = () => {};
    m.traverse((o) => { o.raycast = () => {}; });
    this._mergePool.add(m);
    return m;
  }

  // fusionne le kit par matériau (~15 draws au lieu de ~200)
  finalize() {
    const merged = Assets.mergeStatic(this._mergePool);
    merged.traverse((o) => { o.raycast = () => {}; });
    merged.castShadow = true;
    this.scene.add(merged);
    for (const child of merged.children) this._geos.push(child.geometry);
    this._mergePool.clear();
    this.merged = merged;
  }

  // ---------- animations (cascades, halos, montgolfières) ----------
  update(dt) {
    this._t += dt;
    if (this.waterMat) this.waterMat.map.offset.y = -this._t * 1.15;
    if (this._padHalos) {
      for (const h of this._padHalos) {
        const pad = this.pads.find(p => (p.color === COLORS.you) === (h.color === 0));
        if (!pad) continue;
        const s = CFG.pads.radius * (1 + Math.sin(this._t * 2.6 + pad.x) * 0.06);
        h.mesh.scale.set(s, s, 1);
        h.mesh.position.set(pad.x, 0.1, pad.z);
        h.mesh.material.opacity = 0.4 + Math.sin(this._t * 3.1 + pad.x) * 0.18;
      }
    }
    if (this._balloons) {
      for (const b of this._balloons) {
        b.obj.position.y = b.y0 + Math.sin(this._t * b.sp + b.ph) * 1.6;
        b.obj.rotation.y += dt * 0.06;
      }
    }
    if (this.flagMat && this.flagMat._uTime) this.flagMat._uTime.value = this._t;
  }
}

// ---------- îles flottantes autour du tube (décor, cf. tube2.jpeg) ----------
export function buildIslands(scene, assets, rngSeed = 31) {
  const rng = new Rng(rngSeed);
  const group = new THREE.Group();
  const count = 9;
  for (let i = 0; i < count; i++) {
    const a = rng.angle();
    const dist = rng.range(16, 34);
    const y = rng.range(50, 270);
    const isl = new THREE.Group();
    const s = rng.range(1.7, 3.6);
    const rock = assets.get('island');
    rock.scale.setScalar(s);
    rock.rotation.set(0, rng.range(0, 6), 0);
    isl.add(rock);
    const tr = assets.get('tree');
    tr.scale.setScalar(s * rng.range(0.5, 0.8));
    tr.position.set(rng.range(-1, 1) * s * 0.25, s * 0.55, rng.range(-1, 1) * s * 0.25);
    isl.add(tr);
    const cry = assets.get('crystal_deco');
    cry.scale.setScalar(s * 0.3);
    cry.position.set(rng.range(-1, 1) * s * 0.45, s * 0.55, rng.range(-1, 1) * s * 0.45);
    isl.add(cry);
    isl.position.set(Math.cos(a) * dist, y, Math.sin(a) * dist);
    isl.raycast = () => {};
    isl.traverse((o) => { o.raycast = () => {}; });
    group.add(isl);
  }
  const merged = Assets.mergeStatic(group);
  merged.traverse((o) => { o.raycast = () => {}; });
  scene.add(merged);
  return merged;
}
