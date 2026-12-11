// ============================================================
// GOMIES — phys.js : adaptateur Rapier (remplace cannon-es).
//
// World + EventQueue Rapier, accumulateur à pas fixe
// (CFG.physics.fixedStep, maxSub), PBody = enveloppe légère
// (position/vitesse cachées rafraîchies après le step, setters
// explicites setPos/setVel), tags de collision (type obstacle
// /floor/gomie/fall pour l'IA et le gameplay), événements de
// contact avec VITESSE D''IMPACT RÉELLE :
//   — la vitesse est capturée AVANT chaque sous-step (le solver
//     résout au step suivant, la vitesse au drain a déjà rebondi) ;
//   — la normale vient du manifold si disponible, sinon d'un repli
//     géométrique (radial pour les sphères, point-le-plus-proche
//     pour les boîtes tournées, +Y pour le sol).
// RÈGLE INCHANGÉE : jamais d'élimination en chute, la physique est
// rigid-body ; le squishy reste purement visuel (js/gomie.js).
// ============================================================
import RAPIER from 'rapier';
import { CFG } from './config.js';
import { clamp } from './utils.js';

// valeurs PAR COLLIDER : Rapier combine par MOYENNE → calibrées
// pour retrouver les paires cannon (voir README.md) :
//   gomie-gomie fr .08 rest .52 · gomie-obstacle fr .05 rest .35
//   bumper rest 1.25 · sol glissant (damping linéaire 0.6 côté jeu)
const MAT = {
  gomie:    { fr: 0.08, rest: 0.42 },   // gelée dense : rebond présent mais amorti
  obstacle: { fr: 0.02, rest: 0.18 },
  bumper:   { fr: 0.00, rest: 1.98 },
  floor:    { fr: 0.00, rest: 0.12 },
  platform: { fr: 0.00, rest: 0.00 },
};

const ZERO = { x: 0, y: 0, z: 0 };

// ---------- quaternions (repère {x,y,z,w}) ----------
function qRot(v, q) {
  // tourne v par q
  const ix = q.w * v.x + q.y * v.z - q.z * v.y;
  const iy = q.w * v.y + q.z * v.x - q.x * v.z;
  const iz = q.w * v.z + q.x * v.y - q.y * v.x;
  const iw = -q.x * v.x - q.y * v.y - q.z * v.z;
  return {
    x: ix * q.w + iw * -q.x + iy * -q.z - iz * -q.y,
    y: iy * q.w + iw * -q.y + iz * -q.x - ix * -q.z,
    z: iz * q.w + iw * -q.z + ix * -q.y - iy * -q.x,
  };
}
function qRotInv(v, q) {
  return qRot(v, { x: -q.x, y: -q.y, z: -q.z, w: q.w });
}

// ---------- PBody : enveloppe d'un rigid body ----------
export class PBody {
  constructor(phys, rb, colliders, dynamic) {
    this.phys = phys;
    this.rb = rb;
    this.colliders = colliders;
    this.dynamic = dynamic;
    this.tag = null;        // défini par le jeu ({type, kind, ...})
    this.onHit = null;     // (otherTag, impact, normal) => {} — pendant le step
    this.pos = { x: 0, y: 0, z: 0 };
    this.vel = { x: 0, y: 0, z: 0 };
    this.quat = { x: 0, y: 0, z: 0, w: 1 };
    this.angvel = { x: 0, y: 0, z: 0 };
    this._preVel = { x: 0, y: 0, z: 0 };
    this._sync();
  }

  _sync() {
    const p = this.rb.translation();
    this.pos.x = p.x; this.pos.y = p.y; this.pos.z = p.z;
    const v = this.rb.linvel();
    this.vel.x = v.x; this.vel.y = v.y; this.vel.z = v.z;
    const q = this.rb.rotation();
    this.quat.x = q.x; this.quat.y = q.y; this.quat.z = q.z; this.quat.w = q.w;
    const a = this.rb.angvel();
    this.angvel.x = a.x; this.angvel.y = a.y; this.angvel.z = a.z;
  }

  _capturePre() {
    const v = this.rb.linvel();
    this._preVel.x = v.x; this._preVel.y = v.y; this._preVel.z = v.z;
  }

