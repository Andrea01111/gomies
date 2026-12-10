// ============================================================
// GOMIES — visuals : toon shading, ciel, nuages, outlines, FX
// ============================================================
import * as THREE from 'three';
import { COLORS, CFG } from './config.js';
import { Rng, clamp, lerp } from './utils.js';

// ---------- gradientMap toon 3 marches ----------
export const gradientMap = (() => {
  const data = new Uint8Array([
    90, 90, 90, 255,
    165, 165, 165, 255,
    255, 255, 255, 255,
  ]);
  const tex = new THREE.DataTexture(data, 3, 1, THREE.RGBAFormat);
  tex.minFilter = THREE.NearestFilter;
  tex.magFilter = THREE.NearestFilter;
  tex.generateMipmaps = false;
  tex.needsUpdate = true;
  return tex;
})();

// matériaux toon mis en cache par couleur hex
const _toonCache = new Map();
export function toonMat(color) {
  const key = color;
  if (!_toonCache.has(key)) {
    _toonCache.set(key, new THREE.MeshToonMaterial({ color, gradientMap }));
  }
  return _toonCache.get(key);
}

// coquille d'outline (encre foncée, BackSide)
export const outlineMat = new THREE.MeshBasicMaterial({
  color: COLORS.ink, side: THREE.BackSide, fog: true,
});
export function addOutline(mesh, scale = 1.055) {
  const o = new THREE.Mesh(mesh.geometry, outlineMat);
  o.scale.setScalar(scale);
  o.raycast = () => {}; // jamais pickable
  mesh.add(o);
  return o;
}

// matériaux additifs glow mis en cache
const _glowCache = new Map();
export function glowMat(color, opacity = 0.5) {
  const key = color + '_' + opacity;
  if (!_glowCache.has(key)) {
    _glowCache.set(key, new THREE.MeshBasicMaterial({
      color, transparent: true, opacity,
      blending: THREE.AdditiveBlending, depthWrite: false, fog: false,
      side: THREE.DoubleSide,
    }));
  }
  return _glowCache.get(key);
}

// ---------- drapeaux qui flottent (vague sinusoïdale) ----------
// Le matériau porte son uniform uTime : js/arena.js l'anime chaque frame.
export function wavePatch(mat) {
  const uTime = { value: 0 };
  mat._uTime = uTime;
  mat.onBeforeCompile = (shader) => {
    shader.uniforms.uTime = uTime;
    shader.vertexShader = 'uniform float uTime;\n' + shader.vertexShader.replace(
      '#include <begin_vertex>',
      `vec3 transformed = vec3( position );
       float ph = position.x * 0.9 + position.y * 0.35;
       transformed.z += sin(uTime * 3.4 + ph) * 0.16;
       transformed.y += sin(uTime * 2.1 + ph * 1.4) * 0.05;`
    );
  };
  mat.customProgramCacheKey = () => 'flagwave';
  return mat;
}

// ---------- dôme de ciel BLEU VIF (référence tube2/Arène) ----------
export function makeSky() {
  const geo = new THREE.SphereGeometry(760, 24, 16);
  const mat = new THREE.ShaderMaterial({
    side: THREE.BackSide,
    depthWrite: false,
    fog: false,
    uniforms: {
      cTop: { value: new THREE.Color(CFG.render.skyTop) },
      cMid: { value: new THREE.Color(CFG.render.skyMid) },
      cBot: { value: new THREE.Color(CFG.render.skyBot) },
    },
    vertexShader: `
      varying vec3 vP;
      void main(){ vP = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`,
    fragmentShader: `
      varying vec3 vP;
      uniform vec3 cTop; uniform vec3 cMid; uniform vec3 cBot;
      void main(){
        float h = normalize(vP).y;
        vec3 c = h > 0.0 ? mix(cMid, cTop, pow(h, 0.8)) : mix(cMid, cBot, pow(-h, 0.55));
        gl_FragColor = vec4(c, 1.0);
        #include <colorspace_fragment>
      }`,
  });
  const m = new THREE.Mesh(geo, mat);
  m.renderOrder = -20;
  return m;
}

