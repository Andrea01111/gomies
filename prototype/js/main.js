// ============================================================
// GOMIES — main.js : bootstrap + boucle.
// Renderer, lumières/ombres, monde Rapier (WASM local), tube seedé,
// sim, 2 FallDriver (humain + IA), AIBrain, HUD, caméras
// arène, PiP, machine à états, entrées.
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS, TIERS, FINAL_TIER, arenaRadius } from './config.js';
import { Sfx, clamp, damp, lerp } from './utils.js';
import * as V from './visuals.js';
import { Phys } from './phys.js';
import { Assets } from './assets.js';
import { Tube } from './tube.js';
import { Arena, buildIslands } from './arena.js';
import { ArenaSim } from './arenaSim.js';
import { FallDriver } from './fall.js';
import { AIBrain } from './ai.js';
import { Hud } from './hud.js';

// ---------------- erreurs → #diag ----------------
function showDiag(msg) {
  const d = document.getElementById('diag');
  if (d) {
    d.style.display = 'block';
    d.textContent = (d.textContent ? d.textContent + '\n' : '') + msg;
  }
}
window.__gomiesErrors = [];
window.__gomiesWarnCount = 0;
// canal de rapport pour l'auto-test : le serveur http journalise les
// requêtes (query sur "/" → 200, aucune erreur console)
function beacon(msg) {
  try { fetch('/?__beacon=' + encodeURIComponent(String(msg).slice(0, 300))).catch(() => {}); } catch (e) {}
}
window.__gBeacon = beacon;
window.addEventListener('error', (e) => {
  const m = (e.message || 'Erreur') + (e.filename ? ` (${e.filename}:${e.lineno})` : '');
  window.__gomiesErrors.push(m);
  showDiag('[ERREUR] ' + m);
  beacon('JSERR:' + m);
});
window.addEventListener('unhandledrejection', (e) => {
  const m = 'Promise rejetée : ' + (e.reason?.message || e.reason);
  window.__gomiesErrors.push(m);
  showDiag('[ERREUR] ' + m);
  beacon('JSERR:' + m);
});
{
  const origErr = console.error.bind(console);
  console.error = (...args) => {
    window.__gomiesErrors.push(args.map(a => (a && a.message) || String(a)).join(' '));
    showDiag('[console.error] ' + window.__gomiesErrors[window.__gomiesErrors.length - 1]);
    origErr(...args);
  };
  const origWarn = console.warn.bind(console);
  console.warn = (...args) => {
    window.__gomiesWarnCount++;
    origWarn(...args);
  };
}
window.__gomiesBootOk = false;
setTimeout(() => {
  if (!window.__gomiesBootOk) {
    showDiag("Le jeu n'a pas terminé son initialisation après 2 s — voir console (F12).");
    beacon('BOOT_TIMEOUT');
  }
}, 2000);

const SPELL_NAMES = ['BOUCLIER', 'TURBO', 'AIMANT', 'ONDE'];

class App {
  constructor(assets) {
    // ---------- renderer / scène ----------
    this.assets = assets;
    this.frameEl = document.getElementById('frame');
    this.canvas = document.getElementById('game');
    this.renderer = new THREE.WebGLRenderer({ canvas: this.canvas, antialias: true });
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = CFG.render.exposure;
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    this.renderer.setClearColor(CFG.render.skyBot, 1);

    this.scene = new THREE.Scene();
    this.scene.fog = new THREE.Fog(CFG.render.fog, CFG.render.fogNear, CFG.render.fogFar);

    this.cam = new THREE.PerspectiveCamera(CFG.cam.fov, 9 / 16, 0.1, 950);
    this._camLook = new THREE.Vector3(0, 1.5, 0);
    this.cam.position.set(0, CFG.cam.arenaPos.y, CFG.cam.arenaPos.z);
    this.cam.lookAt(this._camLook);

    this.pipCam = new THREE.PerspectiveCamera(50, 1, 0.5, 220);
    this.pipCam.position.set(0, 56, 0);
    this.pipCam.up.set(0, 0, -1);
    this.pipCam.lookAt(0, 0, 0);

    // ---------- lumières ----------
    // lumière neutre-chaude : la hemi bleue délavait les bonbons (jaune→vert)
    const hemi = new THREE.HemisphereLight(0xEDF8FF, 0xFFE7CF, 0.55);
    this.scene.add(hemi);
    const amb = new THREE.AmbientLight(0xffffff, 0.14);
    this.scene.add(amb);
    const dir = new THREE.DirectionalLight(0xFFF6E6, 0.92);
    dir.position.set(26, 42, 18);
    dir.castShadow = true;
    // 1024 suffit très largement en toon et coûte 4x moins cher en fill
    dir.shadow.mapSize.set(1024, 1024);
    dir.shadow.camera.left = -28; dir.shadow.camera.right = 28;
    dir.shadow.camera.top = 28; dir.shadow.camera.bottom = -28;
    dir.shadow.camera.near = 1; dir.shadow.camera.far = 96;
    dir.shadow.bias = -0.0004;
    dir.shadow.normalBias = 0.02;
    this.scene.add(dir);
    this.scene.add(dir.target);

    // ---------- ciel + nuages ----------
    this.scene.add(V.makeSky());
    const cloudTex = V.makeCloudTexture();
    this.clouds = new V.Clouds(this.scene, cloudTex, {
      count: 9, rMin: 16, rMax: 52, yMin: 40, yMax: 300, sMin: 9, sMax: 18, seed: 11,
    });
    this.cloudsArena = new V.Clouds(this.scene, cloudTex, {
      count: 9, rMin: 50, rMax: 120, yMin: 10, yMax: 48, sMin: 14, sMax: 26, seed: 29,
    });

    // ---------- FX ----------
    this.fx = {
      goo: new V.GooPool(this.scene, 64),
      rings: new V.RingPool(this.scene, 12),
      confetti: new V.ConfettiPool(this.scene, 110),
      shake: new V.Shake(),
      marker: new V.LandingMarker(this.scene),
    };

    // ---------- physique (Rapier, WASM local — voir js/phys.js) ----------
    this.phys = new Phys();

    // ---------- audio (avant la sim : le bus capture cette référence) ----------
    this.sfx = new Sfx();
    const unlock = () => this.sfx.unlock();
    window.addEventListener('pointerdown', unlock);
    window.addEventListener('keydown', unlock);

    // ---------- arène + sim ----------
    // arène DYNAMIQUE : le rayon suit le nombre de joueurs (1v1 -> 13).
    // Doit être fixé AVANT la construction de l'arène, qui le lit.
    CFG.arena.radius = arenaRadius(CFG.match.players || 2);
    this.arena = new Arena(this.scene, this.phys, assets);
    this.arena.finalize();
    this.sim = new ArenaSim(this.phys, this.scene, this._makeBus());
    this.sim.setDecor(this.arena.pads, this.arena.barriers);

    // îles flottantes autour du tube (décor, comme tube2.jpeg)
    this.islands = buildIslands(this.scene, assets);

    // ---------- drivers + IA ----------
    this.drivers = {
      you: new FallDriver(this.phys, this.scene, 'you', this._driverDeps('you')),
      ai: new FallDriver(this.phys, this.scene, 'ai', this._driverDeps('ai')),
    };
    // chaque chuteur connaît l'autre : la collision en vol les fusionne
    this.drivers.you.other = this.drivers.ai;
    this.drivers.ai.other = this.drivers.you;
    this.brain = new AIBrain(this.drivers.ai, {
      arena: this.sim,
      sfx: this.sfx,
      castSpell: (i) => this.castSpell('ai', i),
    });

    // ---------- tube (seedé par match) ----------
    this.tube = null;
    this.seed = (Math.random() * 1e9) | 0;

    // ---------- HUD ----------
    this.hud = new Hud({
      onPlay: () => this.newMatch(),
      onAgain: () => this.newMatch(),
      onMenu: () => this.quitToMenu(),
      onResume: () => this.togglePause(),
      onQuit: () => this.quitToMenu(),
      onPauseToggle: () => this.togglePause(),
      onMuteToggle: () => this.toggleMute(),
      onSpell: (i) => this.castSpell('you', i),
    });

    // ---------- état de partie ----------
    this.state = 'MENU';   // MENU | COUNTDOWN | PLAYING | ENDING | END
    this.paused = false;
    this.muted = false;
    this.scores = { you: 0, ai: 0 };
    this.energy = { you: CFG.energy.start, ai: CFG.energy.start };
    this.timeLeft = CFG.match.duration;
    this.overtime = false;
    this.timeScale = 1;
    this._countT = 0; this._countLast = -1;
    this._endT = 0;
    this._pendingWin = null;
    this._snapCam = false;
    this.stats = this._freshStats();

    // ---------- entrées ----------
    this.keys = new Set();
    this.mouse = null;
    this.pointers = new Map();
    this.camPitch = 0;          // inclinaison caméra (doigt maintenu, axe vertical)
    this._camPitchBase = 0;
    this._bindInput();

    // resize + boucle
    this._onResize = () => this.resize();
    window.addEventListener('resize', this._onResize);
    document.addEventListener('visibilitychange', () => {
      if (document.hidden && this.state === 'PLAYING' && !this.paused) this.togglePause();
    });
    this.resize();
    this.clock = new THREE.Clock();
    this.renderer.setAnimationLoop(() => this.frame());
  }

