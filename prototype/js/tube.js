// ============================================================
// GOMIES — tube.js : tube de verre + obstacles ORGANIQUES
// v0.4 — plateau de départ suspendu au-dessus du tube (emplacements
//   par joueur + trappe iris ouverte au GO), récif de CORAIL lisible :
//   un type = une lecture (corail mural/bras = dégâts, corail-cerveau
//   turquoise = rebond, corail-table menthe = sûr, on marche dessus),
//   « portes » lumineuses aux passages, bulles et graduations du verre.
// v0.2 — fidèle à la référence (tube2.jpeg) :
//   · branches de CORAIL ramifiées fixées aux parois (2-4 bras,
//     extrémités bulbeuses), rose / jaune / violet / orange vif ;
//   · grandes plateformes rocheuses irrégulières, cristaux gemmes,
//     cônes suspendus ;
//   · disque de lancement suspendu par des câbles, halo doré ;
//   · verre plus lisible (liserés cyan haut/bas), ciel bleu vif.
// Assets .glb générés par tools/blender/ (seedés par match).
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS } from './config.js';
import { Rng } from './utils.js';
import { toonMat, glowMat } from './visuals.js';
import { CORAL_COLLIDERS, Assets } from './assets.js';
import { deckSlotsInfo } from './fall.js';

// géométries utilitaires (procedural) partagées
const GEO = {
  ring: new THREE.TorusGeometry(1, 0.06, 6, 48),
  knuckle: new THREE.SphereGeometry(0.62, 14, 12),
  crystalCore: new THREE.OctahedronGeometry(0.5, 0),
};

// lecture des obstacles par couleur
const C_BOUNCE = 0x21E0CE;      // corail-cerveau : rebondit, sans dégâts
const C_SAFE = 0x7CF7D0;        // corail-table : sûr, on marche dessus
const C_GATE = 0xB9FFE2;        // passage libre dans une rangée de corail

// corail-cerveau : sphère à sillons (géométrie partagée, construite une fois)
let _brainGeo = null;
function brainGeo() {
  if (_brainGeo) return _brainGeo;
  const g = new THREE.IcosahedronGeometry(1, 4);
  const p = g.attributes.position;
  const v = new THREE.Vector3();
  for (let i = 0; i < p.count; i++) {
    v.fromBufferAttribute(p, i).normalize();
    const k = Math.sin(v.x * 9 + Math.sin(v.y * 7) * 1.6) * Math.cos(v.z * 8 - v.y * 3);
    v.multiplyScalar(1 + 0.075 * k);
    v.y *= 0.86;
    p.setXYZ(i, v.x, v.y, v.z);
  }
  g.computeVertexNormals();
  _brainGeo = g;
  return g;
}

// texture de bulle (canvas) partagée
let _bubbleTex = null;
function bubbleTex() {
  if (_bubbleTex) return _bubbleTex;
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const x = c.getContext('2d');
  const gr = x.createRadialGradient(32, 32, 18, 32, 32, 30);
  gr.addColorStop(0, 'rgba(255,255,255,0.05)');
  gr.addColorStop(0.75, 'rgba(220,250,255,0.55)');
  gr.addColorStop(1, 'rgba(255,255,255,0)');
  x.fillStyle = gr;
  x.beginPath(); x.arc(32, 32, 30, 0, Math.PI * 2); x.fill();
  x.fillStyle = 'rgba(255,255,255,0.9)';
  x.beginPath(); x.arc(24, 23, 5, 0, Math.PI * 2); x.fill();
  _bubbleTex = new THREE.CanvasTexture(c);
  _bubbleTex.colorSpace = THREE.SRGBColorSpace;
  return _bubbleTex;
}
const CORAL_VARIANTS = 4;

export class Tube {
  constructor(scene, phys, seed, deps = {}) {
    this.scene = scene;
    this.phys = phys;
    this.deps = deps;            // { sfx, assets }
    this.assets = deps.assets;
    this.rng = new Rng(seed);
    this.obstacles = [];         // infos pour l'IA
    this._colliders = [];        // colliders statiques
    this._bodies = [];           // PBody (barres kinématiques)
    this._meshes = [];
    this._geos = [];             // géométries propres à l'instance
    this._bars = [];             // { mesh, body }
    this._bumpers = [];          // { mesh, punch }
    this._glowRings = [];
    this._petals = [];           // trappe iris du plateau
    this._gateT = -1;            // -1 fermée, 0..1 ouverture en cours
    this._bands = new Map();     // pools par bande verticale (culling)
    this._t = 0;
    this._build();
    this._generateObstacles();
    this._makeWalkPlatforms();
    this._buildBubbles();
    this._finalizeMerge();
  }

