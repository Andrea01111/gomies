// ============================================================
// GOMIES — utils : RNG seedé, maths, audio procédural (WebAudio)
// ============================================================

export function mulberry32(seed) {
  let a = seed >>> 0;
  return function () {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export class Rng {
  constructor(seed = 1234) { this.fn = mulberry32(seed); this.seed = seed >>> 0; }
  next() { return this.fn(); }
  range(a, b) { return a + this.fn() * (b - a); }
  int(a, b) { return Math.floor(this.range(a, b + 1)); }
  pick(arr) { return arr[Math.floor(this.fn() * arr.length) % arr.length]; }
  sign() { return this.fn() < 0.5 ? -1 : 1; }
  angle() { return this.fn() * Math.PI * 2; }
  chance(p) { return this.fn() < p; }
}

export const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
export const lerp = (a, b, t) => a + (b - a) * t;
// lissage exponentiel indépendant du framerate
export const damp = (a, b, lambda, dt) => lerp(a, b, 1 - Math.exp(-lambda * dt));
export const easeOutCubic = (t) => 1 - Math.pow(1 - t, 3);

// distance angulaire signée la plus courte (radians)
export function angleDelta(from, to) {
  let d = (to - from) % (Math.PI * 2);
  if (d > Math.PI) d -= Math.PI * 2;
  if (d < -Math.PI) d += Math.PI * 2;
  return d;
}

export function fmtTime(seconds) {
  const total = Math.max(0, Math.ceil(seconds));
  const m = Math.floor(total / 60);
  const s = total % 60;
  return `${m}:${s.toString().padStart(2, '0')}`;
}

// ============================================================
// Sfx — 100% WebAudio, zéro asset. Débloqué au 1er geste.
// ============================================================
export class Sfx {
  constructor() {
    this.ctx = null;
    this.master = null;
    this.muted = false;
    this._last = {};          // rate-limit par son
    this._windGain = null;
    this._noiseBuf = null;
  }

  unlock() {
    if (!this.ctx) {
      const AC = window.AudioContext || window.webkitAudioContext;
      if (!AC) return;
      try {
        this.ctx = new AC();
        this.master = this.ctx.createGain();
        this.master.gain.value = this.muted ? 0 : 0.55;
        this.master.connect(this.ctx.destination);
        this._buildNoise();
        this._buildWind();
      } catch (e) { this.ctx = null; }
    }
    if (this.ctx && this.ctx.state === 'suspended') this.ctx.resume().catch(() => {});
  }

  setMuted(m) {
    this.muted = m;
    if (this.master) {
      const t = this.ctx.currentTime;
      this.master.gain.setTargetAtTime(m ? 0 : 0.55, t, 0.05);
    }
  }

  get ready() { return !!this.ctx; }

  _gate(name, minGap = 0.06) {
    const now = performance.now() / 1000;
    if ((this._last[name] || -1) + minGap > now) return false;
    this._last[name] = now;
    return true;
  }

  _buildNoise() {
    const len = this.ctx.sampleRate * 1.0;
    const buf = this.ctx.createBuffer(1, len, this.ctx.sampleRate);
    const d = buf.getChannelData(0);
    for (let i = 0; i < len; i++) d[i] = Math.random() * 2 - 1;
    this._noiseBuf = buf;
  }

  // enveloppe simple : attaque + release
  _env(g, t0, peak, dur, attack = 0.005) {
    g.gain.setValueAtTime(0.0001, t0);
    g.gain.exponentialRampToValueAtTime(Math.max(peak, 0.0002), t0 + attack);
    g.gain.exponentialRampToValueAtTime(0.0001, t0 + dur);
  }

  _osc(type, f0, t0, dur, peak, dest, f1 = null, rampT = null) {
    const o = this.ctx.createOscillator();
    const g = this.ctx.createGain();
    o.type = type;
    o.frequency.setValueAtTime(f0, t0);
    if (f1 != null) o.frequency.exponentialRampToValueAtTime(Math.max(f1, 1), t0 + (rampT || dur));
    this._env(g, t0, peak, dur);
    o.connect(g); g.connect(dest || this.master);
    o.start(t0); o.stop(t0 + dur + 0.05);
  }

  _noise(t0, dur, peak, filterFreq, type = 'lowpass', dest = null) {
    const src = this.ctx.createBufferSource();
    src.buffer = this._noiseBuf; src.loop = true;
    const f = this.ctx.createBiquadFilter();
    f.type = type; f.frequency.value = filterFreq;
    const g = this.ctx.createGain();
    this._env(g, t0, peak, dur, 0.004);
    src.connect(f); f.connect(g); g.connect(dest || this.master);
    src.start(t0); src.stop(t0 + dur + 0.05);
  }

  // impact / rebond gélatineux
  boing(strength = 1) {
    if (!this.ctx || !this._gate('boing', 0.05)) return;
    const t = this.ctx.currentTime;
    const s = clamp(strength, 0.2, 1.4);
    this._osc('triangle', 200 * s, t, 0.22, 0.34 * s, null, 62 * s, 0.16);
    this._osc('sine', 96, t, 0.12, 0.16 * s, null, 70, 0.1);
  }

  // fusion : pitch plus grave pour les gros paliers (tier 2..5)
  plip(tier) {
    if (!this.ctx) return;
    if (!this._gate('plip' + tier, 0.05)) return;
    const t = this.ctx.currentTime;
    const f = [0, 660, 545, 435, 345, 275][clamp(tier, 1, 5)] || 660;
    this._osc('sine', f, t, 0.16, 0.34, null, f * 1.6, 0.09);
    this._osc('sine', f * 2, t + 0.03, 0.12, 0.1, null, f * 2.8, 0.08);
    this._noise(t, 0.06, 0.06, 1400);
  }

  splat(strength = 1) {
    if (!this.ctx || !this._gate('splat', 0.05)) return;
    const t = this.ctx.currentTime;
    const s = clamp(strength, 0.2, 1.5);
    this._noise(t, 0.14, 0.3 * s, 750);
    this._osc('sine', 150 * s, t, 0.1, 0.12 * s, null, 60, 0.09);
  }

  pew() {
    if (!this.ctx || !this._gate('pew', 0.08)) return;
    const t = this.ctx.currentTime;
    this._osc('sawtooth', 860, t, 0.16, 0.09, null, 260, 0.15);
  }

  ding() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this._osc('sine', 988, t, 0.34, 0.22, null, 990, 0.3);
    this._osc('sine', 1319, t + 0.05, 0.3, 0.14, null, 1320, 0.28);
  }

  tick() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this._osc('square', 640, t, 0.06, 0.16, null, 640, 0.05);
  }

  go() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this._osc('square', 830, t, 0.22, 0.18, null, 830, 0.2);
    this._osc('sine', 1245, t + 0.02, 0.26, 0.12, null, 1245, 0.24);
  }

  win() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    const notes = [523.25, 659.25, 783.99, 1046.5];
    notes.forEach((f, i) => {
      this._osc('sine', f, t + i * 0.13, 0.3, 0.2, null, f, 0.28);
      this._osc('triangle', f * 2, t + i * 0.13, 0.22, 0.05, null, f * 2, 0.2);
    });
  }

  lose() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    const notes = [392, 311, 262, 196];
    notes.forEach((f, i) => this._osc('triangle', f, t + i * 0.17, 0.26, 0.16, null, f * 0.99, 0.24));
  }

  spell() {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this._osc('sine', 520, t, 0.2, 0.14, null, 1040, 0.18);
    this._noise(t, 0.1, 0.05, 2600, 'highpass');
  }

  // vent de chute : bruit filtré, gain ∝ vitesse
  _buildWind() {
    const src = this.ctx.createBufferSource();
    src.buffer = this._noiseBuf; src.loop = true;
    const bp = this.ctx.createBiquadFilter();
    bp.type = 'bandpass'; bp.frequency.value = 420; bp.Q.value = 0.55;
    this._windGain = this.ctx.createGain();
    this._windGain.gain.value = 0;
    src.connect(bp); bp.connect(this._windGain); this._windGain.connect(this.master);
    src.start();
  }

  setWind(v01) {
    if (!this.ctx || !this._windGain) return;
    const v = clamp(v01, 0, 1);
    this._windGain.gain.setTargetAtTime(v * v * 0.42, this.ctx.currentTime, 0.08);
  }
}
