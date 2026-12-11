// ============================================================
// GOMIES — ai.js : AIBrain. Difficulté modérée, symétrique.
// Pilotage du tube (gaps des arcs, écart des barres rotatives,
// fuite des bumpers/plateformes, bruit + proba d'erreur),
// visée de fusion en phase d'atterrissage, pulls d'arène,
// sorts selon la situation.
// v0.4 : vise PILE un de ses Gomies (cible mobile : anticipe le
// manège avec CFG.ai.landSkill, sinon visée décalée), ignore les
// parasites et les Gomies englués.
// ============================================================
import { CFG, TIERS } from './config.js';
import { Rng, clamp, angleDelta } from './utils.js';

export class AIBrain {
  constructor(driver, deps) {
    // deps = { arena, sfx, castSpell(i)->bool }
    this.driver = driver;
    this.arena = deps.arena;
    this.deps = deps;
    this.rng = new Rng((Math.random() * 1e9) | 0);
    this.tube = null;              // défini par setTube à chaque match
    this.steer = { x: 0, z: 0 };
    this._target = { x: 0, z: 0 };
    this._reactionT = 0;
    this._spellT = 1.5;
    this._dragT = 3.5;
    this._pull = null;             // { a, b, t }
    this._noiseSeed = this.rng.range(0, 100);
    this._aimBody = null;          // chute pour laquelle la visée a été tirée
    this._aimErr = { x: 0, z: 0 };
    this._t = 0;
  }

  setTube(tube) { this.tube = tube; }

  update(dt) {
    this._t += dt;

    if (this.driver.falling && this.driver.body) {
      this._reactionT -= dt;
      if (this._reactionT <= 0) {
        this._reactionT = CFG.ai.reaction;
        this._computeTarget();
      }
      // pilotage lissé vers la cible
      const b = this.driver.body.pos;
      const tx = this._target.x - b.x;
      const tz = this._target.z - b.z;
      const d = Math.hypot(tx, tz);
      const mag = d > 0.01 ? clamp(d / 1.6, 0.25, 1) : 0;
      this.steer.x = clamp(tx / (d || 1) * mag, -1, 1);
      this.steer.z = clamp(tz / (d || 1) * mag, -1, 1);
    } else {
      this.steer.x = 0; this.steer.z = 0;
    }

    // ---- arène : rapprocher deux Gomies de même palier ----
    this._dragT -= dt;
    if (this._dragT <= 0) {
      this._dragT = CFG.ai.dragEvery * (0.8 + this.rng.next() * 0.5);
      const pair = this._findPair();
      if (pair) this._pull = { a: pair[0], b: pair[1], t: 1.3 };
    }
    if (this._pull) {
      const { a, b } = this._pull;
      if (a.dead || b.dead) { this._pull = null; }
      else {
        this._pull.t -= dt;
        const dx = b.body.pos.x - a.body.pos.x;
        const dz = b.body.pos.z - a.body.pos.z;
        const d = Math.hypot(dx, dz) || 1;
        const av = a.body.vel, bv = b.body.vel;
        a.body.setVel(av.x + (dx / d) * 7 * dt, av.y, av.z + (dz / d) * 7 * dt);
        b.body.setVel(bv.x - (dx / d) * 7 * dt, bv.y, bv.z - (dz / d) * 7 * dt);
        if (this._pull.t <= 0 || d < a.r + b.r) this._pull = null;
      }
    }

    // ---- sorts ----
    this._spellT -= dt;
    if (this._spellT <= 0) {
      this._spellT = 0.7;
      this._considerSpells();
    }
  }

  // paire de Gomies IA de même palier la plus proche
  _findPair() {
    const list = this.arena.gomies.filter(g => !g.dead && !g.parasite && !g.jelly && g.owner === 'ai');
    let best = null, bd = Infinity;
    for (let i = 0; i < list.length; i++) {
      for (let j = i + 1; j < list.length; j++) {
        if (list[i].tier !== list[j].tier) continue;
        const dx = list[i].body.pos.x - list[j].body.pos.x;
        const dz = list[i].body.pos.z - list[j].body.pos.z;
        const d = dx * dx + dz * dz;
        if (d < bd) { bd = d; best = [list[i], list[j]]; }
      }
    }
    return best;
  }