  // ---------- verre du tube : fresnel + liserés ----------
  _build() {
    const { radius, top, exit } = CFG.tube;
    const height = top - exit;
    const midY = (top + exit) / 2;

    const shellGeo = new THREE.CylinderGeometry(radius, radius, height, 56, 1, true);
    this._geos.push(shellGeo);
    const shellMat = new THREE.ShaderMaterial({
      transparent: true,
      depthWrite: false,
      side: THREE.DoubleSide,
      uniforms: {
        cRim: { value: new THREE.Color(0x9FE8FF) },
        cGlass: { value: new THREE.Color(0xBFEFFF) },
        cTop: { value: new THREE.Color(0x7FD8FF) },
        cDeep: { value: new THREE.Color(0x1C6FB0) },
        uTop: { value: top }, uExit: { value: exit },
        uTime: { value: 0 },
      },
      vertexShader: `
        varying vec3 vN; varying vec3 vV; varying float vY; varying float vA;
        void main(){
          vN = normalize(normalMatrix * normal);
          vec4 wp = modelMatrix * vec4(position, 1.0);
          vY = wp.y;
          vA = atan(position.z, position.x);
          vec4 mv = viewMatrix * wp;
          vV = -mv.xyz;
          gl_Position = projectionMatrix * mv;
        }`,
      fragmentShader: `
        varying vec3 vN; varying vec3 vV; varying float vY; varying float vA;
        uniform vec3 cRim; uniform vec3 cGlass; uniform vec3 cTop; uniform vec3 cDeep;
        uniform float uTop; uniform float uExit; uniform float uTime;
        void main(){
          float f = pow(1.0 - abs(dot(normalize(vN), normalize(vV))), 3.4);
          // COLONNE D'EAU : plus on descend, plus l'eau est profonde ;
          // caustiques animées. Elle estompe le décor extérieur pour que
          // les coraux (couleurs chaudes) se détachent nettement.
          float depth = clamp((uTop - vY) / (uTop - uExit), 0.0, 1.0);
          vec3 water = mix(cTop, cDeep, depth);
          float c1 = sin(vA * 7.0 + vY * 0.35 + uTime * 0.9);
          float c2 = sin(vA * 11.0 - vY * 0.22 - uTime * 0.7);
          float caus = smoothstep(0.55, 1.0, c1 * c2);
          water += caus * 0.22;
          // GRADUATIONS : une bande claire tous les 12 u (lecture de la
          // vitesse et de la profondeur) + fines nervures verticales.
          float band = smoothstep(0.86, 0.98, fract(vY / 12.0));
          float rib = smoothstep(0.93, 1.0, abs(sin(vA * 12.0)));
          // verre = surtout le liseré (rim) : le centre reste transparent,
          // sinon la paroi lointaine voilait le Gomie et les coraux.
          // face AVANT = paroi vue de l'extérieur (la caméra de chute peut
          // sortir du verre) : on n'y garde que le liseré, sinon l'eau
          // voilerait le Gomie et les coraux.
          float inner = gl_FrontFacing ? 0.0 : 1.0;
          float aw = (mix(0.34, 0.52, depth) + caus * 0.06) * inner;
          vec3 col = mix(water, cRim, f * 0.8) + band * 0.12;
          float a = min(0.85, aw + f * 0.22 + (band * 0.06 + rib * 0.035) * inner);
          gl_FragColor = vec4(col, a);
          #include <colorspace_fragment>
        }`,
    });
    const shell = new THREE.Mesh(shellGeo, shellMat);
    shell.position.y = midY;
    shell.renderOrder = 10;
    this._shellMat = shellMat;
    shell.raycast = () => {};
    this.scene.add(shell);
    this._meshes.push(shell);

    // liserés haut / bas (le tube "verre" de la référence)
    for (const [y, s] of [[top - 0.2, 1.0], [exit + 0.2, 1.0]]) {
      const rim = new THREE.TorusGeometry(radius - 0.04, 0.13, 8, 64);
      this._geos.push(rim);
      const m = new THREE.Mesh(rim, glowMat(0xBFF0FF, 0.22));
      m.rotation.x = Math.PI / 2;
      m.position.y = y;
      m.scale.setScalar(s);
      m.renderOrder = 9;
      m.raycast = () => {};
      this.scene.add(m);
      this._meshes.push(m);
    }

    // 3 anneaux lumineux espacés (repères de profondeur) : fins, collés
    // au verre (l'ancien tore épais barrait l'écran en passant)
    const depthRing = new THREE.TorusGeometry(radius - 0.05, 0.07, 6, 72);
    this._geos.push(depthRing);
    for (let y = exit + 30; y < top - 20; y += 65) {
      const ring = new THREE.Mesh(depthRing, glowMat(0x9FE8FF, 0.16));
      ring.rotation.x = Math.PI / 2;
      ring.position.y = y;
      ring.renderOrder = 9;
      ring.raycast = () => {};
      this.scene.add(ring);
      this._meshes.push(ring);
      this._glowRings.push({ mesh: ring, y });
    }

    this._buildDeck();
  }

