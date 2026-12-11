// ============================================================
// GOMIES — grab.js : ATTRAPER l'adversaire pendant la chute.
//
// Quand les deux Gomies en chute se croisent (distance < CFG.grab.range),
// un simple bouton « ATTRAPER » (ou E) permet d'agripper l'autre pour le
// gêner : la victime perd le contrôle, suit son capteur (qui peut la
// traîner contre le corail) et chute moins vite. Prise de 5 s MAX ;
// le capteur peut lâcher (même bouton), la victime se débat (même
// bouton : chaque tap retire CFG.grab.struggle s). Pas de fusion en vol
// pendant la prise. L'IA attrape et se débat aussi.
// ============================================================
import { CFG, COLORS } from './config.js';
import { clamp } from './utils.js';

const other = (o) => (o === 'you' ? 'ai' : 'you');

export class GrabSystem {
  // drivers = { you: FallDriver, ai: FallDriver }
  // deps = { sfx, fx, announce(text, size, sub) }
  constructor(drivers, deps) {
    this.d = drivers;
    this.sfx = deps.sfx;
    this.fx = deps.fx;
    this.announce = deps.announce || (() => {});
    this.cur = null;         // { by, target, t, aiLen }
    this.cd = { you: 0, ai: 0 };
    this.count = 0;          // prises réalisées (auto-test)
    this._aiStruggleT = 0;
    this.btn = typeof document !== 'undefined' ? document.getElementById('grabBtn') : null;
    if (this.btn) {
      this.btn.addEventListener('pointerdown', (e) => {
        e.stopPropagation();
        e.preventDefault();
        this.press('you');
      });
      this.btn.addEventListener('click', (e) => e.preventDefault());
    }
    this._btnState = '';
  }

  reset() {
    if (this.cur) this.release('reset');
    this.cd.you = 0; this.cd.ai = 0;
    this.count = 0;
  }

  _ok(o) {
    const d = this.d[o];
    return d && d.falling && d.body && !d._fused;
  }

