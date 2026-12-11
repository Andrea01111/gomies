// ============================================================
// GOMIES — gomie.js : créature gummy HABILLÉE par gomie.glb
// (pipeline Blender, tools/blender/make_gomie.py).
//
// v0.2 :
//  — couleur BONBON aléatoire (palette CANDY, comme l'arène de
//    référence) : le corps, les bras et les pieds en sont teintés ;
//  — l'appartenance se lit à l'ANNEAU coloré sous le Gomie +
//    l'OUTLINE de la couleur de l'owner (cyan = toi, rose = IA) ;
//  — ORIENTATION 100 % PHYSIQUE : le groupe `spin` suit le
//    quaternion du body Rapier (culbutes en chute libre), le
//    squash/wobble s'applique PAR-DESSUS dans le repère du corps.
//
// Hiérarchie : root (position, anneaux horizon) → spin (quaternion
// du body) → squash (échelle gélatineuse) → modèle GLB.
// Le collider Rapier ne change jamais : le squishy est visuel.
// ============================================================
import * as THREE from 'three';
import { COLORS, CANDY, TIERS } from './config.js';
import { clamp, damp } from './utils.js';
import { gradientMap, outlineMat } from './visuals.js';
import { Assets, TIER_ACCESSORY } from './assets.js';

// ---------- géométries procédurales restantes ----------
const G = {
  hpRing: new THREE.TorusGeometry(1, 0.07, 6, 28),
  ownerRing: new THREE.TorusGeometry(1, 0.075, 8, 40),
  shield: new THREE.SphereGeometry(1.3, 20, 14),
};

// ---------- matériaux de visage partagés ----------
const M = {
  shield: new THREE.MeshBasicMaterial({
    color: 0x9FE8FF, transparent: true, opacity: 0.28,
    blending: THREE.AdditiveBlending, depthWrite: false, fog: false,
  }),
};

// ---------- temporaires (zéro allocation par frame) ----------
const _v = new THREE.Vector3();
const _qi = new THREE.Quaternion();

// couleur owner (anneau + outline)
export function ownerColor(owner) {
  return owner === 'you' ? COLORS.you : COLORS.ai;
}

// teinte bonbon aléatoire (une par Gomie)
export function randomCandy() {
  return CANDY[(Math.random() * CANDY.length) | 0].hex;
}

// ---------- teinte du corps : couleur bonbon, saturée ----------
function bodyMatFor(candy, uni) {
  const col = new THREE.Color(candy);
  return gummyPatch(new THREE.MeshToonMaterial({ color: col, gradientMap }), uni, { sparkle: true });
}

// ---------- patch gummy (wobble des sommets + fresnel + paillettes) ----------
const gummyPatch = (mat, uni, opts = {}) => {
  mat.onBeforeCompile = (shader) => {
    shader.uniforms.uTime = uni.uTime;
    shader.uniforms.uWobble = uni.uWobble;
    shader.uniforms.uSeed = uni.uSeed;
    shader.vertexShader = `
      uniform float uTime;
      uniform float uWobble;
      varying vec3 vObjPos;
    ` + shader.vertexShader.replace(
      '#include <begin_vertex>',
      `vec3 transformed = vec3( position );
       // wobble gélatineux : déplacement sinusoïdal le long des normales
       transformed += normal * uWobble * (
         sin(position.y * 9.0 + position.x * 3.0 + uTime * 15.0) * 0.6 +
         sin(position.x * 7.3 - position.z * 4.0 - uTime * 11.0) * 0.4 );
       vObjPos = position;`
    );
    if (opts.sparkle) {
      shader.fragmentShader = `
        uniform float uTime;
        uniform float uSeed;
        varying vec3 vObjPos;
        float gHash13(vec3 p){ p = fract(p * 0.1031); p += dot(p, p.yzx + 33.33); return fract((p.x + p.y) * p.z); }
        float gSparkle(vec3 p, float t){
          vec3 id = floor(p);
          float h = gHash13(id + uSeed);
          vec3 c = vec3(gHash13(id + 17.1), gHash13(id + 31.7), gHash13(id + 51.3)) * 0.42 + 0.29;
          float d = length(fract(p) - c);
          float tw = 0.35 + 0.65 * (0.5 + 0.5 * sin(t * 2.6 + h * 44.0));
          return smoothstep(0.14, 0.0, d) * tw;
        }
      ` + shader.fragmentShader.replace(
        '#include <opaque_fragment>',
        `#include <opaque_fragment>
         {
           // rim gummy brillant (fresnel) + paillettes internes qui scintillent
           vec3 gN = normalize(vNormal);
           vec3 gV = normalize(vViewPosition);
           float fres = pow(1.0 - abs(dot(gN, gV)), 2.1);
           float sp = gSparkle(vObjPos * 6.5, uTime);
           gl_FragColor.rgb += fres * vec3(0.26, 0.30, 0.34)
                             + sp * vec3(0.42, 0.42, 0.40) * (0.5 + fres);
         }`
      );
    }
  };
  mat.customProgramCacheKey = () => 'gummy' + (opts.sparkle ? 'S' : '');
  return mat;
};