  // ---------- PLATEAU DE DÉPART ----------
  // Anneau rayé façon manège, suspendu par des câbles au-dessus du tube.
  // Un emplacement coloré par joueur, chevrons vers l'ouverture, trappe
  // iris (6 pétales) fermée pendant le compte à rebours.
  _buildDeck() {
    const T = CFG.tube;
    const y = T.top + T.deckRise;
    const rIn = T.deckHoleR, rOut = T.deckR, th = 0.7;
    const g = new THREE.Group();

    // profil de l'anneau (bord extérieur arrondi, lèvre intérieure)
    const prof = [
      new THREE.Vector2(rIn, -th * 0.5),
      new THREE.Vector2(rIn - 0.12, -th * 0.1),
      new THREE.Vector2(rIn, 0),
      new THREE.Vector2(rOut - 0.35, 0),
      new THREE.Vector2(rOut - 0.08, -0.08),
      new THREE.Vector2(rOut, -th * 0.45),
      new THREE.Vector2(rOut - 0.25, -th),
      new THREE.Vector2(rIn + 0.6, -th * 1.25),
      new THREE.Vector2(rIn, -th * 0.5),
    ];
    const N = 16;
    const stripes = [toonMat(0xFFF1D6), toonMat(0xFF7FB8)];
    for (let i = 0; i < N; i++) {
      const geo = new THREE.LatheGeometry(prof, 3, (i / N) * Math.PI * 2, (Math.PI * 2) / N);
      const m = new THREE.Mesh(geo, stripes[i % 2]);
      g.add(m);
    }
    // liseré doré de l'ouverture + bord extérieur
    const lip = new THREE.Mesh(new THREE.TorusGeometry(rIn, 0.16, 8, 48), toonMat(COLORS.gold));
    lip.rotation.x = Math.PI / 2;
    g.add(lip);
    const edge = new THREE.Mesh(new THREE.TorusGeometry(rOut - 0.1, 0.2, 8, 64), toonMat(0xD2418B));
    edge.rotation.x = Math.PI / 2;
    edge.position.y = -0.2;
    g.add(edge);
    // ampoules de manège sur le bord
    const bulbGeo = new THREE.SphereGeometry(0.16, 8, 6);
    for (let i = 0; i < 24; i++) {
      const a = (i / 24) * Math.PI * 2;
      const b = new THREE.Mesh(bulbGeo, toonMat(i % 2 ? 0xFFF6B0 : 0xFFFFFF));
      b.position.set(Math.cos(a) * (rOut - 0.1), 0.02, Math.sin(a) * (rOut - 0.1));
      g.add(b);
    }
    // jambes de force : le plateau repose sur le bord du tube (sous le
    // plateau, hors du champ de la caméra de départ)
    for (let i = 0; i < 6; i++) {
      const a = (i / 6) * Math.PI * 2;   // aucune jambe sur l axe caméra (±Z)
      const from = new THREE.Vector3(Math.cos(a) * (rOut - 1.2), -th, Math.sin(a) * (rOut - 1.2));
      const to = new THREE.Vector3(Math.cos(a) * (CFG.tube.radius + 0.1), -T.deckRise, Math.sin(a) * (CFG.tube.radius + 0.1));
      const strut = new THREE.Mesh(
        new THREE.TubeGeometry(new THREE.LineCurve3(from, to), 1, 0.22, 6, false), toonMat(0xD2418B));
      g.add(strut);
    }
    // emplacements des joueurs (couleur owner) + chevrons vers le centre
    const slots = deckSlotsInfo();
    const chevShape = new THREE.Shape();
    chevShape.moveTo(0.45, 0); chevShape.lineTo(-0.3, 0.45); chevShape.lineTo(-0.08, 0);
    chevShape.lineTo(-0.3, -0.45); chevShape.closePath();
    const chevGeo = new THREE.ShapeGeometry(chevShape);
    chevGeo.rotateX(-Math.PI / 2);          // à plat, pointe vers +X
    for (const s of slots) {
      const col = s.owner === 'you' ? COLORS.you : COLORS.ai;
      const pad = new THREE.Mesh(new THREE.CylinderGeometry(1.15, 1.25, 0.14, 28), toonMat(col));
      pad.position.set(s.x, 0.07, s.z);
      g.add(pad);
      const inner = new THREE.Mesh(new THREE.CylinderGeometry(0.8, 0.8, 0.16, 28), toonMat(0xFFFFFF));
      inner.position.set(s.x, 0.08, s.z);
      g.add(inner);
      for (let k = 0; k < 2; k++) {
        const f = (T.deckSlotR - 1.5 - k * 0.7) / T.deckSlotR;
        const ch = new THREE.Mesh(chevGeo, toonMat(k ? COLORS.gold : 0xFFE38A));
        ch.position.set(s.x * f, 0.04, s.z * f);
        ch.rotation.y = Math.PI - s.a;         // +X -> vers l'ouverture
        g.add(ch);
      }
      // halo de l'emplacement (non fusionné : il pulse)
      const halo = new THREE.Mesh(GEO.ring, glowMat(col, 0.6));
      halo.rotation.x = Math.PI / 2;
      halo.scale.setScalar(1.45);
      halo.position.set(s.x, y + 0.2, s.z);
      this._addMesh(halo);
      this._glowRings.push({ mesh: halo, y, entrance: true });
    }
    g.position.y = y;
    this._addStaticMesh(g, true);

    // trappe iris : 6 pétales (animés à l'ouverture, non fusionnés)
    for (let i = 0; i < 6; i++) {
      const a0 = (i / 6) * Math.PI * 2;
      const geo = new THREE.CylinderGeometry(rIn - 0.05, rIn - 0.05, 0.22, 8, 1, false, a0, Math.PI / 3);
      this._geos.push(geo);
      const m = new THREE.Mesh(geo, toonMat(i % 2 ? 0xFFD84D : 0xFFF1D6));
      m.position.y = y - 0.12;
      this._addMesh(m);
      const mid = a0 + Math.PI / 6;
      // CylinderGeometry : theta mesuré depuis +Z vers +X
      this._petals.push({ mesh: m, dx: Math.sin(mid), dz: Math.cos(mid) });
    }

    // halo doré de l'ouverture (pulse)
    const halo = new THREE.Mesh(GEO.ring, glowMat(COLORS.gold, 0.65));
    halo.rotation.x = Math.PI / 2;
    halo.scale.setScalar(rIn + 0.25);
    halo.position.y = y + 0.08;
    this._addMesh(halo);
    this._glowRings.push({ mesh: halo, y: T.top, entrance: true });
  }

