// ============================================================
// GOMIES — fall.js : FallDriver (un par joueur).
// v0.4 : DÉPART SUR LE PLATEAU au-dessus du tube. Chaque Gomie
// apparaît sur son emplacement (un par joueur, tous visibles au
// compte à rebours), puis saute dans l'ouverture centrale (GO, saut
// auto après CFG.tube.readyHold, ou tap du joueur). PRÉCISION
// D'ATTERRISSAGE : tomber PILE sur son jumeau (même joueur, même
// palier) le fusionne automatiquement — relie la chute à l'arène.
// Palier DROP_TIER, pilotage horizontal,
// ORIENTATION DEBOUT : aucune rotation gratuite, le Gomie ne tourne
// sur lui-même QUE sur un choc (couple de contact + redressement
// amorti, vitesse angulaire plafonnée) — physique réaliste type
// personnage GTA6. Dégâts d'obstacles + knockback
// (∝ vitesse d'impact réelle), atterrissage (gros squash +
// poussière), handoff body+view vers arenaSim, compteur de
// lâchers (fallsPerPlayer).
// RÈGLE : un Gomie n'est JAMAIS éliminé pendant la chute.
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS, TIERS, DROP_TIER, FINAL_TIER } from './config.js';
import { clamp, damp, angleDelta } from './utils.js';
import { Gomie } from './gomie.js';

const DROP_R = TIERS[DROP_TIER].r * CFG.gomie.hitR;
const _q = new THREE.Quaternion();
const _up = new THREE.Vector3();
const _fw = new THREE.Vector3();

// ---- plateau de départ (voir tube.js _buildDeck) ----
export const DECK_Y = () => CFG.tube.top + CFG.tube.deckRise;
// tous les drivers créés : l'ordre de création = numéro d'emplacement
const ALL = [];
// emplacement i sur N : le joueur 0 côté caméra (+Z), les autres répartis
// emplacements de tous les joueurs (décor du plateau, tube.js)
export function deckSlotsInfo() {
  return ALL.map((d, i) => ({ owner: d.owner, ...deckSlot(i, ALL.length) }));
}
export function deckSlot(i, n) {
  const a = Math.PI / 2 + (i / Math.max(1, n)) * Math.PI * 2;
  return { x: Math.cos(a) * CFG.tube.deckSlotR, z: Math.sin(a) * CFG.tube.deckSlotR, a };
}

export class FallDriver {
  constructor(phys, scene, owner, deps) {
    this.phys = phys;
    this.scene = scene;
    this.owner = owner;
    // deps = { arena, sfx, fx, marker, bus:{onEvent} }
    this.arena = deps.arena;
    this.sfx = deps.sfx;
    this.fx = deps.fx;
    this.marker = deps.marker || null;
    this.bus = deps.bus;

    this.state = 'idle';     // idle | ready | falling | cooldown | exhausted
    this.slot = ALL.length;  // emplacement sur le plateau de départ
    ALL.push(this);
    this.readyT = 0;         // temps restant sur le plateau (Infinity = attend le GO)
    this.hopT = 0;           // saut plateau -> ouverture en cours
    this._fuseTarget = null; // jumeau touché par le dessus
    this.timer = 0;
    this.body = null;
    this.view = null;
    this.hp = CFG.fall.hp;
    this.hits = 0;
    this.shieldT = 0;
    this.turboT = 0;
    this.diveT = 0;
    this.diveCd = 0;
    this.iframesT = 0;
    this.dropsLeft = CFG.match.fallsPerPlayer;
    this.dropsMax = CFG.match.fallsPerPlayer;
    this._landQueued = false;
    this._landOn = null;     // Gomie d'arène percuté à l'atterrissage (chute pile)
    this._critical = false;
    this._trailT = 0;
    this._lastCapAnn = 0;
    this._spinT = 0;
    // cap (lacet) : piloté par le joueur (js/controls.js) ; l'IA regarde
    // là où elle va. Hors choc, le corps s'aligne sur ce cap.
    this.heading = 0;
    this.autoHeading = owner !== 'you';
    this._hitT = 0;          // > 0 : rotation libre après un contact
    this.grabLock = 0;       // > 0 : pas de fusion en vol (prise en cours)
  }

  // 'ready' compte comme en chute pour la caméra / le HUD : le Gomie
  // est déjà « en jeu » sur le plateau.
  get falling() { return this.state === 'falling' || this.state === 'ready'; }
  get onDeck() { return this.state === 'ready'; }

