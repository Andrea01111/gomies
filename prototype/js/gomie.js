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
const TAU = Math.PI * 2;

// ---------- squishy : ressort du squash (ζ ≈ 0.42, ~1.7 Hz) ----------
// réglé « gelée dense » : visible sans être caoutchouc (ni trop fort,
// ni trop faible). Amplitude saturée : un gros choc écrase à ~0.6 max.
const SQ = { k: 110, c: 8.8, min: 0.56, max: 1.45, amp: 0.55 };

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
    this.lean = new THREE.Group();          // inertie : penche dans l'accélération
    this.squash = new THREE.Group();        // déformation (échelle non uniforme)
    this.root.add(this.spin);
    this.spin.add(this.lean);
    this.lean.add(this.squash);
    // animation procédurale (poses mélangées + inertie secondaire)
    this._lean = { x: 0, z: 0, vx: 0, vz: 0 };
    this._plv = { x: 0, z: 0, ok: false };   // vitesse locale précédente
    this._stride = Math.random() * TAU;       // phase de foulée (∝ distance)
    this._pose = { raise: 0.1, swing: 0, back: 0, reach: 0, tuck: 0 };
    this._reach = null;                      // cible monde des bras (prise)
    this._struggle = false;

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
        pivot: footP, base: { x: 0, z: footP.position.z, y: footP.position.y },
        // pivot à la HANCHE (jambe boudin qui pend) ou au pied (ancien modèle)
        hip: footP.position.y > -0.8,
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
    // amplitude saturée (1 - e^-k) : petits chocs lisibles, gros chocs
    // plafonnés — la gelée ne s'écrase jamais en galette
    const A = SQ.amp * (1 - Math.exp(-Math.max(0, k) * 1.3));
    this.sq.v -= A * Math.sqrt(SQ.k);
    this.wob.v -= Math.min(k, 1.6) * 4;   // ... et la gelée frémit
  }
  stretch(k = 0.4) {
    this.sq.y = Math.min(SQ.max, this.sq.y + k * 0.6);
    this.sq.v += k * 3;
    this.wob.v -= k * 2;
  }
  // bras tendus vers une position monde (prise) — null pour relâcher
  setReach(pos) { this._reach = pos ? { x: pos.x, y: pos.y, z: pos.z } : null; }
  setStruggle(on) { this._struggle = !!on; }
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
    const sy = clamp(this.sq.y, SQ.min, SQ.max);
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
    const k = SQ.k, c = SQ.c;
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
    this._animate(dt, env, mode, speed01);

    // ---- yeux : clignements + regard (vitesse ramenée dans le repère du corps)
    this._blinkT -= dt;
    if (this._blinkT <= 0) { this._blink = 0.13; this._blinkT = 1.6 + Math.random() * 3.6; }
    if (this._blink > 0) this._blink -= dt;
    const eyeY = this._blink > 0 ? 0.1 : 1.12;
    if (this.eyesMesh) this.eyesMesh.scale.y = damp(this.eyesMesh.scale.y, eyeY, 30, dt);

    // vitesse ramenée dans le repère du corps (regard vers l'avant)
    const vx = env.vx || 0, vz = env.vz || 0;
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

  // ============================================================
  //  Animation procédurale « réaliste » : poses mélangées en douceur
  //  (chute libre bras écartés, plongeon profilé, marche à foulée
  //  calée sur la distance parcourue — pas de pieds qui glissent —,
  //  idle qui respire, prise bras tendus, victime qui se débat) +
  //  inertie secondaire (le corps penche dans l'accélération via un
  //  ressort amorti, comme une gelée lestée).
  // ============================================================
  _animate(dt, env, mode, speed01) {
    const q = env.quat;
    const vx = env.vx || 0, vz = env.vz || 0;
    // vitesse horizontale dans le repère du corps
    let lx = vx, lz = vz;
    if (q) {
      _qi.set(-q.x, -q.y, -q.z, q.w);
      _v.set(vx, 0, vz).applyQuaternion(_qi);
      lx = _v.x; lz = _v.z;
    }
    const hSpeed = Math.hypot(vx, vz);
    const air = mode === 'fall' && !env.walking;
    const ground = !air && (mode !== 'fall' ? env.grounded !== false : true);

    // ---- inertie : accélération locale → penche (ressort 2e ordre) ----
    const P = this._plv;
    let ax = 0, az = 0;
    if (P.ok && dt > 0) {
      ax = clamp((lx - P.x) / dt, -60, 60);
      az = clamp((lz - P.z) / dt, -60, 60);
    }
    P.x = lx; P.z = lz; P.ok = true;
    // cible : penche vers l'avant quand il avance (course), et dans le
    // sens de l'accélération (démarrage / virage / freinage)
    const lean = this._lean;
    let tX = clamp(lz * 0.035 + az * 0.010, -0.38, 0.38);  // tangage (+ = avant)
    let tZ = clamp(-lx * 0.03 - ax * 0.010, -0.32, 0.32);  // roulis
    if (env.dive) tX = 0.55;
    const K = 60, C = 9;   // ζ ≈ 0.58 : un léger ballant puis stable
    lean.vx += (K * (tX - lean.x) - C * lean.vx) * dt;
    lean.vz += (K * (tZ - lean.z) - C * lean.vz) * dt;
    lean.x += lean.vx * dt;
    lean.z += lean.vz * dt;

    // ---- foulée calée sur la distance (marche / course) ----
    const strideLen = 0.9 * this.r * 2.2;
    if (ground && hSpeed > 0.25) this._stride += (hSpeed / strideLen) * Math.PI * dt;
    const st = this._stride;
    const gait = ground ? clamp(hSpeed / 4, 0, 1) : 0;          // 0 idle → 1 course

    // ---- pose cible ----
    const po = this._pose;
    let raise, swingAmp, back, reach = 0, tuck = 0;
    if (air) {
      // chute libre : bras écartés et relevés (skydiver), qui se
      // replient vers l'arrière quand la vitesse monte
      raise = 0.95 - speed01 * 0.35;
      back = 0.25 + speed01 * 0.35;
      swingAmp = 0;
      if (env.dive) { raise = -0.55; back = 1.25; tuck = 1; }
    } else {
      raise = -0.05 + gait * 0.1;
      back = 0;
      swingAmp = 0.15 + gait * 0.55;
    }
    if (this._reach) { reach = 1; raise = 0.15; back = 0; }
    const kp = clamp(10 * dt, 0, 1);
    po.raise += (raise - po.raise) * kp;
    po.back += (back - po.back) * kp;
    po.swing += (swingAmp - po.swing) * kp;
    po.reach += (reach - po.reach) * kp;
    po.tuck += (tuck - po.tuck) * kp;

    // direction de la prise dans le repère du corps : bras orientés vers la cible
    let reachYaw = 0;
    if (this._reach && q) {
      _v.set(this._reach.x - this.root.position.x, 0, this._reach.z - this.root.position.z);
      _v.applyQuaternion(_qi);
      reachYaw = clamp(Math.atan2(_v.x, _v.z), -0.9, 0.9);
    }

    // ---- secousses : vent en chute, débat de la victime, choc ----
    const t = this._t;
    const buffet = air ? (0.05 + speed01 * 0.12) : 0;
    const strug = this._struggle ? 0.55 : 0;
    const hitF = env.hit ? 0.35 : 0;

    for (let i = 0; i < this.limbs.length; i++) {
      const L = this.limbs[i];
      const sx = (i < 2) ? -1 : 1;                 // limbs : L arm, L foot, R arm, R foot
      if (L.isArm) {
        // swing de marche en opposition avec le pied du même côté
        const sw = Math.sin(st + (sx < 0 ? 0 : Math.PI)) * po.swing;
        const n1 = Math.sin(t * 13.7 + L.phase * 3.1) * Math.sin(t * 5.3 + i);
        const wob = n1 * (buffet + strug + hitF);
        // rotation.z : lever (R : +z lève, L : -z lève → sx)
        L.pivot.rotation.z = L.base.z + sx * (po.raise + wob * 0.8);
        // rotation.y : balancer avant/arrière (R : -y = avant, L : +y = avant → -sx)
        const fwd = sw - po.back * 0.6 + po.reach * 1.45 + wob * 0.6;
        L.pivot.rotation.y = -sx * fwd + po.reach * reachYaw * 0.8;
        L.pivot.rotation.x = 0;
      } else {
        // jambes : pas posés (balancier + levée) ou ballantes en l'air
        const ph = st + (sx < 0 ? Math.PI : 0);
        const g = ground ? gait : 0;
        const lift = Math.max(0, Math.sin(ph)) * (0.05 + g * 0.09);
        const dangle = air ? Math.sin(t * 7 + L.phase) * (0.02 + buffet * 0.3 + strug * 0.08) : 0;
        if (L.hip) {
          // pivot de hanche : rotation.x balance toute la jambe
          // (+x = pied vers l'arrière). Foulée : pied avant quand cos(ph) > 0.
          L.pivot.rotation.x = ground
            ? -Math.cos(ph) * (0.12 + g * 0.45)
            : 0.3 + po.tuck * 0.55 + dangle * 4;
          L.pivot.position.y = L.base.y + (ground ? lift * 0.5 : 0);
          L.pivot.position.z = L.base.z;
        } else {
          // pivot au pied : on déplace le pied lui-même
          const strideZ = Math.cos(ph) * (0.04 + g * 0.11);
          L.pivot.position.y = L.base.y + (ground ? lift : 0.04 + po.tuck * 0.06);
          L.pivot.position.z = L.base.z + (ground ? strideZ : -0.05 - po.tuck * 0.12 + dangle);
          L.pivot.rotation.x = ground ? -Math.cos(ph) * 0.35 * g : 0.4 + po.tuck * 0.5;
        }
      }
    }

    // ---- corps : roulis de marche + respiration au repos ----
    const sway = ground ? Math.sin(st) * 0.05 * gait : 0;
    const breathe = ground && gait < 0.2 ? Math.sin(t * 2.4) * 0.012 : 0;
    this.lean.rotation.set(lean.x + (this._struggle ? Math.sin(t * 17) * 0.06 : 0),
      0, lean.z + sway);
    // rebond vertical de la foulée (léger, sans casser le squash)
    this.lean.position.y = ground ? Math.abs(Math.sin(st)) * 0.05 * this.r * gait : 0;
    this.lean.scale.set(1 - breathe * 0.5, 1 + breathe, 1 - breathe * 0.5);
  }

  dispose() {
    this.scene.remove(this.root);
    for (const m of this._ownedMats) m.dispose();
    this._ownedMats.length = 0;
  }
}