  // GO : la trappe s'ouvre (les pétales glissent sous le plateau)
  openGate() {
    if (this._gateT < 0) this._gateT = 0;
    if (this.deps.sfx && this.deps.sfx.boing) this.deps.sfx.boing(0.3);
  }

  // ---------- obstacles organiques ----------
  _generateObstacles() {
    const rng = this.rng;
    let y = CFG.tube.top - 16;
    let first = true;
    let last = '';
    while (y >= CFG.tube.obstacleMinY) {
      let kind = first ? 'coral' : this._pickKind(rng);
      if (kind === last && kind !== 'coral') kind = 'coral';   // varier le rythme
      first = false;
      last = kind;
      if (kind === 'coral') this._makeCoralRow(y, rng, false);
      else if (kind === 'branch') this._makeCoralRow(y, rng, true);
      else if (kind === 'bar') this._makeOrganicBar(y, rng);
      else this._makeBrainCorals(y, rng);
      y -= rng.range(CFG.tube.obstacleStep[0], CFG.tube.obstacleStep[1]);
    }
  }

  // un récif 100 % corail : chaque famille a UNE lecture
  _pickKind(rng) {
    const r = rng.next();
    if (r < 0.36) return 'coral';     // rangée murale à 2 passages (dégâts)
    if (r < 0.56) return 'branch';    // rangée organique décalée (dégâts)
    if (r < 0.78) return 'brain';     // corail-cerveau turquoise (rebond)
    return 'bar';                     // bras de corail rotatif (dégâts)
  }