  // ---------- spawn ----------
  // Compte à rebours : place le Gomie sur le plateau, il attend le GO.
  stage() {
    if (this.state !== 'idle' || this.dropsLeft <= 0) return;
    this.spawnDrop(true);
  }

  trySpawn() {
    // GO (ou relance) : un Gomie qui attend sur le plateau saute
    if (this.state === 'ready') { this.release(); return; }
    if (this.state === 'falling' || this.state === 'cooldown') return;
    if (this.dropsLeft <= 0) { this.state = 'exhausted'; return; }
    const counts = this.arena.counts(this.owner);
    if (counts.total >= CFG.arena.capPerPlayer) {
      this.state = 'cooldown';
      this.timer = 0.9;
      const now = this.arena.time;
      if (now - this._lastCapAnn > 4) {
        this._lastCapAnn = now;
        this.bus.onEvent('cap', { owner: this.owner });
      }
      return;
    }
    this.spawnDrop();
  }

  // Apparition sur SON emplacement du plateau, debout, immobile.
  // hold = true : attend le GO (compte à rebours), sinon saute seul
  // après CFG.tube.readyHold (ou au premier tap du joueur).
  spawnDrop(hold = false) {
    const r = DROP_R;
    const s = deckSlot(this.slot, ALL.length);
    this._slotPos = { x: s.x, y: DECK_Y() + r + 0.02, z: s.z };
    const body = this.phys.gomieBody({
      x: s.x, y: this._slotPos.y, z: s.z,
      r, mass: 4, damping: 0, angDamping: CFG.fall.angularDamping,
    });
    body.setVel(0, 0, 0);
    body.tag = { type: 'fall', owner: this.owner, driver: this };
    body.onHit = (other, impact, normal) => this._onCollide(other, impact, normal);
    this.body = body;

    this.view = new Gomie(this.scene, this.owner, DROP_TIER);
    this.view.stretch(0.5);
    this.view.root.position.set(body.pos.x, body.pos.y, body.pos.z);
    // petit « pop » d'apparition sur le plateau
    this.fx.goo.burst(this._slotPos, this.view.candy, { n: 8, power: 3, up: 3.5, size: 0.1, life: 0.5 });
    this.fx.rings.pulse({ x: s.x, y: DECK_Y() + 0.05, z: s.z }, this.owner === 'you' ? COLORS.you : COLORS.ai, 1.8, 0.45);

    this.dropsLeft = Math.max(0, this.dropsLeft - 1);
    this.state = 'ready';
    this.readyT = hold ? Infinity : CFG.tube.readyHold;
    this.hopT = 0;
    this._fuseTarget = null;
    this.hp = CFG.fall.hp;
    this.hits = 0;
    this.shieldT = 0;
    this.turboT = 0;
    this.diveT = 0;
    this.diveCd = 0;
    this.iframesT = 0.2;
    this._landQueued = false;
    this._landOn = null;     // Gomie d'arène percuté à l'atterrissage (chute pile)
    this._critical = false;
    this._stuckY0 = undefined;
    this._stuckTime = 0;
    this._stuckN = 0;
    this._plat = null;
    this.jumpCd = 0;
    this._fused = false;
    this._walkDir = { x: 1, z: 0 };
    this.bus.onEvent('spawn', { owner: this.owner, dropsLeft: this.dropsLeft });
  }

  // Saut du plateau vers l'ouverture centrale (trajectoire calculée pour
  // arriver au centre en CFG.tube.hopTime). La chute commence ensuite.
  release() {
    if (this.state !== 'ready' || !this.body) return false;
    const T = CFG.tube.hopTime;
    const p = this._slotPos;
    // vise SON côté de l'ouverture : deux Gomies qui sautent ensemble ne
    // se percutent pas (sinon fusion en vol dès le GO)
    const ds = Math.hypot(p.x, p.z) || 1;
    const k = 1 - (CFG.tube.deckHoleR * 0.5) / ds;
    this.body.setPos(p.x, p.y, p.z);
    this.body.setVel(-p.x * k / T, CFG.tube.hopVy, -p.z * k / T);
    this._airT = 0;
    this.state = 'falling';
    this.hopT = T;
    this.iframesT = 0.4;
    this.view && this.view.squashKick(0.6);
    this.view && this.view.stretch(0.45);
    this.sfx.boing(0.55);
    this.bus.onEvent('jump', { owner: this.owner, fromDeck: true });
    return true;
  }

