// ============================================================
// GOMIES — meta/store.js : COUCHE DE DONNÉES du compte joueur.
//
// L'UI ne parle QU'À MetaStore (API asynchrone, orientée actions).
// MetaStore délègue à un « adaptateur » :
//   - LocalAdapter (aujourd'hui) : règles exécutées dans le client,
//     profil persisté en localStorage.
//   - RemoteAdapter (demain, duel en ligne) : mêmes méthodes, chaque
//     action devient un appel HTTP ; le serveur exécute rules.js et
//     renvoie le profil à jour (le client n'est plus l'autorité).
// Changer d'adaptateur ne demande aucune modification de l'UI.
// ============================================================
import * as R from './rules.js';

const KEY = 'gomies.profile.v1';

// ---------- adaptateur local (localStorage) ----------
export class LocalAdapter {
  constructor(storage = globalThis.localStorage, { now = () => Date.now(), rng = Math.random } = {}) {
    this.storage = storage;
    this.now = now;
    this.rng = rng;
    this.profile = null;
  }

  async load() {
    let p = null, raw = null;
    try { raw = this.storage?.getItem(KEY) ?? null; p = R.migrate(JSON.parse(raw || 'null')); } catch { p = null; }
    if (!p && raw) {
      // profil illisible : on le garde de côté au lieu de l'écraser sans trace
      try { this.storage.setItem(KEY + '.corrupt-' + this.now(), raw); } catch { /* ignore */ }
      console.warn('[meta] profil illisible, sauvegardé à part et remplacé par un neuf');
    }
    if (!p) p = R.newProfile(this.now(), this.rng);
    p = R.refreshShop(p, this.now(), this.rng);
    this._save(p);
    return p;
  }

  // Retourne false si la persistance a échoué (quota, mode privé) :
  // la partie continue en mémoire, l'UI prévient le joueur.
  _save(p) {
    this.profile = p;
    try { this.storage?.setItem(KEY, JSON.stringify(p)); return true; } catch { return false; }
  }

  // Exécute une règle pure et persiste le résultat si elle réussit.
  async run(action, args) {
    const fn = ACTIONS[action];
    if (!fn) throw new Error('Action inconnue : ' + action);
    const res = fn(this.profile, args, this.now(), this.rng);
    const saved = res.error ? true : this._save(R.grantLeagueUnlocks(res.profile));
    return { ...res, profile: this.profile, ...(saved ? {} : { warning: 'Sauvegarde impossible sur cet appareil' }) };
  }

  async reset() {
    try { this.storage?.removeItem(KEY); } catch { /* ignore */ }
    return this.load();
  }
}

// Table des actions : même nom que les futurs endpoints serveur
// (POST /me/actions/<nom>), mêmes arguments.
const ACTIONS = {
  reportMatch:  (p, a, now)      => R.applyMatch(p, a.result, now),
  startUnlock:  (p, a, now)      => R.startUnlock(p, a.slot, now),
  openChest:    (p, a, now, rng) => R.openChest(p, a.slot, now, rng, { pay: !!a.pay }),
  claimFree:    (p, a, now, rng) => R.claimFreeChest(p, now, rng),
  upgradeCard:  (p, a, now)      => R.upgradeCard(p, a.cardId, now),
  buySkin:      (p, a, now)      => R.buySkin(p, a.skinId, now),
  equipSkin:    (p, a, now)      => R.equipSkin(p, a.skinId, now),
  buyDaily:     (p, a, now)      => R.buyDaily(p, a.index, now),
  buyOffer:     (p, a, now, rng) => R.buyOffer(p, a.offerId, now, rng),
  rename:       (p, a, now)      => {
    const name = String(a.name || '').trim().slice(0, 16);
    if (name.length < 2) return { profile: p, error: 'Pseudo trop court' };
    return { profile: { ...p, name, updatedAt: now } };
  },
};

// ---------- squelette d'adaptateur serveur (non branché) ----------
// Exemple de contrat pour le futur backend :
//   GET  {base}/me            -> profil
//   POST {base}/me/actions/X  -> { profile, ...résultat de la règle }
export class RemoteAdapter {
  constructor(base, token) { this.base = base; this.token = token; this.profile = null; }
  async _call(method, path, body) {
    const r = await fetch(this.base + path, {
      method, headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + this.token },
      body: body ? JSON.stringify(body) : undefined,
    });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    return r.json();
  }
  async load() { this.profile = await this._call('GET', '/me'); return this.profile; }
  async run(action, args) {
    try {
      const res = await this._call('POST', '/me/actions/' + action, args);
      if (res.profile) this.profile = res.profile;
      return res;
    } catch (err) {
      return { profile: this.profile, error: 'Serveur injoignable (' + (err?.message || err) + ')' };
    }
  }
  async reset() { throw new Error('Non disponible en ligne'); }
}

// ---------- façade utilisée par l'UI et le jeu ----------
export class MetaStore {
  constructor(adapter = new LocalAdapter()) {
    this.adapter = adapter;
    this.listeners = new Set();
  }
  get profile() { return this.adapter.profile; }
  onChange(fn) { this.listeners.add(fn); return () => this.listeners.delete(fn); }
  _emit() { for (const fn of this.listeners) fn(this.profile); }

  async init() { await this.adapter.load(); this._emit(); return this.profile; }
  async act(action, args = {}) {
    const res = await this.adapter.run(action, args);
    if (!res.error) this._emit();
    return res;
  }
  async reset() { await this.adapter.reset(); this._emit(); }

  // ---- lectures dérivées (synchrones, pour le jeu) ----
  cardLevel(cardId) { return this.profile?.cards[cardId]?.level || 1; }
  league() { return R.leagueFor(this.profile?.trophies || 0); }
}