  // NB : les setters ne RESYNCROMISENT PAS tout le cache — ils ne
  // touchent qu'à leurs propres champs. (Au départ _sync() était
  // appelé ici : il réimportait pos/vel du moteur et écrasait les
  // ajustements de clamp effectués par le jeu sur les objets
  // cachés — les gomies ne pouvaient plus atterrir.)
  setPos(x, y, z) {
    this.rb.setTranslation({ x, y, z }, true);
    this.pos.x = x; this.pos.y = y; this.pos.z = z;
  }
  setVel(x, y, z) {
    this.rb.setLinvel({ x, y, z }, true);
    this.vel.x = x; this.vel.y = y; this.vel.z = z;
  }
  setQuat(q) {
    this.rb.setRotation({ x: q.x, y: q.y, z: q.z, w: q.w }, true);
    this.quat.x = q.x; this.quat.y = q.y; this.quat.z = q.z; this.quat.w = q.w;
  }
  setAngvel(x, y, z) {
    this.rb.setAngvel({ x, y, z }, true);
    this.angvel.x = x; this.angvel.y = y; this.angvel.z = z;
  }
  addVel(dx, dy, dz) { this.setVel(this.vel.x + dx, this.vel.y + dy, this.vel.z + dz); }
  addAngvel(dx, dy, dz) { this.setAngvel(this.angvel.x + dx, this.angvel.y + dy, this.angvel.z + dz); }
  setAngvelY(w) { this.setAngvel(0, w, 0); }
  setAngularDamping(d) { this.rb.setAngularDamping(d); }

  remove() { this.phys._remove(this); }
}

// ---------- Phys : monde + step + events ----------
export class Phys {
  static async init() {
    await RAPIER.init();
  }

  constructor() {
    this.world = new RAPIER.World({ x: 0, y: CFG.physics.gravity, z: 0 });
    this.world.timestep = CFG.physics.fixedStep;
    this.eq = new RAPIER.EventQueue(true);
    this.bodies = new Set();       // PBody dynamiques/kinématiques
    this.handleToBody = new Map(); // colliderHandle → PBody
    this.staticTags = new Map();   // colliderHandle → {tag, pos, shape, half, quat}
    this._acc = 0;
  }

  // ----- création -----
  // corps gomie : composé 2 sphères (capsule crédible, bornes ±r).
  // v0.2 : ROTATION LIBRE (plus de lockRotations) → culbutes en chute,
  // le couple des contacts de Rapier fait le reste.
  gomieBody({ x, y, z, r, mass, damping = 0, angDamping = 0.06, spin = null }) {
    const desc = RAPIER.RigidBodyDesc.dynamic()
      .setTranslation(x, y, z)
      .setLinearDamping(damping)
      .setAngularDamping(angDamping)
      .setCanSleep(false);
    const rb = this.world.createRigidBody(desc);
    if (spin) rb.setAngvel(spin, true);
    const cols = [];
    const vol = 2 * (4 / 3) * Math.PI * Math.pow(r * 0.7, 3);
    const density = mass / Math.max(vol, 1e-6);
    for (const off of [r * 0.3, -r * 0.3]) {
      const cd = RAPIER.ColliderDesc.ball(r * 0.7)
        .setTranslation(0, off, 0)
        .setFriction(MAT.gomie.fr)
        .setRestitution(MAT.gomie.rest)
        .setDensity(density)
        .setActiveEvents(RAPIER.ActiveEvents.COLLISION_EVENTS);
      cols.push(this.world.createCollider(cd, rb));
    }
    const body = this._register(rb, cols, true);
    body.r = r;             // rayon PHYSIQUE (le gabarit visuel est TIERS[tier].r)
    return body;
  }

  _register(rb, cols, dynamic) {
    const body = new PBody(this, rb, cols, dynamic);
    this.bodies.add(body);
    for (const c of cols) this.handleToBody.set(c.handle, body);
    return body;
  }

  staticBall(x, y, z, r, matName = 'obstacle', tag = null) {
    return this._static(
      RAPIER.ColliderDesc.ball(r).setTranslation(x, y, z), matName, tag,
      { x, y, z }, { shape: 'ball', r });
  }

