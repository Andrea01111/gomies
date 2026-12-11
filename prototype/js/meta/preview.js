// ============================================================
// GOMIES — meta/preview.js : Gomie 3D de vitrine (accueil, profil,
// collection). Petit renderer dédié, rendu UNIQUEMENT quand un écran
// méta est visible (zéro coût pendant la partie). Réutilise le vrai
// modèle GLB et le matériau gummy du jeu (gomie.js).
// ============================================================
import * as THREE from 'three';
import { Gomie } from '../gomie.js';
import { SKINS } from './catalog.js';

export class GomiePreview {
  constructor(assets) {
    this.assets = assets;
    this.canvas = document.createElement('canvas');
    this.canvas.className = 'metaPreview';
    this.renderer = new THREE.WebGLRenderer({ canvas: this.canvas, antialias: true, alpha: true });
    this.renderer.setPixelRatio(Math.min(2, window.devicePixelRatio || 1));
    this.renderer.outputColorSpace = THREE.SRGBColorSpace;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.renderer.toneMappingExposure = 1.2;
    this.scene = new THREE.Scene();
    this.cam = new THREE.PerspectiveCamera(32, 1, 0.1, 50);
    this.cam.position.set(0, 1.3, 6.2);
    this.cam.lookAt(0, 0.35, 0);
    this.scene.add(new THREE.HemisphereLight(0xCFEFFF, 0x6B4FA0, 1.6));
    const sun = new THREE.DirectionalLight(0xFFF2DD, 2.4);
    sun.position.set(2.5, 4, 3.5);
    this.scene.add(sun);
    // socle bonbon
    const pedestal = new THREE.Mesh(
      new THREE.CylinderGeometry(1.15, 1.25, 0.22, 40),
      new THREE.MeshToonMaterial({ color: 0xFFF6E9 }));
    pedestal.position.y = -0.98;
    this.scene.add(pedestal);
    const rim = new THREE.Mesh(new THREE.TorusGeometry(1.2, 0.06, 8, 48),
      new THREE.MeshBasicMaterial({ color: 0x35E0FF }));
    rim.rotation.x = -Math.PI / 2; rim.position.y = -0.86;
    this.scene.add(rim);

    this.gomie = null;
    this.key = '';
    this.t = 0;
    this.spinY = 0;
    this.drag = null;
    this.running = false;
    this._last = 0;
    this._bindDrag();
  }

  // Applique les cosmétiques équipés (recrée le Gomie si besoin).
  setLook(colorId, accId) {
    const key = colorId + '|' + accId;
    if (key === this.key && this.gomie) return;
    this.key = key;
    if (this.gomie) this.gomie.dispose();
    const color = SKINS.find(s => s.id === colorId)?.hex ?? 0x2FA8FF;
    const acc = SKINS.find(s => s.id === accId)?.asset;
    const g = new Gomie(this.scene, 'you', 0, this.assets, { candy: color });
    g.ownerRing.visible = false;
    g.hpRing.visible = false;
    g.shell.visible = false;               // vitrine : sans le contour d'équipe
    if (acc) { g.accessory = this.assets.get(acc); g.squash.add(g.accessory); }
    g.root.position.y = -0.05;
    this.gomie = g;
    g.squashKick(0.5); g.wobble(0.6);       // petit « boing » à chaque changement
  }

  mount(container) {
    if (this.canvas.parentElement !== container) container.appendChild(this.canvas);
    this._resize();
    this.start();
  }

  _resize() {
    const r = this.canvas.parentElement?.getBoundingClientRect();
    if (!r || !r.width || !r.height) return;
    if (r.width === this._w && r.height === this._h) return;
    this._w = r.width; this._h = r.height;
    this.renderer.setSize(r.width, r.height, false);
    this.cam.aspect = r.width / r.height;
    this.cam.updateProjectionMatrix();
  }

  _bindDrag() {
    const c = this.canvas;
    c.addEventListener('pointerdown', (e) => { this.drag = { x: e.clientX, s: this.spinY }; c.setPointerCapture(e.pointerId); });
    c.addEventListener('pointermove', (e) => { if (this.drag) this.spinY = this.drag.s + (e.clientX - this.drag.x) * 0.012; });
    c.addEventListener('pointercancel', () => { this.drag = null; });
    c.addEventListener('pointerup', (e) => {
      if (this.drag && Math.abs(e.clientX - this.drag.x) < 6 && this.gomie) { this.gomie.squashKick(0.7); this.gomie.wobble(1); }
      this.drag = null;
    });
  }

  start() {
    if (this.running) return;
    this.running = true;
    this._last = performance.now();
    const loop = () => {
      if (!this.running) return;
      const now = performance.now();
      const dt = Math.min(0.05, (now - this._last) / 1000);
      this._last = now;
      this.t += dt;
      if (!this.drag) this.spinY += dt * 0.5;
      if (this.gomie) {
        const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), Math.sin(this.spinY) * 0.9);
        this.gomie.tick(dt, { mode: 'arena', quat: q, vx: Math.cos(this.t * 2) * 0.4 });
        this.gomie.root.position.y = -0.05 + Math.abs(Math.sin(this.t * 2.2)) * 0.08;
      }
      if (this.canvas.parentElement && this.canvas.offsetParent !== null) {
        this._resize();
        this.renderer.render(this.scene, this.cam);
      }
      this._raf = requestAnimationFrame(loop);
    };
    this._raf = requestAnimationFrame(loop);
  }

  stop() { this.running = false; cancelAnimationFrame(this._raf); }
}
