// ============================================================
// GOMIES — pressure.js : la PRESSION façon Tetris (scénario C).
// Le « bruit » qu'on envoie chez l'adversaire dans la cuvette
// partagée :
//   - PARASITES : petits Gomies gris qui collent au plus gros Gomie
//     de leur victime (ils gênent les atterrissages pile), ne fusionnent
//     jamais, comptent dans le cap. Une fusion de la victime à côté les
//     fait éclater, une chute pile dessus aussi, sinon ils fondent seuls.
//   - GELÉE : flaque collante sous un Gomie de la victime. Ses Gomies
//     englués sont ralentis et ne peuvent ni fusionner ni être nourris
//     par une chute tant qu'ils sont dedans.
// Rendu léger (2 draw calls par parasite, 1 par flaque) : le budget
// < 200 draw calls tient même avec la cuvette pleine.
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS, TIERS } from './config.js';
import { clamp } from './utils.js';
import { gradientMap } from './visuals.js';

const PARA_GEO = new THREE.SphereGeometry(1, 14, 10);
const PARA_RING_GEO = new THREE.RingGeometry(0.78, 1.0, 20);
const JELLY_GEO = new THREE.CircleGeometry(1, 28);
const PARA_MAT = new THREE.MeshToonMaterial({ color: CFG.pressure.parasiteColor, gradientMap });
const RING_MAT = {
  you: new THREE.MeshBasicMaterial({ color: COLORS.you, transparent: true, opacity: 0.85, depthWrite: false }),
  ai: new THREE.MeshBasicMaterial({ color: COLORS.ai, transparent: true, opacity: 0.85, depthWrite: false }),
};
// texture de flaque : gelée brillante, bord plus sombre, bulles
const JELLY_TEX = (() => {
  const S = 128, c = document.createElement('canvas');
  c.width = c.height = S;
  const x = c.getContext('2d');
  const g = x.createRadialGradient(S / 2, S / 2, 4, S / 2, S / 2, S / 2);
  g.addColorStop(0, 'rgba(255,255,255,0.80)');
  g.addColorStop(0.72, 'rgba(225,225,225,0.86)');
  g.addColorStop(0.9, 'rgba(120,120,120,0.95)');
  g.addColorStop(1, 'rgba(120,120,120,0)');
  x.fillStyle = g;
  x.fillRect(0, 0, S, S);
  for (let i = 0; i < 14; i++) {
    const a = i * 2.39, r = 8 + (i * 37 % 40);
    x.beginPath();
    x.arc(S / 2 + Math.cos(a) * r, S / 2 + Math.sin(a) * r, 2 + (i % 4), 0, Math.PI * 2);
    x.fillStyle = 'rgba(255,255,255,0.95)';
    x.fill();
  }
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  return t;
})();
const jellyMat = (owner) => new THREE.MeshBasicMaterial({
  map: JELLY_TEX,
  color: new THREE.Color(CFG.pressure.jellyColor).lerp(new THREE.Color(owner === 'you' ? COLORS.you : COLORS.ai), 0.22),
  transparent: true, opacity: 0.9, depthWrite: false,
});
const JELLY_MAT = { you: jellyMat('you'), ai: jellyMat('ai') };

export const other = (owner) => (owner === 'you' ? 'ai' : 'you');

// Vue minimale d'un parasite : même API que Gomie (arenaSim l'utilise
// sans savoir) mais une sphère gélatineuse + anneau du propriétaire.
export class ParasiteView {
  constructor(scene, owner) {
    this.scene = scene;
    this.owner = owner;
    this.candy = CFG.pressure.parasiteColor;
    this.r = TIERS[0].r * CFG.pressure.parasiteScale;
    this.sq = { y: 1, v: 0 };
    this._t = Math.random() * 10;
    this.root = new THREE.Group();
    this.spin = new THREE.Group();
    this.squash = new THREE.Group();
    this.root.add(this.spin);
    this.spin.add(this.squash);
    this.bodyMesh = new THREE.Mesh(PARA_GEO, PARA_MAT);
    this.bodyMesh.castShadow = false;
    this.bodyMesh.scale.set(0.42, 0.5, 0.42);
    this.bodyMesh.raycast = () => {};
    this.squash.add(this.bodyMesh);
    this.ring = new THREE.Mesh(PARA_RING_GEO, RING_MAT[owner]);
    this.ring.rotation.x = -Math.PI / 2;
    this.ring.scale.setScalar(this.r * 0.62);
    this.ring.position.y = -this.r * 0.48;
    this.ring.raycast = () => {};
    this.root.add(this.ring);
    scene.add(this.root);
  }
  squashKick(k) { this.sq.v -= k * 14; }
  stretch(k = 0.4) { this.sq.y = Math.min(1.6, this.sq.y + k); }
  wobble() {}
  setHp() {}
  setShield() {}
  tick(dt, env = {}) {
    this._t += dt;
    const a = -95 * (this.sq.y - 1) - 7 * this.sq.v;
    this.sq.v += a * dt;
    this.sq.y += this.sq.v * dt;
    // frémissement permanent : ça grouille
    const sy = clamp(this.sq.y + Math.sin(this._t * 9) * 0.06, 0.45, 1.6);
    const sxz = 1 / Math.sqrt(sy);
    this.squash.scale.set(this.r * sxz, this.r * sy, this.r * sxz);
    if (env.quat) this.spin.quaternion.set(env.quat.x, env.quat.y, env.quat.z, env.quat.w);
  }
  dispose() { this.scene.remove(this.root); }
}