  // Sur le plateau : tenu sur son emplacement (aucun collider, la
  // physique ne le fait pas glisser), animation d'attente.
  _holdOnDeck(dt) {
    const b = this.body, p = this._slotPos;
    b.setPos(p.x, p.y, p.z);
    b.setVel(0, 0, 0);
    b.setAngvel(0, 0, 0);
    b.setQuat({ x: 0, y: 0, z: 0, w: 1 });
    // trépigne d'impatience : petits sauts sur place
    const t = (this.view ? this.view._t : 0) + this.slot * 0.37;
    const bob = Math.max(0, Math.sin(t * 7)) * 0.16;
    this.view.root.position.set(p.x, p.y + bob, p.z);
    if (bob === 0 && Math.random() < dt * 2.5) this.view.squashKick(0.12);
    this.view.tick(dt, { mode: 'arena', vx: 0, vz: 0, vy: 0, grounded: true,
      quat: { x: 0, y: 0, z: 0, w: 1 } });
    if (this.readyT !== Infinity) {
      this.readyT -= dt;
      if (this.readyT <= 0) this.release();
    }
  }

  // Le Gomie qui tombe touche-t-il PILE (par le dessus) un de ses Gomies ?
  // Règle de l'arène v0.4 (arenaSim.canFeed / CFG.landing) : n'importe quel
  // palier si CFG.landing.anyTier, sinon son jumeau seulement → +1 palier.
  _canLandFuse(g) {
    if (!g || g.dead || !g.body || !this.body) return false;
    if (g.owner !== this.owner || !this.arena.canFeed(g)) return false;
    const a = this.body.pos, b = g.body.pos;
    const sum = DROP_R + (g.body.r || DROP_R);
    const dh = Math.hypot(a.x - b.x, a.z - b.z);
    return a.y - b.y > sum * 0.25 && dh < sum + CFG.landing.tolerance;
  }

  // jumeau visé par la trajectoire actuelle (marqueur doré)
  _fuseCandidateAt(x, z) {
    const g = this.arena.targetAt(this.owner, x, z, DROP_R);
    return g && this.arena.canFeed(g) ? g : null;
  }

  // Couple de contact PHYSIQUE : le frottement au point de contact fait
  // rouler le Gomie autour de n × v_tangentielle (pas de sens aléatoire).
  // C'est la SEULE source de rotation libre : pendant hitStun, le cap
  // n'est plus imposé, puis il se redresse et reprend son cap.
  _flip(normal, strength) {
    if (!this.body) return;
    const s = strength * CFG.fall.hitSpin;
    const v = this.body.vel;
    let nx = normal.x, ny = normal.y || 0, nz = normal.z;
    // normale orientée obstacle → Gomie (il allait VERS l'obstacle)
    if (v.x * nx + v.y * ny + v.z * nz > 0) { nx = -nx; ny = -ny; nz = -nz; }
    const vn = v.x * nx + v.y * ny + v.z * nz;
    const tx = v.x - vn * nx, ty = v.y - vn * ny, tz = v.z - vn * nz;
    let ax = ny * tz - nz * ty, ay = nz * tx - nx * tz, az = nx * ty - ny * tx;
    let l = Math.hypot(ax, ay, az);
    let k = 1;
    if (l < 0.5) {
      // choc frontal : petite bascule autour de la tangente horizontale
      ax = -nz; ay = 0; az = nx; l = Math.hypot(ax, az) || 1; k = 0.45;
    }
    k *= 0.85 + Math.random() * 0.25;
    this.body.addAngvel(ax / l * s * k, ay / l * s * k * 0.5, az / l * s * k);
    this._hitT = CFG.fall.hitStun;
    this._sinceContact = 0;
  }

