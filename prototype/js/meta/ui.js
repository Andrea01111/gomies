// ============================================================
// GOMIES — meta/ui.js : écrans méta (maquettes jouables, sans backend)
//   Accueil (combat + coffres) · Collection · Boutique · Profil
// + panneau de récompenses de fin de partie + ouverture de coffres.
// Toute action passe par MetaStore.act() (voir store.js).
// ============================================================
import {
  CARDS, RARITY, CHESTS, CHEST_SLOTS, LEAGUES, SKINS, SHOP, xpForLevel, MAX_ACCOUNT_LEVEL,
} from './catalog.js';
import * as R from './rules.js';
import { TIERS } from '../config.js';

const $ = (sel, root = document) => root.querySelector(sel);
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const fmt = (n) => n >= 10000 ? (n / 1000).toFixed(n >= 100000 ? 0 : 1).replace('.', ',') + ' k' : String(n);
const hex = (n) => '#' + n.toString(16).padStart(6, '0');

function fmtDur(ms) {
  const s = Math.max(0, Math.ceil(ms / 1000));
  if (s >= 3600) return Math.floor(s / 3600) + ' h ' + String(Math.floor((s % 3600) / 60)).padStart(2, '0');
  if (s >= 60) return Math.floor(s / 60) + ' min ' + String(s % 60).padStart(2, '0');
  return s + ' s';
}

export class MetaUI {
  constructor(store, preview, { onPlay, onHelp }) {
    this.store = store;
    this.preview = preview;
    this.onPlay = onPlay;
    this.onHelp = onHelp;
    this.tab = 'home';
    this.root = document.createElement('div');
    this.root.id = 'metaHub';
    this.root.innerHTML = `
      <div class="mTop">
        <div class="mLvl"><div class="mLvlNum"></div><div class="mXp"><div class="mXpFill"></div></div></div>
        <div class="mName"></div>
        <div class="mCur" data-cur="gold"><span>🪙</span><b></b></div>
        <div class="mCur" data-cur="gems"><span>💎</span><b></b></div>
      </div>
      <div class="mBody"></div>
      <nav class="mTabs">
        <button data-tab="shop"><span>🛒</span>Boutique</button>
        <button data-tab="cards"><span>🃏</span>Collection</button>
        <button data-tab="home"><span>⚔️</span>Combat</button>
        <button data-tab="profile"><span>👤</span>Profil</button>
      </nav>
      <div class="mModal hidden"></div>
      <div class="mToast"></div>`;
    document.getElementById('frame').appendChild(this.root);
    this.body = $('.mBody', this.root);
    this.modal = $('.mModal', this.root);
    this.root.querySelectorAll('.mTabs button').forEach(b =>
      b.addEventListener('click', () => this.show(b.dataset.tab)));
    $('.mTop .mLvl', this.root).addEventListener('click', () => this.show('profile'));
    store.onChange(() => this.render());
    // minuteurs des coffres
    setInterval(() => { if (this.visible && this.tab === 'home') this._tickTimers(); }, 1000);
  }

  get p() { return this.store.profile; }
  get visible() { return !this.root.classList.contains('hidden'); }

  setVisible(v) {
    this.root.classList.toggle('hidden', !v);
    if (v) this.render(); else this.preview.stop();
  }

  show(tab) { this.tab = tab; this.render(); this.body.scrollTop = 0; }

  toast(msg, bad = false) {
    const t = $('.mToast', this.root);
    t.textContent = msg; t.className = 'mToast show' + (bad ? ' bad' : '');
    clearTimeout(this._toastT);
    this._toastT = setTimeout(() => { t.className = 'mToast'; }, 1800);
  }

  async act(action, args, okMsg) {
    const res = await this.store.act(action, args);
    if (res.error) { this.toast(res.error, true); return null; }
    if (res.warning) this.toast(res.warning, true);
    else if (okMsg) this.toast(okMsg);
    for (const e of res.events || []) this._event(e);
    return res;
  }

  _event(e) {
    if (e.type === 'levelUp') this.toast(`Niveau ${e.level} ! +${e.reward.gold} 🪙 +${e.reward.gems} 💎`);
  }