  _addMesh(mesh) {
    mesh.raycast = () => {};
    this.scene.add(mesh);
    this._meshes.push(mesh);
    return mesh;
  }

  // statique → pool de fusion PAR BANDE VERTICALE de 100 u (le culling
  // frustum peut alors exclure les bandes hors champ — sinon la géométrie
  // fusionnée du tube entier se rendrait même en vue arène)
  // yHint : altitude de la bande pour une géométrie déjà en coordonnées
  // monde (tiges en TubeGeometry, position = origine)
  _addStaticMesh(mesh, ownBand = false, yHint) {
    mesh.raycast = () => {};
    mesh.traverse((o) => { o.raycast = () => {}; });
    const y = ownBand ? CFG.tube.top : (yHint !== undefined ? yHint : (mesh.position.y || 0));
    const band = Math.floor(y / 100);
    if (!this._bands.has(band)) this._bands.set(band, new THREE.Group());
    this._bands.get(band).add(mesh);
    return mesh;
  }

  // fusionne chaque bande par matériau : N meshes → ~1 draw/matériau/bande
  _finalizeMerge() {
    for (const [, pool] of this._bands) {
      const merged = Assets.mergeStatic(pool);
      merged.traverse((o) => { o.raycast = () => {}; o.castShadow = false; });
      this.scene.add(merged);
      this._meshes.push(merged);
      for (const child of merged.children) this._geos.push(child.geometry);
      pool.clear();
    }
    this._bands.clear();
  }

  // cluster de corail fixé à la paroi (origine = ancrage, branche vers -X)
  _placeCoral(a, y, rng, scale = 1) {
    const R = CFG.tube.radius;
    const variant = 1 + ((this.obstacles.length + Math.floor(a * 10)) % CORAL_VARIANTS);
    const cluster = this.assets.get('coral' + variant);
    cluster.position.set(Math.cos(a) * (R - 0.2), y, Math.sin(a) * (R - 0.2));
    cluster.rotation.y = -a;
    cluster.scale.setScalar(scale);
    this._addStaticMesh(cluster);

    // colliders : sphères locales tournées vers l'angle a
    const ca = Math.cos(a), sa = Math.sin(a);
    for (const c of CORAL_COLLIDERS) {
      const wx = Math.cos(a) * (R - 0.2) + (c.p[0] * ca - c.p[2] * sa) * scale;
      const wz = Math.sin(a) * (R - 0.2) + (c.p[0] * sa + c.p[2] * ca) * scale;
      const col = this.phys.staticBall(wx, y + c.p[1] * scale, wz, c.r * scale, 'obstacle',
        { type: 'obstacle', kind: 'coral', y });
      this._colliders.push(col);
    }
    return cluster;
  }

  // ring de corail à DEUX gaps opposés : on CHOISIT un chemin au lieu de
  // viser un trou unique (viser 60° en chute libre était le pire contrôle).
  _makeCoralRow(y, rng, organic) {
    const gapAngle = rng.angle();
    const n = organic ? rng.int(2, 3) : rng.int(3, 4);
    const total = Math.PI * 2;
    for (let i = 0; i < n; i++) {
      // demie-anneau : on laisse libres [gapAngle ± w] et l'opposé
      const a = gapAngle + 0.95 + (i + 0.5) * ((total - 1.9) / n);
      const yy = organic ? y + rng.range(-3.2, 3.2) : y;
      this._placeCoral(a, yy, rng, organic ? rng.range(1.15, 1.45) : rng.range(1.25, 1.5));
    }
    // « portes » : un anneau menthe marque chaque passage libre
    for (const ga of [gapAngle, gapAngle + Math.PI]) {
      const d = CFG.tube.radius * 0.58;
      const gate = new THREE.Mesh(GEO.ring, glowMat(C_GATE, 0.4));
      gate.rotation.x = Math.PI / 2;
      gate.scale.setScalar(2.1);
      gate.position.set(Math.cos(ga) * d, y + 2.6, Math.sin(ga) * d);
      this._addStaticMesh(gate);
      const dot = new THREE.Mesh(GEO.crystalCore, glowMat(C_GATE, 0.55));
      dot.scale.set(0.35, 0.5, 0.35);
      dot.position.set(Math.cos(ga) * d, y + 2.6, Math.sin(ga) * d);
      this._addStaticMesh(dot);
    }
    this.obstacles.push({ kind: 'arc', y, gapAngle, gap2: gapAngle + Math.PI });
  }

