// ============================================================
// GOMIES — arenaSim.js : le cœur de l'arène.
// Registre de Gomies, errance + attraction de groupe, clamp au
// mur, redressement (rotation physique, il se relève), fusions
// (Suika) + FUSIONS BONUS aléatoires (bouclier / dégâts / énergie),
// tours qui tirent des projectiles balistiques, drag du joueur,
// aimant, onde de choc, cap.
// v0.2 : PADS lumineux (bonus d'énergie + points + boost des
// tours) et BARRIÈRES rayées rebondissantes.
// (physique Rapier via js/phys.js — le palier 0/1 ne prend
// JAMAIS de dégât, les tours ne ciblent que les évolués)
// v0.4 (mélange A + D + C) : cuvette PARTAGÉE et tournante (manège),
// chute PILE sur un de ses Gomies = +1 palier (landDrop), pression
// Tetris (parasites + gelée, voir js/pressure.js).
// ============================================================
import * as THREE from 'three';
import { CFG, COLORS, TIERS, FINAL_TIER, DROP_TIER } from './config.js';
import { clamp, damp } from './utils.js';
import { Gomie, randomCandy } from './gomie.js';
import { glowMat } from './visuals.js';
import { Pressure, ParasiteView, other } from './pressure.js';

const PROJECTILE_GEO = new THREE.SphereGeometry(0.16, 10, 8);
const _up = new THREE.Vector3();
const _q = new THREE.Quaternion();

export class ArenaSim {
  constructor(phys, scene, bus) {
    this.phys = phys;
    this.scene = scene;
    this.bus = bus;       // { sfx, fx, onMerge, onElimination, onDamage, onPad, onBonus, onEnergy }
    this.gomies = [];
    this.time = 0;
    this.magnetT = { you: 0, ai: 0 };
    this.drag = null;
    this._ghosts = [];
    this.pads = [];       // { x, z, r, color } — rempli par main (js/arena.js)
    this.barriers = [];   // { x, z, r }
    this.pressure = new Pressure(this, scene);
    this.streak = { you: 0, ai: 0 };   // chutes PILE d'affilée

    // pool de projectiles
    this.projectiles = [];
    for (let i = 0; i < 16; i++) {
      const m = new THREE.Mesh(PROJECTILE_GEO, glowMat(COLORS.you, 0.95));
      m.visible = false;
      m.raycast = () => {};
      scene.add(m);
      this.projectiles.push({ mesh: m, active: false });
    }
  }

  setDecor(pads, barriers) {
    this.pads = pads || [];
    this.barriers = barriers || [];
  }

  // ---------- registre ----------
  register(body, view, owner, tier, opts = {}) {
    body.tag = { type: 'gomie', sim: this, g: null };
    // rotation libre avec un damping modéré : il roule un peu en
    // arène mais reste lisible (redressement doux ci-dessous)
    body.setAngularDamping(CFG.physics.arenaAngularDamping);
    const g = {
      body, view, owner, tier,
      r: TIERS[tier].r,
      hp: TIERS[tier].hp, maxHp: TIERS[tier].hp,
      candy: opts.candy !== undefined ? opts.candy : (view.candy !== undefined ? view.candy : randomCandy()),
      mergeImmunity: CFG.merge.immunity,
      atkCd: 0.6 + Math.random() * 1.2,
      wanderSeed: Math.random() * 100,
      dead: false,
      wasAir: body.pos.y > TIERS[tier].r + 0.25,
      shieldT: 0,
      dmgT: 0,
      padBuffT: 0,
      padT: 0,
      onPad: false,
      parasite: !!opts.parasite,
      lifeT: opts.parasite ? CFG.pressure.parasiteLife : 0,
      jelly: false,
      g: null,
    };
    g.g = g;
    body.tag.g = g;
    if (view.bodyMesh) view.bodyMesh.userData.g = g;
    body.setVel(body.vel.x * 0.3, body.vel.y * 0.3, body.vel.z * 0.3);
    this.gomies.push(g);
    return g;
  }

  spawn(owner, tier, pos, popVy = 0, candy) {
    const r = TIERS[tier].r * CFG.gomie.hitR;
    const body = this.phys.gomieBody({
      x: pos.x, y: Math.max(pos.y, r + 0.05), z: pos.z,
      r, mass: 1.2 + tier * 1.3, damping: 0.6,
      angDamping: CFG.physics.arenaAngularDamping,
    });
    body.setVel(0, popVy, 0);
    const view = new Gomie(this.scene, owner, tier, undefined,
      candy !== undefined ? { candy } : {});
    if (popVy > 0) view.stretch(0.3);
    return this.register(body, view, owner, tier, { candy: view.candy });
  }

