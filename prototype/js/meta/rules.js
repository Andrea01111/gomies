// ============================================================
// GOMIES — meta/rules.js : RÈGLES de la méta-progression.
// Fonctions PURES : (profil, entrée, now, rng) -> { profile, ... }.
// Elles ne touchent ni au DOM ni au stockage, pour pouvoir être
// exécutées telles quelles côté serveur quand le duel en ligne
// arrivera (le serveur devient alors l'autorité).
// ============================================================
import {
  CARDS, RARITY, LEVEL_BONUS, UPGRADE_CARDS, UPGRADE_GOLD, UPGRADE_XP, RARITY_CARD_MULT,
  xpForLevel, MAX_ACCOUNT_LEVEL, levelUpReward, LEAGUES, TROPHIES, CHESTS, CHEST_CYCLE,
  CHEST_SLOTS, FREE_CHEST_HOURS, GEMS_PER_10MIN, DEMO_TIME_SCALE, SKINS, SHOP, STARTER,
} from './catalog.js';

export const SCHEMA_VERSION = 1;
const H = 3600 * 1000;
const clone = (o) => JSON.parse(JSON.stringify(o));
const randInt = (rng, a, b) => a + Math.floor(rng() * (b - a + 1));

export function chestDurationMs(type) { return CHESTS[type].hours * H * DEMO_TIME_SCALE; }
export function cardById(id) { return CARDS.find(c => c.id === id); }

// ---------------- profil neuf ----------------
export function newProfile(now = Date.now(), rng = Math.random) {
  const cards = {};
  for (const c of CARDS) cards[c.id] = { level: STARTER.cardLevel, count: 0 };
  const id = 'local-' + now.toString(36) + '-' + Math.floor(rng() * 1e9).toString(36);
  return {
    schema: SCHEMA_VERSION,
    id,
    name: 'Gomeur' + randInt(rng, 100, 999),
    createdAt: now,
    updatedAt: now,
    level: 1, xp: 0,
    gold: STARTER.gold, gems: STARTER.gems,
    trophies: 0, bestTrophies: 0,
    cards,
    skins: {
      owned: SKINS.filter(s => s.price === 0 && !s.unlock).map(s => s.id),
      color: STARTER.colorSkin, acc: STARTER.accSkin,
    },
    chests: [{ type: 'wood', unlockAt: null }, null, null, null],
    chestCycle: 0,
    freeChestAt: now,                       // le 1er coffre gratuit est prêt
    shop: { day: null, offers: [] },
    stats: { played: 0, wins: 0, losses: 0, fusions: 0, gomyssah: 0, bestTier: -1, perfects: 0, kills: 0 },
    history: [],
  };
}

// Migration de schéma (à compléter à chaque évolution du format).
export function migrate(p) {
  if (!p || typeof p !== 'object') return null;
  if (p.schema === SCHEMA_VERSION) {
    // nouvelles cartes ajoutées au catalogue -> niveau 1
    for (const c of CARDS) if (!p.cards[c.id]) p.cards[c.id] = { level: 1, count: 0 };
    return p;
  }
  return null; // format inconnu : on repart d'un profil neuf
}

// ---------------- dérivés ----------------
export function leagueFor(trophies) {
  let L = LEAGUES[0];
  for (const l of LEAGUES) if (trophies >= l.min) L = l;
  return L;
}
export function nextLeague(trophies) { return LEAGUES.find(l => l.min > trophies) || null; }

export function spellMultiplier(level) { return 1 + LEVEL_BONUS * (Math.max(1, level) - 1); }

export function upgradeCost(card, level) {
  if (level >= RARITY[card.rarity].maxLevel) return null;
  return {
    cards: Math.max(1, Math.ceil(UPGRADE_CARDS[level] * RARITY_CARD_MULT[card.rarity])),
    gold: UPGRADE_GOLD[level],
    xp: UPGRADE_XP[level],
  };
}

export function gemsToOpen(msLeft) {
  return Math.max(1, Math.ceil(msLeft / (10 * 60 * 1000 * DEMO_TIME_SCALE)) * GEMS_PER_10MIN);
}

export function chestState(slot, now) {
  if (!slot) return 'empty';
  if (slot.unlockAt === null) return 'locked';
  return now >= slot.unlockAt ? 'ready' : 'unlocking';
}

// ---------------- XP / niveau de compte ----------------
function addXp(p, amount, events) {
  p.xp += amount;
  while (p.level < MAX_ACCOUNT_LEVEL && p.xp >= xpForLevel(p.level)) {
    p.xp -= xpForLevel(p.level);
    p.level++;
    const r = levelUpReward(p.level);
    p.gold += r.gold; p.gems += r.gems;
    events.push({ type: 'levelUp', level: p.level, reward: r });
  }
}