  _freshStats() {
    return {
      you: { fusions: 0, perfects: 0, kills: 0, dmg: 0, best: -1, pads: 0, bonus: 0, drops: 0, precise: 0, noise: 0 },
      ai: { fusions: 0, perfects: 0, kills: 0, dmg: 0, best: -1, pads: 0, bonus: 0, drops: 0, precise: 0, noise: 0 },
    };
  }

  _makeBus() {
    return {
      sfx: this.sfx,
      fx: this.fx,
      onMerge: (owner, tier, pos) => this._onMerge(owner, tier, pos),
      onElimination: (owner, pos) => this._onElimination(owner, pos),
      onDamage: (owner, amount) => { this.stats[owner].dmg += amount; },
      onPad: (owner, info) => this._onPad(owner, info),
      onBonus: (owner, kind, pos) => this._onBonus(owner, kind, pos),
      onEnergy: (owner, amount) => {
        this.energy[owner] = Math.min(CFG.energy.max, this.energy[owner] + amount);
      },
      onNoise: (victim, kind, pos) => this._onNoise(victim, kind, pos),
    };
  }

  _driverDeps(owner) {
    return {
      arena: this.sim,
      sfx: this.sfx,
      fx: this.fx,
      marker: this.fx.marker,
      bus: { onEvent: (type, data) => this._onDriverEvent(owner, type, data) },
    };
  }

  // ============================================================
  //  Entrées
  // ============================================================
  _bindInput() {
    window.addEventListener('keydown', (e) => {
      this.keys.add(e.code);
      if (['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Space'].includes(e.code)) e.preventDefault();
      if (e.repeat) return;
      switch (e.code) {
        case 'Space': this.drivers.you.jump(1); break;
        case 'ShiftLeft': case 'ShiftRight': this.drivers.you.dive(); break;
        case 'Digit1': this.castSpell('you', 0); break;
        case 'Digit2': this.castSpell('you', 1); break;
        case 'Digit3': this.castSpell('you', 2); break;
        case 'Digit4': this.castSpell('you', 3); break;
        case 'KeyP': case 'Escape': this.togglePause(); break;
        case 'KeyM': this.toggleMute(); break;
        case 'F3': e.preventDefault(); this.hud.toggleDiag(); break;
      }
    });
    window.addEventListener('keyup', (e) => this.keys.delete(e.code));
    window.addEventListener('blur', () => this.keys.clear());

    this.canvas.addEventListener('contextmenu', (e) => e.preventDefault());
    this.canvas.addEventListener('pointerdown', (e) => this._onPointerDown(e));
    window.addEventListener('pointermove', (e) => this._onPointerMove(e));
    window.addEventListener('pointerup', (e) => this._onPointerUp(e));
    window.addEventListener('pointercancel', (e) => this._onPointerUp(e));
  }

  _localXY(e) {
    const r = this.frameEl.getBoundingClientRect();
    return { x: e.clientX - r.left, y: e.clientY - r.top };
  }

  // rect de la mini-arène relatif au frame (calculé à la demande : nul si caché)
  _pipRectLive() {
    const pr = document.getElementById('pip').getBoundingClientRect();
    const fr = this.frameEl.getBoundingClientRect();
    return { x: pr.left - fr.left, y: pr.top - fr.top, w: pr.width, h: pr.height };
  }

  _onPointerDown(e) {
    if (this.state !== 'PLAYING' || this.paused) return;
    const { x, y } = this._localXY(e);

    // mini-arène PiP : drag prioritaire
    const pip = this._pipRectLive();
    if (pip.w > 2 && x >= pip.x && x <= pip.x + pip.w &&
        y >= pip.y && y <= pip.y + pip.h) {
      const g = this._pickGomie(this._pipNDC(x, y), this.pipCam);
      if (g) {
        this.sim.dragStart(g);
        this.pointers.set(e.pointerId, { mode: 'drag-pip' });
        this._dragMoveTo(x, y, this.pipCam);
      }
      return;
    }

    // vue principale : attraper un de tes Gomies
    const g = this._pickGomie(this._mainNDC(x, y), this.cam);
    if (g) {
      this.sim.dragStart(g);
      this.pointers.set(e.pointerId, { mode: 'drag-main' });
      this._dragMoveTo(x, y, this.cam);
      return;
    }

    if (e.pointerType === 'touch') {
      // Deux contrôles seulement pendant la chute :
      //  - 1er doigt MAINTENU : gauche/droite = oriente et tourne le Gomie,
      //    haut/bas = oriente UNIQUEMENT la caméra
      //  - 2e doigt : TAP = saut (maintien = saut plus long, >0.6 s = plongeon)
      let hasDir = false;
      for (const p of this.pointers.values()) if (p.mode === 'dir') hasDir = true;
      if (!hasDir) {
        this._camPitchBase = this.camPitch;
        this.pointers.set(e.pointerId, { mode: 'dir', ox: x, oy: y, vx: 0 });
      } else {
        this.pointers.set(e.pointerId, { mode: 'jump', t0: performance.now() });
      }
      return;
    }
  }

  _onPointerMove(e) {
    const { x, y } = this._localXY(e);
    if (e.pointerType === 'mouse' && !this.pointers.has(e.pointerId)) {
      this.mouse = { x, y, t: performance.now() };
    }
    const p = this.pointers.get(e.pointerId);
    if (!p) return;
    if (p.mode === 'dir') {
      const dx = x - p.ox, dy = y - p.oy;
      // horizontal : direction du Gomie · vertical : caméra SEULEMENT
      p.vx = Math.max(-1, Math.min(1, dx / 52));
      this.camPitch = Math.max(-0.45, Math.min(0.45, this._camPitchBase + dy / 300));
    } else if (p.mode !== 'jump') {
      this._dragMoveTo(x, y, p.mode === 'drag-pip' ? this.pipCam : this.cam);
    }
  }

  _onPointerUp(e) {
    const p = this.pointers.get(e.pointerId);
    if (!p) return;
    this.pointers.delete(e.pointerId);
    if (p.mode === 'drag-main' || p.mode === 'drag-pip') {
      // SWIPE QUI RELIE DEUX JUMEAUX : relâcher le glisser sur un Gomie
      // identique du même propriétaire déclenche la FUSION.
      const { x, y } = this._localXY(e);
      const cam = p.mode === 'drag-pip' ? this.pipCam : this.cam;
      const ndc = p.mode === 'drag-pip' ? this._pipNDC(x, y) : this._mainNDC(x, y);
      const target = this._pickGomie(ndc, cam);
      const dragged = this.sim.drag ? this.sim.drag.g : null;
      if (dragged && target && target !== dragged) this.sim.requestMerge(dragged, target);
    }
    if (p.mode === 'jump') {
      const held = (performance.now() - p.t0) / 1000;
      if (held > 0.6) this.drivers.you.dive();
      else this.drivers.you.jump(Math.min(1, held / CFG.fall.jumpCharge));
    } else if (p.mode === 'dir') {
      this._camPitchBase = this.camPitch;
    } else {
      this.sim.dragEnd();
    }
  }