  // PARASITE (bruit reçu) : petit Gomie gris qui ne fusionne jamais
  spawnParasite(owner, pos) {
    const r = TIERS[DROP_TIER].r * CFG.pressure.parasiteScale * CFG.gomie.hitR;
    const body = this.phys.gomieBody({
      x: pos.x, y: Math.max(pos.y, r + 0.05), z: pos.z,
      r, mass: 0.8, damping: 0.6, angDamping: CFG.physics.arenaAngularDamping,
    });
    body.setVel(0, -6, 0);
    const view = new ParasiteView(this.scene, owner);
    const g = this.register(body, view, owner, DROP_TIER, { parasite: true, candy: view.candy });
    g.r = view.r;
    return g;
  }

  spawnTwin(owner, pos) {
    const a = Math.random() * Math.PI * 2;
    const off = TIERS[DROP_TIER].r * 3.2;
    const g = this.spawn(owner, DROP_TIER, {
      x: clamp(pos.x + Math.cos(a) * off, -CFG.arena.radius + 1, CFG.arena.radius - 1),
      y: TIERS[DROP_TIER].r + 0.4,
      z: clamp(pos.z + Math.sin(a) * off, -CFG.arena.radius + 1, CFG.arena.radius - 1),
    }, 5);
    return g;
  }

  // ---------- requêtes ----------
  // total inclut les parasites (ils prennent de la place : cap), tiers non
  counts(owner) {
    const tiers = new Array(TIERS.length).fill(0);
    let total = 0, parasites = 0;
    for (const g of this.gomies) {
      if (g.dead || g.owner !== owner) continue;
      total++;
      if (g.parasite) parasites++;
      else tiers[g.tier]++;
    }
    return { tiers, total, parasites };
  }

  bestTier(owner) {
    let best = -1;
    for (const g of this.gomies) {
      if (g.dead || g.parasite || g.owner !== owner) continue;
      if (g.tier > best) best = g.tier;
    }
    return best;
  }

  biggest(owner) {
    let best = null;
    for (const g of this.gomies) {
      if (g.dead || g.parasite || g.owner !== owner) continue;
      if (!best || g.tier > best.tier || (g.tier === best.tier &&
        Math.hypot(g.body.pos.x, g.body.pos.z) <
        Math.hypot(best.body.pos.x, best.body.pos.z))) best = g;
    }
    return best;
  }

  // ---------- fusion ----------
  // RÈGLE (game owner) : le CONTACT ne fusionne plus. Les Gomies
  // identiques se regroupent tout seuls, et c'est le JOUEUR qui fusionne
  // (swipe qui relie deux jumeaux, voir requestMerge). Filet de sécurité :
  // une paire restée collée anormalement longtemps fusionne seule.
  _tryMerges(dt = 0) {
    const list = this.gomies;
    for (let i = 0; i < list.length; i++) {
      const a = list[i];
      if (a.dead) continue;
      for (let j = i + 1; j < list.length; j++) {
        const b = list[j];
        if (b.dead) continue;
        if (a.owner !== b.owner || a.tier !== b.tier) continue;
        if (a.parasite || b.parasite || a.jelly || b.jelly) continue;
        // deux GOMYSSAH ne fusionnent pas (l'évolution finale termine le match)
        if (a.tier >= FINAL_TIER) continue;
        if (a.mergeImmunity > 0 || b.mergeImmunity > 0) continue;
        const dx = a.body.pos.x - b.body.pos.x;
        const dz = a.body.pos.z - b.body.pos.z;
        const dy = a.body.pos.y - b.body.pos.y;
        // rayon PHYSIQUE (g.r est le gabarit visuel depuis CFG.gomie.hitR)
        const ra = a.body.r || a.r, rb = b.body.r || b.r;
        const contact = ra + rb;
        // 1) chevauchement franc (impacts, empilements)
        const distW2 = dx * dx + dz * dz + dy * dy * 0.35;
        const strict = contact * CFG.merge.contactFactor;
        // 2) contact physique réel (paires rassemblées au sol)
        const distH = Math.hypot(dx, dz);
        const touching = distH < contact * 1.02 && Math.abs(dy) < Math.min(ra, rb) * 0.9;
        if (distW2 > strict * strict && !touching) {
          if (a._nearWith === b.id) { a._nearWith = null; a._nearT = 0; }
          continue;
        }
        if (CFG.merge.contactMerge) {
          this._merge(a, b);
          break; // a est mort, passe au suivant
        }
        if (a._nearWith === b.id) a._nearT = (a._nearT || 0) + dt;
        else { a._nearWith = b.id; a._nearT = 0; }
        if (a._nearT > CFG.merge.autoAfter) {
          this._merge(a, b);
          break;
        }
      }
    }
  }

  // Fusion DEMANDÉE (swipe qui relie deux jumeaux). Le contact seul ne
  // fusionne plus : voir _tryMerges.
  requestMerge(a, b) {
    if (!a || !b || a === b || a.dead || b.dead) return false;
    if (a.owner !== b.owner || a.tier !== b.tier) return false;
    if (a.parasite || b.parasite || a.jelly || b.jelly) return false;   // englués : bloqués
    if (a.tier >= FINAL_TIER) return false;
    if (a.mergeImmunity > 0 || b.mergeImmunity > 0) return false;
    this._merge(a, b);
    return true;
  }

