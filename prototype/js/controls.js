// ============================================================
// GOMIES — controls.js : commandes de la CHUTE (tactile + clavier).
//
//   - TAP (doigt court, quasi immobile)   = saut
//   - double tap                           = plongeon
//   - SLIDE GAUCHE/DROITE                  = le Gomie TOURNE (cap),
//                                            la caméra suit derrière lui
//   - SLIDE HAUT/BAS                       = SEULE la caméra s'incline
//   - doigt maintenu (ou slide horizontal) = le Gomie avance devant lui
//
// Un geste est verrouillé sur un axe dès qu'il dépasse le seuil de
// mouvement : un slide vertical ne fait jamais tourner le Gomie, un
// slide horizontal ne touche jamais la caméra verticale.
// Clavier : ←/→ (Q/D) tourner · ↑ (Z) avancer · ↓ (S) reculer.
// ============================================================
import { CFG } from './config.js';
import { clamp } from './utils.js';

export class FallControls {
  // cb = { onJump(charge), onDive() }
  constructor(cb) {
    this.cb = cb;
    this.heading = 0;        // cap (rad). 0 = face à -Z (dos à la caméra)
    this.camPitch = 0;       // inclinaison caméra (rad)
    this.g = new Map();      // gestes en cours, par pointerId
    this._lastTap = -1;
  }

  get C() { return CFG.controls; }

  reset() {
    this.heading = 0;
    this.camPitch = 0;
    this.g.clear();
  }

  down(id, x, y) {
    this.g.set(id, { x0: x, y0: y, x, y, t0: performance.now(), axis: null, moved: 0 });
  }

  move(id, x, y) {
    const p = this.g.get(id);
    if (!p) return false;
    const C = this.C;
    const dx = x - p.x, dy = y - p.y;
    p.x = x; p.y = y;
    p.moved = Math.max(p.moved, Math.hypot(x - p.x0, y - p.y0));
    if (!p.axis && p.moved > C.slop) {
      p.axis = Math.abs(x - p.x0) >= Math.abs(y - p.y0) ? 'h' : 'v';
    }
    // slide horizontal : le Gomie tourne (glisser à droite = tourner à droite)
    if (p.axis === 'h') this.heading -= dx * C.turnPerPx;
    // slide vertical : caméra seulement
    else if (p.axis === 'v') {
      this.camPitch = clamp(this.camPitch + dy * C.pitchPerPx, -C.pitchMax, C.pitchMax);
    }
    return true;
  }

  // renvoie true si le geste était à nous
  up(id) {
    const p = this.g.get(id);
    if (!p) return false;
    this.g.delete(id);
    const held = (performance.now() - p.t0) / 1000;
    if (!p.axis && p.moved <= this.C.slop && held <= this.C.tapMax) {
      const now = performance.now() / 1000;
      if (now - this._lastTap < this.C.doubleTap) {
        this._lastTap = -1;
        this.cb.onDive && this.cb.onDive();
      } else {
        this._lastTap = now;
        this.cb.onJump && this.cb.onJump(1);
      }
    }
    return true;
  }

  // ---- intention d'avancer (0..1), hors clavier ----
  _forwardTouch() {
    const now = performance.now();
    for (const p of this.g.values()) {
      if (p.axis === 'v') continue;                   // caméra seulement
      if (p.axis === 'h' || now - p.t0 > this.C.holdToGo * 1000) return 1;
    }
    return 0;
  }

  // keys : Set de e.code. Renvoie l'entrée MONDE {x,z} attendue par FallDriver.
  resolve(keys, dt) {
    const C = this.C;
    let turn = 0, fwd = 0;
    if (keys.has('KeyA') || keys.has('ArrowLeft')) turn += 1;
    if (keys.has('KeyD') || keys.has('ArrowRight')) turn -= 1;
    if (keys.has('KeyW') || keys.has('ArrowUp')) fwd += 1;
    if (keys.has('KeyS') || keys.has('ArrowDown')) fwd -= 1;
    this.heading += turn * C.keyTurnSpeed * dt;
    if (!fwd) fwd = this._forwardTouch();
    // garde l'angle dans ]-π, π]
    if (this.heading > Math.PI) this.heading -= Math.PI * 2;
    else if (this.heading < -Math.PI) this.heading += Math.PI * 2;
    if (!fwd) return { x: 0, z: 0 };
    const s = fwd * C.forward;
    return { x: -Math.sin(this.heading) * s, z: -Math.cos(this.heading) * s };
  }
}