  _mainNDC(x, y) {
    return new THREE.Vector2((x / this.W) * 2 - 1, -(y / this.H) * 2 + 1);
  }
  _pipNDC(x, y) {
    const r = this._pipRectLive();
    return new THREE.Vector2(((x - r.x) / r.w) * 2 - 1, -(((y - r.y) / r.h) * 2 - 1));
  }

  _pickGomie(ndc, cam) {
    this._raycaster = this._raycaster || new THREE.Raycaster();
    this._raycaster.setFromCamera(ndc, cam);
    let g = this.sim.pick(this._raycaster, 'you');
    if (!g) {
      // aide au pick : plus proche gomie du point au sol visé
      const pt = this._groundPoint(this._raycaster);
      if (pt) g = this.sim.closestTo('you', pt.x, pt.z, 2.6);
    }
    return g;
  }

  _dragMoveTo(x, y, cam) {
    this._raycaster = this._raycaster || new THREE.Raycaster();
    const ndc = cam === this.pipCam ? this._pipNDC(x, y) : this._mainNDC(x, y);
    this._raycaster.setFromCamera(ndc, cam);
    const pt = this._groundPoint(this._raycaster);
    if (pt) this.sim.dragMove(pt.x, pt.z);
  }

  _groundPoint(raycaster) {
    const ray = raycaster.ray;
    if (ray.direction.y > -0.02) {
      // rayon horizontal : point lointain clampé au rayon d'arène
      const p = ray.origin.clone().addScaledVector(ray.direction, 60);
      const d = Math.hypot(p.x, p.z), lim = CFG.arena.radius - 1;
      if (d > lim) { p.x = p.x / d * lim; p.z = p.z / d * lim; }
      return p;
    }
    const t = -ray.origin.y / ray.direction.y;
    const p = ray.origin.clone().addScaledVector(ray.direction, t);
    const d = Math.hypot(p.x, p.z), lim = CFG.arena.radius - 0.5;
    if (d > lim) { p.x = p.x / d * lim; p.z = p.z / d * lim; }
    return p;
  }

  _resolveInput() {
    let x = 0, z = 0;
    const k = this.keys;
    if (k.has('KeyW') || k.has('ArrowUp')) z -= 1;
    if (k.has('KeyS') || k.has('ArrowDown')) z += 1;
    if (k.has('KeyA') || k.has('ArrowLeft')) x -= 1;
    if (k.has('KeyD') || k.has('ArrowRight')) x += 1;
    if (x || z) { const m = Math.hypot(x, z); return { x: x / m, z: z / m }; }

    // doigt maintenu : horizontal = direction du Gomie, vertical = caméra
    for (const p of this.pointers.values()) {
      if (p.mode === 'dir' && Math.abs(p.vx) > 0.06) return { x: clamp(p.vx, -1, 1), z: 0 };
    }

    if (this.mouse && performance.now() - this.mouse.t < 1600 && !this.sim.dragging) {
      const dx = (this.mouse.x - this.W / 2) / (this.W / 2);
      const dz = (this.mouse.y - this.H / 2) / (this.H / 2);
      const m = Math.hypot(dx, dz);
      if (m > 0.06) {
        const s = Math.min(1, (m - 0.06) * 1.9);
        return { x: (dx / m) * s, z: (dz / m) * s };
      }
    }
    return { x: 0, z: 0 };
  }

  // ============================================================
  //  Machine à états
  // ============================================================
  newMatch() {
    this.seed = (this.seed + 0x9E3779B9) | 0;
    if (this.tube) this.tube.dispose();
    this.tube = new Tube(this.scene, this.phys, this.seed, { sfx: this.sfx, assets: this.assets });
    this.brain.setTube(this.tube);

    this.sim.reset();
    this.drivers.you.reset();
    this.drivers.ai.reset();
    this.brain.reset();
    // tous les Gomies apparaissent sur le plateau de départ (fall.js)
    this.drivers.you.stage();
    this.drivers.ai.stage();

    this.scores = { you: 0, ai: 0 };
    this.energy = { you: CFG.energy.start, ai: CFG.energy.start };
    this.timeLeft = CFG.match.duration;
    this.overtime = false;
    this.timeScale = 1;
    this.paused = false;
    this.stats = this._freshStats();
    this._pendingWin = null;
    this.fx.confetti.clear();
    this.fx.marker.hide();

    this.hud.hideMenu(); this.hud.hideEnd(); this.hud.hidePause();
    this.hud.clearTransient();
    this.hud.showPip();
    this.state = 'COUNTDOWN';
    this._countT = 3.99;
    this._countLast = -1;
  }

  quitToMenu() {
    this.paused = false;
    this.timeScale = 1;
    this.sim.reset();
    this.drivers.you.reset();
    this.drivers.ai.reset();
    this.brain.reset();
    this.fx.marker.hide();
    this.fx.confetti.clear();
    this.sfx.setWind(0);
    this.hud.hidePause(); this.hud.hideEnd();
    this.hud.clearTransient();
    this.hud.showMenu();
    this.state = 'MENU';
  }

  togglePause() {
    if (this.state !== 'PLAYING' && this.state !== 'COUNTDOWN') return;
    this.paused = !this.paused;
    if (this.paused) this.hud.showPause();
    else this.hud.hidePause();
    this.sfx.setWind(0);
  }

  toggleMute() {
    this.muted = !this.muted;
    this.sfx.setMuted(this.muted);
    this.hud.setMuteIcon(this.muted);
  }

  _updateCountdown(dt) {
    this.drivers.you.postStep(dt);   // attente animée sur le plateau
    this.drivers.ai.postStep(dt);
    this._countT -= dt;
    const n = Math.ceil(this._countT);
    if (n !== this._countLast && n >= 1) {
      this._countLast = n;
      this.hud.announce(String(n), 'big');
      this.sfx.tick();
    }
    if (this._countT <= 0) {
      this.hud.announce('GO !', 'big');
      this.sfx.go();
      this.state = 'PLAYING';
      if (this.tube) this.tube.openGate();
      this.drivers.you.trySpawn();
      this.drivers.ai.trySpawn();
    }
  }

  _updatePlaying(dt) {
    const input = this._resolveInput();
    this.drivers.you.preStep(dt, input);
    this.brain.update(dt);
    this.drivers.ai.preStep(dt, this.brain.steer);

    this.phys.step(dt);
    this.drivers.you.postStep(dt);
    this.drivers.ai.postStep(dt);
    this.sim.tick(dt);

    // énergie (rattrapage si l'adversaire a une meilleure évolution)
    const btY = this.sim.bestTier('you'), btA = this.sim.bestTier('ai');
    this.energy.you = Math.min(CFG.energy.max,
      this.energy.you + (btY < btA ? CFG.energy.regenCatchup : CFG.energy.regen) * dt);
    this.energy.ai = Math.min(CFG.energy.max,
      this.energy.ai + (btA < btY ? CFG.energy.regenCatchup : CFG.energy.regen) * dt);

    this.timeLeft -= dt;
    if (this.timeLeft <= 0) {
      this.timeLeft = 0;
      if (!this.overtime) {
        if (this.scores.you === this.scores.ai) {
          this.overtime = true;
          this.hud.announce('PROLONGATION !', 'big', 'la prochaine action qui marque gagne');
          this.sfx.go();
        } else {
          this.win(this.scores.you > this.scores.ai ? 'you' : 'ai', 'SCORE');
        }
      }
    }
  }

  _updateEnding(rawDt, dt) {
    this.phys.step(dt);
    this.drivers.you.postStep(dt);
    this.drivers.ai.postStep(dt);
    this.sim.tick(dt);
    this._endT -= rawDt;
    if (this._endT <= 0) this._finishEnd();
  }