  distance() {
    if (!this._ok('you') || !this._ok('ai')) return Infinity;
    const a = this.d.you.body.pos, b = this.d.ai.body.pos;
    return Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z);
  }

  canGrab(owner) {
    return !this.cur && this.cd[owner] <= 0 && this.distance() < CFG.grab.range;
  }

  // 'grab' (je tiens) · 'held' (je suis tenu) · 'ready' · 'idle' · 'off'
  status(owner) {
    if (this.cur) return this.cur.by === owner ? 'grab' : 'held';
    if (!this._ok(owner)) return 'off';
    return this.canGrab(owner) ? 'ready' : 'idle';
  }

  press(owner) {
    const c = this.cur;
    if (c) {
      if (c.by === owner) this.release('drop');
      else if (c.target === owner) this._struggle();
      return;
    }
    if (this.canGrab(owner)) this._start(owner);
  }

  _start(owner) {
    const tgt = other(owner);
    this.cur = { by: owner, target: tgt, t: 0, aiLen: 2 + Math.random() * 3 };
    this.count++;
    const a = this.d[owner], b = this.d[tgt];
    a.grabLock = b.grabLock = CFG.grab.maxTime + CFG.grab.fuseImmunity;
    const p = b.body.pos;
    this.sfx.boing(0.7);
    this.fx.rings.pulse({ x: p.x, y: p.y, z: p.z }, owner === 'you' ? COLORS.you : COLORS.ai, 2.4, 0.4);
    b.view && b.view.squashKick(0.35);
    a.view && a.view.stretch(0.25);
    if (owner === 'you') this.announce('ATTRAPÉ !', 'mid', 'traîne-le dans le corail');
    else this.announce('L\'IA T\'ATTRAPE !', 'mid', 'tape ✊ pour te débattre');
  }

  _struggle() {
    const c = this.cur;
    if (!c) return;
    c.t += CFG.grab.struggle;
    const v = this.d[c.target].view;
    v && v.wobble(0.4);
    this.sfx.boing(0.25);
  }

  release(reason) {
    const c = this.cur;
    if (!c) return;
    this.cur = null;
    this.lastReason = reason;    // drop | time | lost | reset (auto-test)
    this.cd[c.by] = CFG.grab.cooldown;
    for (const o of ['you', 'ai']) {
      const d = this.d[o];
      d.grabLock = Math.min(d.grabLock, CFG.grab.fuseImmunity);
      d.view && d.view.setReach(null);
      d.view && d.view.setStruggle(false);
    }
    // la victime est relâchée avec une petite poussée latérale
    if (this._ok(c.target) && this._ok(c.by)) {
      const a = this.d[c.by].body, b = this.d[c.target].body;
      let nx = b.pos.x - a.pos.x, nz = b.pos.z - a.pos.z;
      const l = Math.hypot(nx, nz) || 1;
      b.setVel(b.vel.x + nx / l * 4, b.vel.y, b.vel.z + nz / l * 4);
    }
    if (reason !== 'reset' && c.by === 'you') this.announce('LÂCHÉ', 'mid');
    if (reason !== 'reset' && c.target === 'you') this.announce('LIBRE !', 'mid');
  }

  // Appelé après les preStep des drivers, AVANT phys.step.
  preStep(dt) {
    for (const o of ['you', 'ai']) {
      this.cd[o] = Math.max(0, this.cd[o] - dt);
      const d = this.d[o];
      if (d) d.grabLock = Math.max(0, d.grabLock - dt);
    }
    this._ai(dt);

    const c = this.cur;
    if (c) {
      if (!this._ok(c.by) || !this._ok(c.target)) { this.release('lost'); }
      else {
        c.t += dt;
        if (c.t >= CFG.grab.maxTime) this.release('time');
        else this._constrain(dt, c);
      }
    }
    this._updateBtn();
  }

  // contrainte « bras tendus » : la victime est ramenée à distance de prise
  // et suit la vitesse de son capteur ; les deux chutent moins vite.
  _constrain(dt, c) {
    const G = CFG.grab;
    const A = this.d[c.by], B = this.d[c.target];
    const a = A.body, b = B.body;
    const L = (a.r + b.r) * G.hold;
    let nx = b.pos.x - a.pos.x, ny = b.pos.y - a.pos.y, nz = b.pos.z - a.pos.z;
    const dist = Math.hypot(nx, ny, nz) || 1;
    // arrachés l'un de l'autre (éjection, plateforme…) : la prise casse
    if (dist > G.range * 2.2) { this.lastBreak = dist; this.release('lost'); return; }
    nx /= dist; ny /= dist; nz /= dist;
    const corr = clamp((L - dist) * 7, -14, 14);       // ressort de distance
    const av = a.vel, bv = b.vel;
    const f = 1 - Math.pow(1 - G.follow, dt * 60);
    const tx = av.x + nx * corr, ty = av.y + ny * corr, tz = av.z + nz * corr;
    // la victime suit (vitesse du capteur + ressort) : elle perd le contrôle
    b.setVel(bv.x + (tx - bv.x) * f, bv.y + (ty - bv.y) * f, bv.z + (tz - bv.z) * f);
    // le capteur porte la victime : la PAIRE chute moins vite (léger
    // frein + réaction du ressort)
    a.setVel(av.x - nx * corr * 0.08, Math.max(av.y, -CFG.fall.maxSpeed * G.slowFall), av.z - nz * corr * 0.08);

    A.view && A.view.setReach(b.pos);
    B.view && B.view.setReach(a.pos);
    B.view && B.view.setStruggle(true);
  }

  _ai(dt) {
    const c = this.cur;
    if (!c) {
      if (this.canGrab('ai') && Math.random() < CFG.grab.aiRate * dt) this._start('ai');
      return;
    }
    if (c.by === 'ai' && c.t > c.aiLen) this.release('drop');
    else if (c.target === 'ai') {
      this._aiStruggleT -= dt;
      if (this._aiStruggleT <= 0) {
        this._aiStruggleT = 0.45 + Math.random() * 0.6;
        if (Math.random() < 0.55) this._struggle();
      }
    }
  }

  _updateBtn() {
    if (!this.btn) return;
    const s = this.status('you');
    if (s === this._btnState) return;
    this._btnState = s;
    this.btn.classList.toggle('show', s !== 'off');
    this.btn.classList.toggle('ready', s === 'ready');
    this.btn.classList.toggle('active', s === 'grab' || s === 'held');
    const lab = this.btn.querySelector('.lab');
    if (lab) lab.textContent = s === 'grab' ? 'LÂCHER' : s === 'held' ? 'DÉBATS-TOI' : 'ATTRAPER';
  }
}