// ---------- nuages sprites (texture canvas) ----------
export function makeCloudTexture() {
  const c = document.createElement('canvas');
  c.width = 256; c.height = 144;
  const x = c.getContext('2d');
  const rng = new Rng(777);
  x.clearRect(0, 0, 256, 144);
  for (let i = 0; i < 9; i++) {
    const cx = 40 + rng.range(0, 176);
    const cy = 60 + rng.range(-26, 26);
    const r = 20 + rng.range(0, 30);
    const g = x.createRadialGradient(cx, cy, 2, cx, cy, r);
    g.addColorStop(0, 'rgba(255,255,255,0.95)');
    g.addColorStop(0.65, 'rgba(255,255,255,0.55)');
    g.addColorStop(1, 'rgba(255,255,255,0)');
    x.fillStyle = g;
    x.beginPath(); x.arc(cx, cy, r, 0, Math.PI * 2); x.fill();
  }
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
}

export class Clouds {
  constructor(scene, tex, opts = {}) {
    const {
      count = 16, rMin = 16, rMax = 46, yMin = 40, yMax = 300,
      sMin = 8, sMax = 17, drift = 0.02,
    } = opts;
    const rng = new Rng(opts.seed || 42);
    const mat = new THREE.MeshBasicMaterial({
      map: tex, transparent: true, opacity: 0.85, depthWrite: false, fog: false,
      side: THREE.DoubleSide,
    });
    // InstancedMesh billboard : 1 draw pour toutes les instances
    const geo = new THREE.PlaneGeometry(1, 1);
    this.mesh = new THREE.InstancedMesh(geo, mat, count);
    this.mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    this.mesh.raycast = () => {};
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = 5;
    scene.add(this.mesh);
    this.items = [];
    for (let i = 0; i < count; i++) {
      const r = rng.range(rMin, rMax);
      this.items.push({
        r, a: rng.angle(),
        y: rng.range(yMin, yMax),
        w: rng.range(sMin, sMax), h: 0,
        speed: rng.range(drift * 0.4, drift * 1.5),
      });
      this.items[i].h = this.items[i].w * rng.range(0.45, 0.62);
    }
    this._m4 = new THREE.Matrix4();
    this._q = new THREE.Quaternion();
    this._s = new THREE.Vector3();
    this._p = new THREE.Vector3();
    this._t = 0;
  }
  update(dt, camera) {
    this._t += dt;
    const camQ = (camera && camera.quaternion) ? camera.quaternion : null;
    for (let i = 0; i < this.items.length; i++) {
      const it = this.items[i];
      it.a += it.speed * dt;
      this._p.set(Math.cos(it.a) * it.r, it.y, Math.sin(it.a) * it.r);
      if (camQ) this._q.copy(camQ);
      this._s.set(it.w, it.h, 1);
      this._m4.compose(this._p, this._q, this._s);
      this.mesh.setMatrixAt(i, this._m4);
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }
  dispose() { this.mesh.parent?.remove(this.mesh); }
}

// ---------- GooBurst : éclats de gelée colorés (InstancedMesh → 1 draw) ----------
export class GooPool {
  constructor(scene, n = 60) {
    const geo = new THREE.IcosahedronGeometry(1, 0);
    const mat = new THREE.MeshBasicMaterial({ transparent: true, opacity: 0.95, fog: true });
    this.mesh = new THREE.InstancedMesh(geo, mat, n);
    this.mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    this.mesh.raycast = () => {};
    this.mesh.frustumCulled = false;
    scene.add(this.mesh);
    this.items = [];
    for (let i = 0; i < n; i++) {
      this.items.push({ v: new THREE.Vector3(), x: 0, y: -999, z: 0, life: 0, maxLife: 1, size: 1, grav: 26 });
    }
    this._cursor = 0;
    this._m4 = new THREE.Matrix4();
    this._q = new THREE.Quaternion();
    this._s = new THREE.Vector3();
    this._p = new THREE.Vector3();
    this._c = new THREE.Color();
    // toutes les instances hors-champ au départ
    for (let i = 0; i < n; i++) {
      this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
      this.mesh.setMatrixAt(i, this._m4);
      this.mesh.setColorAt(i, this._c.set(0xffffff));
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }

  burst(pos, color, { n = 8, power = 6, up = 4, size = 0.14, life = 0.7, grav = 26 } = {}) {
    for (let k = 0; k < n; k++) {
      const i = this._cursor;
      const it = this.items[i];
      this._cursor = (this._cursor + 1) % this.items.length;
      it.life = it.maxLife = life * (0.7 + Math.random() * 0.6);
      it.grav = grav;
      it.size = size * (0.6 + Math.random() * 0.9);
      it.x = pos.x; it.y = pos.y; it.z = pos.z;
      const a = Math.random() * Math.PI * 2;
      const b = (Math.random() - 0.5) * Math.PI;
      it.v.set(Math.cos(a) * Math.cos(b), Math.sin(b), Math.sin(a) * Math.cos(b))
        .multiplyScalar(power * (0.5 + Math.random() * 0.8));
      it.v.y += up * (0.4 + Math.random() * 0.8);
      this.mesh.setColorAt(i, this._c.set(color));
    }
    if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }

  update(dt) {
    let any = false;
    for (let i = 0; i < this.items.length; i++) {
      const it = this.items[i];
      if (it.life <= 0) continue;
      any = true;
      it.life -= dt;
      if (it.life > 0) {
        it.v.y -= it.grav * dt;
        it.x += it.v.x * dt;
        it.y += it.v.y * dt;
        it.z += it.v.z * dt;
        if (it.y < 0.02) { it.y = 0.02; it.v.y *= -0.4; it.v.x *= 0.8; it.v.z *= 0.8; }
        const k = it.life / it.maxLife;
        this._m4.compose(
          this._p.set(it.x, it.y, it.z), this._q,
          this._s.setScalar(it.size * (0.35 + 0.65 * k))
        );
        this.mesh.setMatrixAt(i, this._m4);
      } else {
        this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
        this.mesh.setMatrixAt(i, this._m4);
      }
    }
    if (any) this.mesh.instanceMatrix.needsUpdate = true;
  }
}
// ---------- RingPulse : anneaux qui s'étendent (InstancedMesh) ----------
// Le fade se fait par COULEUR vers le noir : en blending additif, une
// couleur sombre ne contribue pas — équivalent d'un fondu d'opacité,
// sans matériau par instance (1 draw pour tous les anneaux).
export class RingPool {
  constructor(scene, n = 10) {
    const geo = new THREE.TorusGeometry(1, 0.05, 6, 40);
    const mat = new THREE.MeshBasicMaterial({
      transparent: true, blending: THREE.AdditiveBlending,
      depthWrite: false, fog: false, side: THREE.DoubleSide,
    });
    this.mesh = new THREE.InstancedMesh(geo, mat, n);
    this.mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    this.mesh.raycast = () => {};
    this.mesh.frustumCulled = false;
    scene.add(this.mesh);
    this.items = [];
    for (let i = 0; i < n; i++) this.items.push({ life: 0, maxLife: 1, maxR: 4, col: new THREE.Color() });
    this._cursor = 0;
    this._m4 = new THREE.Matrix4();
    this._q = new THREE.Quaternion();
    this._s = new THREE.Vector3();
    this._p = new THREE.Vector3();
    this._e = new THREE.Euler(-Math.PI / 2, 0, 0);
    this._c = new THREE.Color();
    for (let i = 0; i < n; i++) {
      this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
      this.mesh.setMatrixAt(i, this._m4);
      this.mesh.setColorAt(i, this._c.set(0x000000));
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }
  pulse(pos, color, maxR = 4, dur = 0.6, y = 0.1) {
    const i = this._cursor;
    this._cursor = (this._cursor + 1) % this.items.length;
    const it = this.items[i];
    it.life = it.maxLife = dur;
    it.maxR = maxR;
    it.col.set(color);
    it.x = pos.x; it.y = (pos.y ?? 0) + y; it.z = pos.z;
    if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }
  update(dt) {
    let any = false;
    for (let i = 0; i < this.items.length; i++) {
      const it = this.items[i];
      if (it.life <= 0) continue;
      any = true;
      it.life -= dt;
      if (it.life <= 0) {
        this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
        this.mesh.setMatrixAt(i, this._m4);
        this.mesh.setColorAt(i, this._c.set(0x000000));
        continue;
      }
      const k = 1 - it.life / it.maxLife;
      this._q.setFromEuler(this._e);
      this._m4.compose(this._p.set(it.x, it.y, it.z), this._q, this._s.setScalar(0.2 + it.maxR * k));
      this.mesh.setMatrixAt(i, this._m4);
      const fade = 0.72 * (1 - k) * (1 - k);
      this.mesh.setColorAt(i, this._c.copy(it.col).multiplyScalar(fade));
    }
    if (any) {
      this.mesh.instanceMatrix.needsUpdate = true;
      if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
    }
  }
}

// ---------- Confettis (victoire — InstancedMesh → 1 draw) ----------
const CONF_COLORS = [0xFF6FB5, 0x35E0FF, 0xFFC93C, 0x6BE3A5, 0xB491FF, 0xFF9F45];
export class ConfettiPool {
  constructor(scene, n = 110) {
    const geo = new THREE.PlaneGeometry(0.3, 0.42);
    const mat = new THREE.MeshBasicMaterial({
      side: THREE.DoubleSide, transparent: true, opacity: 1, fog: false,
    });
    this.mesh = new THREE.InstancedMesh(geo, mat, n);
    this.mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    this.mesh.raycast = () => {};
    this.mesh.frustumCulled = false;
    scene.add(this.mesh);
    this.items = [];
    for (let i = 0; i < n; i++) {
      this.items.push({
        x: 0, y: -999, z: 0, v: new THREE.Vector3(), w: new THREE.Vector3(),
        life: 0, maxLife: 1, size: 1, rot: new THREE.Euler(),
      });
    }
    this._cursor = 0;
    this._m4 = new THREE.Matrix4();
    this._q = new THREE.Quaternion();
    this._s = new THREE.Vector3();
    this._p = new THREE.Vector3();
    this._c = new THREE.Color();
    for (let i = 0; i < n; i++) {
      this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
      this.mesh.setMatrixAt(i, this._m4);
      this.mesh.setColorAt(i, this._c.set(CONF_COLORS[i % CONF_COLORS.length]));
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }

  burst(center, n = 90) {
    for (let k = 0; k < n; k++) {
      const i = this._cursor;
      const it = this.items[i];
      this._cursor = (this._cursor + 1) % this.items.length;
      it.x = center.x + (Math.random() - 0.5) * 6;
      it.y = center.y + 6 + Math.random() * 8;
      it.z = center.z + (Math.random() - 0.5) * 6;
      it.v.set((Math.random() - 0.5) * 6, 2 + Math.random() * 5, (Math.random() - 0.5) * 6);
      it.w.set(Math.random() * 8, Math.random() * 8, Math.random() * 8);
      it.rot.set(Math.random() * 6, Math.random() * 6, Math.random() * 6);
      it.life = it.maxLife = 3.2 + Math.random() * 1.6;
      it.size = 0.6 + Math.random() * 0.8;
      this.mesh.setColorAt(i, this._c.set(CONF_COLORS[(i + Math.floor(Math.random() * 3)) % CONF_COLORS.length]));
    }
    if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }

  update(dt) {
    let any = false;
    for (let i = 0; i < this.items.length; i++) {
      const it = this.items[i];
      if (it.life <= 0) continue;
      any = true;
      it.life -= dt;
      if (it.life > 0 && it.y > -1) {
        it.v.y -= 5.5 * dt;
        it.v.x *= (1 - 0.4 * dt);
        it.v.z *= (1 - 0.4 * dt);
        it.x += it.v.x * dt;
        it.y += it.v.y * dt;
        it.z += it.v.z * dt;
        it.rot.x += it.w.x * dt;
        it.rot.y += it.w.y * dt;
        it.rot.z += it.w.z * dt;
        const fade = it.life < 0.6 ? it.life / 0.6 : 1;
        this._q.setFromEuler(it.rot);
        this._m4.compose(
          this._p.set(it.x, it.y, it.z), this._q,
          this._s.setScalar(it.size * fade)
        );
        this.mesh.setMatrixAt(i, this._m4);
      } else {
        it.life = 0;
        this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
        this.mesh.setMatrixAt(i, this._m4);
      }
    }
    if (any) this.mesh.instanceMatrix.needsUpdate = true;
  }

  clear() {
    for (let i = 0; i < this.items.length; i++) {
      this.items[i].life = 0;
      this._m4.compose(this._p.set(0, -999, 0), this._q, this._s.setScalar(0.001));
      this.mesh.setMatrixAt(i, this._m4);
    }
    this.mesh.instanceMatrix.needsUpdate = true;
  }
}

// ---------- Screen shake ----------
export class Shake {
  constructor() { this.a = 0; }
  add(amount) { this.a = Math.min(this.a + amount, 2.4); }
  update(dt) { this.a *= Math.exp(-5.5 * dt); if (this.a < 0.001) this.a = 0; }
  get offset() {
    if (this.a <= 0) return null;
    return {
      x: (Math.random() - 0.5) * this.a * 0.9,
      y: (Math.random() - 0.5) * this.a * 0.9,
      z: (Math.random() - 0.5) * this.a * 0.5,
    };
  }
}

// ---------- Marqueur d'atterrissage ----------
export class LandingMarker {
  constructor(scene) {
    const g = new THREE.Group();
    const ringGeo = new THREE.RingGeometry(0.78, 1, 36);
    const mat = new THREE.MeshBasicMaterial({
      color: 0xffffff, transparent: true, opacity: 0.4,
      blending: THREE.AdditiveBlending, depthWrite: false, fog: false,
      side: THREE.DoubleSide,
    });
    this.ring = new THREE.Mesh(ringGeo, mat);
    this.ring.rotation.x = -Math.PI / 2;
    this.ring.raycast = () => {};
    g.add(this.ring);

    const dotGeo = new THREE.CircleGeometry(0.16, 16);
    this.dot = new THREE.Mesh(dotGeo, mat.clone());
    this.dot.rotation.x = -Math.PI / 2;
    this.dot.raycast = () => {};
    g.add(this.dot);

    g.position.y = 0.06;
    g.visible = false;
    g.renderOrder = 8;
    scene.add(g);
    this.group = g;
    this._t = 0;
    this._r = 1;
  }
  set(x, z, radius, color) {
    this.group.visible = true;
    this.group.position.set(x, 0.06, z);
    this._r = Math.max(0.4, radius);
    this.ring.material.color.set(color);
    this.dot.material.color.set(color);
  }
  hide() { this.group.visible = false; }
  update(dt) {
    if (!this.group.visible) return;
    this._t += dt;
    const pulse = 1 + Math.sin(this._t * 6) * 0.12;
    this.ring.scale.setScalar(this._r * pulse);
    this.dot.scale.setScalar(0.8 + Math.sin(this._t * 6) * 0.2);
    this.ring.material.opacity = 0.28 + Math.sin(this._t * 6) * 0.12;
  }
}