  // Redressement amorti + cap + plafond de vitesse angulaire. Le Gomie
  // reste debout et tourné vers son cap ; seuls les chocs (_flip) le
  // font tourner librement, le temps de hitStun.
  _standUp(dt) {
    const b = this.body;
    if (!b) return;
    const q = b.quat;
    _q.set(q.x, q.y, q.z, q.w);
    _up.set(0, 1, 0).applyQuaternion(_q);
    const aw = b.angvel;
    const free = this._hitT > 0;
    const k = clamp(6 * dt, 0, 1);
    let wx = aw.x, wy = aw.y, wz = aw.z;
    if (_up.y < 0.995) {
      const angle = Math.acos(clamp(_up.y, -1, 1));
      let ax = -_up.z, az = _up.x;
      const al = Math.hypot(ax, az) || 1;
      ax /= al; az /= al;
      // pendant la culbute, redressement plus doux (la rotation se voit)
      const gain = CFG.fall.upright * angle * (free ? 0.3 : 1);
      const kk = free ? k * 0.35 : k;
      wx += (ax * gain * 2.2 - wx) * kk;
      wz += (az * gain * 2.2 - wz) * kk;
    }
    if (!free) {
      // lacet : s'aligne sur le cap (face = +Z local ; cap 0 = face à -Z)
      _fw.set(0, 0, 1).applyQuaternion(_q);
      if (Math.hypot(_fw.x, _fw.z) > 0.3) {
        const err = angleDelta(Math.atan2(_fw.x, _fw.z), this.heading + Math.PI);
        const want = clamp(err * CFG.fall.yawGain, -CFG.fall.yawMax, CFG.fall.yawMax);
        wy += (want - wy) * clamp(12 * dt, 0, 1);
      } else wy *= 1 - k;
    }
    // plafond : jamais de toupie
    const w = Math.hypot(wx, wy, wz);
    const maxS = CFG.fall.maxSpin;
    const f = w > maxS ? maxS / w : 1;
    b.setAngvel(wx * f, wy * f, wz * f);
  }

  // ---------- collisions (pendant le step : flags + vélocité) ----------
  _onCollide(tag, impact, normal) {
    if (this.state !== 'falling' || !this.body) return;
    if (!tag) return;
    this._sinceContact = 0;
    const sq = clamp(impact * CFG.fall.impactSquash, 0.18, 1.7);
    const f = clamp(impact / 14, 0.45, 1.5);

    if (tag.type === 'floor') {
      this._landQueued = true;
      return;
    }
    if (tag.type === 'gomie') {
      // PRÉCISION : PILE sur son jumeau = fusion automatique (cœur du jeu)
      if (this._canLandFuse(tag.g)) {
        this._fuseTarget = tag.g;
        this._landQueued = true;
        return;
      }
      this.view && this.view.squashKick(sq * 0.6);
      this._flip(normal, f * 0.5);
      if (this.body.pos.y < DROP_R + 3.4) {
        this._landQueued = true;
        if (tag.g && !this._landOn) this._landOn = tag.g;
      }
      else this.sfx.boing(0.55);
      return;
    }
    if (tag.type === 'fall') {
      // PERFECT EN CHUTE : les deux Gomies qui tombent se percutent ->
      // ils FUSIONNENT immédiatement (plus de simple rebond).
      this.sfx.boing(0.9);
      this.view && this.view.squashKick(0.45);
      this._flip(normal, f * 0.6);
      if (CFG.merge.fuseInAir) this._fuseWith(this.other, this.body.pos);
      return;
    }
    if (tag.type === 'obstacle' &&
        (tag.kind === 'walk' || tag.kind === 'platform' || tag.kind === 'spawnpad')) {
      // surface PRATICABLE : aucun dégât, il se pose dessus et se relève.
      // La marche reprend dans postStep (voir _updateWalk).
      this.view && this.view.squashKick(sq * 0.5);
      this.sfx.boing(0.18);
      if (normal.y > 0.25 && this.body.vel.y < 2) {
        this._plat = { x: tag.x, z: tag.z, y: tag.y + 0.3, hx: tag.hx, hz: tag.hz };
      }
      return;
    }
    if (tag.type === 'obstacle') {
      // AU MOINDRE CHOC ça culbute
      this._flip(normal, f);
      this.view && this.view.squashKick(sq);
      this.view && this.view.wobble(0.35 + f * 0.3);
      if (tag.kind === 'bumper') {
        this.sfx.boing(1.25);
        return;
      }
      if (this.shieldT > 0) {
        this.sfx.boing(0.8);
        return;
      }
      if (this.iframesT > 0) return;

      this.iframesT = CFG.fall.iframes;
      this.hits++;
      // RÈGLE : jamais d'élimination en chute — dégâts ∝ impact réel
      this.hp = Math.max(0, this.hp - CFG.fall.obstacleDmg * f);

      // knockback : normale de contact (repli radial si dégénérée)
      const p = this.body.pos;
      let nx = normal.x, nz = normal.z;
      let l = Math.hypot(nx, nz);
      if (l < 0.05) {
        const q = tag.pos || { x: 0, z: 0 };
        nx = p.x - q.x; nz = p.z - q.z;
        l = Math.hypot(nx, nz);
        if (l < 0.01) {
          const rl = Math.hypot(p.x, p.z) || 1;
          nx = p.x / rl; nz = p.z / rl; l = 1;
        }
      }
      nx /= l; nz /= l;
      const v = this.body.vel;
      this.body.setVel(
        v.x + nx * CFG.fall.knockOut * f,
        CFG.fall.knockUp * (0.65 + f * 0.45),
        v.z + nz * CFG.fall.knockOut * f
      );

      this.sfx.splat(0.5 + f * 0.4);
      this.sfx.boing(0.35 + f * 0.3);
      this.bus.onEvent('hit', { owner: this.owner, hp: this.hp });
      if (this.hp <= 0 && !this._critical) {
        this._critical = true;
        this.bus.onEvent('critical', { owner: this.owner });
      }
    }
  }