  // bras rotatif organique : collider cuboid KINEMATIC, visuel = 2 branches
  _makeOrganicBar(y, rng) {
    const angVel = rng.sign() * rng.range(0.5, 0.85);
    const yaw = rng.angle();
    const tag = {
      type: 'obstacle', kind: 'bar', y,
      shape: 'cuboid', half: { hx: 5.4, hy: 0.45, hz: 0.55 },
    };
    const body = this.phys.kinematicCuboid(
      0, y, 0, 5.4, 0.45, 0.55,
      { x: 0, y: Math.sin(yaw / 2), z: 0, w: Math.cos(yaw / 2) },
      angVel, 'obstacle', tag);
    this._bodies.push(body);

    const g = new THREE.Group();
    const v = 1 + rng.int(0, CORAL_VARIANTS - 1);
    for (const s of [-1, 1]) {
      const arm = this.assets.get('coral' + v);
      arm.position.set(0.3 * s, 0.05, 0);
      if (s > 0) arm.rotation.y = Math.PI;   // branche miroir vers +X
      arm.scale.setScalar(1.15);
      g.add(arm);
    }
    const knuckle = new THREE.Mesh(GEO.knuckle, toonMat(0xFF5F8E));
    g.add(knuckle);

    g.position.y = y;
    const merged = Assets.mergeStatic(g);
    merged.position.y = y;
    this._addMesh(merged);
    this._bars.push({ mesh: merged, body });
    this.obstacles.push({
      kind: 'bar', y, angVel, body,
      angle: () => {
        const q = body.quat;
        return Math.atan2(2 * (q.w * q.y), 1 - 2 * q.y * q.y);
      },
    });
  }

  // CORAUX-CERVEAUX turquoise : rebondissent (aucun dégât). Chacun est
  // relié à la paroi par une tige de corail (plus de boule qui flotte).
  _makeBrainCorals(y, rng) {
    const angles = [];
    const n = rng.int(2, 3);
    const baseA = rng.angle();
    const R = CFG.tube.radius;
    for (let i = 0; i < n; i++) {
      const a = baseA + i * rng.range(1.5, 2.3);
      angles.push(a);
      const d = rng.range(3.0, 4.2);
      const rad = rng.range(1.05, 1.3);
      const yy = y + rng.range(-1.5, 1.5);
      const cx = Math.cos(a) * d, cz = Math.sin(a) * d;
      const tag = { type: 'obstacle', kind: 'bumper', y: yy };
      const col = this.phys.staticBall(cx, yy, cz, rad * 0.92, 'bumper', tag);
      this._colliders.push(col);

      const g = new THREE.Group();
      g.position.set(cx, yy, cz);
      g.rotation.y = rng.angle();
      const brain = new THREE.Mesh(brainGeo(), toonMat(C_BOUNCE));
      brain.scale.setScalar(rad);
      g.add(brain);
      const glow = new THREE.Mesh(GEO.knuckle, glowMat(C_BOUNCE, 0.18));
      glow.scale.setScalar(rad * 2.05);
      g.add(glow);
      this._addMesh(g);
      const st = { mesh: g, punch: 0 };
      this._bumpers.push(st);
      tag.onHit = () => { st.punch = 1; };

      // tige : de la paroi jusque sous la boule
      const wall = new THREE.Vector3(Math.cos(a) * (R - 0.2), yy - 1.6, Math.sin(a) * (R - 0.2));
      const mid = new THREE.Vector3(Math.cos(a) * (d + rad + 0.8), yy - 1.2, Math.sin(a) * (d + rad + 0.8));
      const end = new THREE.Vector3(Math.cos(a) * (d + rad * 0.5), yy - rad * 0.4, Math.sin(a) * (d + rad * 0.5));
      const tgeo = new THREE.TubeGeometry(new THREE.QuadraticBezierCurve3(wall, mid, end), 10, 0.24, 6, false);
      const stem = new THREE.Mesh(tgeo, toonMat(0x14A89A));
      this._addStaticMesh(stem, false, yy);
    }
    // petits polypes muraux (décor) pour annoncer la famille de loin
    for (let i = 0; i < 3; i++) {
      const a = rng.angle();
      const p = new THREE.Mesh(brainGeo(), toonMat(0x63F0E0));
      p.scale.setScalar(rng.range(0.35, 0.6));
      p.position.set(Math.cos(a) * (R - 0.35), y + rng.range(-4, 4), Math.sin(a) * (R - 0.35));
      this._addStaticMesh(p);
    }
    this.obstacles.push({ kind: 'bumper', y, angles });
  }

