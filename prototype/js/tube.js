// ============================================================
// GOMIES — tube.js : tube de verre + obstacles ORGANIQUES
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
import { Rng, clamp } from './utils.js';
import { toonMat, glowMat } from './visuals.js';
import { CORAL_COLLIDERS, Assets } from './assets.js';
import { eulerYXZ } from './phys.js';

// géométries utilitaires (procedural) partagées
const GEO = {
  ring: new THREE.TorusGeometry(1, 0.06, 6, 48),
  knuckle: new THREE.SphereGeometry(0.62, 14, 12),
  crystalCore: new THREE.OctahedronGeometry(0.5, 0),
};

const CRYSTAL_COLORS = [0xFF6FB5, 0x6BE3A5, 0xFFD400, 0x21E0CE];
// yaw qui oriente l'axe X d'une boîte sur la tangente à l'angle a
const yawFor = (a) => -(a + Math.PI / 2);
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
    this._bands = new Map();     // pools par bande verticale (culling)
    this._t = 0;
    this._build();
    this._generateObstacles();
    this._makeWalkPlatforms();
    this._buildSpawnPad();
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
        cGlass: { value: new THREE.Color(0xD9F2FF) },
      },
      vertexShader: `
        varying vec3 vN; varying vec3 vV;
        void main(){
          vN = normalize(normalMatrix * normal);
          vec4 mv = modelViewMatrix * vec4(position, 1.0);
          vV = -mv.xyz;
          gl_Position = projectionMatrix * mv;
        }`,
      fragmentShader: `
        varying vec3 vN; varying vec3 vV;
        uniform vec3 cRim; uniform vec3 cGlass;
        void main(){
          float f = pow(1.0 - abs(dot(normalize(vN), normalize(vV))), 3.4);
          // verre = UNIQUEMENT le liseré (rim) : le centre reste transparent,
          // sinon la paroi lointaine voilait le Gomie et les coraux.
          gl_FragColor = vec4(mix(cGlass, cRim, f), f * 0.26);
          #include <colorspace_fragment>
        }`,
    });
    const shell = new THREE.Mesh(shellGeo, shellMat);
    shell.position.y = midY;
    shell.renderOrder = 10;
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

    // 3 anneaux lumineux espacés (repères de profondeur)
    for (let y = exit + 30; y < top - 20; y += 65) {
      const ring = new THREE.Mesh(GEO.ring, glowMat(0x9FE8FF, 0.16));
      ring.rotation.x = Math.PI / 2;
      ring.scale.setScalar(radius + 0.02);
      ring.position.y = y;
      ring.renderOrder = 9;
      ring.raycast = () => {};
      this.scene.add(ring);
      this._meshes.push(ring);
      this._glowRings.push({ mesh: ring, y });
    }

    this._buildLaunchDisc();
  }

  // disque de lancement suspendu (launchpad.glb) + halo
  _buildLaunchDisc() {
    const { top } = CFG.tube;
    const g = this.assets.get('launchpad');
    g.position.y = top + 1.2;
    this._addStaticMesh(g, true);

    const halo = new THREE.Mesh(GEO.ring, glowMat(COLORS.gold, 0.65));
    halo.rotation.x = Math.PI / 2;
    halo.scale.setScalar(4.2);
    halo.position.y = top + 1.25;
    halo.renderOrder = 9;
    halo.raycast = () => {};
    this.scene.add(halo);
    this._meshes.push(halo);
    this._glowRings.push({ mesh: halo, y: top, entrance: true });
  }

  // ---------- obstacles organiques ----------
  _generateObstacles() {
    const rng = this.rng;
    let y = CFG.tube.top - 16;
    let first = true;
    while (y >= CFG.tube.obstacleMinY) {
      const kind = first ? 'coral' : this._pickKind(rng);
      first = false;
      if (kind === 'coral') this._makeCoralRow(y, rng, false);
      else if (kind === 'branch') this._makeCoralRow(y, rng, true);
      else if (kind === 'bar') this._makeOrganicBar(y, rng);
      else if (kind === 'crystal') this._makeCrystals(y, rng);
      else if (kind === 'cone') this._makeCones(y, rng);
      else this._makeRockPlatforms(y, rng);
      y -= rng.range(CFG.tube.obstacleStep[0], CFG.tube.obstacleStep[1]);
    }
  }

  _pickKind(rng) {
    const r = rng.next();
    if (r < 0.34) return 'coral';
    if (r < 0.52) return 'branch';
    if (r < 0.66) return 'platform';
    if (r < 0.80) return 'crystal';
    if (r < 0.90) return 'cone';
    return 'bar';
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
  _addStaticMesh(mesh, ownBand = false) {
    mesh.raycast = () => {};
    mesh.traverse((o) => { o.raycast = () => {}; });
    const y = ownBand ? CFG.tube.top : (mesh.position.y || 0);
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

  // cristaux gemmes rebondissants (bumpers) + gems décoratives murales
  _makeCrystals(y, rng) {
    const angles = [];
    const n = rng.int(2, 3);
    const baseA = rng.angle();
    for (let i = 0; i < n; i++) {
      const a = baseA + i * rng.range(1.2, 2.4);
      angles.push(a);
      const cx = Math.cos(a) * 3.1, cz = Math.sin(a) * 3.1;
      const tag = { type: 'obstacle', kind: 'bumper', y };
      const col = this.phys.staticBall(cx, y, cz, 0.78, 'bumper', tag);
      this._colliders.push(col);
      const color = CRYSTAL_COLORS[rng.int(0, CRYSTAL_COLORS.length - 1)];
      const g = new THREE.Group();
      g.position.set(cx, y, cz);
      g.rotation.y = rng.angle();
      const cry = this.assets.get('crystal');
      _recolor(cry, color);
      g.add(cry);
      const core = new THREE.Mesh(GEO.crystalCore, glowMat(0xffffff, 0.8));
      core.scale.set(0.8, 1.3, 0.8);
      g.add(core);
      this._addMesh(g);
      const st = { mesh: g, punch: 0 };
      this._bumpers.push(st);
      tag.onHit = () => { st.punch = 1; };
    }
    // gems décoratives collées à la paroi (comme sur la référence)
    for (let i = 0; i < 2; i++) {
      const a = rng.angle();
      const gem = this.assets.get('crystal');
      _recolor(gem, CRYSTAL_COLORS[rng.int(0, CRYSTAL_COLORS.length - 1)]);
      gem.position.set(Math.cos(a) * (CFG.tube.radius - 0.35), y + rng.range(-4, 4),
        Math.sin(a) * (CFG.tube.radius - 0.35));
      gem.rotation.y = -a;
      gem.scale.setScalar(rng.range(0.6, 1.0));
      this._addStaticMesh(gem);
    }
    this.obstacles.push({ kind: 'bumper', y, angles });
  }

  // cônes suspendus (rebondissants eux aussi)
  _makeCones(y, rng) {
    const angles = [];
    const n = rng.int(2, 3);
    const baseA = rng.angle();
    for (let i = 0; i < n; i++) {
      const a = baseA + i * rng.range(1.6, 2.8);
      angles.push(a);
      const d = rng.range(2.6, 3.6);
      const cx = Math.cos(a) * d, cz = Math.sin(a) * d;
      const tag = { type: 'obstacle', kind: 'bumper', y };
      const col = this.phys.staticBall(cx, y, cz, 0.72, 'bumper', tag);
      this._colliders.push(col);
      const cone = this.assets.get('cone');
      cone.position.set(cx, y, cz);
      cone.rotation.set(Math.PI / 2 + rng.range(-0.25, 0.25), -a, 0);
      cone.scale.setScalar(0.85);
      this._addStaticMesh(cone);
    }
    this.obstacles.push({ kind: 'bumper', y, angles });
  }

  // plateformes rocheuses flottantes, inclinées, glissantes
  _makeRockPlatforms(y, rng) {
    const angles = [];
    const n = rng.int(1, 2);
    const baseA = rng.angle();
    for (let i = 0; i < n; i++) {
      const a = baseA + i * rng.range(2.2, 3.6);
      angles.push(a);
      const tilt = rng.range(0.32, 0.5);
      const yaw = yawFor(a);
      const px = Math.cos(a) * (CFG.tube.radius * 0.45), pz = Math.sin(a) * (CFG.tube.radius * 0.45);
      const quat = eulerYXZ(tilt * rng.sign(), yaw, 0);
      const col = this.phys.staticCuboid(
        px, y, pz, 2.6, 0.35, 1.9, quat, 'platform',
        { type: 'obstacle', kind: 'platform', y, x: px, z: pz, hx: 2.6, hz: 1.9 });
      this._colliders.push(col);

      const rock = this.assets.get('rock');
      rock.position.set(px, y, pz);
      rock.quaternion.set(quat.x, quat.y, quat.z, quat.w);
      rock.scale.setScalar(rng.range(0.95, 1.25));
      this._addStaticMesh(rock);

      // petit cristal lumineux dessus
      const cry = new THREE.Mesh(GEO.crystalCore, glowMat(CRYSTAL_COLORS[rng.int(0, 3)], 0.9));
      cry.scale.set(0.8, 1.2, 0.8);
      cry.position.set(px, y + 0.55, pz);
      this._addStaticMesh(cry);
    }
    this.obstacles.push({ kind: 'platform', y, angles });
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
      const hx = rng.range(1.9, 2.6), hz = rng.range(1.9, 2.6);
      this.phys.staticCuboid(px, y, pz, hx, 0.3, hz, null, 'platform',
        { type: 'obstacle', kind: 'walk', y, x: px, z: pz, hx, hz });
      const rock = this.assets.get('rock');
      rock.position.set(px, y, pz);
      rock.scale.set(hx / 2.0, 0.8, hz / 2.0);
      this._addStaticMesh(rock);
      // liseré lumineux : une plateforme praticable se lit de loin
      const ring = new THREE.Mesh(GEO.ring, glowMat(0x7CF7D0, 0.5));
      ring.rotation.x = Math.PI / 2;
      ring.scale.setScalar(Math.max(hx, hz) * 1.02);
      ring.position.set(px, y + 0.32, pz);
      ring.raycast = () => {};
      this.scene.add(ring);
      this._meshes.push(ring);
      this.obstacles.push({ kind: 'walk', y, angles: [a] });
      y -= rng.range(CFG.tube.platformStep[0], CFG.tube.platformStep[1]);
    }
  }

  // Disque de spawn SOLIDE : le Gomie apparaît DEBOUT dessus à chaque
  // lâcher, puis il marche et saute. Avant, le launchpad était décoratif.
  _buildSpawnPad() {
    const y = CFG.tube.top + 1.2;
    const r = CFG.tube.spawnPadR;
    this.phys.staticCuboid(0, y, 0, r, 0.25, r, null, 'platform',
      { type: 'obstacle', kind: 'spawnpad', y, x: 0, z: 0, hx: r, hz: r });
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
    this.obstacles.length = 0;
  }
}

// recolorie un clone d'asset (cristaux / gemmes)
function _recolor(obj, hex) {
  obj.traverse((o) => { if (o.isMesh) o.material = toonMat(hex); });
}