export class Gomie {
  // assets : instance Assets (main.js la pose dans window.__gomiesAssets
  // au bootstrap, avant toute création de Gomie)
  constructor(scene, owner, tier, assets = window.__gomiesAssets, opts = {}) {
    this.scene = scene;
    this.owner = owner;
    this.tier = tier;
    this.r = TIERS[tier].r;
    this.assets = assets;
    this.candy = opts.candy !== undefined ? opts.candy : randomCandy();

    // squash & stretch (ressort 2e ordre, récupération lente et gooey)
    this.sq = { y: 1, v: 0 };
    // wobble des sommets (excité aux impacts, anneaux amortis lents)
    this.wob = { a: 0, v: 0 };
    // uniforms partagés corps + coquille
    this.uni = {
      uTime: { value: Math.random() * 20 },
      uWobble: { value: 0 },
      uSeed: { value: Math.random() * 100 },
    };

    this._t = Math.random() * 10;
    this._blinkT = 1 + Math.random() * 3;
    this._blink = 0;
    this._shieldOn = false;
    this._hpFrac = 1;
    this._ownedMats = [];

    this.root = new THREE.Group();          // position (anneaux à l'horizon)
    this.spin = new THREE.Group();          // quaternion PHYSIQUE du body
    this.squash = new THREE.Group();        // déformation (échelle non uniforme)
    this.root.add(this.spin);
    this.spin.add(this.squash);

    // ---- modèle GLB (contrat de noms, voir tools/blender) ----
    const model = assets.get('gomie');
    this.model = model;
    this.squash.add(model);
    // perf : SEUL le corps projette une ombre (les yeux/pupilles/membres
    // détaillés coûtaient ~10 draw calls d'ombre par Gomie pour rien)
    model.traverse((o) => { if (o.isMesh) o.castShadow = false; });

    // corps gummy + coquille d'outline couleur owner qui wobble avec lui
    this.bodyMesh = model.getObjectByName('Body');
    this.bodyMesh.material = bodyMatFor(this.candy, this.uni);
    this._ownedMats.push(this.bodyMesh.material);
    this.bodyMesh.raycast = THREE.Mesh.prototype.raycast;   // pickable
    this.bodyMesh.castShadow = true;
    const oMat = gummyPatch(new THREE.MeshBasicMaterial({
      color: ownerColor(owner), side: THREE.BackSide, fog: true,
    }), this.uni, { sparkle: false });
    this._ownedMats.push(oMat);
    this.outlineMat = oMat;
    this.shell = new THREE.Mesh(this.bodyMesh.geometry, oMat);
    this.shell.scale.setScalar(1.055);
    this.shell.raycast = () => {};
    this.bodyMesh.add(this.shell);

    // membres teintés de la couleur bonbon
    Assets.tintLimbs(model, this.candy);
    // bras et jambes : même gelée que le corps (référence : un seul matériau gummy)
    model.traverse((o) => { if (o.isMesh && /^(Arm|Foot).*Mesh$/.test(o.name)) o.material = this.bodyMesh.material; });
    this.limbs = [];
    for (const side of ['L', 'R']) {
      const armP = model.getObjectByName('Arm' + side);
      this.limbs.push({
        pivot: armP, base: { x: 0, z: armP.rotation.z }, phase: side === 'L' ? 0 : Math.PI, isArm: true,
      });
      const footP = model.getObjectByName('Foot' + side);
      this.limbs.push({
        pivot: footP, base: { x: 0, z: 0, y: footP.position.y },
        phase: side === 'L' ? Math.PI * 0.5 : Math.PI * 1.5, isArm: false,
      });
    }
    // visage fusionné (paires mergées au chargement — voir assets.js) :
    // clignement = scale.y du mesh Eyes, regard = position des pupilles
    this.eyesMesh = model.getObjectByName('Eyes');
    this.pupilsMesh = model.getObjectByName('Pupils');
    this.glintsMesh = model.getObjectByName('Glints');
    this.mouthIn = model.getObjectByName('MouthIn');
    this.lip = model.getObjectByName('MouthLip');

    // ---- accessoire de palier (GLB) ----
    this.accessory = null;
    const accName = TIER_ACCESSORY[Math.min(tier, TIER_ACCESSORY.length - 1)];
    if (accName) {
      this.accessory = assets.get(accName);
      this.squash.add(this.accessory);
    }

    // ---- ANNEAU OWNER sous le Gomie (toujours visible, à l'horizontale) ----
    const ringMat = new THREE.MeshBasicMaterial({
      color: ownerColor(owner), transparent: true, opacity: 0.85,
      depthWrite: false, fog: false,
    });
    this._ownedMats.push(ringMat);
    this.ownerRing = new THREE.Mesh(G.ownerRing, ringMat);
    this.ownerRing.rotation.x = -Math.PI / 2;
    this.ownerRing.scale.setScalar(this.r * 1.12);
    this.ownerRing.position.y = -this.r * 1.0;
    this.ownerRing.raycast = () => {};
    this.root.add(this.ownerRing);

    // ---- anneau HP (visible si blessé, juste à l'extérieur de l'anneau owner)
    const hpMat = new THREE.MeshBasicMaterial({
      color: 0x59E38B, transparent: true, opacity: 0.95,
      depthWrite: false, fog: false,
    });
    this._ownedMats.push(hpMat);
    this.hpRing = new THREE.Mesh(G.hpRing, hpMat);
    this.hpRing.rotation.x = -Math.PI / 2;
    this.hpRing.scale.setScalar(this.r * 1.34);
    this.hpRing.position.y = -this.r * 1.0 - 0.02;
    this.hpRing.visible = false;
    this.hpRing.raycast = () => {};
    this.root.add(this.hpRing);

    // ---- bulle de bouclier ----
    this.shieldMesh = new THREE.Mesh(G.shield, M.shield);
    this.shieldMesh.visible = false;
    this.shieldMesh.scale.setScalar(this.r);
    this.shieldMesh.raycast = () => {};
    this.root.add(this.shieldMesh);

    scene.add(this.root);
    this._applySquash();
  }