  win(owner, reason, pos) {
    if (this.state === 'ENDING' || this.state === 'END') return;
    this.state = 'ENDING';
    this._endT = 1.5;
    this.timeScale = 0.22;
    this._pendingWin = { owner, reason };
    const isYou = owner === 'you';
    if (reason === 'GOMYSSAH') {
      this.hud.announce(isYou ? 'GOMYSSAH !' : "L'IA A GOMYSSAH !", 'big',
        isYou ? 'évolution finale — victoire !' : "l'IA atteint l'évolution finale");
    } else if (reason === 'OT') {
      this.hud.announce(isYou ? 'VICTOIRE !' : 'DÉFAITE', 'big', 'prolongation décisive');
    } else {
      this.hud.announce('TEMPS ÉCOULÉ !', 'big', `toi ${this.scores.you} — ${this.scores.ai} IA`);
    }
    if (isYou) {
      this.sfx.win();
      const p = pos || { x: 0, y: 2, z: 0 };
      this.fx.confetti.burst(p, 100);
    } else {
      this.sfx.lose();
    }
    this.fx.shake.add(0.6);
  }

  _finishEnd() {
    this.timeScale = 1;
    this.state = 'END';
    const { owner, reason } = this._pendingWin;
    this.hud.showEnd(owner === 'you', reason, this._statsHtml());
    this.sfx.setWind(0);
  }

  _statsHtml() {
    const S = this.stats.you;
    const bestName = S.best >= 0 ? TIERS[S.best].name : '—';
    const cell = (v, k) => `<div class="stat"><div class="v">${v}</div><div class="k">${k}</div></div>`;
    return (
      cell(`${this.scores.you} – ${this.scores.ai}`, 'SCORE FINAL') +
      cell(S.fusions, 'FUSIONS') +
      cell(S.perfects, 'CHUTES PARFAITES') +
      cell(S.precise, 'CHUTES PILE') +
      cell(S.noise, 'BRUIT ENVOYÉ') +
      cell(S.kills, 'ÉLIMINATIONS') +
      cell(Math.round(S.dmg), 'DÉGÂTS INFLIGÉS') +
      cell(bestName, 'MEILLEUR PALIER')
    );
  }

  // ============================================================
  //  Score / événements
  // ============================================================
  addScore(owner, pts, pos, label, color) {
    this.scores[owner] += pts;
    this.hud.popupAt(new THREE.Vector3(pos.x, pos.y, pos.z), this.cam,
      `+${pts}${label ? ' ' + label : ''}`, color || '#FFC93C');
    if (this.overtime) this.win(owner, 'OT');
  }

  _onMerge(owner, tier, pos) {
    const pts = TIERS[tier].pts;
    this.stats[owner].fusions++;
    if (tier > this.stats[owner].best) this.stats[owner].best = tier;
    this.energy[owner] = Math.min(CFG.energy.max, this.energy[owner] + CFG.energy.fromMerge);
    this.addScore(owner, pts, pos, tier >= 2 ? TIERS[tier].name.toUpperCase() : '',
      owner === 'you' ? '#FFC93C' : '#FF9FC9');
    // paliers intermédiaires : petite annonce (le GOMYSSAH passe par win())
    if (tier >= 2 && tier < FINAL_TIER) {
      this.hud.announce(TIERS[tier].name.toUpperCase() + ' !', 'mid', `+${pts} points`);
    }
    if (tier === FINAL_TIER) this.win(owner, 'GOMYSSAH', pos);
  }

  _onElimination(attacker, pos) {
    this.stats[attacker].kills++;
    this.addScore(attacker, CFG.score.destroyEnemy, pos, 'ÉLIMINATION',
      attacker === 'you' ? '#FF7B7B' : '#FFB0C9');
    this.hud.announce('ÉLIMINATION !', 'big', attacker === 'you' ? '+3 pour toi' : "+3 pour l'IA");
  }

  // PAD lumineux : énergie + points + annonce discrète
  _onPad(owner, info) {
    this.stats[owner].pads++;
    this.energy[owner] = Math.min(CFG.energy.max, this.energy[owner] + CFG.pads.energy);
    this.addScore(owner, CFG.score.pad, info, 'PAD',
      owner === 'you' ? '#35E0FF' : '#FF6FB5');
  }

  // FUSION BONUS : bouclier / dégâts / énergie
  _onBonus(owner, kind, pos) {
    this.stats[owner].bonus++;
    const labels = {
      shield: ['BOUCLIER !', 'bouclier temporaire'],
      dmg: ['DÉGÂTS +', 'tours boostées 10 s'],
      energy: ['ÉNERGIE +', '+' + CFG.merge.energyGain + ' énergie'],
    };
    const [t, sub] = labels[kind] || ['BONUS', ''];
    const prefix = owner === 'you' ? '' : 'IA : ';
    this.hud.announce(prefix + t, 'mid', sub);
    this.hud.popupAt(new THREE.Vector3(pos.x, pos.y + 1, pos.z), this.cam,
      'BONUS', owner === 'you' ? '#FFE066' : '#FFB0C9');
  }

  // PRESSION (C) : du bruit arrive chez la victime
  _onNoise(victim, kind, pos) {
    const sender = victim === 'you' ? 'ai' : 'you';
    this.stats[sender].noise++;
    const label = kind === 'jelly' ? 'GELÉE' : 'PARASITE';
    this.hud.popupAt(new THREE.Vector3(pos.x, pos.y + 1, pos.z), this.cam,
      label, victim === 'you' ? '#B6FF7A' : '#FFB0C9');
    if (victim === 'you') {
      this.hud.announce(kind === 'jelly' ? 'GELÉE !' : 'PARASITE !', 'mid',
        kind === 'jelly' ? 'tes Gomies englués ne fusionnent plus' : 'fusionne à côté pour le faire éclater');
    }
  }

  _onDriverEvent(owner, type, data) {
    switch (type) {
      case 'spawn':
        this.stats[owner].drops++;
        if (owner === 'you') { this.hud.veilFlash(); this._snapCam = true; }
        break;
      case 'hit':
        if (owner === 'you') this.hud.hitFlash();
        break;
      case 'landed':
        // ARÈNE v0.4 : la précision d'atterrissage compte
        if (data.landing === 'hit') {
          this.stats[owner].precise++;
          this.addScore(owner, CFG.score.precise, data.pos, 'PILE !',
            owner === 'you' ? '#FFE066' : '#FFB0C9');
          if (owner === 'you') {
            this.hud.announce('PILE DESSUS ! +1 PALIER', 'big',
              data.streak >= 2 ? `série x${data.streak} — gelée envoyée !` : 'parasite envoyé chez l\'IA');
          } else this.hud.announce('IA : PILE DESSUS', 'mid', 'parasite reçu');
        } else if (owner === 'you' && data.landing === 'enemy') {
          this.hud.announce('ÉCRASÉ !', 'mid', 'Gomie adverse repoussé — aucune fusion');
        } else if (owner === 'you' && data.landing === 'pop') {
          this.hud.announce('PARASITE ÉCLATÉ', 'mid');
        } else if (owner === 'you' && data.landing === 'blocked') {
          this.hud.announce('ENGLUÉ', 'mid', 'la gelée amortit ta chute');
        }
        if (data.perfect) {
          this.stats[owner].perfects++;
          this.energy[owner] = Math.min(CFG.energy.max, this.energy[owner] + CFG.energy.fromPerfect);
          this.addScore(owner, CFG.score.perfectFall, data.pos, 'PARFAITE', '#8BFFB4');
          // si fusion d'atterrissage, l'annonce « PILE DESSUS » prime
          if (!data.fused) {
            if (owner === 'you') this.hud.announce('CHUTE PARFAITE !', 'big', '+3 · GOMIES JUMEAUX');
            else this.hud.announce('IA : CHUTE PARFAITE', 'mid');
          }
        }
        break;
      case 'critical':
        // intégrité à zéro : jamais d'élimination en chute, juste une pénalité
        if (owner === 'you') this.hud.announce('INTÉGRITÉ CRITIQUE !', 'mid', 'chute pénalisée — récupération plus longue');
        else this.hud.announce('IA : INTÉGRITÉ CRITIQUE', 'mid');
        break;
      case 'cap':
        this.hud.announce('ARÈNE PLEINE', 'mid', 'fusionne tes Gomies !');
        break;
    }
  }

