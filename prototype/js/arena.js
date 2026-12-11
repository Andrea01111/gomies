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
import * as Kit from './arenaKit.js';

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

    // ============================================================
    // v0.4 — fidèle à Images/jeu/Arène.jpeg : FOSSE en dalles de grès,
    // GRADINS en terrasses (pierre corail + margelle dorée), escalier
    // central vers le château, île flottante ouverte vers l'avant.
    // Repère : la caméra d'arène est côté +z ; « l'arrière » est a = -π/2.
    // ============================================================
    const BACK = -Math.PI / 2;
    const L1 = 2.0, L2 = 4.0;                 // hauteurs des 2 gradins
    const R1 = R + 4.2, R2 = R + 7.6;         // rayons extérieurs des gradins
    this.levels = { L1, L2, R1, R2, BACK };
    this.islandR = R + 13;

    // ---- sol : dalles de grès (plat, la cuvette est jouée par arenaSim) ----
    const floorTex = Kit.flagstoneTexture();
    floorTex.repeat.set(4, 4);
    const floorGeo = new THREE.CircleGeometry(R + 0.3, 72);
    this._geos.push(floorGeo);
    this.floorMesh = new THREE.Mesh(floorGeo, new THREE.MeshToonMaterial({ map: floorTex, gradientMap }));
    this.floorMesh.rotation.x = -Math.PI / 2;
    this.floorMesh.receiveShadow = true;
    this.floorMesh.raycast = () => {};
    scene.add(this.floorMesh);
    // ombre de contact au pied du mur (volume, lisibilité du bord)
    const aoGeo = new THREE.CircleGeometry(R + 0.3, 72);
    this._geos.push(aoGeo);
    const ao = new THREE.Mesh(aoGeo, new THREE.MeshBasicMaterial({
      map: Kit.contactShadowTexture(), transparent: true, depthWrite: false }));
    ao.rotation.x = -Math.PI / 2;
    ao.position.y = 0.015;
    ao.renderOrder = 2;
    ao.raycast = () => {};
    scene.add(ao);
    this._meshes.push(ao);

    // ---- GRADINS ----
    const face = new Kit.QuadAcc(), top = new Kit.QuadAcc();
    const GAP = 0.19;                          // demi-ouverture de l'escalier (rad)
    const SPAN1 = 1.95, SPAN2 = 1.12;          // demi-étendues angulaires
    // niveau 1 : enveloppe l'arrière et les côtés
    Kit.terraceSector(face, top, { r0: R, r1: R1, y1: L1, a0: BACK - SPAN1, a1: BACK - GAP });
    Kit.terraceSector(face, top, { r0: R, r1: R1, y1: L1, a0: BACK + GAP, a1: BACK + SPAN1 });
    // niveau 2 : l'arrière, sous le château
    Kit.terraceSector(face, top, { r0: R1, r1: R2 + 2.6, y0: L1 - 0.2, y1: L2, a0: BACK - SPAN2, a1: BACK - GAP * 0.72 });
    Kit.terraceSector(face, top, { r0: R1, r1: R2 + 2.6, y0: L1 - 0.2, y1: L2, a0: BACK + GAP * 0.72, a1: BACK + SPAN2 });
    // margelle basse à l'avant (la fosse reste fermée)
    Kit.terraceSector(face, top, { r0: R, r1: R + 1.0, y1: 0.55, a0: BACK + SPAN1, a1: BACK + Math.PI * 2 - SPAN1, lip: 0.18 });
    // escalier central : du sable jusqu'au château
    Kit.radialStairs(face, top, { a: BACK, r0: R - 0.2, r1: R2 + 0.6, y1: L2, steps: 9, width: 2 * R * Math.sin(GAP) + 0.3 });
    const stoneTex = Kit.stoneTexture();
    const sandTex = Kit.sandTopTexture();
    const faceMesh = Kit.texturedMesh([face.geometry()], stoneTex);
    const topMesh = Kit.texturedMesh([top.geometry()], sandTex);
    for (const m of [faceMesh, topMesh]) { scene.add(m); this._meshes.push(m); this._geos.push(m.geometry); }

    // ---- CHÂTEAU sur le gradin du haut : rempart à arcades + tours ----
    const segA = 7.41 / 20.6;                  // largeur angulaire d'un segment GLB
    for (let k = -3; k <= 3; k++) {
      if (k === 0) continue;                   // ouverture en haut de l'escalier
      const a = BACK + k * segA;
      const seg = assets.get('wall_segment');
      seg.rotation.y = -a;
      seg.position.y = L2 - 0.05;
      seg.scale.y = 1.6;                       // rempart plus haut (référence)
      this._add(seg);
    }
    // grandes tours (toits rouges à écailles) : de part et d'autre de
    // l'escalier et aux coins du château
    const towers = [
      { a: BACK - 0.55, r: R2 + 1.6, y: L2, s: 0.86 },
      { a: BACK + 0.55, r: R2 + 1.6, y: L2, s: 0.86 },
      { a: BACK - 0.88, r: R2 - 1.2, y: L2, s: 0.78 },
      { a: BACK + 0.88, r: R2 - 1.2, y: L2, s: 0.78 },
    ];
    for (const t of towers) {
      const tw = assets.get('tower');
      tw.position.set(Math.cos(t.a) * t.r, t.y, Math.sin(t.a) * t.r);
      tw.rotation.y = -t.a + Math.PI / 2;
      tw.scale.setScalar(t.s);
      this._add(tw);
    }
    // tourelle avec cristal à l'avant droite (référence)
    {
      const a = 0.78, r = R + 3.1;
      const tw = assets.get('tower');
      tw.position.set(Math.cos(a) * r, 0, Math.sin(a) * r);
      tw.rotation.y = -a + Math.PI / 2;
      tw.scale.setScalar(0.62);
      this._add(tw);
    }

    // ---- bannières qui flottent sur le rempart (shader de vague) ----
    this.flagMat = new THREE.MeshToonMaterial({
      color: 0xFFD400, gradientMap, side: THREE.DoubleSide,
    });
    wavePatch(this.flagMat);
    for (const k of [-2.5, -1.5, 1.5, 2.5]) {
      const a = BACK + k * segA;
      const b = assets.get('banner');
      b.position.set(Math.cos(a) * (R2 + 0.2), L2 + 1.9, Math.sin(a) * (R2 + 0.2));
      b.rotation.y = -a;
      b.traverse((o) => {
        if (o.isMesh && (o.name === 'BannerFlag' || o.name === 'BannerTip')) {
          o.material = this.flagMat;
        }
      });
      this._add(b);
    }

    // ---- PADS décoratifs sur les gradins + chevrons holographiques ----
    const ledgePads = [
      { a: BACK - 0.78, r: R + 2.2, y: L1, c: COLORS.you },
      { a: BACK + 0.78, r: R + 2.2, y: L1, c: COLORS.ai },
      { a: BACK - 1.55, r: R + 2.2, y: L1, c: COLORS.you },
      { a: BACK + 1.55, r: R + 2.2, y: L1, c: COLORS.ai },
      { a: BACK - 0.42, r: R1 + 1.6, y: L2, c: COLORS.you },
      { a: BACK + 0.42, r: R1 + 1.6, y: L2, c: COLORS.ai },
    ];
    const chevTex = Kit.chevronTexture();
    this._chevrons = [];
    for (const lp of ledgePads) {
      const x = Math.cos(lp.a) * lp.r, z = Math.sin(lp.a) * lp.r;
      const pad = assets.get('pad');
      pad.position.set(x, lp.y + 0.01, z);
      pad.scale.setScalar(0.62);
      pad.traverse((o) => {
        if (o.isMesh && o.name === 'PadGlow') o.material = toonMat(lp.c);
        else if (o.isMesh && o.name.startsWith('PadChevron')) o.visible = false;
      });
      this._add(pad);
      const sp = new THREE.Sprite(new THREE.SpriteMaterial({
        map: chevTex, color: lp.c === COLORS.you ? 0xBFF6FF : 0xFFD0EC,
        transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, fog: false,
      }));
      sp.scale.set(1.25, 1.25, 1);
      sp.position.set(x, lp.y + 1.7, z);
      sp.renderOrder = 9;
      sp.raycast = () => {};
      scene.add(sp);
      this._meshes.push(sp);
      this._chevrons.push({ sp, y0: sp.position.y, ph: lp.a * 3 });
    }

    // ---- barrières rayées décoratives au bout des gradins + rouleaux ----
    const stripeCyan = Kit.stripeTexture('#35D6F5');
    const stripePink = Kit.stripeTexture('#FF6FB5');
    stripeCyan.repeat.set(3, 1); stripePink.repeat.set(3, 1);
    this._stripeTex = { cyan: stripeCyan, pink: stripePink };
    const deco = { cyan: [], pink: [] };
    const gatePanel = new THREE.BoxGeometry(2.6, 0.75, 0.2);
    const roll = new THREE.CylinderGeometry(0.32, 0.32, 1.9, 16);
    this._geos.push(gatePanel, roll);
    const postGeo = new THREE.CylinderGeometry(0.2, 0.22, 1.5, 12);
    const capGeo = new THREE.SphereGeometry(0.27, 12, 8);
    const postBox = new THREE.Group();
    const gates = [
      { a: BACK - 1.95 + 0.12, r: R + 2.1, col: 'cyan', post: 0x35D6F5 },
      { a: BACK + 1.95 - 0.12, r: R + 2.1, col: 'pink', post: 0xFF6FB5 },
    ];
    for (const gt of gates) {
      const x = Math.cos(gt.a) * gt.r, z = Math.sin(gt.a) * gt.r, ry = -gt.a;
      deco[gt.col].push(Kit.placed(gatePanel, { x, y: L1 + 0.75, z, ry }));
      for (const s of [-1, 1]) {
        const px = x + Math.cos(gt.a + Math.PI / 2) * 1.35 * s;
        const pz = z + Math.sin(gt.a + Math.PI / 2) * 1.35 * s;
        const post = new THREE.Mesh(postGeo, toonMat(gt.post));
        post.position.set(px, L1 + 0.75, pz);
        const cap = new THREE.Mesh(capGeo, toonMat(0xFFF6E9));
        cap.position.set(px, L1 + 1.55, pz);
        postBox.add(post, cap);
      }
    }
    for (const [a, col] of [[BACK - 0.33, 'cyan'], [BACK + 1.2, 'pink'], [BACK - 1.2, 'pink']]) {
      const r = a === BACK - 0.33 ? R + 3.3 : R + 3.0;
      deco[col].push(Kit.placed(roll, { x: Math.cos(a) * r, y: L1 + 0.33, z: Math.sin(a) * r, rz: Math.PI / 2, ry: -a }));
    }
    this._add(postBox);
    this._decoStripes = deco;      // fusionnés avec les bumpers (_buildBarriers)

    // ---- ÎLE : bande d'herbe devant + ruisseau, pont et cristaux ----
    this._buildStream(rng);

    this._buildPads(rng);
    this._buildBarriers(rng);
    this._buildWaterfalls(rng);
    this._buildBalloons(rng);
    this._buildDecor(rng);

    // ---- ÎLE FLOTTANTE : plateau d'herbe + falaise rocheuse (référence) ----
    const ISL = this.islandR = R + 13;
    const outerGeo = new THREE.CircleGeometry(ISL, 48);
    this._geos.push(outerGeo);
    const outer = new THREE.Mesh(outerGeo, toonMat(0x7FD96F));
    outer.rotation.x = -Math.PI / 2;
    outer.position.y = -0.05;
    outer.raycast = () => {};
    scene.add(outer);
    this.outerMesh = outer;

    // dessous de l'île : cône rocheux inversé (elle FLOTTE dans le ciel)
    const cliffGeo = new THREE.ConeGeometry(ISL, 30, 26, 1, true);
    this._geos.push(cliffGeo);
    const cliff = new THREE.Mesh(cliffGeo, toonMat(0xA9744F));
    cliff.position.y = -15.1;
    cliff.rotation.x = Math.PI;          // pointe vers le bas
    cliff.raycast = () => {};
    scene.add(cliff);
    this._meshes.push(cliff);

    // ceinture de rochers sous le plateau (bord de falaise)
    const rimGeo = new THREE.TorusGeometry(ISL - 0.8, 1.1, 8, 48);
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

  // ---------- BARRIÈRES rayées : bumpers bonbon (rayures cyan / rose) ----------
  _buildBarriers(rng) {
    const R = CFG.arena.radius;
    const n = CFG.barriers.count;
    const rad = CFG.barriers.radius;
    const drum = new THREE.CylinderGeometry(rad * 0.86, rad * 0.92, 0.95, 28, 1, true);
    this._geos.push(drum);
    const caps = new THREE.Group();
    const stripes = this._decoStripes || { cyan: [], pink: [] };
    for (let i = 0; i < n; i++) {
      const a = (i / n) * Math.PI * 2 + 1.35;
      const x = Math.cos(a) * (R - 5.8);
      const z = Math.sin(a) * (R - 5.8);
      const col = i % 2 === 0 ? 'cyan' : 'pink';
      stripes[col].push(Kit.placed(drum, { x, y: 0.48, z, ry: rng.range(0, 6) }));
      // couvercle crème bombé + bourrelet coloré (lecture « bumper »)
      const top = new THREE.Mesh(new THREE.SphereGeometry(rad * 0.86, 24, 8, 0, Math.PI * 2, 0, Math.PI / 2),
        toonMat(0xFFF6E9));
      top.scale.y = 0.28;
      top.position.set(x, 0.95, z);
      const rim = new THREE.Mesh(new THREE.TorusGeometry(rad * 0.88, 0.12, 8, 28),
        toonMat(col === 'cyan' ? 0x35D6F5 : 0xFF6FB5));
      rim.rotation.x = Math.PI / 2;
      rim.position.set(x, 0.95, z);
      caps.add(top, rim);
      this.barriers.push({ x, z, r: rad });
    }
    this._add(caps);
    // une seule fusion texturée par couleur (bumpers + barrières + rouleaux)
    for (const col of ['cyan', 'pink']) {
      if (!stripes[col].length) continue;
      const m = Kit.texturedMesh(stripes[col], this._stripeTex[col], { cast: true });
      this.scene.add(m);
      this._meshes.push(m);
      this._geos.push(m.geometry);
    }
  }

  // ---------- CASCADES sur les bords de l'île ----------
  _buildWaterfalls(rng) {
    // NB : PAS de fusion ici — la fusion jette les UV et la cascade
    // texturée en a besoin (les plans partagent le même matériau).
    const ISL = this.islandR;
    const falls = [
      { a: this._streamA, r: ISL - 0.6, y: -12.5, w: 2.4, h: 25 },   // sortie du ruisseau
      { a: 1.05, r: ISL - 0.6, y: -12.5, w: 1.6, h: 25 },            // déversoir avant droit
      { a: -0.25, r: ISL - 0.6, y: -12.5, w: 2.2, h: 25 },
      { a: Math.PI + 0.25, r: ISL - 0.6, y: -12.5, w: 2.2, h: 25 },
    ];
    for (const f of falls) {
      const geo = new THREE.PlaneGeometry(f.w, f.h, 1, 8);
      this._geos.push(geo);
      const m = new THREE.Mesh(geo, this.waterMat);
      m.position.set(Math.cos(f.a) * f.r, f.y, Math.sin(f.a) * f.r);
      m.rotation.y = -f.a + Math.PI / 2;
      m.rotation.x = 0.04;
      m.renderOrder = 4;
      m.raycast = () => {};
      this.scene.add(m);
      this._meshes.push(m);
    }
  }

  // ---------- RUISSEAU devant (avant gauche), pont en arc, cristaux ----------
  _buildStream(rng) {
    const R = CFG.arena.radius;
    const ISL = R + 13;
    const a = this._streamA = 2.2;                 // avant gauche
    const r0 = R + 0.9, r1 = ISL - 0.4;
    const len = r1 - r0, mid = (r0 + r1) / 2;
    this.waterMat = new THREE.MeshBasicMaterial({
      map: makeWaterTexture(), transparent: true, opacity: 0.92,
      side: THREE.DoubleSide, depthWrite: false, fog: false,
    });
    // lit du ruisseau (pierre corail) + eau qui défile vers le bord
    const bedGeo = new THREE.BoxGeometry(2.9, 0.3, len);
    this._geos.push(bedGeo);
    const bed = new THREE.Mesh(bedGeo, toonMat(0xE79A86));
    bed.position.set(Math.cos(a) * mid, 0.0, Math.sin(a) * mid);
    bed.rotation.y = -a + Math.PI / 2;
    this._add(bed);
    const wGeo = new THREE.PlaneGeometry(2.3, len, 1, 4);
    this._geos.push(wGeo);
    const water = new THREE.Mesh(wGeo, this.waterMat);
    water.rotation.order = 'YXZ';
    water.rotation.y = -a + Math.PI / 2;
    water.rotation.x = -Math.PI / 2;
    water.position.set(Math.cos(a) * mid, 0.17, Math.sin(a) * mid);
    water.renderOrder = 4;
    water.raycast = () => {};
    this.scene.add(water);
    this._meshes.push(water);
    // pont en arc doré, perpendiculaire au ruisseau
    const bridge = new THREE.Mesh(new THREE.TorusGeometry(1.75, 0.32, 10, 20, Math.PI), toonMat(0xFFD27A));
    const br = mid - 1.2;
    bridge.position.set(Math.cos(a) * br, 0.05, Math.sin(a) * br);
    bridge.rotation.y = -a;
    this._add(bridge);
    // piliers à cristaux de part et d'autre du ruisseau (référence)
    const side = [-Math.sin(a), Math.cos(a)];
    for (const s of [-1, 1]) {
      const pr = br + 1.9;
      const px = Math.cos(a) * pr + side[0] * 2.4 * s, pz = Math.sin(a) * pr + side[1] * 2.4 * s;
      const ped = new THREE.Mesh(new THREE.BoxGeometry(1.3, 1.1, 1.3), toonMat(0xF2A08E));
      ped.position.set(px, 0.55, pz);
      const cap = new THREE.Mesh(new THREE.BoxGeometry(1.5, 0.22, 1.5), toonMat(0xFFE3B0));
      cap.position.set(px, 1.15, pz);
      const cry = this.assets.get('crystal');
      cry.position.set(px, 2.05, pz);
      cry.scale.setScalar(0.7);
      cry.traverse((o) => { if (o.isMesh) o.material = toonMat(0xC9A8FF); });
      this._add(ped); this._add(cap); this._add(cry);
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

  // ---------- décor : îles flottantes, arbres, buissons, drapeau ----------
  _buildDecor(rng) {
    const R = CFG.arena.radius;
    const { BACK, R2 } = this.levels;
    // deux grandes îles rocheuses en arrière-plan, avec cascade (référence)
    this._isleFalls = [];
    for (const s of [-1, 1]) {
      const a = BACK + s * 0.42;
      const d = R + 30;
      const IY = 14;
      const isl = this.assets.get('island');
      isl.position.set(Math.cos(a) * d, IY, Math.sin(a) * d);
      isl.rotation.y = rng.angle();
      isl.scale.setScalar(2.4);
      this._add(isl);
      for (let k = 0; k < 2; k++) {
        const tr = this.assets.get('tree');
        tr.position.set(isl.position.x + rng.range(-3, 3), IY + 3.6, isl.position.z + rng.range(-2, 2));
        tr.scale.setScalar(rng.range(1.1, 1.5));
        this._add(tr);
      }
      const rk = this.assets.get('rock');
      rk.position.set(isl.position.x - s * 2, IY + 3.2, isl.position.z);
      rk.scale.set(1.2, 2.6, 1.2);
      this._add(rk);
      // cascade qui tombe de l'île (plan d'eau qui défile)
      const fGeo = new THREE.PlaneGeometry(2.2, 30, 1, 8);
      this._geos.push(fGeo);
      const fall = new THREE.Mesh(fGeo, this.waterMat);
      fall.position.set(isl.position.x - s * 1.2, IY - 15, isl.position.z + 4.2);
      fall.renderOrder = 4;
      fall.raycast = () => {};
      this.scene.add(fall);
      this._meshes.push(fall);
    }
    // petites îles lointaines
    for (let i = 0; i < 3; i++) {
      const a = BACK + rng.range(-2.6, 2.6);
      const d = rng.range(R + 34, R + 46);
      const isl = this.assets.get('island');
      isl.position.set(Math.cos(a) * d, rng.range(-4, 22), Math.sin(a) * d);
      isl.rotation.y = rng.angle();
      isl.scale.setScalar(rng.range(0.9, 1.6));
      this._add(isl);
    }
    // arbres ronds et buissons sur l'herbe (côtés et avant)
    const greens = [
      [BACK - 2.25, R + 4.2], [BACK + 2.25, R + 4.4], [BACK - 1.75, R1Of(this) + 1.2],
      [BACK + 1.72, R1Of(this) + 1.4], [0.35, R + 6.5], [2.75, R + 5.8], [1.45, R + 9.5],
    ];
    for (const [a, r] of greens) {
      const tr = this.assets.get('tree');
      const onL1 = r <= this.levels.R1 && Math.abs(a - BACK) < 1.95;
      tr.position.set(Math.cos(a) * r, onL1 ? this.levels.L1 + 0.75 : 0.75, Math.sin(a) * r);
      tr.scale.setScalar(rng.range(1.0, 1.35));
      this._add(tr);
    }
    for (let i = 0; i < 9; i++) {
      const a = rng.range(0.15, Math.PI - 0.15);
      if (Math.abs(a - this._streamA) < 0.25) continue;
      const rr = rng.range(R + 1.8, R + 10);
      const b = this.assets.get('bush');
      b.position.set(Math.cos(a) * rr, 0.35, Math.sin(a) * rr);
      b.scale.setScalar(rng.range(1.6, 2.4));
      b.rotation.y = rng.angle();
      this._add(b);
    }
    // cristaux sur les gradins (rose / bleu, comme les tourelles de la référence)
    const cry = [[BACK - 1.32, R2Of(this) - 1.6, 0xFF8FD0], [BACK + 1.32, R2Of(this) - 1.6, 0x7FE6FF]];
    for (const [a, r, c] of cry) {
      const cd = this.assets.get('crystal');
      cd.position.set(Math.cos(a) * r, this.levels.L2 + 1.0, Math.sin(a) * r);
      cd.scale.setScalar(0.85);
      cd.traverse((o) => { if (o.isMesh) o.material = toonMat(c); });
      this._add(cd);
    }
    // drapeau au logo à l'avant droite
    {
      const a = 1.25, r = R + 2.0;
      const fl = this.assets.get('banner');
      fl.position.set(Math.cos(a) * r, 0, Math.sin(a) * r);
      fl.scale.setScalar(1.25);
      fl.rotation.y = -0.4;
      fl.traverse((o) => {
        if (o.isMesh && (o.name === 'BannerFlag' || o.name === 'BannerTip')) o.material = toonMat(0xFF6F7D);
      });
      this._add(fl);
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
    if (this._chevrons) {
      for (const c of this._chevrons) {
        c.sp.position.y = c.y0 + Math.sin(this._t * 2.2 + c.ph) * 0.16;
        c.sp.material.opacity = 0.75 + Math.sin(this._t * 3.4 + c.ph) * 0.2;
      }
    }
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

function R1Of(a) { return a.levels.R1; }
function R2Of(a) { return a.levels.R2; }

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