  staticCuboid(x, y, z, hx, hy, hz, quat, matName = 'obstacle', tag = null) {
    quat = quat || { x: 0, y: 0, z: 0, w: 1 };   // null = pas de rotation
    const cd = RAPIER.ColliderDesc.cuboid(hx, hy, hz)
      .setTranslation(x, y, z)
      .setRotation(quat);
    return this._static(cd, matName, tag, { x, y, z },
      { shape: 'cuboid', hx, hy, hz, quat: quat || { x: 0, y: 0, z: 0, w: 1 } });
  }

  // sol : grand cuboid (surface plane y=0), glissant (voir README)
  staticFloor(tag = null) {
    return this._static(
      RAPIER.ColliderDesc.cuboid(80, 0.5, 80).setTranslation(0, -0.5, 0),
      'floor', tag || { type: 'floor' }, { x: 0, y: 0, z: 0 }, { shape: 'floor' });
  }

  _static(cd, matName, tag, pos, shapeInfo) {
    const m = MAT[matName] || MAT.obstacle;
    cd.setFriction(m.fr).setRestitution(m.rest)
      .setActiveEvents(RAPIER.ActiveEvents.COLLISION_EVENTS);
    const col = this.world.createCollider(cd);
    const fullTag = tag || {};
    fullTag.pos = { x: pos.x, y: pos.y, z: pos.z };   // repli knockback (fall.js)
    if (shapeInfo.shape === 'cuboid') {
      fullTag.shape = 'cuboid';
      fullTag.half = { hx: shapeInfo.hx, hy: shapeInfo.hy, hz: shapeInfo.hz };
    }
    this.staticTags.set(col.handle, {
      tag: fullTag, pos, quat: shapeInfo.quat || { x: 0, y: 0, z: 0, w: 1 },
      ...shapeInfo,
    });
    return col;
  }

  // barre rotative : KINEMATIC, angularVelocity.y constante
  kinematicCuboid(x, y, z, hx, hy, hz, quat, angVelY, matName = 'obstacle', tag = null) {
    const desc = RAPIER.RigidBodyDesc.kinematicVelocityBased()
      .setTranslation(x, y, z)
      .setRotation(quat)
      .setAngvel({ x: 0, y: angVelY, z: 0 });
    const rb = this.world.createRigidBody(desc);
    const m = MAT[matName] || MAT.obstacle;
    const col = this.world.createCollider(
      RAPIER.ColliderDesc.cuboid(hx, hy, hz)
        .setFriction(m.fr).setRestitution(m.rest)
        .setActiveEvents(RAPIER.ActiveEvents.COLLISION_EVENTS), rb);
    const body = this._register(rb, [col], false);
    body.tag = tag;
    return body;
  }

  _remove(body) {
    for (const c of body.colliders) {
      this.handleToBody.delete(c.handle);
      this.staticTags.delete(c.handle);
    }
    this.world.removeRigidBody(body.rb);
    this.bodies.delete(body);
  }

  // retire un collider statique (obstacles : corail, cristaux, plateformes)
  removeCollider(col) {
    this.staticTags.delete(col.handle);
    this.handleToBody.delete(col.handle);
    this.world.removeCollider(col, true);
  }

  // re-tag un body après enregistrement (arenaSim.register)
  retag(body) {
    for (const c of body.colliders) this.handleToBody.set(c.handle, body);
  }

  // ----- step + events -----
  step(dt) {
    const ts = this.world.timestep;
    this._acc += Math.min(dt, 0.1);
    let n = 0;
    while (this._acc >= ts && n < CFG.physics.maxSub) {
      for (const b of this.bodies) if (b.dynamic) b._capturePre();
      this.world.step(this.eq);
      this.eq.drainCollisionEvents((h1, h2, started) => {
        if (started) this._dispatch(h1, h2);
      });
      this._acc -= ts;
      n++;
    }
    for (const b of this.bodies) b._sync();
  }

  _info(handle) {
    const body = this.handleToBody.get(handle);
    if (body) {
      return {
        tag: body.tag, pos: body.pos, vel: body._preVel, body,
        shape: (body.tag && body.tag.shape) || 'gomie',
        half: body.tag && body.tag.half,
        quat: body.quat,
      };
    }
    const s = this.staticTags.get(handle);
    if (s) {
      return {
        tag: s.tag, pos: s.pos, vel: ZERO, body: null,
        shape: s.shape, half: { hx: s.hx, hy: s.hy, hz: s.hz },
        quat: s.quat || (s.tag && s.tag._quat) || { x: 0, y: 0, z: 0, w: 1 },
      };
    }
    return null;
  }