  // at : point de naissance (chute pile = sur la cible, sinon milieu)
  _merge(a, b, at = null) {
    const newTier = a.tier + 1;
    const mx = at ? at.x : (a.body.pos.x + b.body.pos.x) / 2;
    const mz = at ? at.z : (a.body.pos.z + b.body.pos.z) / 2;
    const my = Math.max(a.body.pos.y, b.body.pos.y);
    const candy = a.candy;

    // FX avant suppression
    const color = a.owner === 'you' ? COLORS.you : COLORS.ai;
    this.bus.fx.goo.burst({ x: mx, y: my, z: mz }, color, { n: 14, power: 7, up: 6, size: TIERS[newTier].r * 0.24 });
    this.bus.fx.goo.burst({ x: mx, y: my, z: mz }, candy, { n: 10, power: 6, up: 5, size: TIERS[newTier].r * 0.2 });
    this.bus.fx.rings.pulse({ x: mx, y: 0.1, z: mz }, color, TIERS[newTier].r * 3.4, 0.55);
    this.bus.fx.shake.add(0.22 + newTier * 0.13);
    this.bus.sfx.plip(newTier);

    // ANIMATION : les deux parents se compriment et s'aspirent vers le
    // point de fusion (fantômes, 0.3 s) au lieu de disparaître d'un coup.
    this._collapse(a, mx, my, mz);
    this._collapse(b, mx, my, mz);

    const g = this.spawn(a.owner, newTier, { x: mx, y: TIERS[newTier].r + 0.1, z: mz }, CFG.merge.popVy, candy);
    g.view.stretch(0.5);
    g.view.wobble(0.9);
    this.bus.onMerge(a.owner, newTier, { x: mx, y: my, z: mz });

    // ---- PRESSION (C) : la fusion libère la place, les grosses envoient du bruit
    this.pressure.onMerge(a.owner, { x: mx, z: mz });
    if (newTier >= CFG.pressure.mergeSendMinTier && newTier < FINAL_TIER) {
      this.pressure.send(other(a.owner), 'parasite', a.owner);
    }

    // ---- FUSION BONUS (aléatoire, paliers élevés) ----
    if (newTier >= CFG.merge.bonusMinTier && Math.random() < CFG.merge.bonusChance) {
      const kinds = ['shield', 'dmg', 'energy'];
      const kind = kinds[(Math.random() * kinds.length) | 0];
      if (kind === 'shield') {
        g.shieldT = CFG.merge.shieldDuration;
        g.view.setShield(true);
      } else if (kind === 'dmg') {
        g.dmgT = CFG.merge.dmgDuration;
      } else {
        this.bus.onEnergy?.(a.owner, CFG.merge.energyGain);
      }
      this.bus.fx.rings.pulse({ x: mx, y: 0.1, z: mz }, 0xFFE066, TIERS[newTier].r * 4.2, 0.7);
      this.bus.onBonus?.(a.owner, kind, { x: mx, y: my, z: mz });
    }
  }

  // parent aspiré vers le point de fusion : se comprime en 0.3 s
  _collapse(g, mx, my, mz) {
    g.dead = true;
    g.body.remove();
    this._ghosts.push({ view: g.view, r: g.r, t: 0, dur: CFG.merge.suckDuration, x: mx, y: my, z: mz });
  }

  _updateGhosts(dt) {
    for (let i = this._ghosts.length - 1; i >= 0; i--) {
      const gh = this._ghosts[i];
      gh.t += dt;
      const k = Math.min(1, gh.t / gh.dur);
      const v = gh.view;
      if (v && v.root) {
        const f = Math.min(1, 14 * dt);
        v.root.position.x += (gh.x - v.root.position.x) * f;
        v.root.position.y += (gh.y - v.root.position.y) * f;
        v.root.position.z += (gh.z - v.root.position.z) * f;
        const sq = 1 - k * 0.85;
        v.squash.scale.set(gh.r * sq, gh.r * sq * (1 + k * 0.5), gh.r * sq);
      }
      if (k >= 1) {
        if (v) v.dispose();
        this._ghosts.splice(i, 1);
      }
    }
  }

  _remove(g) {
    g.dead = true;
    g.body.remove();
    g.view.dispose();
  }