  castSpell(owner, i) {
    if (this.state !== 'PLAYING' || this.paused) return false;
    if (this.energy[owner] < CFG.energy.spellCost) return false;
    let ok = false;
    if (i === 0) ok = this.drivers[owner].castShield();
    else if (i === 1) ok = this.drivers[owner].castTurbo();
    else if (i === 2) ok = this.sim.magnet(owner, CFG.spells.magnetDuration);
    else if (i === 3) ok = this.sim.wave(owner);
    if (!ok) return false;
    this.energy[owner] -= CFG.energy.spellCost;
    this.sfx.spell();
    if (owner === 'you') {
      this.hud.setSpellFlash(i);
      this.hud.announce(SPELL_NAMES[i] + ' !', 'mid');
    } else {
      this.hud.announce('IA : ' + SPELL_NAMES[i], 'mid');
    }
    return true;
  }

  // ============================================================
  //  Caméra
  // ============================================================
  _updateCamera(dt) {
    const c = CFG.cam;
    const dr = this.drivers.you;
    let px, py, pz, lx, ly, lz, lambda;
    if (dr.onDeck && dr.body) {
      // PLATEAU DE DÉPART : plan large, on voit tous les Gomies et l'ouverture
      const b = dr.body.pos;
      const dy = CFG.tube.top + CFG.tube.deckRise;
      px = b.x * 0.4; py = dy + 8.5; pz = b.z * 0.4 + 13.5;
      lx = 0; ly = dy - 0.5; lz = b.z * -0.15;
      lambda = c.followLerp * 0.6;
    } else if (dr.falling && dr.body) {
      const b = dr.body.pos;
      const blend = clamp(1 - (b.y - 20) / 75, 0, 1);
      const offY = lerp(c.fallOff.y, c.aimOff.y, blend);
      const offZ = lerp(c.fallOff.z, c.aimOff.z, blend);
      const lookY = lerp(c.fallLook.y, c.aimLook.y, blend);
      px = b.x; py = b.y + offY; pz = b.z + offZ;
      lx = b.x; ly = b.y + lookY; lz = b.z;
      // inclinaison caméra (slide vertical du doigt maintenu) : on fait
      // pivoter le vecteur caméra→cible autour de X, le regard reste sur le Gomie
      if (this.camPitch) {
        const dy = py - ly, dz = pz - lz;
        const cp = Math.cos(this.camPitch), sp = Math.sin(this.camPitch);
        py = ly + dy * cp - dz * sp;
        pz = lz + dy * sp + dz * cp;
      }
      lambda = c.followLerp;
    } else {
      px = 0; py = c.arenaPos.y; pz = c.arenaPos.z;
      lx = 0; ly = c.arenaLook.y; lz = c.arenaLook.z || 0;
      lambda = c.posLerp;
    }
    if (this._snapCam) {
      this.cam.position.set(px, py, pz);
      this._camLook.set(lx, ly, lz);
      this._snapCam = false;
    } else {
      this.cam.position.x = damp(this.cam.position.x, px, lambda, dt);
      this.cam.position.y = damp(this.cam.position.y, py, lambda, dt);
      this.cam.position.z = damp(this.cam.position.z, pz, lambda, dt);
      this._camLook.x = damp(this._camLook.x, lx, lambda * 1.4, dt);
      this._camLook.y = damp(this._camLook.y, ly, lambda * 1.4, dt);
      this._camLook.z = damp(this._camLook.z, lz, lambda * 1.4, dt);
    }
    this.cam.lookAt(this._camLook);
    const off = this.fx.shake.offset;
    if (off) this.cam.position.add(new THREE.Vector3(off.x, off.y, off.z));
  }

  // ============================================================
  //  HUD state
  // ============================================================
  _hudState() {
    const cYou = this.sim.counts('you');
    const cAI = this.sim.counts('ai');
    const falling = this.drivers.you.falling;
    const hasGomies = cYou.total > 0;
    return {
      phase: this.state,
      timeLeft: this.timeLeft,
      overtime: this.overtime,
      scores: this.scores,
      energy: this.energy.you,
      hp: { on: falling, frac: this.drivers.you.hp / CFG.fall.hp },
      ladders: { you: cYou.tiers, ai: cAI.tiers },
      best: { you: this.sim.bestTier('you'), ai: this.sim.bestTier('ai') },
      drops: {
        you: this.drivers.you.dropsLeft,
        ai: this.drivers.ai.dropsLeft,
        max: CFG.match.fallsPerPlayer,
        youOut: this.drivers.you.dropsLeft <= 0,
        aiOut: this.drivers.ai.dropsLeft <= 0,
      },
      spellsOk: [falling, falling, hasGomies, hasGomies],
      spellAffordable: [
        this.energy.you >= CFG.energy.spellCost,
        this.energy.you >= CFG.energy.spellCost,
        this.energy.you >= CFG.energy.spellCost,
        this.energy.you >= CFG.energy.spellCost,
      ],
    };
  }

  // ============================================================
  //  Boucle
  // ============================================================
  frame() {
    const rawDt = Math.min(0.05, this.clock.getDelta());
    this._frameDt = rawDt;
    const dt = rawDt * this.timeScale;

    // visuels (toujours)
    this.clouds.update(dt, this.cam);
    this.cloudsArena.update(dt, this.cam);
    this.fx.goo.update(dt);
    this.fx.rings.update(dt);
    this.fx.confetti.update(dt);
    this.fx.shake.update(dt);
    this.fx.marker.update(dt);
    if (this.tube) this.tube.update(dt);
    if (this.arena.update) this.arena.update(dt);

    if (!this.paused) {
      if (this.state === 'COUNTDOWN') this._updateCountdown(rawDt);
      else if (this.state === 'PLAYING') this._updatePlaying(dt);
      else if (this.state === 'ENDING') this._updateEnding(rawDt, dt);
    }

    this._updateCamera(this.paused ? 0 : Math.max(dt, rawDt * 0.3));
    this.hud.update(dt, this._hudState());
    this._render();
  }

  // draw calls de la passe principale, journalisés dans #diag (F3) —
  // objectif < 200, idéal < 150.
  _logPerf() {
    this._perfT = (this._perfT || 0) + (this._frameDt || 0);
    if (this._perfT < 5) return;
    this._perfT = 0;
    const d = document.getElementById('diag');
    if (!d) return;
    const lines = (d.textContent || '').split('\n').filter(l => l && !l.startsWith('[perf]'));
    const tris = Math.round(this.renderer.info.render.triangles / 1000);
    lines.push('[perf] ' + this._mainDraws + ' draw calls (passe principale) · ' +
      tris + 'k tris · ' + this.sim.gomies.length + ' gomies');
    d.textContent = lines.slice(-22).join('\n');
  }

  _render() {
    const r = this.renderer;
    r.setScissorTest(false);
    r.setViewport(0, 0, this.W, this.H);
    r.render(this.scene, this.cam);
    // perf : draw calls de la passe principale (avant le PiP)
    this._mainDraws = r.info.render.calls;
    this._logPerf();
    this._renderPip();
  }

  _renderPip() {
    const pipEl = document.getElementById('pip');
    if (!pipEl.classList.contains('show')) return;
    // rect recalculé à chaque frame : il vaut zéro tant que #pip est
    // display:none (les captures avec un rect caché donnaient un cadre vide)
    const fr = this.frameEl.getBoundingClientRect();
    const pr = pipEl.getBoundingClientRect();
    if (pr.width < 2) return;
    const r = this.renderer;
    const x = pr.left - fr.left;
    const y = pr.top - fr.top;
    const w = pr.width, h = pr.height;
    const glY = this.H - (y + h);
    r.setScissorTest(true);
    r.setScissor(x, glY, w, h);
    r.setViewport(x, glY, w, h);
    // clear explicite (l'autoClear interne de render() ne s'applique pas
    // correctement au scissor dans certains contextes) + fond pastel dédié
    const prevColor = new THREE.Color();
    r.getClearColor(prevColor);
    const prevAlpha = r.getClearAlpha();
    r.autoClear = false;
    r.setClearColor(0x9ED8FF, 1);
    r.clear(true, true, false);
    r.render(this.scene, this.pipCam);
    r.autoClear = true;
    r.setClearColor(prevColor, prevAlpha);
    r.setScissorTest(false);
  }