  _computeTarget() {
    const b = this.driver.body.pos;
    const y = b.y;
    const vy = Math.abs(this.driver.body.vel.y);

    // ---- phase de visée : atterrir près d'un Gomie de même palier ----
    if (y < CFG.tube.exit + 25) {
      const target = this._fusionSpot(y, vy);
      this._target = { x: target.x, z: target.z };
      if (this.driver.hp > 70 && this.rng.next() < CFG.ai.skill * 0.35) {
        this.driver.dive();
      }
      return;
    }

    const obs = this.tube ? this.tube.nextObstacleBelow(y) : null;
    let angle, radius = 1.6;
    if (!obs) {
      angle = Math.atan2(b.z, b.x) + this.rng.range(-0.4, 0.4);
    } else {
      const tImpact = clamp((y - obs.y) / Math.max(vy, 8), 0.1, 4);
      switch (obs.kind) {
        case 'arc':
          angle = obs.gapAngle;
          radius = 1.5;
          break;
        case 'bar': {
          const barA = obs.angle();
          const safe1 = barA + Math.PI / 2;
          const safe2 = barA - Math.PI / 2;
          const cur = Math.atan2(b.z, b.x);
          angle = Math.abs(angleDelta(cur, safe1)) < Math.abs(angleDelta(cur, safe2)) ? safe1 : safe2;
          radius = 2.0;
          // mène légèrement la rotation
          angle += (obs.angVel || 0) * tImpact * 0.4;
          break;
        }
        case 'bumper':
        case 'platform': {
          // viser l'angle le plus loin des obstacles
          let bestA = 0, bestScore = -1;
          for (let k = 0; k < 8; k++) {
            const cand = (k / 8) * Math.PI * 2;
            let score = Infinity;
            for (const a of obs.angles) score = Math.min(score, Math.abs(angleDelta(cand, a)));
            if (score > bestScore) { bestScore = score; bestA = cand; }
          }
          angle = bestA;
          radius = 2.1;
          break;
        }
        default:
          angle = 0;
      }
    }

    // proba d'erreur + bruit dérivé
    if (this.rng.next() < CFG.ai.mistake) {
      angle += this.rng.sign() * this.rng.range(0.3, 0.85);
    }
    const nx = Math.sin(this._t * 0.7 + this._noiseSeed) * CFG.ai.drift;
    const nz = Math.cos(this._t * 0.9 + this._noiseSeed * 2) * CFG.ai.drift;

    this._target = {
      x: Math.cos(angle) * radius + nx,
      z: Math.sin(angle) * radius + nz,
    };
  }

  // CHUTE PILE (D) : viser son plus gros Gomie nourrissable (le plus
  // proche de GOMYSSAH, et la plus grosse cible), en anticipant le
  // manège. Une visée « ratée » est tirée UNE fois par chute.
  _fusionSpot(y = 0, vy = 0) {
    let best = null, score = -Infinity;
    for (const g of this.arena.gomies) {
      if (g.dead || g.owner !== 'ai' || !this.arena.canFeed(g)) continue;
      const d = Math.hypot(g.body.pos.x, g.body.pos.z);
      const s = g.tier * 3 - d * 0.15;
      if (s > score) { score = s; best = g; }
    }
    if (!best) return { x: 0, z: 0 };
    const body = this.driver.body;
    if (body !== this._aimBody) {
      this._aimBody = body;
      if (this.rng.next() < CFG.ai.landSkill) this._aimErr = { x: 0, z: 0, lead: 1 };
      else {
        const a = this.rng.range(0, Math.PI * 2);
        const e = this.rng.range(CFG.ai.landError[0], CFG.ai.landError[1]);
        this._aimErr = { x: Math.cos(a) * e, z: Math.sin(a) * e, lead: 0.3 };
      }
    }
    // anticipation : position de la cible au moment de l'impact
    const tImpact = clamp(y / Math.max(8, vy), 0, 3);
    const v = best.body.vel;
    return {
      x: best.body.pos.x + v.x * tImpact * this._aimErr.lead + this._aimErr.x,
      z: best.body.pos.z + v.z * tImpact * this._aimErr.lead + this._aimErr.z,
    };
  }

  _considerSpells() {
    const d = this.driver;
    const falling = d.falling;
    const counts = this.arena.counts('ai');

    if (falling && d.hp < 45) {
      this.deps.castSpell(0); // bouclier
      return;
    }
    if (falling && d.hp > 85 && d.body && d.body.pos.y > CFG.tube.exit + 55) {
      this.deps.castSpell(1); // turbo
      return;
    }
    if (!falling) {
      // aimant si >= 2 paires de même palier
      let pairs = 0;
      for (let t = 0; t < TIERS.length - 1; t++) pairs += Math.floor(counts.tiers[t] / 2);
      if (pairs >= 2) {
        if (this.deps.castSpell(2)) return;
      }
      // onde si tes évolutions menacent les siennes
      if (this._threatened() && this.deps.castSpell(3)) return;
    }
  }

  _threatened() {
    let aiEvo = null;
    for (const g of this.arena.gomies) {
      if (!g.dead && !g.parasite && g.owner === 'ai' && g.tier >= 2) { aiEvo = g; break; }
    }
    if (!aiEvo) return false;
    for (const g of this.arena.gomies) {
      if (g.dead || g.owner !== 'you' || g.tier < 2) continue;
      const dx = g.body.pos.x - aiEvo.body.pos.x;
      const dz = g.body.pos.z - aiEvo.body.pos.z;
      if (Math.hypot(dx, dz) < CFG.spells.ondeRadius + 1.5) return true;
    }
    return false;
  }

  reset() {
    this.steer.x = 0; this.steer.z = 0;
    this._pull = null;
    this._reactionT = 0;
    this._spellT = 1.5;
    this._dragT = 3.5;
  }
}