  // ---------- commandes ----------
  dive() {
    if (this.state !== 'falling' || this.diveCd > 0) return;
    this.diveT = CFG.fall.diveDuration;
    this.diveCd = CFG.fall.diveCooldown;
    if (this.body) {
      const v = this.body.vel;
      this.body.setVel(v.x, -CFG.fall.diveSpeed * 0.85, v.z);
      // pas de rotation physique : la pose « plongeon » est jouée par
      // l'animation (bras collés, corps penché) — cf. gomie.js
    }
    this.view && this.view.stretch(0.5);
    this.sfx.boing(0.4);
  }

  // Fusion EN CHUTE : les deux Gomies qui se percutent deviennent un seul
  // Gomie au palier +1. Il appartient à celui qui a initié le contact ;
  // l'autre joueur perd son lâcher. À trancher avec le game owner si la
  // règle doit être inversée (voir la PR).
  _fuseWith(other, pos) {
    if (!other || this._fused || other._fused) return;
    if (this.grabLock > 0 || other.grabLock > 0) return;   // prise en cours
    if (this.state !== 'falling' || other.state !== 'falling') return;
    // pas pendant le saut du plateau : il faut s'être déjà croisé en chute
    if (this.hopT > 0 || other.hopT > 0 || this._airT < 1 || other._airT < 1) return;
    this._fused = true;
    other._fused = true;
    const at = { x: pos.x, y: 6, z: pos.z };
    this.fx.goo.burst(at, this.view ? this.view.candy : COLORS.gold, { n: 18, power: 8, up: 7, size: 0.14 });
    this.fx.rings.pulse(at, COLORS.gold, 4.2, 0.6);
    this.fx.shake.add(0.35);
    this.sfx.plip(DROP_TIER + 1);
    this.arena.spawn(this.owner, DROP_TIER + 1, at, CFG.merge.popVy, this.view ? this.view.candy : undefined);
    this.bus.onEvent('fuse', { owner: this.owner, other: other.owner });
    other._endFall();
    this._endFall();
  }

  // sortie de chute sans atterrissage (fusion en vol)
  _endFall() {
    const b = this.body;
    if (b) {
      b.onHit = null;
      b.tag = null;
      b.remove();
    }
    if (this.view) {
      this.view.dispose();
      this.view = null;
    }
    this.body = null;
    this.state = 'cooldown';
    this.timer = CFG.fall.startDelay;
    if (this.owner === 'you') {
      this.sfx.setWind(0);
      if (this.marker) this.marker.hide();
    }
  }

  // Saut : déclenché par le joueur (tap) ou automatiquement en fin de
  // plateforme. Une charge courte augmente légèrement l'impulsion.
  jump(charge = 0, auto = false) {
    // sur le plateau : le tap fait sauter tout de suite (hors compte à rebours)
    if (this.state === 'ready') return this.readyT !== Infinity && this.release();
    if (this.state !== 'falling' || !this.body || this.jumpCd > 0) return false;
    this.jumpCd = CFG.fall.jumpCooldown;
    const b = this.body;
    const vy = CFG.fall.jumpVy * (0.88 + 0.28 * clamp(charge, 0, 1));
    b.setVel(b.vel.x, vy, b.vel.z);
    this._plat = null;
    this.view && this.view.squashKick(auto ? 0.35 : 0.55);
    this.sfx.boing(auto ? 0.32 : 0.5);
    if (!auto) this.bus.onEvent('jump', { owner: this.owner });
    return true;
  }