  // ---------- tours (palier >= 2) ----------
  _towers(dt) {
    for (const g of this.gomies) {
      if (g.dead) continue;
      if (g.padBuffT > 0) g.padBuffT = Math.max(0, g.padBuffT - dt);
      if (g.shieldT > 0) {
        g.shieldT = Math.max(0, g.shieldT - dt);
        if (g.shieldT === 0) g.view.setShield(false);
      }
      if (g.dmgT > 0) g.dmgT = Math.max(0, g.dmgT - dt);
      if (g.tier < 2) continue;
      g.atkCd -= dt;
      if (g.atkCd > 0) continue;
      const atk = TIERS[g.tier].atk;
      // cible : ennemi évolué le plus proche à portée
      let target = null, bestD = Infinity;
      for (const e of this.gomies) {
        if (e.dead || e.owner === g.owner || e.tier < 2) continue;
        const dx = e.body.pos.x - g.body.pos.x;
        const dz = e.body.pos.z - g.body.pos.z;
        const d = Math.hypot(dx, dz);
        if (d < atk.range && d < bestD) { bestD = d; target = e; }
      }
      if (!target) { g.atkCd = 0.4; continue; }
      const buff = g.padBuffT > 0 ? 0.55 : 1;
      g.atkCd = atk.cd * buff * (0.85 + Math.random() * 0.3);
      this._fire(g, target);
    }
  }

  _fire(from, target) {
    const p = this.projectiles.find(pr => !pr.active);
    if (!p) return;
    const atk = TIERS[from.tier].atk;
    const src = from.body.pos;
    const dst = target.body.pos;
    const dist = Math.hypot(dst.x - src.x, dst.z - src.z, (dst.y - src.y) * 0.6);
    p.active = true;
    p.mesh.visible = true;
    p.mesh.material = glowMat(from.owner === 'you' ? COLORS.you : COLORS.ai, 0.95);
    p.mesh.scale.setScalar(0.7 + from.tier * 0.22);
    p.from = new THREE.Vector3(src.x, src.y + from.r * 0.7, src.z);
    p.to = new THREE.Vector3(dst.x, dst.y + target.r * 0.5, dst.z);
    p.t = 0;
    p.dur = clamp(dist / 24, 0.32, 0.95);
    p.arc = 1.1 + dist * 0.14;
    p.dmg = atk.dmg * (from.dmgT > 0 ? CFG.merge.dmgFactor : 1);
    p.shooter = from;
    p.target = target;
    p.owner = from.owner;
    this.bus.sfx.pew();
  }

  _updateProjectiles(dt) {
    for (const p of this.projectiles) {
      if (!p.active) continue;
      p.t += dt;
      const k = Math.min(1, p.t / p.dur);
      p.mesh.position.lerpVectors(p.from, p.to, k);
      p.mesh.position.y += p.arc * 4 * k * (1 - k);
      if (p.t >= p.dur) {
        p.active = false;
        p.mesh.visible = false;
        const t = p.target;
        if (!t || t.dead || t.tier < 2) continue;   // le palier 1 ne prend JAMAIS de dégât
        // fusion bonus bouclier : le projectile est absorbé
        if (t.shieldT > 0) {
          this.bus.fx.rings.pulse(
            { x: t.body.pos.x, y: t.body.pos.y, z: t.body.pos.z }, 0x9FE8FF, t.r * 2.4, 0.4);
          this.bus.sfx.boing(0.6);
          continue;
        }
        t.hp -= p.dmg;
        t.view.setHp(t.hp / t.maxHp);
        t.view.squashKick(0.5);
        t.body.addAngvel((Math.random() - 0.5) * 6, (Math.random() - 0.5) * 4, (Math.random() - 0.5) * 6);
        this.bus.fx.goo.burst(
          { x: t.body.pos.x, y: t.body.pos.y + t.r * 0.5, z: t.body.pos.z },
          t.candy,
          { n: 6, power: 4, up: 3, size: 0.1, life: 0.5 }
        );
        this.bus.sfx.splat(0.5);
        this.bus.onDamage(p.owner, p.dmg);
        if (t.hp <= 0) this._destroy(t, p.owner);
      }
    }
  }

  _destroy(g, attackerOwner) {
    const pos = { x: g.body.pos.x, y: g.body.pos.y, z: g.body.pos.z };
    this.bus.fx.goo.burst(pos, g.candy, { n: 22, power: 9, up: 8, size: g.r * 0.3, life: 0.9 });
    this.bus.fx.rings.pulse({ x: pos.x, y: 0.1, z: pos.z }, g.candy, g.r * 5, 0.7);
    this.bus.fx.shake.add(0.55);
    this.bus.sfx.splat(1.3);
    this._remove(g);
    this.bus.onElimination(attackerOwner, pos);
  }

  // ---------- sorts ----------
  magnet(owner, duration) {
    if (this.counts(owner).total === 0) return false;
    this.magnetT[owner] = Math.max(this.magnetT[owner], duration);
    for (const g of this.gomies) {
      if (g.dead || g.owner !== owner) continue;
      this.bus.fx.rings.pulse(
        { x: g.body.pos.x, y: g.body.pos.y, z: g.body.pos.z },
        owner === 'you' ? COLORS.you : COLORS.ai, g.r * 2.6, 0.5, g.r * 0.6
      );
    }
    return true;
  }