  // ---- API squash & stretch + wobble ----
  squashKick(k) {
    this.sq.v -= k * 16;                 // aplati fort à l'impact
    this.wob.v -= k * 5;                 // ... et la gelée frémit
  }
  stretch(k = 0.4) {
    this.sq.y = Math.min(1.7, this.sq.y + k);
    this.sq.v += k * 5;
    this.wob.v -= k * 2;
  }
  wobble(k) { this.wob.v -= k * 8; }

  setHp(frac) {
    this._hpFrac = clamp(frac, 0, 1);
    const f = this._hpFrac;
    this.hpRing.visible = f < 0.995;
    const c = new THREE.Color(0x59E38B).lerp(new THREE.Color(0xFF4E4E), 1 - f);
    this.hpRing.material.color.copy(c);
  }

  setShield(on) {
    this._shieldOn = on;
    this.shieldMesh.visible = on;
  }

  _applySquash() {
    const sy = clamp(this.sq.y, 0.38, 1.75);
    const sxz = 1 / Math.sqrt(sy);
    this.squash.scale.set(this.r * sxz, this.r * sy, this.r * sxz);
  }

  // env : { mode:'fall'|'arena', vx, vz, vy, speed01, grounded,
  //         quat:{x,y,z,w} (quaternion du body, appliqué tel quel) }
  tick(dt, env = {}) {
    this._t += dt;
    this.uni.uTime.value += dt;
    const mode = env.mode || 'arena';
    const speed01 = clamp(env.speed01 || 0, 0, 1);

    // ---- ressort squash & stretch : mou, lent, très gooey ----
    const k = 88, c = 6.5;
    const a = -k * (this.sq.y - 1) - c * this.sq.v;
    this.sq.v += a * dt;
    this.sq.y += this.sq.v * dt;
    this._applySquash();

    // ---- wobble des sommets : anneaux amortis lents ----
    const wa = -70 * this.wob.a - 4.2 * this.wob.v;
    this.wob.v += wa * dt;
    this.wob.a += this.wob.v * dt;
    this.uni.uWobble.value = clamp(this.wob.a, 0, 0.16) * 0.55;

    // ---- orientation : SUIT LE BODY (culbutes libres) ----
    const q = env.quat;
    if (q) this.spin.quaternion.set(q.x, q.y, q.z, q.w);

    // ---- membres qui gesticulent ----
    const vx = env.vx || 0, vz = env.vz || 0;
    const hSpeed = Math.hypot(vx, vz);
    const flailAmp = mode === 'fall' ? 0.8 + speed01 * 0.9 : (hSpeed > 0.7 ? 0.45 : 0.18);
    const flailFreq = mode === 'fall' ? 10 + speed01 * 6 : (hSpeed > 0.7 ? 11 : 2.3);
    for (let i = 0; i < this.limbs.length; i++) {
      const L = this.limbs[i];
      const s = Math.sin(this._t * flailFreq + L.phase);
      if (L.isArm) {
        L.pivot.rotation.x = L.base.x + s * flailAmp * 0.6;
        L.pivot.rotation.z = L.base.z + Math.cos(this._t * flailFreq + L.phase) * flailAmp * 0.75;
      } else {
        L.pivot.rotation.x = s * flailAmp * 0.7;
        L.pivot.position.y = L.base.y + Math.abs(s) * flailAmp * 0.05;
      }
    }

    // ---- yeux : clignements + regard (vitesse ramenée dans le repère du corps)
    this._blinkT -= dt;
    if (this._blinkT <= 0) { this._blink = 0.13; this._blinkT = 1.6 + Math.random() * 3.6; }
    if (this._blink > 0) this._blink -= dt;
    const eyeY = this._blink > 0 ? 0.1 : 1.12;
    if (this.eyesMesh) this.eyesMesh.scale.y = damp(this.eyesMesh.scale.y, eyeY, 30, dt);

    // vitesse ramenée dans le repère du corps (regard vers l'avant)
    let lvx = vx, lvz = vz;
    if (q) {
      _qi.set(-q.x, -q.y, -q.z, q.w);
      _v.set(vx, 0, vz).applyQuaternion(_qi);
      lvx = _v.x; lvz = _v.z;
    }
    const px = clamp(lvx * 0.045, -0.055, 0.055);
    const py = clamp((env.vy || 0) * 0.004, -0.04, 0.02);
    if (this.pupilsMesh) this.pupilsMesh.position.set(px * 0.7, py, 0);
    if (this.glintsMesh) this.glintsMesh.position.set(px * 0.5, py * 0.8, 0);

    // ---- bouche : crie en chute (s'ouvre avec la vitesse), sourit au sol ----
    if (this.mouthIn) {
      if (mode === 'fall') {
        const open = 0.06 + speed01 * 0.5;
        this.mouthIn.scale.y = damp(this.mouthIn.scale.y, 0.12 + open, 8, dt);
        this.mouthIn.scale.x = damp(this.mouthIn.scale.x, 0.135 + speed01 * 0.06, 8, dt);
        if (this.lip) this.lip.scale.y = damp(this.lip.scale.y, 0.17 + open, 8, dt);
      } else {
        this.mouthIn.scale.y = damp(this.mouthIn.scale.y, 0.13, 6, dt);
        this.mouthIn.scale.x = damp(this.mouthIn.scale.x, 0.14, 6, dt);
        if (this.lip) this.lip.scale.y = damp(this.lip.scale.y, 0.185, 6, dt);
      }
    }

    // ---- bulle bouclier ----
    if (this._shieldOn) {
      const p = 1 + Math.sin(this._t * 9) * 0.05;
      this.shieldMesh.scale.setScalar(this.r * p);
    }
    // ---- anneau owner : léger battement ----
    if (this.ownerRing) {
      this.ownerRing.material.opacity = 0.62 + Math.sin(this._t * 3.4) * 0.14;
    }
  }

  dispose() {
    this.scene.remove(this.root);
    for (const m of this._ownedMats) m.dispose();
    this._ownedMats.length = 0;
  }
}