  // ======================= rendu =======================
  render() {
    if (!this.p || !this.visible) return;
    const p = this.p;
    const need = p.level >= MAX_ACCOUNT_LEVEL ? 1 : xpForLevel(p.level);
    $('.mLvlNum', this.root).textContent = p.level;
    $('.mXpFill', this.root).style.width = Math.min(100, (p.xp / need) * 100) + '%';
    $('.mName', this.root).textContent = p.name;
    $('[data-cur="gold"] b', this.root).textContent = fmt(p.gold);
    $('[data-cur="gems"] b', this.root).textContent = fmt(p.gems);
    this.root.querySelectorAll('.mTabs button').forEach(b => b.classList.toggle('on', b.dataset.tab === this.tab));
    this.root.dataset.tab = this.tab;
    const fn = { home: this._home, cards: this._cards, shop: this._shop, profile: this._profile }[this.tab];
    fn.call(this);
    const slot = $('.mStage', this.body);
    if (slot) { this.preview.setLook(p.skins.color, p.skins.acc); this.preview.mount(slot); }
    else this.preview.stop();
  }

  // ---------------- ACCUEIL ----------------
  _home() {
    const p = this.p;
    const L = R.leagueFor(p.trophies), N = R.nextLeague(p.trophies);
    const prog = N ? (p.trophies - L.min) / (N.min - L.min) : 1;
    const now = Date.now();
    const freeReady = now >= p.freeChestAt;
    this.body.innerHTML = `
      <div class="mLeague" style="--lc:${L.color}">
        <div class="mLeagueIc">${L.icon}</div>
        <div class="mLeagueTxt"><b>${esc(L.name)}</b>
          <div class="mBar"><div style="width:${prog * 100}%"></div></div>
          <small>🏆 ${p.trophies}${N ? ' / ' + N.min + ' → ' + esc(N.name) : ' · ligue max'}</small></div>
      </div>
      <div class="mStage"></div>
      <button class="btn mPlay">⚔️ COMBAT</button>
      <div class="mSub">Duel IA · sorts de l'IA niv. ${L.aiLevel} · <a class="mHelp">règles</a></div>
      <button class="mFree ${freeReady ? 'ready' : ''}">🎁 <span>${freeReady ? 'Coffre gratuit !' : 'Coffre gratuit dans <i data-free></i>'}</span></button>
      <div class="mChests">${Array.from({ length: CHEST_SLOTS }, (_, i) => this._slotHtml(i, now)).join('')}</div>`;
    $('.mPlay', this.body).addEventListener('click', () => this.onPlay());
    $('.mHelp', this.body).addEventListener('click', () => this.onHelp());
    $('.mFree', this.body).addEventListener('click', async () => {
      const res = await this.act('claimFree', {});
      if (res) this.openReveal(res.chest, res.loot);
    });
    this.body.querySelectorAll('.mSlot').forEach(el => el.addEventListener('click', () => this._slotClick(+el.dataset.i)));
    this._tickTimers();
  }

  _slotHtml(i, now) {
    const s = this.p.chests[i];
    const st = R.chestState(s, now);
    if (st === 'empty') return `<div class="mSlot empty" data-i="${i}"><small>Emplacement libre</small></div>`;
    const C = CHESTS[s.type];
    const label = st === 'ready' ? '<b class="ok">OUVRIR !</b>'
      : st === 'locked' ? `<small>${fmtDur(R.chestDurationMs(s.type))}</small><b>Déverrouiller</b>`
      : `<small data-unlock="${i}"></small><b>💎 <span data-gems="${i}"></span></b>`;
    return `<div class="mSlot ${st}" data-i="${i}" style="--cc:${C.color}"><div class="mChestIc">${C.icon}</div>${label}</div>`;
  }

  _tickTimers() {
    const now = Date.now(), p = this.p;
    const f = $('[data-free]', this.body);
    if (f) { if (now >= p.freeChestAt) return this.render(); f.textContent = fmtDur(p.freeChestAt - now); }
    for (let i = 0; i < CHEST_SLOTS; i++) {
      const s = p.chests[i], u = $(`[data-unlock="${i}"]`, this.body);
      if (!u || !s) continue;
      if (now >= s.unlockAt) return this.render();
      u.textContent = fmtDur(s.unlockAt - now);
      $(`[data-gems="${i}"]`, this.body).textContent = R.gemsToOpen(s.unlockAt - now);
    }
  }