  wave(owner) {
    const src = this.biggest(owner);
    if (!src) return false;
    const pos = { x: src.body.pos.x, y: 0.1, z: src.body.pos.z };
    const color = owner === 'you' ? COLORS.you : COLORS.ai;
    this.bus.fx.rings.pulse(pos, color, CFG.spells.ondeRadius * 2.4, 0.8);
    this.bus.fx.rings.pulse(pos, 0xFFFFFF, CFG.spells.ondeRadius * 1.6, 0.55);
    this.bus.fx.goo.burst(pos, color, { n: 16, power: 10, up: 5, size: 0.13, life: 0.6, grav: 14 });
    this.bus.fx.shake.add(0.5);
    this.bus.sfx.splat(1);
    for (const e of this.gomies) {
      if (e.dead || e.owner === owner) continue;
      const dx = e.body.pos.x - pos.x;
      const dz = e.body.pos.z - pos.z;
      const d = Math.hypot(dx, dz);
      if (d > CFG.spells.ondeRadius) continue;
      const nx = d > 0.01 ? dx / d : 1, nz = d > 0.01 ? dz / d : 0;
      const v = e.body.vel;
      e.body.setVel(v.x + nx * CFG.spells.ondePush, v.y + 5.5, v.z + nz * CFG.spells.ondePush);
      e.body.addAngvel(nz * 7, (Math.random() - 0.5) * 5, -nx * 7);
      e.view.squashKick(0.7);
      if (e.tier >= 2 && e.shieldT <= 0) {
        e.hp -= CFG.spells.ondeDmg;
        e.view.setHp(e.hp / e.maxHp);
        this.bus.onDamage(owner, CFG.spells.ondeDmg);
        if (e.hp <= 0) this._destroy(e, owner);
      }
    }
    return true;
  }

  // ---------- ATTERRISSAGE (D) : la précision compte ----------
  // Gomie à soi sous le point (x, z) qu'une chute de rayon rD toucherait
  // « pile ». Sert au marqueur (doré = pile), à l'IA et à landDrop.
  targetAt(owner, x, z, rD = TIERS[DROP_TIER].r * CFG.gomie.hitR, exclude = null) {
    let best = null, bestD = Infinity;
    for (const g of this.gomies) {
      if (g.dead || g === exclude || g.owner !== owner) continue;
      const dx = g.body.pos.x - x, dz = g.body.pos.z - z;
      const d = Math.hypot(dx, dz);
      const reach = rD + (g.body.r || g.r) + CFG.landing.tolerance;
      if (d < reach && d < bestD) { bestD = d; best = g; }
    }
    return best;
  }

  // peut-on nourrir g par une chute ? (pas englué, pas au palier final…)
  canFeed(g) {
    if (!g || g.dead || g.parasite || g.jelly) return false;
    if (g.tier >= FINAL_TIER || g.tier + 1 > CFG.landing.maxFeedTier) return false;
    return CFG.landing.anyTier || g.tier === DROP_TIER;
  }

  // Le Gomie qui finit sa chute entre dans la cuvette. hitG = le Gomie
  // percuté (collision), sinon on regarde sous lui.
  landDrop(body, view, owner, hitG = null) {
    const g = this.register(body, view, owner, DROP_TIER);
    g.wasAir = true;
    g.candy = view.candy;
    return this.resolveLanding(g, hitG);
  }

  // { kind: 'hit' | 'pop' | 'enemy' | 'miss' | 'blocked', tier, g }
  resolveLanding(g, hitG = null) {
    const owner = g.owner;
    const p = g.body.pos;
    const rD = g.body.r || g.r;
    let target = hitG && !hitG.dead && hitG !== g ? hitG : null;
    if (!target) {
      // sous lui : à soi d'abord, puis l'adverse
      target = this.targetAt(owner, p.x, p.z, rD, g);
      if (!target) {
        const t2 = this.targetAt(other(owner), p.x, p.z, rD);
        if (t2) target = t2;
      }
    }
    // pile sur un de SES Gomies → +1 palier
    if (target && target.owner === owner && !target.parasite) {
      if (!this.canFeed(target)) {
        this.streak[owner] = 0;
        return { kind: 'blocked', tier: target.tier, g };
      }
      const at = { x: target.body.pos.x, z: target.body.pos.z };
      g.mergeImmunity = 0;
      this._merge(target, g, at);
      const s = ++this.streak[owner];
      const opp = other(owner);
      for (let i = 0; i < CFG.pressure.perPreciseHit; i++) this.pressure.send(opp, 'parasite', owner);
      if (s % CFG.pressure.streakJelly === 0) this.pressure.send(opp, 'jelly', owner);
      return { kind: 'hit', tier: target.tier + 1, g: null, streak: s };
    }
    // pile sur un de ses PARASITES → il éclate (la précision nettoie)
    if (target && target.owner === owner && target.parasite) {
      this.pressure.pop(target);
      return { kind: 'pop', tier: DROP_TIER, g };
    }
    this.streak[owner] = 0;
    // sur un Gomie ADVERSE : il est repoussé, aucune fusion (A)
    if (target && target.owner !== owner) {
      const dx = target.body.pos.x - p.x, dz = target.body.pos.z - p.z;
      const d = Math.hypot(dx, dz) || 1;
      const v = target.body.vel;
      const k = CFG.landing.enemyPush / Math.max(1, 1 + target.tier * 0.35);
      target.body.setVel(v.x + dx / d * k, v.y + 3.5, v.z + dz / d * k);
      target.view.squashKick(0.8);
      target.view.wobble(0.6);
      if (target.parasite) this.pressure.pop(target);
      return { kind: 'enemy', tier: DROP_TIER, g };
    }
    // à côté : rien (et une petite flaque qui englue ses propres Gomies)
    if (CFG.landing.missJelly) {
      this.pressure.jellyAt(owner, p.x, p.z, CFG.landing.missJellyR, CFG.landing.missJellyLife);
    }
    return { kind: 'miss', tier: DROP_TIER, g };
  }