  // Marche automatique sur une plateforme : il avance seul dans la
  // direction du joueur (ou la dernière), et saute TOUT SEUL quand la
  // plateforme se termine. Louper la plateforme ne punit pas : il
  // retombe simplement dans le vide.
  _updateWalk(dt, input) {
    const P = this._plat;
    if (!P) return false;
    const b = this.body;
    if (b.pos.y < P.y - 1.0) { this._plat = null; return false; }
    const ix = clamp(input ? input.x : 0, -1, 1);
    const iz = clamp(input ? input.z : 0, -1, 1);
    const m = Math.hypot(ix, iz);
    if (m > 0.25) { this._walkDir.x = ix / m; this._walkDir.z = iz / m; }
    const sp = CFG.fall.walkSpeed;
    b.setVel(this._walkDir.x * sp, Math.min(b.vel.y, 0), this._walkDir.z * sp);
    const dx = (b.pos.x - P.x) / P.hx;
    const dz = (b.pos.z - P.z) / P.hz;
    if (Math.hypot(dx, dz) > 0.78) this.jump(0, true);   // plateau rond
    return true;
  }

  castShield() {
    if (this.state !== 'falling' || this.shieldT > 0) return false;
    this.shieldT = CFG.spells.shieldDuration;
    return true;
  }

  castTurbo() {
    if (this.state !== 'falling' || this.turboT > 0) return false;
    this.turboT = CFG.spells.turboDuration;
    return true;
  }

  // ---------- update ----------
  preStep(dt, input) {
    this.iframesT = Math.max(0, this.iframesT - dt);
    this.shieldT = Math.max(0, this.shieldT - dt);
    this.turboT = Math.max(0, this.turboT - dt);
    this.diveT = Math.max(0, this.diveT - dt);
    this.diveCd = Math.max(0, this.diveCd - dt);
    this.jumpCd = Math.max(0, this.jumpCd - dt);
    this.hopT = Math.max(0, this.hopT - dt);
    if (this.state === 'falling') this._airT = (this._airT || 0) + dt;
    this._hitT = Math.max(0, this._hitT - dt);
    // posé sur une plateforme = en contact (les événements Rapier ne
    // signalent que le DÉBUT d'un contact)
    this._sinceContact = this._plat ? 0 : (this._sinceContact || 0) + dt;

    if (this.state !== 'falling' || !this.body) {
      if (this.owner === 'you') this.sfx.setWind(0);
      return;
    }
    const b = this.body;
    const ix = clamp(input ? input.x : 0, -1, 1);
    const iz = clamp(input ? input.z : 0, -1, 1);
    if (this.autoHeading) {
      // l'IA regarde là où elle va
      const hs = Math.hypot(b.vel.x, b.vel.z);
      if (hs > 2) this.heading = Math.atan2(-b.vel.x, -b.vel.z);
    }
    // pendant le saut du plateau : trajectoire balistique, pas de pilotage
    if (this.hopT > 0) {
      // rien : la vitesse du saut est conservée
    } else if (!this._updateWalk(dt, input)) {
      const vx = damp(b.vel.x, ix * CFG.fall.steerSpeed, CFG.fall.steerLerp, dt);
      const vz = damp(b.vel.z, iz * CFG.fall.steerSpeed, CFG.fall.steerLerp, dt);
      b.setVel(vx, b.vel.y, vz);
    }

    // vent : gain ∝ vitesse (joueur seulement)
    if (this.owner === 'you') {
      this.sfx.setWind(clamp(Math.abs(b.vel.y) / CFG.fall.diveSpeed, 0, 1) * 0.95 + 0.05);
    }

    // trail turbo/plongeon
    if (this.turboT > 0 || this.diveT > 0) {
      this._trailT -= dt;
      if (this._trailT <= 0) {
        this._trailT = 0.05;
        const col = this.view ? this.view.candy : COLORS.you;
        this.fx.goo.burst(
          { x: b.pos.x, y: b.pos.y + 0.5, z: b.pos.z },
          this.turboT > 0 ? 0xFFC93C : col,
          { n: 2, power: 1.2, up: 1, size: 0.09, life: 0.4, grav: 4 }
        );
      }
    }
  }