  _slotClick(i) {
    const s = this.p.chests[i], now = Date.now();
    const st = R.chestState(s, now);
    if (st === 'empty') return this.toast('Gagne un duel pour remporter un coffre');
    const C = CHESTS[s.type];
    if (st === 'ready') return this._open(i, false);
    const left = st === 'locked' ? R.chestDurationMs(s.type) : s.unlockAt - now;
    const gems = R.gemsToOpen(left);
    const busy = this.p.chests.some(c => R.chestState(c, now) === 'unlocking');
    this.openModal(`
      <div class="mBigIc">${C.icon}</div><h3>${C.name}</h3>
      <p>${C.cards} cartes · ${C.gold[0]}-${C.gold[1]} 🪙${C.gems[1] ? ` · jusqu'à ${C.gems[1]} 💎` : ''}</p>
      <div class="mRow">
        ${st === 'locked' ? `<button class="btn" data-a="unlock" ${busy ? 'disabled' : ''}>⏱ ${fmtDur(left)}</button>` : ''}
        <button class="btn ghost" data-a="pay">Ouvrir · ${gems} 💎</button>
      </div>
      ${st === 'locked' && busy ? '<small>Un seul coffre se déverrouille à la fois.</small>' : ''}`, {
      unlock: async () => { this.closeModal(); await this.act('startUnlock', { slot: i }, 'Déverrouillage lancé'); },
      pay: () => this._open(i, true),
    });
  }

  async _open(i, pay) {
    const res = await this.act('openChest', { slot: i, pay });
    if (res) this.openReveal(res.chest, res.loot);
  }

  // ---------------- ouverture de coffre (révélation carte par carte) ----------------
  openReveal(type, loot) {
    const C = CHESTS[type];
    const items = [];
    if (loot.gold) items.push({ ic: '🪙', n: '+' + loot.gold, name: 'Or', color: '#FFC93C' });
    if (loot.gems) items.push({ ic: '💎', n: '+' + loot.gems, name: 'Gemmes', color: '#7FE3FF' });
    for (const [id, n] of Object.entries(loot.cards)) {
      const c = R.cardById(id);
      items.push({ ic: c.icon, n: '×' + n, name: c.name, color: RARITY[c.rarity].color, rarity: RARITY[c.rarity].name });
    }
    let k = -1;
    this.openModal(`<div class="mReveal"><div class="mBigIc shake" style="--cc:${C.color}">${C.icon}</div>
      <div class="mRevealItem"></div><small class="mRevealHint">Touche pour ouvrir</small>
      <div class="mRevealAll"></div></div>`, {}, true);
    const step = () => {
      k++;
      const box = $('.mRevealItem', this.modal), ic = $('.mBigIc', this.modal);
      if (k === 0) ic.classList.add('open');
      if (k < items.length) {
        const it = items[k];
        box.innerHTML = `<div class="mCardPop" style="--rc:${it.color}"><div class="ic">${it.ic}</div><b>${it.n}</b><span>${esc(it.name)}</span>${it.rarity ? `<small>${it.rarity}</small>` : ''}</div>`;
        $('.mRevealHint', this.modal).textContent = `${items.length - k - 1} restant(s)`;
      } else if (k === items.length) {
        ic.style.display = 'none'; box.innerHTML = '';
        $('.mRevealAll', this.modal).innerHTML = items.map(it =>
          `<div class="mMini" style="--rc:${it.color}"><span>${it.ic}</span><b>${it.n}</b></div>`).join('');
        $('.mRevealHint', this.modal).textContent = 'Touche pour continuer';
      } else { this.modal.onclick = null; this.closeModal(); }
    };
    this.modal.onclick = step;
  }

  // ---------------- COLLECTION ----------------
  _cards() {
    const p = this.p;
    const cardHtml = (c) => {
      const st = p.cards[c.id], cost = R.upgradeCost(c, st.level);
      const ready = cost && st.count >= cost.cards;
      return `<div class="mCard ${ready ? 'up' : ''}" data-card="${c.id}" style="--rc:${RARITY[c.rarity].color}">
        <div class="ic">${c.icon}</div><div class="lv">Niv. ${st.level}</div>
        <div class="mBar ${ready ? 'full' : ''}"><div style="width:${cost ? Math.min(100, st.count / cost.cards * 100) : 100}%"></div>
          <span>${cost ? st.count + '/' + cost.cards : 'MAX'}</span></div>
        <b>${c.name}</b></div>`;
    };
    const skinHtml = (s) => {
      const owned = p.skins.owned.includes(s.id);
      const eq = p.skins.color === s.id || p.skins.acc === s.id;
      const sw = s.kind === 'color' ? `<i class="sw" style="background:${hex(s.hex)}"></i>` : `<i class="sw acc">${ACC_IC[s.asset] || '∅'}</i>`;
      const tag = eq ? '<em>Équipé</em>' : owned ? '<em class="g">Équiper</em>'
        : s.unlock ? `<em class="l">🔒 ${esc(s.unlock)}</em>` : `<em class="l">${s.price} ${s.currency === 'gems' ? '💎' : '🪙'}</em>`;
      return `<button class="mSkin ${eq ? 'on' : ''}" data-skin="${s.id}">${sw}<span>${esc(s.name)}</span>${tag}</button>`;
    };
    this.body.innerHTML = `
      <h2>Ton deck de sorts</h2>
      <p class="mHint">Chaque niveau = +6 % de puissance en duel. Améliore avec des cartes + de l'or.</p>
      <div class="mDeck">${CARDS.map(cardHtml).join('')}</div>
      <h2>Apparence</h2>
      <div class="mStage small"></div>
      <div class="mSkins">${SKINS.map(skinHtml).join('')}</div>`;
    this.body.querySelectorAll('.mCard').forEach(el => el.addEventListener('click', () => this._cardModal(el.dataset.card)));
    this.body.querySelectorAll('.mSkin').forEach(el => el.addEventListener('click', () => this._skinClick(el.dataset.skin)));
  }

  _cardModal(id) {
    const c = R.cardById(id), st = this.p.cards[id], cost = R.upgradeCost(c, st.level);
    const val = (lv) => {
      const v = c.base * R.spellMultiplier(lv);
      return (c.unit === 's' ? v.toFixed(1).replace('.', ',') : Math.round(v)) + (c.unit ? ' ' + c.unit : '');
    };
    this.openModal(`
      <div class="mCard big" style="--rc:${RARITY[c.rarity].color}"><div class="ic">${c.icon}</div><div class="lv">Niv. ${st.level}</div></div>
      <h3>${c.name} <small style="color:${RARITY[c.rarity].color}">${RARITY[c.rarity].name}</small></h3>
      <p>${esc(c.desc)}</p>
      <div class="mStatLine"><span>${c.stat}</span><b>${val(st.level)}</b>${cost ? `<b class="g">→ ${val(st.level + 1)}</b>` : ''}</div>
      <div class="mStatLine"><span>Cartes</span><b>${st.count}${cost ? ' / ' + cost.cards : ''}</b></div>
      ${cost ? `<button class="btn" data-a="up" ${st.count < cost.cards ? 'disabled' : ''}>Améliorer · ${cost.gold} 🪙</button>
        <small>+${cost.xp} XP de compte</small>` : '<b>Niveau maximum !</b>'}`, {
      up: async () => {
        const res = await this.act('upgradeCard', { cardId: id }, `${c.name} niveau ${st.level + 1} !`);
        if (res) this._cardModal(id);
      },
    });
  }

  async _skinClick(id) {
    const s = SKINS.find(x => x.id === id), p = this.p;
    if (p.skins.owned.includes(id)) return this.act('equipSkin', { skinId: id });
    if (s.unlock) return this.toast('Se débloque en ' + s.unlock);
    this.openModal(`<h3>${esc(s.name)}</h3><p>Acheter pour ${s.price} ${s.currency === 'gems' ? '💎' : '🪙'} ?</p>
      <div class="mRow"><button class="btn" data-a="buy">Acheter</button><button class="btn ghost" data-a="no">Annuler</button></div>`, {
      buy: async () => { this.closeModal(); if (await this.act('buySkin', { skinId: id }, 'Débloqué !')) await this.act('equipSkin', { skinId: id }); },
      no: () => this.closeModal(),
    });
  }

  // ---------------- BOUTIQUE ----------------
  _shop() {
    const p = this.p;
    const daily = p.shop.offers.map((o) => {
      const c = R.cardById(o.cardId);
      return `<button class="mOffer ${o.bought ? 'sold' : ''}" data-daily="${o.i}" style="--rc:${RARITY[c.rarity].color}">
        <div class="ic">${c.icon}</div><b>${c.name} ×${o.qty}</b>
        <em>${o.bought ? 'Acheté' : o.price === 0 ? 'GRATUIT' : o.price + ' 🪙'}</em></button>`;
    }).join('');
    const chests = SHOP.chests.map(o => `<button class="mOffer" data-offer="${o.id}" style="--rc:${CHESTS[o.chest].color}">
      <div class="ic">${CHESTS[o.chest].icon}</div><b>${CHESTS[o.chest].name}</b><em>${o.price} 💎</em></button>`).join('');
    const gold = SHOP.gold.map(o => `<button class="mOffer" data-offer="${o.id}" style="--rc:#FFC93C">
      <div class="ic">${o.icon}</div><b>${fmt(o.qty)} or</b><em>${o.price} 💎</em></button>`).join('');
    const gems = SHOP.gems.map(o => `<button class="mOffer" data-offer="${o.id}" style="--rc:#7FE3FF">
      <div class="ic">${o.icon}</div><b>${o.qty} gemmes</b><em><s>${o.label}</s> DÉMO</em></button>`).join('');
    const skins = SKINS.filter(s => s.price > 0 && !p.skins.owned.includes(s.id)).slice(0, 4).map(s =>
      `<button class="mOffer" data-skin="${s.id}" style="--rc:#FF6FB5"><div class="ic">${s.kind === 'color' ? `<i class="sw" style="background:${hex(s.hex)}"></i>` : ACC_IC[s.asset]}</div>
        <b>${esc(s.name)}</b><em>${s.price} ${s.currency === 'gems' ? '💎' : '🪙'}</em></button>`).join('');
    this.body.innerHTML = `
      <div class="mDemo">Boutique fictive · aperçu du test fermé · aucun paiement réel</div>
      <h2>Offres du jour <small>renouvelées dans ${fmtDur(this._msToMidnight())}</small></h2>
      <div class="mGrid">${daily}</div>
      ${skins ? `<h2>Apparence</h2><div class="mGrid">${skins}</div>` : ''}
      <h2>Coffres</h2><div class="mGrid two">${chests}</div>
      <h2>Or</h2><div class="mGrid two">${gold}</div>
      <h2>Gemmes</h2><div class="mGrid three">${gems}</div>`;
    this.body.querySelectorAll('[data-daily]').forEach(el => el.addEventListener('click', async () => {
      const res = await this.act('buyDaily', { index: +el.dataset.daily });
      if (res) this.openReveal('wood', res.loot);
    }));
    this.body.querySelectorAll('[data-offer]').forEach(el => el.addEventListener('click', async () => {
      const id = el.dataset.offer;
      const res = await this.act('buyOffer', { offerId: id });
      if (!res) return;
      if (res.chest) this.openReveal(res.chest, res.loot);
      else this.toast(res.loot.gems ? `+${res.loot.gems} 💎 (démo, gratuit)` : `+${fmt(res.loot.gold)} 🪙`);
    }));
    this.body.querySelectorAll('[data-skin]').forEach(el => el.addEventListener('click', () => this._skinClick(el.dataset.skin)));
  }

  _msToMidnight() {
    const n = new Date(), m = new Date(n); m.setUTCHours(24, 0, 0, 0); return m - n;
  }

  // ---------------- PROFIL ----------------
  _profile() {
    const p = this.p, s = p.stats;
    const L = R.leagueFor(p.trophies);
    const wr = s.played ? Math.round(s.wins / s.played * 100) : 0;
    const cell = (v, k) => `<div class="stat"><div class="v">${v}</div><div class="k">${k}</div></div>`;
    const leagues = LEAGUES.map(l => `<div class="mLg ${p.bestTrophies >= l.min ? 'on' : ''}" style="--lc:${l.color}">
      <span>${l.icon}</span><b>${esc(l.name)}</b><small>🏆 ${l.min}${l.id === 'olympe' ? ' · 👑 Couronne' : ''}</small></div>`).join('');
    const hist = p.history.length ? p.history.map(h => `<div class="mHist ${h.win ? 'w' : 'l'}">
      <b>${h.win ? 'Victoire' : 'Défaite'}</b><span>${h.score ? h.score.you + ' – ' + h.score.ai : ''}</span>
      <span>${h.best >= 0 ? esc(TIERS[h.best].name) : '—'}</span><em>${h.trophies >= 0 ? '+' : ''}${h.trophies} 🏆</em></div>`).join('')
      : '<p class="mHint">Aucune partie pour l’instant.</p>';
    this.body.innerHTML = `
      <div class="mProfileHead">
        <div class="mStage avatar"></div>
        <div><input class="mNameIn" maxlength="16" value="${esc(p.name)}" aria-label="Pseudo">
          <div class="mHint">Niveau ${p.level} · ${esc(L.icon + ' ' + L.name)}</div>
          <div class="mHint mono">ID ${esc(p.id)}</div></div>
      </div>
      <div class="mDemo">Compte local (démo) · la synchro en ligne arrivera avec le duel en ligne</div>
      <div class="mStats">${cell('🏆 ' + p.trophies, 'TROPHÉES')}${cell(p.bestTrophies, 'RECORD')}
        ${cell(s.wins + ' / ' + s.played, 'VICTOIRES')}${cell(wr + ' %', 'TAUX')}
        ${cell(s.fusions, 'FUSIONS')}${cell(s.gomyssah, 'GOMYSSAH')}
        ${cell(s.bestTier >= 0 ? esc(TIERS[s.bestTier].name) : '—', 'MEILLEUR PALIER')}${cell(s.perfects, 'CHUTES PARFAITES')}</div>
      <h2>Chemin des ligues</h2><div class="mLeagues">${leagues}</div>
      <h2>Dernières parties</h2>${hist}
      <button class="btn ghost mReset">Réinitialiser la progression</button>`;
    const inp = $('.mNameIn', this.body);
    inp.addEventListener('change', () => this.act('rename', { name: inp.value }, 'Pseudo enregistré'));
    inp.addEventListener('keydown', (e) => { if (e.key === 'Enter') inp.blur(); });
    const rb = $('.mReset', this.body);
    rb.addEventListener('click', async () => {
      if (!rb.dataset.armed) { rb.dataset.armed = '1'; rb.textContent = 'Touche encore pour confirmer'; return; }
      await this.store.reset(); this.toast('Progression réinitialisée');
    });
  }

  // ---------------- modale générique ----------------
  openModal(html, actions = {}, bare = false) {
    this.modal.innerHTML = `<div class="mSheet ${bare ? 'bare' : ''}">${bare ? '' : '<button class="mClose">✕</button>'}${html}</div>`;
    this.modal.classList.remove('hidden');
    this.modal.onclick = bare ? null : (e) => { if (e.target === this.modal) this.closeModal(); };
    $('.mClose', this.modal)?.addEventListener('click', () => this.closeModal());
    this.modal.querySelectorAll('[data-a]').forEach(b => b.addEventListener('click', (e) => { e.stopPropagation(); actions[b.dataset.a]?.(); }));
  }
  closeModal() { this.modal.classList.add('hidden'); this.modal.innerHTML = ''; this.modal.onclick = null; }

  // ---------------- récompenses de fin de partie ----------------
  // Panneau inséré dans l'écran de fin existant (#end).
  showRewards(endEl, res) {
    let box = endEl.querySelector('#metaRewards');
    if (!box) {
      box = document.createElement('div');
      box.id = 'metaRewards';
      endEl.insertBefore(box, endEl.lastElementChild);
    }
    const r = res.rewards;
    const ev = res.events || [];
    const line = (ic, v, k) => `<div class="mRw"><span>${ic}</span><b>${v}</b><small>${k}</small></div>`;
    const extra = ev.map(e =>
      e.type === 'levelUp' ? `<div class="mRwEv">⭐ Niveau ${e.level} ! +${e.reward.gold} 🪙 +${e.reward.gems} 💎</div>`
      : e.type === 'league' ? `<div class="mRwEv">${e.league.icon} Nouvelle ligue : ${esc(e.league.name)} !</div>`
      : e.type === 'record' ? `<div class="mRwEv">🏅 Nouveau record : ${esc(TIERS[e.tier].name)} !</div>`
      : e.type === 'slotsFull' ? '<div class="mRwEv warn">Emplacements de coffres pleins : ouvre-les !</div>' : '').join('');
    const p = this.p, need = xpForLevel(p.level);
    box.innerHTML = `<div class="mRwRow">
        ${line('🏆', (r.trophies >= 0 ? '+' : '') + r.trophies, 'TROPHÉES')}
        ${line('🪙', '+' + r.gold, 'OR')}
        ${line('⭐', '+' + r.xp, 'XP')}
        ${r.gems ? line('💎', '+' + r.gems, 'RECORD') : ''}
        ${r.chest ? line(CHESTS[r.chest].icon, '1', CHESTS[r.chest].name.toUpperCase()) : ''}
      </div>
      <div class="mRwXp"><span>Niv. ${p.level}</span><div class="mBar"><div style="width:${Math.min(100, p.xp / need * 100)}%"></div></div><span>${p.xp}/${need}</span></div>
      ${extra}`;
  }
}

const ACC_IC = { antenna: '📡', hat: '🎩', glasses: '🕶️', crown: '👑', halo: '😇' };