export class Pressure {
  constructor(sim, scene) {
    this.sim = sim;
    this.scene = scene;
    this.jellies = [];          // { owner, x, z, r, t, life, mesh }
    this.sent = { you: 0, ai: 0 };
  }

  parasites(owner) {
    return this.sim.gomies.filter(g => !g.dead && g.parasite && g.owner === owner);
  }

  // ---- envoi de bruit chez la victime ----
  send(victim, kind, from) {
    const P = CFG.pressure;
    const anchor = this.sim.biggest(victim);
    const ax = anchor ? anchor.body.pos.x : 0, az = anchor ? anchor.body.pos.z : 0;
    if (kind === 'jelly') {
      if (!anchor) return false;
      this.jellyAt(victim, ax, az, P.jellyRadius, P.jellyLife);
    } else {
      if (this.parasites(victim).length >= P.parasiteMax) {
        // trop de parasites : le bruit se transforme en gelée
        if (!anchor) return false;
        this.jellyAt(victim, ax, az, P.jellyRadius * 0.8, P.jellyLife * 0.6);
        kind = 'jelly';
      } else {
        const a = Math.random() * Math.PI * 2;
        const R = CFG.arena.radius * CFG.arena.bowlFlatFrac;
        let x = ax + Math.cos(a) * 2.4, z = az + Math.sin(a) * 2.4;
        const d = Math.hypot(x, z);
        if (d > R) { x = x / d * R; z = z / d * R; }
        this.sim.spawnParasite(victim, { x, y: 7, z });
      }
    }
    this.sent[from || other(victim)]++;
    this.sim.bus.onNoise?.(victim, kind, { x: ax, y: 1.5, z: az });
    return true;
  }

  jellyAt(owner, x, z, r, life) {
    if (this.jellies.length >= CFG.pressure.jellyMax) this._dropJelly(0);
    const mesh = new THREE.Mesh(JELLY_GEO, JELLY_MAT[owner]);
    mesh.rotation.x = -Math.PI / 2;
    mesh.position.set(x, 0.07, z);
    mesh.renderOrder = 7;
    mesh.raycast = () => {};
    this.scene.add(mesh);
    this.jellies.push({ owner, x, z, r, t: 0, life, mesh });
    this.sim.bus.fx.goo.burst({ x, y: 0.6, z }, CFG.pressure.jellyColor, { n: 12, power: 4, up: 4, size: 0.16 });
    this.sim.bus.sfx.splat(0.8);
  }

  _dropJelly(i) {
    this.scene.remove(this.jellies[i].mesh);
    this.jellies.splice(i, 1);
  }

  // un Gomie est-il englué ? (seule la victime de la flaque est gênée)
  inJelly(g) {
    for (const j of this.jellies) {
      if (j.owner !== g.owner) continue;
      const dx = g.body.pos.x - j.x, dz = g.body.pos.z - j.z;
      if (dx * dx + dz * dz < j.r * j.r) return true;
    }
    return false;
  }

  // une fusion de la victime fait éclater ses parasites proches
  onMerge(owner, pos) {
    const R2 = CFG.pressure.popRadius * CFG.pressure.popRadius;
    for (const p of this.parasites(owner)) {
      const dx = p.body.pos.x - pos.x, dz = p.body.pos.z - pos.z;
      if (dx * dx + dz * dz < R2) this.pop(p);
    }
  }

  pop(p, quiet = false) {
    if (!p || p.dead) return;
    const pos = { x: p.body.pos.x, y: p.body.pos.y, z: p.body.pos.z };
    if (!quiet) {
      this.sim.bus.fx.goo.burst(pos, CFG.pressure.parasiteColor, { n: 10, power: 5, up: 5, size: 0.1, life: 0.5 });
      this.sim.bus.sfx.plip(0);
    }
    this.sim._remove(p);
  }

  tick(dt) {
    for (let i = this.jellies.length - 1; i >= 0; i--) {
      const j = this.jellies[i];
      j.t += dt;
      // apparition gooey puis rétrécit sur la dernière seconde
      const grow = Math.min(1, j.t / 0.25);
      const fade = clamp(j.life - j.t, 0, 1);
      const s = j.r * grow * (0.4 + 0.6 * fade) * (1 + Math.sin(j.t * 5) * 0.03);
      j.mesh.scale.setScalar(Math.max(0.01, s));
      if (j.t >= j.life) this._dropJelly(i);
    }
    for (const p of this.parasites('you').concat(this.parasites('ai'))) {
      p.lifeT -= dt;
      if (p.lifeT <= 0) this.pop(p);
    }
  }

  reset() {
    while (this.jellies.length) this._dropJelly(0);
    this.sent.you = 0; this.sent.ai = 0;
  }
}