  // Plateformes PRATICABLES : surfaces horizontales où le Gomie se pose,
  // se relève et marche seul vers l'avant (saut auto en fin de plateforme).
  // Elles ne blessent pas : louper une plateforme = continuer de chuter.
  _makeWalkPlatforms() {
    const rng = this.rng;
    let y = CFG.tube.top - 30;
    const R = CFG.tube.radius;
    while (y >= CFG.tube.obstacleMinY + 6) {
      const a = rng.angle();
      const d = rng.range(R * 0.30, R * 0.52);
      const px = Math.cos(a) * d, pz = Math.sin(a) * d;
      // collider OCTOGONAL (2 carrés dont un tourné de 45°) qui épouse le
      // plateau rond : pas de bord visible où l'on passerait au travers
      const rad = rng.range(2.4, 3.2);
      const h = rad * 0.95, hx = h, hz = h;
      const q45 = { x: 0, y: Math.sin(Math.PI / 8), z: 0, w: Math.cos(Math.PI / 8) };
      for (const q of [null, q45]) {
        const col = this.phys.staticCuboid(px, y, pz, hx, 0.3, hz, q, 'platform',
          { type: 'obstacle', kind: 'walk', y, x: px, z: pz, hx, hz });
        this._colliders.push(col);
      }
      this._makeTableCoral(px, y, pz, rad, a, rng);
      this.obstacles.push({ kind: 'walk', y, angles: [a] });
      y -= rng.range(CFG.tube.platformStep[0], CFG.tube.platformStep[1]);
    }
  }

  // CORAIL-TABLE : plateau festonné menthe (on marche dessus, sûr),
  // pied tordu qui rejoint la paroi, liseré lumineux lisible de loin.
  _makeTableCoral(px, y, pz, rad, a, rng) {
    const top = new THREE.CylinderGeometry(rad, rad * 0.82, 0.55, 30, 1);
    const p = top.attributes.position;
    for (let i = 0; i < p.count; i++) {
      const x = p.getX(i), z = p.getZ(i);
      const r = Math.hypot(x, z);
      if (r < 0.01) continue;
      const th = Math.atan2(z, x);
      const k = 1 + 0.07 * Math.sin(th * 7 + a * 3) + 0.04 * Math.sin(th * 13);
      p.setX(i, x * k); p.setZ(i, z * k);
    }
    top.computeVertexNormals();
    const plate = new THREE.Mesh(top, toonMat(0x6BE3A5));
    plate.position.set(px, y + 0.02, pz);
    this._addStaticMesh(plate);
    // dessus plus clair + pois (texture de corail)
    const cap = new THREE.Mesh(new THREE.CircleGeometry(rad * 0.93, 30), toonMat(0xB8F7D4));
    cap.rotation.x = -Math.PI / 2;
    cap.position.set(px, y + 0.3, pz);
    this._addStaticMesh(cap);
    const dotGeo = new THREE.SphereGeometry(0.13, 6, 4);
    for (let i = 0; i < 9; i++) {
      const da = rng.angle(), dr = Math.sqrt(rng.next()) * rad * 0.8;
      const dt = new THREE.Mesh(dotGeo, toonMat(0x3CC98A));
      dt.scale.y = 0.4;
      dt.position.set(px + Math.cos(da) * dr, y + 0.31, pz + Math.sin(da) * dr);
      this._addStaticMesh(dt);
    }
    // pied court : de la paroi au bord du plateau côté paroi (reste hors
    // du couloir de chute, ne masque jamais le Gomie)
    const R = CFG.tube.radius;
    const dEdge = Math.hypot(px, pz) + rad * 0.55;
    const wall = new THREE.Vector3(Math.cos(a) * (R - 0.2), y - 2.6, Math.sin(a) * (R - 0.2));
    const mid = new THREE.Vector3(Math.cos(a) * (R - 0.6), y - 0.9, Math.sin(a) * (R - 0.6));
    const end = new THREE.Vector3(Math.cos(a) * dEdge, y - 0.15, Math.sin(a) * dEdge);
    const stem = new THREE.Mesh(
      new THREE.TubeGeometry(new THREE.QuadraticBezierCurve3(wall, mid, end), 10, 0.32, 7, false),
      toonMat(0x2FA67A));
    this._addStaticMesh(stem, false, y);
    // liseré lumineux : une plateforme praticable se lit de loin
    const ring = new THREE.Mesh(GEO.ring, glowMat(C_SAFE, 0.5));
    ring.rotation.x = Math.PI / 2;
    ring.scale.setScalar(rad * 1.04);
    ring.position.set(px, y + 0.34, pz);
    this._addMesh(ring);
  }