  postStep(dt) {
    if (this.state === 'ready' && this.body) {
      this._holdOnDeck(dt);
      return;
    }
    if (this.state === 'falling' && this.body) {
      const b = this.body;
      const p = b.pos;
      const v = b.vel;

      // clamp vitesse verticale
      const cap = this.diveT > 0 ? CFG.fall.diveSpeed
        : this.turboT > 0 ? CFG.fall.turboSpeed : CFG.fall.maxSpeed;
      if (v.y < -cap) v.y = -cap;

      // clamp radial : tube au-dessus de la sortie, arène en dessous
      // (mur mathématique avec rebond crédible)
      const r = DROP_R;
      const deckTop = DECK_Y();
      const d = Math.hypot(p.x, p.z);
      // au niveau du plateau : hors de l'ouverture, il marche dessus
      // (saut en cours) ; dans l'ouverture, il ne peut plus en ressortir.
      const holeIn = CFG.tube.deckHoleR - r - 0.15;
      if (d > holeIn && p.y < deckTop + r && p.y > deckTop - 1.2) {
        if (this.hopT > 0 && d > CFG.tube.deckHoleR) {
          p.y = deckTop + r;
          if (v.y < 0) v.y = 0;
        }
      }
      const maxD = p.y > deckTop - 1.2 && d < CFG.tube.deckHoleR && this.hopT <= 0
        ? holeIn
        : p.y > CFG.tube.exit
          ? (p.y > deckTop - 1.2 ? CFG.tube.deckR : CFG.tube.radius - r - CFG.fall.minGapWall)
          : CFG.arena.radius - r - 0.15;
      if (d > maxD) {
        const nx = p.x / d, nz = p.z / d;
        p.x = nx * maxD;
        p.z = nz * maxD;
        const vr = v.x * nx + v.z * nz;
        if (vr > 0) {
          v.x -= vr * nx * 1.55;
          v.z -= vr * nz * 1.55;
          if (vr > 3.5) {
            this.view.squashKick(Math.min(0.9, vr * 0.06));
            this.view.wobble(0.35);
            this.sfx.boing(Math.min(0.8, vr * 0.05));
            this._flip({ x: -nx, y: 0, z: -nz }, Math.min(1.2, vr * 0.08));
          }
        }
      }

      // garde-fou altitude (jamais au-dessus du plateau + saut)
      if (p.y > deckTop + 3) {
        p.y = deckTop + 3;
        if (v.y > 0) v.y = 0;
      }

      // anti-coincement : stagnation d'ALTITUDE
      if (this._stuckY0 === undefined || p.y < this._stuckY0 - 2.5) {
        this._stuckY0 = p.y;
        this._stuckTime = 0;
        this._stuckN = 0;
      } else {
        this._stuckTime += dt;
        if (this._stuckTime > 1.5) {
          this._stuckTime = 0;
          this._stuckN = (this._stuckN || 0) + 1;
          if (this._stuckN >= 2) {
            // éjection franche : 5 u sous le dernier point de progrès
            this._stuckN = 0;
            p.y = Math.max(CFG.tube.obstacleMinY - 2, this._stuckY0 - 5);
            v.x = 0; v.z = 0;
            v.y = -CFG.fall.maxSpeed;
            this.bus.onEvent('hit', { owner: this.owner, hp: this.hp });
          } else {
            const rl = Math.hypot(p.x, p.z);
            if (rl > 0.4) { v.x = (p.x / rl) * 8; v.z = (p.z / rl) * 8; }
            else {
              const aa = Math.random() * Math.PI * 2;
              v.x = Math.cos(aa) * 8; v.z = Math.sin(aa) * 8;
            }
            if (v.y > -7) v.y = -7;
          }
        }
      }

      // ---- orientation : debout, rotation SEULEMENT sur un choc ----
      this._standUp(dt);

      // applique les ajustements (une passe pour pos + vel)
      b.setPos(p.x, p.y, p.z);
      b.setVel(v.x, v.y, v.z);

      // atterrissage
      if (this._landQueued) { this._land(); return; }

      // synchro visuelle (position + QUATERNION physique)
      this.view.root.position.set(b.pos.x, b.pos.y, b.pos.z);
      this.view.setShield(this.shieldT > 0);
      this.view.tick(dt, {
        mode: 'fall',
        vx: v.x, vz: v.z, vy: v.y,
        speed01: clamp(Math.abs(v.y) / CFG.fall.diveSpeed, 0, 1),
        quat: b.quat,
        dive: this.diveT > 0,
        walking: !!this._plat,
        hit: this._hitT > 0,
      });

      // marqueur d'atterrissage (joueur)
      if (this.marker && this.owner === 'you') {
        const vy = v.y, y = b.pos.y, rT = r;
        const disc = vy * vy + 2 * 30 * Math.max(0, y - rT);
        const t = disc > 0 ? (vy + Math.sqrt(disc)) / 30 : 0;
        let mx = b.pos.x + v.x * t;
        let mz = b.pos.z + v.z * t;
        const md = Math.hypot(mx, mz), lim = CFG.arena.radius - rT;
        if (md > lim) { mx = mx / md * lim; mz = mz / md * lim; }
        // trajectoire PILE sur un jumeau : marqueur doré, plus grand
        const tgt = this._fuseCandidateAt(mx, mz);
        if (tgt) this.marker.set(mx, mz, rT * 3.6, COLORS.gold);
        else this.marker.set(mx, mz, rT * 2.6, COLORS.you);
        this._lockOn = !!tgt;
      }
      return;
    }

    // cooldown : respawn (jamais d'état "dead")
    if (this.state === 'cooldown') {
      this.timer -= dt;
      if (this.timer <= 0) {
        this.state = 'idle';
        this.trySpawn();
      }
    }
  }