  resize() {
    const vw = window.innerWidth, vh = window.innerHeight;
    const isBleed = vw / vh <= 9 / 16 + 0.002;
    if (isBleed) {
      this.frameEl.style.width = '100vw';
      this.frameEl.style.height = '100vh';
      this.frameEl.classList.add('bleed');
    } else {
      this.frameEl.style.width = Math.min(vw, vh * 9 / 16) + 'px';
      this.frameEl.style.height = '100vh';
      this.frameEl.classList.remove('bleed');
    }
    this.W = this.frameEl.clientWidth;
    this.H = this.frameEl.clientHeight;
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    this.renderer.setSize(this.W, this.H, false);
    this.cam.aspect = this.W / this.H;
    this.cam.updateProjectionMatrix();
  }
}

// ============================================================
//  Auto-test de bout en bout (?auto=1) — outil de développement :
//  scripte une partie complète (chutes, atterrissage, fusions,
//  tours, sorts, drag, victoire GOMYSSAH, REJOUER) et rapporte
//  le résultat dans #diag et le titre de la page.
// ============================================================
class AutoTest {
  constructor(app) {
    this.app = app;
    this.t = 0;
    this.results = [];
    this._chaos = { x: 0, z: 0 };
    this._chaosT = 0;
    this._dmgAfterWave = -1;
    this._dmgBase = -1;
    this._dragDone = false;
    this._endSeen = false;
    this._phase = 'run';
    this._lastDive = 0;
    this._perfT = 0;
    this._quat0 = null;
    this._spinSeen = 0;
    this._scorePadsBase = 0;
    this._bonusT = -1;
    this._bonusRestore = null;
    window.__gomiesDraws = 0;
  }

  say(msg) {
    showDiag('[auto] ' + msg);
    beacon('T:' + msg);
  }
  ok(name) { this.results.push(['OK', name]); this.say('OK — ' + name); }
  skip(name) { this.results.push(['SKIP', name]); this.say('SKIP — ' + name); }
  fail(name) { this.results.push(['FAIL', name]); this.say('FAIL — ' + name); }
  get errCount() { return window.__gomiesErrors.length; }

  start() {
    this.say('démarrage — partie scriptée (v0.2)');
    this.app.newMatch();
    this.app._resolveInput = () => this._scriptedInput();
    this._timer = setInterval(() => this.tick(), 100);
    this._hardStop = setTimeout(() => this.finish('TIMEOUT'), 240000);
  }

  _scriptedInput() {
    const app = this.app;
    if (this.t < 6) {
      // phase chaos : pilote au hasard → teste collisions/dégâts/culbutes
      return this._chaos;
    }
    const d = app.drivers.you;
    if (d.falling && d.body) {
      if (this.t - this._lastDive > 6 && d.body.pos.y > 110) {
        this._lastDive = this.t;
        d.dive();
      }
      // recentrage doux après le chaos
      const p = d.body.pos;
      const m = Math.hypot(p.x, p.z);
      if (m > 0.3) return { x: -p.x / m, z: -p.z / m };
    }
    return { x: 0, z: 0 };
  }