  _dispatch(h1, h2) {
    const a = this._info(h1), b = this._info(h2);
    if (!a || !b || !a.tag || !b.tag) return;
    const n = this._pairNormal(a, b);
    const dvx = a.vel.x - b.vel.x, dvy = a.vel.y - b.vel.y, dvz = a.vel.z - b.vel.z;
    const impact = Math.abs(dvx * n.x + dvy * n.y + dvz * n.z);
    if (a.body && a.body.onHit) a.body.onHit(b.tag, impact, n);
    else if (a.tag.onHit) a.tag.onHit(b.tag, impact, n);
    if (b.body && b.body.onHit) b.body.onHit(a.tag, impact, n);
    else if (b.tag.onHit) b.tag.onHit(a.tag, impact, n);
  }

  // normale de contact : repli géométrique (le manifold est déjà
  // libéré au moment du drain — cf. note d'implémentation README)
  _pairNormal(a, b) {
    if (a.shape === 'floor') return { x: 0, y: 1, z: 0 };
    if (b.shape === 'floor') return { x: 0, y: -1, z: 0 };
    if (a.shape === 'cuboid' && a.half) {
      return this._boxNormal(a, b.pos);
    }
    if (b.shape === 'cuboid' && b.half) {
      const n = this._boxNormal(b, a.pos);
      return { x: -n.x, y: -n.y, z: -n.z };
    }
    // sphères : radial
    let dx = a.pos.x - b.pos.x, dy = a.pos.y - b.pos.y, dz = a.pos.z - b.pos.z;
    const l = Math.hypot(dx, dy, dz);
    if (l < 1e-4) return { x: 0, y: 1, z: 0 };
    return { x: dx / l, y: dy / l, z: dz / l };
  }

  _boxNormal(box, ballPos) {
    const s = box.half;
    const q = box.quat || { x: 0, y: 0, z: 0, w: 1 };
    const d = qRotInv({
      x: ballPos.x - box.pos.x, y: ballPos.y - box.pos.y, z: ballPos.z - box.pos.z,
    }, q);
    const cl = {
      x: clamp(d.x, -s.hx, s.hx),
      y: clamp(d.y, -s.hy, s.hy),
      z: clamp(d.z, -s.hz, s.hz),
    };
    let nl = { x: d.x - cl.x, y: d.y - cl.y, z: d.z - cl.z };
    if (nl.x === 0 && nl.y === 0 && nl.z === 0) {
      // centre dans la boîte → face la plus proche
      const ex = s.hx - Math.abs(d.x), ey = s.hy - Math.abs(d.y), ez = s.hz - Math.abs(d.z);
      if (ex < ey && ex < ez) nl = { x: Math.sign(d.x) || 1, y: 0, z: 0 };
      else if (ey < ez) nl = { x: 0, y: Math.sign(d.y) || 1, z: 0 };
      else nl = { x: 0, y: 0, z: Math.sign(d.z) || 1 };
    } else {
      const l = Math.hypot(nl.x, nl.y, nl.z) || 1;
      nl = { x: nl.x / l, y: nl.y / l, z: nl.z / l };
    }
    return qRot(nl, q);
  }
}

// compose un quaternion depuis un euler {x,y,z} dans l'ordre 'YXZ'
// (utilisé pour les plateformes inclinées, comme l'ancien
//  body.quaternion.setFromEuler(x, y, 0, 'YXZ') de cannon)
export function eulerYXZ(ex, ey, ez) {
  const cx = Math.cos(ex / 2), sx = Math.sin(ex / 2);
  const cy = Math.cos(ey / 2), sy = Math.sin(ey / 2);
  const cz = Math.cos(ez / 2), sz = Math.sin(ez / 2);
  // formule three.js (Quaternion.setFromEuler, ordre 'YXZ')
  return {
    x: sx * cy * cz + cx * sy * sz,
    y: cx * sy * cz - sx * cy * sz,
    z: cx * cy * sz + sx * sy * cz,
    w: cx * cy * cz - sx * sy * sz,
  };
}