  // ---------- drag (joueur) ----------
  pick(raycaster, owner) {
    const meshes = [];
    for (const g of this.gomies) {
      if (g.dead || g.parasite || g.owner !== owner) continue;
      meshes.push(g.view.bodyMesh);
    }
    if (!meshes.length) return null;
    const hits = raycaster.intersectObjects(meshes, false);
    if (!hits.length) return null;
    return hits[0].object.userData.g || null;
  }

  // plus proche gomie d'un owner à moins de maxDist d'un point (aide au pick)
  closestTo(owner, x, z, maxDist = 3) {
    let best = null, bestD = maxDist * maxDist;
    for (const g of this.gomies) {
      if (g.dead || g.parasite || g.owner !== owner) continue;
      const dx = g.body.pos.x - x, dz = g.body.pos.z - z;
      const d2 = dx * dx + dz * dz;
      if (d2 < bestD) { bestD = d2; best = g; }
    }
    return best;
  }

  dragStart(g) {
    this.drag = { g, tx: g.body.pos.x, tz: g.body.pos.z };
    g.view.squashKick(0.55);
    g.view.wobble(0.55);
  }
  dragMove(x, z) {
    if (!this.drag) return;
    const R = CFG.arena.radius - this.drag.g.r - 0.1;
    const d = Math.hypot(x, z);
    if (d > R) { x = x / d * R; z = z / d * R; }
    this.drag.tx = x; this.drag.tz = z;
  }
  dragEnd() {
    if (this.drag) {
      this.drag.g.view.stretch(0.32);
      this.drag.g.view.wobble(0.4);
    }
    this.drag = null;
  }
  get dragging() { return !!(this.drag && !this.drag.g.dead); }

  // ---------- pads lumineux ----------
  _padTick(g, dt) {
    if (!this.pads.length || g.parasite) return;
    const p = g.body.pos;
    const grounded = p.y <= g.r + 0.35;
    g.onPad = false;
    if (!grounded) return;
    for (const pad of this.pads) {
      const dx = p.x - pad.x, dz = p.z - pad.z;
      if (dx * dx + dz * dz > (pad.r + g.r * 0.3) * (pad.r + g.r * 0.3)) continue;
      g.onPad = true;
      g.padT -= dt;
      if (g.padT <= 0) {
        g.padT = CFG.pads.cooldown;
        // boost des tours de l'owner à proximité
        for (const t of this.gomies) {
          if (t.dead || t.owner !== g.owner || t.tier < 2) continue;
          if (Math.hypot(t.body.pos.x - p.x, t.body.pos.z - p.z) < CFG.pads.towerRange) {
            t.padBuffT = CFG.pads.towerBuff;
          }
        }
        this.bus.fx.rings.pulse({ x: pad.x, y: 0.08, z: pad.z }, pad.color, pad.r * 3.2, 0.6);
        this.bus.fx.goo.burst(
          { x: pad.x, y: 0.4, z: pad.z }, pad.color,
          { n: 5, power: 3, up: 4, size: 0.1, life: 0.5 });
        this.bus.sfx.ding?.();
        this.bus.onPad?.(g.owner, { x: pad.x, y: 0.5, z: pad.z, color: pad.color });
      }
      return;
    }
  }