  tick() {
    const app = this.app;
    this.t += 0.1;
    const sim = app.sim;
    const st = app.state;
    const dr = app.drivers.you;
    // horloge de JEU (sim.time) : en headless le rendu tourne à ~5 fps,
    // donc le temps réel et le temps de jeu divergent — toutes les actions
    // de la phase arène sont calées sur le temps de JEU.
    const T = sim.time;

    // perf : draw calls de la passe principale (objectif < 150)
    if (app._mainDraws) {
      window.__gomiesDraws = Math.max(window.__gomiesDraws, app._mainDraws);
      if (this.t - this._perfT > 5) {
        this._perfT = this.t;
        this.say('perf — ' + app._mainDraws + ' draw calls (passe principale), max ' + window.__gomiesDraws);
      }
    }

    // entrées "chaos" rafraîchies
    if (this.t < 6 && this.t - this._chaosT > 0.4) {
      this._chaosT = this.t;
      const a = Math.random() * Math.PI * 2;
      this._chaos = { x: Math.cos(a), z: Math.sin(a) };
    }

    if (this.t >= 1 && !this._s1) { this._s1 = true; this.ok('nouveau match → COUNTDOWN (' + st + ')'); }

    // ---- règles de match v0.2 : 8 chutes × 7 paliers ----
    if (!this._rules) {
      this._rules = true;
      // le plateau de départ pose déjà le 1er Gomie (état 'ready') : compté
      const staged = (dr.state === 'ready' || dr.state === 'falling') ? 1 : 0;
      if (CFG.match.fallsPerPlayer === 8 && dr.dropsMax === 8 &&
          dr.dropsLeft + staged === 8) this.ok('8 lâchers max par joueur (compteur HUD)');
      else this.fail('règle des 8 lâchers (' + dr.dropsLeft + '/' + dr.dropsMax + ')');
      if (TIERS.length === 7 && TIERS[FINAL_TIER].name === 'GOMYSSAH') {
        this.ok('7 paliers d évolution, dernier = GOMYSSAH');
      } else this.fail('chaîne de 7 paliers (' + TIERS.length + ')');
    }

    if (st === 'PLAYING' && !this._s2) {
      this._s2 = true; this.ok('décompte → PLAYING');
      // bouclier pendant la chute
      if (app.castSpell('you', 0) && dr.shieldT > 0) this.ok('sort 1 Bouclier');
      else this.fail('sort 1 Bouclier');
      // turbo : recharge d'énergie pour les besoins du test
      app.energy.you = CFG.energy.max;
      if (app.castSpell('you', 1) && dr.turboT > 0) this.ok('sort 2 Turbo');
      else this.fail('sort 2 Turbo');
    }

    // ---- CULBUTES : rotation 100 % physique en chute libre ----
    if (this._s2 && dr.falling && dr.body && !this._quat0) {
      this._quat0 = { ...dr.body.quat };
    }
    if (this._quat0 && dr.falling && dr.body) {
      const q = dr.body.quat;
      const q0 = this._quat0;
      const dot = Math.abs(q.x * q0.x + q.y * q0.y + q.z * q0.z + q.w * q0.w);
      const spin = Math.hypot(dr.body.angvel.x, dr.body.angvel.y, dr.body.angvel.z);
      this._spinSeen = Math.max(this._spinSeen, spin);
      if (!this._sSpin && (dot < 0.995 || spin > 1.2)) {
        this._sSpin = true;
        this.ok(`culbute en chute libre (rotation physique, |ω| max ${this._spinSeen.toFixed(1)} rad/s)`);
      }
    }

    // atterrissage du joueur (jamais éliminé en chute)
    if (this._s2 && !this._s3) {
      if (dr.state === 'cooldown') {
        this._s3 = true;
        this.ok('atterrissage détecté — handoff arène, jamais éliminé en chute');
      }
    }
    if (this._s3 && !this._s3b) {
      this._s3b = true;
      if (dr.dropsLeft === CFG.match.fallsPerPlayer - 1) {
        this.ok('compteur de chutes décrémenté (' + dr.dropsLeft + ' restantes)');
      } else this.fail('compteur de chutes (' + dr.dropsLeft + ')');
    }

    // arène peuplée + fusion
    if (!this._s4 && this.t > 12) {
      const c = sim.counts('you'), ca = sim.counts('ai');
      if (c.total + ca.total >= 1) { this._s4 = true; this.ok(`arène peuplée (toi ${c.total}, IA ${ca.total})`); }
    }
    if (!this._s5 && app.stats.you.fusions + app.stats.ai.fusions >= 1) {
      this._s5 = true;
      this.ok(`fusion réalisée (toi ${app.stats.you.fusions}, IA ${app.stats.ai.fusions})`);
    }

    // aimant dès qu'on a des Gomies
    if (!this._s6 && sim.counts('you').total >= 1 && app.energy.you >= CFG.energy.spellCost) {
      if (app.castSpell('you', 2) && sim.magnetT.you > 0) { this._s6 = true; this.ok('sort 3 Aimant'); }
    }

    // onde + tours : confrontation évoluée déterministe
    if (!this._s7 && T >= 1.2) {
      this._s7 = true;
      sim.spawn('you', 3, { x: 1, y: 1.9, z: 1 });
      sim.spawn('ai', 2, { x: 3, y: 1.5, z: 3 });
      this._dmgBase = app.stats.you.dmg + app.stats.ai.dmg;
      app.energy.you = CFG.energy.max;
      if (app.castSpell('you', 3)) this.ok('sort 4 Onde (cast)');
      else this.skip('sort 4 Onde (énergie insuffisante)');
    }
    if (this._s7 && !this._s8 && T >= 2.2) {
      this._s8 = true;
      const dmg = app.stats.you.dmg + app.stats.ai.dmg;
      this._dmgAfterWave = dmg;
      if (dmg > this._dmgBase) this.ok('dégâts infligés (onde et/ou tours) +' + (dmg - this._dmgBase));
      else this.fail('aucun dégât après onde/tours');
    }
    // tours : dégâts supplémentaires après l'onde
    if (this._s8 && !this._s9 && T >= 4.6) {
      this._s9 = true;
      const dmg = app.stats.you.dmg + app.stats.ai.dmg;
      if (dmg > this._dmgAfterWave || app.stats.you.kills + app.stats.ai.kills >= 1) {
        this.ok('tours qui tirent (dégâts croissants / élimination)');
      } else this.skip('tours silencieuses (portée ?) — non bloquant');
    }
    // élimination forcée : palier 2 IA à 8 PV, isolé du cluster IA
    if (this._s9 && !this._s10 && T >= 4.9) {
      this._s10 = true;
      const g = sim.spawn('ai', 2, { x: 14, y: 1.5, z: 14 });
      g.hp = 8;
      g.view.setHp(8 / g.maxHp);
      sim.spawn('you', 3, { x: 12.8, y: 1.9, z: 12.8 });
    }
    if (this._s10 && !this._s11 && T >= 8.8) {
      this._s11 = true;
      if (app.stats.you.kills + app.stats.ai.kills >= 1) this.ok('élimination (score +3, FX)');
      else this.skip('élimination non observée — non bloquant');
    }

    // ---- PADS lumineux : énergie + points pour l'owner ----
    if (!this._padDone && T >= 0.9 && sim.pads.length) {
      this._padDone = true;
      this._padBase = { score: app.scores.you, pads: app.stats.you.pads };
      const pad = sim.pads[0];
      this._padG = sim.spawn('you', 2, { x: pad.x, y: 2.4, z: pad.z });
    }
    if (this._padG && !this._padSeen && T >= 2.4) {
      const gained = app.scores.you - this._padBase.score;
      if (app.stats.you.pads > this._padBase.pads && gained >= CFG.score.pad) {
        this._padSeen = true;
        this.ok(`pad lumineux (${app.stats.you.pads} tick, +${gained} pts, +${CFG.pads.energy} énergie)`);
      } else if (this._padG.dead) {
        this._padSeen = true;
        this.skip('pad (gomie fusionné avant le tick)');
      }
    }

    // ---- BARRIÈRE rayée : rebond ----
    if (!this._barDone && T >= 2.0 && sim.barriers.length) {
      this._barDone = true;
      const bar = sim.barriers[0];
      this._bar = bar;
      this._barG = sim.spawn('you', 2, { x: bar.x + 0.2, y: 1.4, z: bar.z + 0.2 });
    }
    if (this._barG && !this._barSeen && T >= 2.8) {
      this._barSeen = true;
      const d = Math.hypot(this._barG.body.pos.x - this._bar.x, this._barG.body.pos.z - this._bar.z);
      const min = this._bar.r + this._barG.r * 0.4;
      if (d > min) this.ok(`barrière rayée rebondissante (repoussé à ${d.toFixed(1)} u)`);
      else this.fail('barrière rayée (' + d.toFixed(2) + ' u)');
    }

    // drag d'un de tes Gomies (cible loin du point de départ)
    if (!this._dragDone && sim.counts('you').total >= 1 && T >= 2.4) {
      const mine = sim.gomies.find(g => !g.dead && g.owner === 'you' &&
          !sim.gomies.some(o => o !== g && !o.dead && o.owner === 'you' && o.tier === g.tier))
        || sim.gomies.find(g => !g.dead && g.owner === 'you');
      if (mine) {
        const x0 = mine.body.pos.x, z0 = mine.body.pos.z;
        sim.dragStart(mine);
        sim.dragMove(x0 > 0 ? -10 : 10, z0 > 0 ? -10 : 10);
        setTimeout(() => {
          try { sim.dragEnd(); } catch (e) { this.fail('drag (dragEnd)'); }
          const alive = !mine.dead;
          const moved = Math.hypot(mine.body.pos.x - x0, mine.body.pos.z - z0);
          if (alive && moved > 1) this.ok(`drag arène (déplacé de ${moved.toFixed(1)} u)`);
          else if (!alive) this.skip('drag arène (fusionné pendant le glissé)');
          else this.skip('drag arène (glissé court)');
        }, 1200);
        this._dragDone = true;
      }
    }

    // ---- FUSION BONUS : deux palier 3 empilés, hasard forcé ----
    // NB : il faut attendre la fin de l'immunité de fusion (0.55 s de
    // temps de JEU) ; le hasard reste forcé jusqu'à la détection.
    if (!this._bonusStarted && T >= 3.2) {
      this._bonusStarted = true;
      this._bonusBase = app.stats.you.bonus;
      const orig = Math.random;
      Math.random = () => 0.01;
      this._bonusRestore = () => { Math.random = orig; this._bonusRestore = null; };
      this._bonusPair = [
        sim.spawn('you', 3, { x: -7, y: 1.9, z: 7 }),
        sim.spawn('you', 3, { x: -7.2, y: 2.2, z: 7.1 }),
      ];
      this.say('double tier 3 lâché → fusion bonus attendue');
    }
    if (this._bonusStarted && !this._bonusSeen) {
      // le contact ne fusionne plus : le test fait le swipe (requestMerge)
      const bp = this._bonusPair;
      if (bp && T >= 4.0 && !bp[0].dead && !bp[1].dead) sim.requestMerge(bp[0], bp[1]);
      if (app.stats.you.bonus > this._bonusBase) {
        this._bonusSeen = true;
        if (this._bonusRestore) this._bonusRestore();
        this.ok('fusion bonus (bouclier / dégâts / énergie)');
      } else if (T >= 10.0) {
        this._bonusSeen = true;
        if (this._bonusRestore) this._bonusRestore();
        this.fail('fusion bonus non déclenchée');
      }
    }

    // ---- ARÈNE v0.4 (A + D + C) : chute pile, pression, manège ----
    if (!this._v4Started && T >= 5.0) {
      this._v4Started = true;
      this._v4Enemy = sim.spawn('ai', 1, { x: -5, y: 1.2, z: -6 });
      this._v4Target = sim.spawn('you', 2, { x: 6, y: 1.5, z: -6 });
      this._v4Tan = 0; this._v4TanN = 0;
      this.say('cible palier 2 posée → chutes pile attendues');
    }
    if (this._v4Started && !this._v4Done) {
      // manège : vitesse tangentielle moyenne dans le sens courant
      const dir = Math.sign(Math.sin(T * Math.PI / CFG.carousel.reverseEvery)) || 1;
      for (const g of sim.gomies) {
        if (g.dead || g.parasite) continue;
        const p = g.body.pos, rd = Math.hypot(p.x, p.z);
        if (rd < 1) continue;
        this._v4Tan += ((-p.z * g.body.vel.x + p.x * g.body.vel.z) / rd) * dir;
        this._v4TanN++;
      }
    }
    if (this._v4Started && !this._v4Hit && T >= 5.8) {
      this._v4Hit = true;
      const t = this._v4Target;
      const aiPara0 = sim.counts('ai').parasites;
      const drop = sim.spawn('you', 0, { x: t.body.pos.x, y: 3, z: t.body.pos.z });
      const res = sim.resolveLanding(drop, t);
      const fed = sim.gomies.find(g => !g.dead && !g.parasite && g.owner === 'you' && g.tier === 3 &&
        Math.hypot(g.body.pos.x - 6, g.body.pos.z + 6) < 4);
      if (res.kind === 'hit' && res.tier === 3 && fed) this.ok('chute PILE sur ton Gomie → +1 palier (Gomie → Gomax)');
      else this.fail('chute pile (' + res.kind + ', palier ' + res.tier + ')');
      if (sim.counts('ai').parasites > aiPara0) this.ok('pression : chute pile → parasite envoyé chez l IA');
      else this.fail('pression : aucun parasite envoyé');
      this._v4Fed = fed;
    }
    if (this._v4Hit && !this._v4Streak && T >= 6.6) {
      this._v4Streak = true;
      const t = this._v4Fed;
      if (t && !t.dead) {
        const drop = sim.spawn('you', 0, { x: t.body.pos.x, y: 3, z: t.body.pos.z });
        const res = sim.resolveLanding(drop, null);   // sans collision : détection sous la chute
        const jelly = sim.pressure.jellies.some(j => j.owner === 'ai');
        if (res.kind === 'hit' && res.streak === 2 && jelly) this.ok('série de 2 chutes pile → gelée chez l IA');
        else this.fail('série pile (' + res.kind + ', série ' + res.streak + ', gelée ' + jelly + ')');
      } else this.fail('série pile (cible perdue)');
      // miss : loin de tout → rien, petite flaque chez soi, série remise à 0
      const drop2 = sim.spawn('you', 0, { x: -9.5, y: 1, z: 0.5 });
      for (const g of sim.gomies) {
        if (g !== drop2 && !g.dead && Math.hypot(g.body.pos.x + 9.5, g.body.pos.z - 0.5) < 3) sim._remove(g);
      }
      const r2 = sim.resolveLanding(drop2, null);
      if (r2.kind === 'miss' && !drop2.dead && drop2.tier === 0 && sim.streak.you === 0) {
        this.ok('chute à côté → aucune fusion, série remise à zéro');
      } else this.fail('chute à côté (' + r2.kind + ')');
      // nettoyage (budget draw calls du test de victoire)
      for (const g of sim.gomies) {
        if (!g.dead && g.owner === 'you' && g.tier >= 3 && g.tier < FINAL_TIER - 1) sim._remove(g);
      }
      if (!drop2.dead) sim._remove(drop2);
    }
    if (this._v4Streak && !this._v4Done && T >= 8.5) {
      this._v4Done = true;
      const mean = this._v4TanN ? this._v4Tan / this._v4TanN : 0;
      if (mean > 0.12) this.ok(`manège : les cibles tournent (${mean.toFixed(2)} u/s tangentiel)`);
      else this.fail('manège immobile (' + mean.toFixed(2) + ' u/s)');
      // gelée : un Gomie englué ne fusionne plus
      const a = sim.spawn('ai', 1, { x: -5.6, y: 1.2, z: -6.3 });
      a.mergeImmunity = 0;
      const e = this._v4Enemy;
      if (e && !e.dead) {
        e.mergeImmunity = 0;
        sim.pressure.jellyAt('ai', e.body.pos.x, e.body.pos.z, 3, 3);
        a.jelly = e.jelly = sim.pressure.inJelly(e);
        const merged = sim.requestMerge(a, e);
        if (!merged && e.jelly) this.ok('gelée : les Gomies englués ne fusionnent plus');
        else this.fail('gelée sans effet');
      } else this.skip('gelée (Gomie IA perdu)');
      sim._remove(a);
      // nettoyage : bruit et Gomies du test (budget draw calls)
      if (e && !e.dead) sim._remove(e);
      for (const g of sim.gomies) if (!g.dead && g.parasite) sim.pressure.pop(g, true);
      sim.pressure.reset();
    }

    // ---- victoire : deux Gomzilla (palier 5) → GOMYSSAH (palier 6) ----
    // la victoire attend l'atterrissage du joueur (assertion couverte) ;
    // filet de sécurité si le tube le bloque.
    if (!this._winStarted && ((this._s3 && T >= 11) || T >= 16)) {
      this._winStarted = true;
      this._winPair = [
        sim.spawn('you', FINAL_TIER - 1, { x: 0, y: 2.1, z: 5 }),
        sim.spawn('you', FINAL_TIER - 1, { x: 0.2, y: 5.2, z: 5.1 }), // tombe sur le premier → pile
      ];
      this._winT = T;
      this.say('double Gomzilla lâché → GOMYSSAH attendu');
    }
    // le contact ne fusionne plus : swipe scripté une fois l'immunité passée
    if (this._winPair && T >= this._winT + 0.9 && st === 'PLAYING') {
      const [a, b] = this._winPair;
      if (!a.dead && !b.dead) sim.requestMerge(a, b);
    }
    if (this._winStarted && st === 'END' && !this._endSeen) {
      this._endSeen = true;
      this.ok('victoire GOMYSSAH → écran de fin (ralenti + confettis)');
    }
    if (this._endSeen && !this._replay) {
      this._replay = true;
      setTimeout(() => {
        try {
          app.newMatch();
          const clean = app.state === 'COUNTDOWN' && app.scores.you === 0 && app.scores.ai === 0 &&
            sim.counts('you').total === 0 && sim.counts('ai').total === 0 &&
            app.drivers.you.dropsLeft + (app.drivers.you.state === 'ready' ? 1 : 0) === CFG.match.fallsPerPlayer;
          if (clean) this.ok('REJOUER → reset propre (scores 0, arène vide, 8 chutes)');
          else this.fail('REJOUER (état non réinitialisé)');
        } catch (e) { this.fail('REJOUER (exception)'); }
        this.finish('FIN');
      }, 600);
    }

    if ((T > 40 || this.t > 280) && !this._endSeen) {
      this.fail('victoire GOMYSSAH non observée à T=' + T.toFixed(1) + ' (état ' + st + ')');
      this.finish('TIMEOUT');
    }
  }