// ---------------- coffres ----------------
// Tire le contenu d'un coffre (or, gemmes, cartes réparties par rareté).
export function rollChest(type, rng = Math.random) {
  const C = CHESTS[type];
  const loot = { gold: randInt(rng, C.gold[0], C.gold[1]), gems: randInt(rng, C.gems[0], C.gems[1]), cards: {} };
  const byR = (r) => CARDS.filter(c => c.rarity === r);
  const qty = (n) => (n >= 1 ? Math.round(n) : (rng() < n ? 1 : 0));
  const give = (pool, n) => {
    if (!pool.length || n <= 0) return;
    // 1 à 2 cartes différentes par rareté, comme une ouverture Clash
    const picks = pool.length > 1 && n >= 4 ? 2 : 1;
    const shuffled = [...pool].sort(() => rng() - 0.5).slice(0, picks);
    let left = n;
    shuffled.forEach((c, i) => {
      const k = i === shuffled.length - 1 ? left : Math.ceil(left * (0.45 + rng() * 0.3));
      if (k > 0) loot.cards[c.id] = (loot.cards[c.id] || 0) + k;
      left -= k;
    });
  };
  const nEpic = qty(C.cards * C.epicP);
  const nRare = qty(C.cards * C.rareP);
  give(byR('common'), Math.max(1, C.cards - nEpic - nRare));
  give(byR('rare'), nRare);
  give(byR('epic'), nEpic);
  return loot;
}

function applyLoot(p, loot) {
  p.gold += loot.gold; p.gems += loot.gems;
  for (const [id, n] of Object.entries(loot.cards)) p.cards[id].count += n;
}

export function startUnlock(profile, i, now = Date.now()) {
  const p = clone(profile);
  const s = p.chests[i];
  if (!s || s.unlockAt !== null) return { profile, error: 'Coffre indisponible' };
  if (p.chests.some(c => c && c.unlockAt !== null && now < c.unlockAt))
    return { profile, error: 'Un coffre est déjà en cours d’ouverture' };
  s.unlockAt = now + chestDurationMs(s.type);
  return { profile: p };
}

export function openChest(profile, i, now = Date.now(), rng = Math.random, { pay = false } = {}) {
  const p = clone(profile);
  const s = p.chests[i];
  if (!s) return { profile, error: 'Emplacement vide' };
  const state = chestState(s, now);
  if (state !== 'ready') {
    if (!pay) return { profile, error: 'Pas encore prêt' };
    const left = state === 'locked' ? chestDurationMs(s.type) : s.unlockAt - now;
    const cost = gemsToOpen(left);
    if (p.gems < cost) return { profile, error: 'Pas assez de gemmes' };
    p.gems -= cost;
  }
  const loot = rollChest(s.type, rng);
  applyLoot(p, loot);
  p.chests[i] = null;
  p.updatedAt = now;
  return { profile: p, loot, chest: s.type };
}

export function claimFreeChest(profile, now = Date.now(), rng = Math.random) {
  if (now < profile.freeChestAt) return { profile, error: 'Pas encore prêt' };
  const p = clone(profile);
  const loot = rollChest('free', rng);
  applyLoot(p, loot);
  p.freeChestAt = now + FREE_CHEST_HOURS * H * DEMO_TIME_SCALE;
  p.updatedAt = now;
  return { profile: p, loot, chest: 'free' };
}

// ---------------- fin de partie ----------------
// result = { win, reason, scores:{you,ai}, stats:{fusions,perfects,kills,dmg,best} }
export function applyMatch(profile, result, now = Date.now()) {
  const p = clone(profile);
  const S = result.stats || {};
  const events = [];
  const best = S.best ?? -1;

  const trophies = result.win ? TROPHIES.win : TROPHIES.lose;
  const floor = leagueFor(p.trophies).min;              // pas de descente de ligue
  const oldTrophies = p.trophies;
  p.trophies = Math.max(floor, p.trophies + trophies);
  p.bestTrophies = Math.max(p.bestTrophies, p.trophies);
  const oldLeague = leagueFor(oldTrophies), newLeague = leagueFor(p.trophies);
  if (newLeague.id !== oldLeague.id) events.push({ type: 'league', league: newLeague });

  const gold = Math.min(120, (result.win ? 25 : 8) + (S.fusions || 0) + 2 * (S.perfects || 0) + 3 * Math.max(0, best));
  const xp = (result.win ? 12 : 5) + 2 * Math.max(0, best);
  p.gold += gold;

  // Capitaliser sur ses acquis : record de palier = gemmes bonus
  let recordGems = 0;
  if (best > p.stats.bestTier) { recordGems = 5 * Math.max(1, best); p.gems += recordGems; events.push({ type: 'record', tier: best }); }

  // coffre de victoire (si un emplacement est libre)
  let chest = null;
  if (result.win) {
    const free = p.chests.findIndex(c => c === null);
    if (free >= 0) {
      chest = CHEST_CYCLE[p.chestCycle % CHEST_CYCLE.length];
      p.chests[free] = { type: chest, unlockAt: null };
      p.chestCycle++;
    } else events.push({ type: 'slotsFull' });
  }

  const st = p.stats;
  st.played++; result.win ? st.wins++ : st.losses++;
  st.fusions += S.fusions || 0; st.perfects += S.perfects || 0; st.kills += S.kills || 0;
  if (result.reason === 'GOMYSSAH' && result.win) st.gomyssah++;
  st.bestTier = Math.max(st.bestTier, best);

  addXp(p, xp, events);
  p.history.unshift({ at: now, win: !!result.win, score: result.scores, trophies: p.trophies - oldTrophies, best });
  p.history = p.history.slice(0, 10);
  p.updatedAt = now;
  return { profile: p, rewards: { trophies: p.trophies - oldTrophies, gold, xp, gems: recordGems, chest }, events };
}