  _land() {
    const b = this.body;
    const perfect = this.hits === 0;
    b.onHit = null;
    b.tag = null;

    const pos = { x: b.pos.x, y: b.pos.y, z: b.pos.z };
    const landVy = Math.abs(b.vel.y);

    // juice d'atterrissage : GROS squash ∝ vitesse, poussière, puis
    // il se relève (redressement géré par arenaSim)
    this.view.squashKick(Math.min(2.2, 0.9 + landVy * CFG.fall.landSquash * 6));
    this.view.wobble(0.8);
    // élan conservé : il trébuche DANS le sens de sa course (pas de
    // rotation aléatoire), puis arenaSim le redresse
    {
      const hv = b.vel, hs = Math.hypot(hv.x, hv.z);
      const t = Math.min(4, hs * 0.3) / (hs || 1);
      this.body.setAngvel(hv.z * t, 0, -hv.x * t);
    }
    this.fx.goo.burst(pos, 0xFFF0DC, { n: 10, power: 4.2, up: 2.2, size: 0.12, life: 0.55 });
    this.fx.goo.burst(pos, this.view.candy, { n: 6, power: 3.4, up: 2.6, size: 0.1, life: 0.5 });
    if (perfect) {
      this.sfx.ding();
      this.fx.rings.pulse(pos, COLORS.gold, 3.2, 0.7);
      this.fx.goo.burst(pos, COLORS.gold, { n: 12, power: 5, up: 5, size: 0.11 });
    } else {
      this.sfx.boing(0.8);
    }
    this.fx.shake.add(perfect ? 0.3 : 0.16);

    this.view.setShield(false);
    this.view.setHp(1);
    // ARÈNE v0.4 : chute PILE sur un de ses Gomies = +1 palier, fusion
    // immédiate sans swipe (arenaSim.landDrop gère aussi série et pression)
    // un contact latéral avec un de SES Gomies ne compte pas comme « pile » :
    // seuls le contact par le dessus (_fuseTarget) ou l'aplomb (arenaSim) comptent
    const side = this._landOn;
    const sideHit = side && (side.owner !== this.owner || side.parasite) ? side : null;
    const landing = this.arena.landDrop(b, this.view, this.owner, this._fuseTarget || sideHit);
    this._fuseTarget = null;
    this._landOn = null;
    const fused = landing.kind === 'hit';
    if (fused) {
      this.sfx.ding();
      this.fx.rings.pulse({ x: pos.x, y: 0.1, z: pos.z }, COLORS.gold, 5.5, 0.8);
      this.fx.goo.burst(pos, COLORS.gold, { n: 16, power: 7, up: 7, size: 0.13 });
      this.fx.shake.add(0.3);
    }

    if (perfect) this.arena.spawnTwin(this.owner, pos);

    this.bus.onEvent('landed', {
      owner: this.owner, perfect, pos, dropsLeft: this.dropsLeft,
      landing: landing.kind, tier: landing.tier, streak: landing.streak || 0, fused,
    });
    this.body = null;
    this.view = null;
    this.state = 'cooldown';
    // pénalité de récupération si l'intégrité a atteint zéro
    this.timer = this.hp <= 0 ? CFG.fall.deadDelay : CFG.fall.startDelay;
    if (this.owner === 'you') {
      this.sfx.setWind(0);
      if (this.marker) this.marker.hide();
    }
  }

  reset() {
    if (this.body) {
      this.body.remove();
      this.body = null;
    }
    if (this.view) { this.view.dispose(); this.view = null; }
    this.state = 'idle';
    this.timer = 0;
    this.readyT = 0;
    this.hopT = 0;
    this._fuseTarget = null;
    this.dropsLeft = CFG.match.fallsPerPlayer;
    this.dropsMax = CFG.match.fallsPerPlayer;
    if (this.owner === 'you') this.sfx.setWind(0);
  }
}