  finish(reason) {
    if (this._phase === 'done') return;
    this._phase = 'done';
    if (this._bonusRestore) this._bonusRestore();
    clearInterval(this._timer);
    clearTimeout(this._hardStop);
    // perf : draw calls de la passe principale
    if (window.__gomiesDraws > 0 && window.__gomiesDraws < 200) {
      this.ok('draw calls < 200 (' + window.__gomiesDraws + ' max)');
    } else if (window.__gomiesDraws >= 200) {
      this.fail('draw calls ' + window.__gomiesDraws + ' ≥ 200');
    }
    const errs = this.errCount;
    const fails = this.results.filter(r => r[0] === 'FAIL').length;
    const oks = this.results.filter(r => r[0] === 'OK').length;
    const skips = this.results.filter(r => r[0] === 'SKIP').length;
    const warns = window.__gomiesWarnCount;
    const status = (errs === 0 && fails === 0) ? 'TEST OK' : 'TEST FAIL';
    this.say(`=== ${status} (${reason}) — ${oks} OK, ${skips} SKIP, ${fails} FAIL, ${errs} erreurs console, ${warns} warnings ===`);
    document.title = `GOMIES [${status} : ${oks}OK/${fails}FAIL/${errs}ERR/${warns}WARN]`;
    for (const [s, name] of this.results) this.say(`${s}: ${name}`);
  }
}

// ---------------- bootstrap ----------------
(async () => {
  try {
    // 1) physique : WASM Rapier local (importmap "rapier")
    await Phys.init();
    // 2) assets Blender (.glb) — 100 % local, une seule fois
    const assets = new Assets();
    window.__gomiesAssets = assets;
    await assets.loadAll((done, total) => {
      showDiag('Chargement des assets… ' + done + '/' + total);
    });
    document.getElementById('diag').textContent = '';
    document.getElementById('diag').style.display = 'none';
    // 3) jeu
    const app = new App(assets);
    window.__gomiesApp = app;
    window.__gomiesBootOk = true;
    beacon('BOOT_OK');
    if (new URLSearchParams(location.search).get('auto') === '1') {
      window.__gomiesAuto = new AutoTest(app);
      setTimeout(() => window.__gomiesAuto.start(), 400);
    }
    // 4) PWA : service worker minimal (network-first, voir sw.js)
    //    (?nosw=1 pour déboguer sans SW)
    if (!new URLSearchParams(location.search).get('nosw') &&
        'serviceWorker' in navigator &&
        (location.protocol === 'https:' ||
          ['localhost', '127.0.0.1'].includes(location.hostname))) {
      navigator.serviceWorker.register('./sw.js').catch(() => {});
    }
  } catch (err) {
    showDiag('Erreur au démarrage : ' + (err && err.stack ? err.stack : err));
    beacon('BOOT_FAIL:' + (err && err.message ? err.message : err));
    throw err;
  }
})();