  // BULLES : remontent lentement dans tout le tube (lecture de la vitesse
  // de chute, ambiance récif). Un seul draw call.
  _buildBubbles() {
    const n = CFG.tube.bubbles;
    const { top, exit } = CFG.tube;
    const R = CFG.tube.radius - 0.6;
    const pos = new Float32Array(n * 3);
    this._bubbleSpd = new Float32Array(n);
    const rng = this.rng;
    for (let i = 0; i < n; i++) {
      const a = rng.angle(), d = Math.sqrt(rng.next()) * R;
      pos[i * 3] = Math.cos(a) * d;
      pos[i * 3 + 1] = rng.range(exit, top);
      pos[i * 3 + 2] = Math.sin(a) * d;
      this._bubbleSpd[i] = rng.range(1.2, 3.2);
    }
    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
    this._geos.push(geo);
    const mat = new THREE.PointsMaterial({
      size: 0.42, map: bubbleTex(), transparent: true, depthWrite: false,
      sizeAttenuation: true, fog: false,
    });
    const pts = new THREE.Points(geo, mat);
    pts.frustumCulled = false;
    this._addMesh(pts);
    this._bubbles = pts;
  }

  // prochain obstacle sous l'altitude y (pour l'IA)
  nextObstacleBelow(y) {
    let best = null;
    for (const o of this.obstacles) {
      if (o.y < y - 1.5 && (best === null || o.y > best.y)) best = o;
    }
    return best;
  }

  update(dt) {
    this._t += dt;
    if (this._shellMat) this._shellMat.uniforms.uTime.value = this._t;
    // trappe iris : les pétales glissent sous le plateau puis disparaissent
    if (this._gateT >= 0 && this._gateT < 1) {
      this._gateT = Math.min(1, this._gateT + dt / 0.45);
      const e = 1 - Math.pow(1 - this._gateT, 3);
      const y0 = CFG.tube.top + CFG.tube.deckRise - 0.12;
      for (const p of this._petals) {
        p.mesh.position.set(p.dx * e * CFG.tube.deckHoleR * 1.05, y0 - e * 0.5, p.dz * e * CFG.tube.deckHoleR * 1.05);
        p.mesh.scale.setScalar(1 - e * 0.35);
        if (this._gateT >= 1) p.mesh.visible = false;
      }
    }
    // bulles qui remontent (avec un léger zigzag)
    if (this._bubbles) {
      const arr = this._bubbles.geometry.attributes.position;
      const a = arr.array;
      const { top, exit } = CFG.tube;
      for (let i = 0, n = this._bubbleSpd.length; i < n; i++) {
        let y = a[i * 3 + 1] + this._bubbleSpd[i] * dt;
        if (y > top) y = exit;
        a[i * 3 + 1] = y;
        a[i * 3] += Math.sin(this._t * 2 + i) * dt * 0.25;
      }
      arr.needsUpdate = true;
    }
    // barres rotatives : mesh synchronisé du quaternion
    for (const b of this._bars) {
      const q = b.body.quat;
      b.mesh.quaternion.set(q.x, q.y, q.z, q.w);
      b.mesh.position.set(b.body.pos.x, b.body.pos.y, b.body.pos.z);
    }
    // cristaux / cônes : squash visuel quand percutés
    for (const bp of this._bumpers) {
      if (bp.punch > 0) {
        bp.punch = Math.max(0, bp.punch - dt * 5);
        bp.mesh.scale.set(1 + bp.punch * 0.25, Math.max(0.55, 1 - bp.punch * 0.45), 1 + bp.punch * 0.25);
      }
    }
    // pulsation des anneaux
    for (const r of this._glowRings) {
      const base = r.entrance ? 0.65 : 0.22;
      r.mesh.material.opacity = base + Math.sin(this._t * 2.4 + r.y * 0.05) * (r.entrance ? 0.15 : 0.1);
    }
  }

  dispose() {
    for (const c of this._colliders) this.phys.removeCollider(c);
    for (const b of this._bodies) b.remove();
    for (const m of this._meshes) this.scene.remove(m);
    for (const g of this._geos) g.dispose();
    this._colliders.length = 0;
    this._bodies.length = 0;
    this._meshes.length = 0;
    this._geos.length = 0;
    this._bars.length = 0;
    this._bumpers.length = 0;
    this._petals.length = 0;
    this._bubbles = null;
    this.obstacles.length = 0;
  }
}