  // ---------- barrières rebondissantes ----------
  _barrierTick(g) {
    if (!this.barriers.length) return;
    const b = g.body;
    const p = b.pos, v = b.vel;
    for (const bar of this.barriers) {
      const dx = p.x - bar.x, dz = p.z - bar.z;
      const d = Math.hypot(dx, dz);
      const R = bar.r + g.r * 0.85;
      if (d > R || p.y > g.r * 2.4) continue;
      const nx = d > 1e-3 ? dx / d : 1, nz = d > 1e-3 ? dz / d : 0;
      p.x = bar.x + nx * R;
      p.z = bar.z + nz * R;
      const vr = v.x * nx + v.z * nz;
      if (vr < 0) {
        const k = 1 + CFG.barriers.restitution;
        v.x -= vr * nx * k;
        v.z -= vr * nz * k;
      } else {
        v.x += nx * 6; v.z += nz * 6;
      }
      b.addAngvel(nz * 6, (Math.random() - 0.5) * 4, -nx * 6);
      g.view.squashKick(0.5);
      g.view.wobble(0.35);
      this.bus.sfx.boing(0.75);
      this.bus.fx.rings.pulse({ x: bar.x, y: 0.2, z: bar.z }, 0xFFFFFF, bar.r * 2.2, 0.4);
    }
  }

  // ---------- redressement (arène) ----------
  _upright(g, dt, grounded, hSpeed) {
    if (!grounded || hSpeed > 4.5 || this.drag && this.drag.g === g) return;
    const b = g.body;
    const q = b.quat;
    _q.set(q.x, q.y, q.z, q.w);
    _up.set(0, 1, 0).applyQuaternion(_q);
    if (_up.y > 0.995) return;
    const angle = Math.acos(clamp(_up.y, -1, 1));
    // axe de rotation = up × monde-haut
    const ax = -_up.z, az = _up.x;
    const al = Math.hypot(ax, az) || 1;
    const gain = CFG.wander.upright * angle;
    const k = clamp(6 * dt, 0, 1);
    const aw = b.angvel;
    b.setAngvel(
      aw.x + ((ax / al) * gain * 2.2 - aw.x) * k,
      aw.y * (1 - k),
      aw.z + ((az / al) * gain * 2.2 - aw.z) * k
    );
  }