// ---------------- cartes ----------------
export function upgradeCard(profile, cardId, now = Date.now()) {
  const card = cardById(cardId);
  const p = clone(profile);
  const c = p.cards[cardId];
  const cost = upgradeCost(card, c.level);
  if (!cost) return { profile, error: 'Niveau max' };
  if (c.count < cost.cards) return { profile, error: 'Pas assez de cartes' };
  if (p.gold < cost.gold) return { profile, error: 'Pas assez d’or' };
  c.count -= cost.cards; p.gold -= cost.gold; c.level++;
  const events = [];
  addXp(p, cost.xp, events);
  p.updatedAt = now;
  return { profile: p, events };
}

// ---------------- cosmétiques ----------------
export function buySkin(profile, skinId, now = Date.now()) {
  const s = SKINS.find(x => x.id === skinId);
  if (!s || s.unlock) return { profile, error: 'Indisponible' };
  if (profile.skins.owned.includes(skinId)) return { profile, error: 'Déjà possédé' };
  const p = clone(profile);
  if (p[s.currency] < s.price) return { profile, error: s.currency === 'gems' ? 'Pas assez de gemmes' : 'Pas assez d’or' };
  p[s.currency] -= s.price;
  p.skins.owned.push(skinId);
  p.updatedAt = now;
  return { profile: p };
}

export function equipSkin(profile, skinId, now = Date.now()) {
  const s = SKINS.find(x => x.id === skinId);
  if (!s || !profile.skins.owned.includes(skinId)) return { profile, error: 'Non possédé' };
  const p = clone(profile);
  if (s.kind === 'color') p.skins.color = skinId; else p.skins.acc = skinId;
  p.updatedAt = now;
  return { profile: p };
}

// Récompenses débloquées par la ligue (ex. couronne en Olympe).
export function grantLeagueUnlocks(profile) {
  if (leagueFor(profile.bestTrophies).id !== 'olympe' || profile.skins.owned.includes('a-crown')) return profile;
  const p = clone(profile);
  p.skins.owned.push('a-crown');
  return p;
}

// ---------------- boutique ----------------
const dayKey = (now) => new Date(now).toISOString().slice(0, 10);

export function refreshShop(profile, now = Date.now(), rng = Math.random) {
  const day = dayKey(now);
  if (profile.shop.day === day) return profile;
  const p = clone(profile);
  const pick = (r) => { const pool = CARDS.filter(c => c.rarity === r); return pool[Math.floor(rng() * pool.length)]; };
  const offers = [pick('common'), pick('common'), pick('rare'), rng() < 0.5 ? pick('epic') : pick('rare')]
    .map((c, i) => ({ i, cardId: c.id, qty: SHOP.dailyCardQty[c.rarity], price: SHOP.dailyCardPrice[c.rarity] * SHOP.dailyCardQty[c.rarity], bought: false }));
  offers[0] = { ...offers[0], price: 0, qty: 3 };   // cadeau du jour
  p.shop = { day, offers };
  return p;
}

export function buyDaily(profile, i, now = Date.now()) {
  const p = clone(profile);
  const o = p.shop.offers[i];
  if (!o || o.bought) return { profile, error: 'Déjà acheté' };
  if (p.gold < o.price) return { profile, error: 'Pas assez d’or' };
  p.gold -= o.price; o.bought = true;
  p.cards[o.cardId].count += o.qty;
  p.updatedAt = now;
  return { profile: p, loot: { gold: 0, gems: 0, cards: { [o.cardId]: o.qty } } };
}

export function buyOffer(profile, offerId, now = Date.now(), rng = Math.random) {
  const p = clone(profile);
  const g = SHOP.gold.find(x => x.id === offerId);
  if (g) {
    if (p.gems < g.price) return { profile, error: 'Pas assez de gemmes' };
    p.gems -= g.price; p.gold += g.qty; p.updatedAt = now;
    return { profile: p, loot: { gold: g.qty, gems: 0, cards: {} } };
  }
  const c = SHOP.chests.find(x => x.id === offerId);
  if (c) {
    if (p.gems < c.price) return { profile, error: 'Pas assez de gemmes' };
    p.gems -= c.price;
    const loot = rollChest(c.chest, rng);
    applyLoot(p, loot); p.updatedAt = now;
    return { profile: p, loot, chest: c.chest };
  }
  const gm = SHOP.gems.find(x => x.id === offerId);
  if (gm) {                       // ACHAT FICTIF : aucun paiement, démo uniquement
    p.gems += gm.qty; p.updatedAt = now;
    return { profile: p, loot: { gold: 0, gems: gm.qty, cards: {} } };
  }
  return { profile, error: 'Offre inconnue' };
}