  // ---------- tick principal ----------
  tick(dt) {
    this.time += dt;
    const R = CFG.arena.radius;
    const magnetYou = this.magnetT.you > 0, magnetAI = this.magnetT.ai > 0;
    this.magnetT.you = Math.max(0, this.magnetT.you - dt);
    this.magnetT.ai = Math.max(0, this.magnetT.ai - dt);

    // ---- MANÈGE (D) : la cuvette tourne, les cibles bougent ----
    // le sens s'inverse en douceur toutes les reverseEvery secondes
    const C = CFG.carousel;
    const spinDir = clamp(Math.sin(this.time * Math.PI / C.reverseEvery) * 2.5, -1, 1);
    const flatR = R * CFG.arena.bowlFlatFrac;
    const bigYou = this.biggest('you'), bigAI = this.biggest('ai');

    for (const g of this.gomies) {
      if (g.dead) continue;
      g.mergeImmunity -= dt;

      const b = g.body;
      const p = b.pos;
      const v = b.vel;
      const isDragged = this.drag && this.drag.g === g;

      if (!isDragged) {
        // ---- errance + attraction de groupe ----
        let ax = 0, az = 0;
        const w1 = Math.sin(this.time * 0.7 + g.wanderSeed * 3.1);
        const w2 = Math.cos(this.time * 0.53 + g.wanderSeed * 7.7);
        ax += w1 * CFG.wander.jitter;
        az += w2 * CFG.wander.jitter;

        // attraction même palier / même propriétaire (les parasites, eux,
        // collent au plus gros Gomie de leur victime pour gêner les chutes)
        let near = null, nd = Infinity;
        if (g.parasite) {
          near = g.owner === 'you' ? bigYou : bigAI;
          if (near) {
            const dx = near.body.pos.x - p.x, dz = near.body.pos.z - p.z;
            nd = dx * dx + dz * dz;
            // il se colle AUTOUR (pas dessous) : visible, et il gêne la visée
            const stick = (near.body.r || near.r) + g.body.r + 0.45;
            if (nd < stick * stick) near = null;
          }
        } else for (const o of this.gomies) {
          if (o === g || o.dead || o.parasite || o.owner !== g.owner || o.tier !== g.tier) continue;
          const dx = o.body.pos.x - p.x;
          const dz = o.body.pos.z - p.z;
          const d2 = dx * dx + dz * dz;
          if (d2 < nd) { nd = d2; near = o; }
        }
        const magnetOn = g.owner === 'you' ? magnetYou : magnetAI;
        if (near) {
          const d = Math.sqrt(nd) || 1;
          const pull = g.parasite ? CFG.pressure.parasitePull
            : magnetOn ? CFG.wander.magnetPull : CFG.wander.groupPull;
          ax += ((near.body.pos.x - p.x) / d) * pull;
          az += ((near.body.pos.z - p.z) / d) * pull;
        }

        // ---- CUVETTE : dans la pente, rappel doux vers le centre ----
        const flat = flatR;
        const rd = Math.hypot(p.x, p.z);
        // ---- manège : vitesse tangentielle (la cible d'une chute bouge) ----
        if (rd > 0.05) {
          const tv = C.speed * spinDir * (C.inner + (1 - C.inner) * Math.min(1, rd / flatR));
          ax += (-p.z / rd) * tv;
          az += (p.x / rd) * tv;
        }
        if (rd > flat && rd > 0.001) {
          const k = Math.min(1, (rd - flat) / Math.max(0.001, CFG.arena.radius - flat));
          ax -= (p.x / rd) * CFG.arena.bowlPull * (0.35 + k);
          az -= (p.z / rd) * CFG.arena.bowlPull * (0.35 + k);
        }

        // au sol et à basse vitesse on pilote doucement la vélocité
        const grounded = p.y <= g.r + 0.12;
        const hs0 = Math.hypot(v.x, v.z);
        g.jelly = this.pressure.inJelly(g);
        const cap = g.jelly ? CFG.pressure.jellySpeed : magnetOn ? 8 : 3.4;
        if (grounded && hs0 < 4.5) {
          const hs = Math.hypot(ax, az);
          if (hs > cap) { ax = ax / hs * cap; az = az / hs * cap; }
          v.x = damp(v.x, ax, 6, dt);
          v.z = damp(v.z, az, 6, dt);
        } else {
          v.x += ax * dt;
          v.z += az * dt;
          const hs = Math.hypot(v.x, v.z);
          if (hs > cap) {
            v.x *= cap / hs;
            v.z *= cap / hs;
          }
        }
      } else {
        // ---- glissé par le joueur ----
        const dx = this.drag.tx - p.x;
        const dz = this.drag.tz - p.z;
        const d = Math.hypot(dx, dz);
        const sp = Math.min(20, 3 + d * 7);
        v.x = d > 0.05 ? (dx / d) * sp : 0;
        v.z = d > 0.05 ? (dz / d) * sp : 0;
        if (p.y > g.r + 0.06) v.y = Math.min(v.y, -6);
        else v.y = Math.min(v.y, 0);
      }

      // ---- barrières rayées (avant le mur) ----
      this._barrierTick(g);

      // ---- clamp au mur de l'arène (mathématique, rebond crédible) ----
      const dist = Math.hypot(p.x, p.z);
      const maxD = R - g.r - 0.05;
      if (dist > maxD) {
        const nx = p.x / dist, nz = p.z / dist;
        p.x = nx * maxD;
        p.z = nz * maxD;
        const vr = v.x * nx + v.z * nz;
        if (vr > 0) {
          v.x -= vr * nx * 1.55;
          v.z -= vr * nz * 1.55;
          if (vr > 3) {
            g.view.squashKick(Math.min(0.9, vr * 0.07));
            g.view.wobble(0.4);
            this.bus.sfx.boing(Math.min(0.9, vr * 0.06));
            b.addAngvel(nz * 5, 0, -nx * 5);
          }
        }
      }

      // ---- atterrissage : squash de juice ----
      const grounded = p.y <= g.r + 0.06;
      if (!g.wasAir && grounded && v.y < -3.5) {
        g.view.squashKick(Math.min(1.35, Math.abs(v.y) * 0.09));
      }
      g.wasAir = !grounded && p.y > g.r + 0.3;

      // ---- applique pos/vel ajustés ----
      b.setPos(p.x, p.y, p.z);
      b.setVel(v.x, v.y, v.z);

      // ---- pads lumineux ----
      this._padTick(g, dt);

      // ---- redressement doux (lisibilité) ----
      this._upright(g, dt, grounded, Math.hypot(v.x, v.z));

      // ---- synchro visuelle (position + quaternion du body) ----
      g.view.root.position.set(p.x, p.y, p.z);
      g.view.tick(dt, {
        mode: 'arena',
        vx: v.x, vz: v.z, vy: v.y,
        speed01: clamp(Math.hypot(v.x, v.z) / 8, 0, 1),
        grounded,
        quat: b.quat,
      });
    }

    // drag annulé si le gomie meurt/fusionne
    if (this.drag && this.drag.g.dead) this.drag = null;

    this._tryMerges(dt);
    this.pressure.tick(dt);
    this._updateGhosts(dt);
    this._towers(dt);
    this._updateProjectiles(dt);

    // nettoyage
    if (this.gomies.some(g => g.dead)) {
      this.gomies = this.gomies.filter(g => !g.dead);
    }
  }

  reset() {
    for (const g of this.gomies) {
      if (!g.dead) this._remove(g);
    }
    this.gomies.length = 0;
    for (const p of this.projectiles) { p.active = false; p.mesh.visible = false; }
    this.drag = null;
    this.magnetT.you = 0; this.magnetT.ai = 0;
    this.pressure.reset();
    this.streak.you = 0; this.streak.ai = 0;
  }
}
