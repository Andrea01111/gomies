// ============================================================
// GOMIES — meta/catalog.js : contenu STATIQUE de la méta-progression
// (cartes, ligues, coffres, boutique, courbes). Aucune logique ici :
// tout est donnée pure, réutilisable telle quelle côté serveur.
// Inspiration : Clash Royale (cartes améliorables, coffres à
// minuteur, trophées/ligues) + Clash of Clans (niveau de compte).
// ============================================================

// Démo / test fermé : les minuteurs de coffres sont accélérés
// (1 h réelle = 1 min). Mettre 1 pour des durées « vraies ».
export const DEMO_TIME_SCALE = 1 / 60;

export const RARITY = {
  common: { name: 'Commune', color: '#8FD0F5', maxLevel: 10 },
  rare:   { name: 'Rare',    color: '#FFA94D', maxLevel: 10 },
  epic:   { name: 'Épique',  color: '#B491FF', maxLevel: 10 },
};

// Cartes de sorts : l'index `slot` correspond aux 4 sorts du HUD
// (main.js castSpell(owner, i)). `boost` = paramètres de CFG.spells
// multipliés par le bonus de niveau.
export const CARDS = [
  { id: 'shield', slot: 0, name: 'Bouclier', icon: '🛡️', rarity: 'common',
    desc: 'Bulle protectrice pendant la chute.', stat: 'Durée', base: 3.5, unit: 's',
    boost: ['shieldDuration'] },
  { id: 'turbo',  slot: 1, name: 'Turbo',    icon: '⚡', rarity: 'common',
    desc: 'Accélère ta chute et ton pilotage.', stat: 'Durée', base: 3.0, unit: 's',
    boost: ['turboDuration'] },
  { id: 'magnet', slot: 2, name: 'Aimant',   icon: '🧲', rarity: 'rare',
    desc: 'Attire tes Gomies jumeaux pour fusionner.', stat: 'Durée', base: 3.0, unit: 's',
    boost: ['magnetDuration'] },
  { id: 'wave',   slot: 3, name: 'Onde',     icon: '💥', rarity: 'epic',
    desc: "Onde de choc qui repousse et blesse l'adversaire.", stat: 'Dégâts', base: 12, unit: '',
    boost: ['ondeDmg', 'ondePush'] },
];

// Bonus par niveau au-dessus du niveau 1 (choix d'Andrea : modèle
// Clash Royale, la progression donne un avantage en partie).
export const LEVEL_BONUS = 0.06;

// Cartes (copies) et or nécessaires pour passer du niveau n au n+1.
// index = niveau actuel (1..9).
export const UPGRADE_CARDS = [0, 2, 4, 10, 20, 50, 100, 200, 400, 800];
export const UPGRADE_GOLD  = [0, 5, 20, 50, 150, 400, 1000, 2000, 4000, 8000];
export const UPGRADE_XP    = [0, 4, 5, 6, 10, 25, 50, 100, 200, 400];
// les raretés supérieures démarrent plus haut (comme dans Clash Royale)
export const RARITY_CARD_MULT = { common: 1, rare: 0.4, epic: 0.1 };

// Niveau de compte : XP nécessaire pour passer au niveau suivant.
export function xpForLevel(lv) { return 20 + lv * 25 + lv * lv * 5; }
export const MAX_ACCOUNT_LEVEL = 30;
export function levelUpReward(lv) { return { gold: 50 * lv, gems: 10 }; }

// Ligues (arènes de trophées). `aiLevel` = niveau des sorts de l'IA.
export const LEAGUES = [
  { id: 'prairie', name: 'Prairie Bonbon',   min: 0,    aiLevel: 1, color: '#7BE495', icon: '🍬' },
  { id: 'lagon',   name: 'Lagon Corail',     min: 200,  aiLevel: 2, color: '#2FD3FF', icon: '🪸' },
  { id: 'chateau', name: 'Château Gélatine', min: 500,  aiLevel: 3, color: '#FF6FB5', icon: '🏰' },
  { id: 'ciel',    name: 'Ciel Sucré',       min: 1000, aiLevel: 5, color: '#B491FF', icon: '🎈' },
  { id: 'olympe',  name: 'Olympe Gomie',     min: 1800, aiLevel: 7, color: '#FFC93C', icon: '👑' },
];

export const TROPHIES = { win: 30, lose: -18 };

// Coffres : durée en HEURES (accélérée par DEMO_TIME_SCALE).
export const CHESTS = {
  free:   { name: 'Coffre gratuit',   icon: '🎁', hours: 0, gold: [15, 30],  cards: 4,  rareP: 0.15, epicP: 0.02, gems: [0, 0],  color: '#59E38B' },
  wood:   { name: 'Coffre en bois',   icon: '📦', hours: 0.5, gold: [20, 40], cards: 5, rareP: 0.15, epicP: 0.02, gems: [0, 0],  color: '#C98A4B' },
  silver: { name: "Coffre d'argent",  icon: '🥈', hours: 3,  gold: [40, 70],  cards: 12, rareP: 0.2,  epicP: 0.04, gems: [0, 2],  color: '#C9D6E8' },
  gold:   { name: "Coffre d'or",      icon: '🥇', hours: 8,  gold: [120, 200], cards: 35, rareP: 0.25, epicP: 0.08, gems: [2, 6],  color: '#FFC93C' },
  magic:  { name: 'Coffre magique',   icon: '🔮', hours: 12, gold: [300, 450], cards: 80, rareP: 0.35, epicP: 0.15, gems: [5, 12], color: '#B491FF' },
};
// Cycle de coffres gagnés en victoire (déterministe, comme Clash Royale).
export const CHEST_CYCLE = ['silver', 'silver', 'wood', 'gold', 'silver', 'silver', 'gold', 'silver', 'magic'];
export const CHEST_SLOTS = 4;
export const FREE_CHEST_HOURS = 4;
// Gemmes pour ouvrir tout de suite : 1 gemme / 10 min restantes (temps réel affiché).
export const GEMS_PER_10MIN = 1;

// Cosmétiques (collection) : couleurs du Gomie + accessoires GLB.
export const SKINS = [
  { id: 'c-gelee',     kind: 'color', name: 'Gelée turquoise', hex: 0x2596A4, price: 0,   currency: 'gold' },
  { id: 'c-bleu',      kind: 'color', name: 'Bleu bonbon',     hex: 0x2FA8FF, price: 0,   currency: 'gold' },
  { id: 'c-rose',      kind: 'color', name: 'Rose fraise',     hex: 0xFF5FA8, price: 0,   currency: 'gold' },
  { id: 'c-jaune',     kind: 'color', name: 'Jaune citron',    hex: 0xFFD400, price: 300, currency: 'gold' },
  { id: 'c-violet',    kind: 'color', name: 'Violet raisin',   hex: 0x9B5BFF, price: 300, currency: 'gold' },
  { id: 'c-turquoise', kind: 'color', name: 'Turquoise lagon', hex: 0x21E0CE, price: 60,  currency: 'gems' },
  { id: 'c-orange',    kind: 'color', name: 'Orange sanguine', hex: 0xFF8A1F, price: 60,  currency: 'gems' },
  { id: 'a-none',      kind: 'acc',   name: 'Sans accessoire', asset: null,      price: 0,   currency: 'gold' },
  { id: 'a-antenna',   kind: 'acc',   name: 'Antenne',         asset: 'antenna', price: 500, currency: 'gold' },
  { id: 'a-hat',       kind: 'acc',   name: 'Chapeau',         asset: 'hat',     price: 120, currency: 'gems' },
  { id: 'a-glasses',   kind: 'acc',   name: 'Lunettes',        asset: 'glasses', price: 150, currency: 'gems' },
  { id: 'a-crown',     kind: 'acc',   name: 'Couronne',        asset: 'crown',   price: 0,   currency: 'gold', unlock: 'Ligue Olympe Gomie' },
  { id: 'a-halo',      kind: 'acc',   name: 'Auréole',         asset: 'halo',    price: 400, currency: 'gems' },
];

// Boutique (fictive : aucun paiement réel, tout est simulé).
export const SHOP = {
  // offres quotidiennes : cartes contre or (tirées chaque jour)
  dailyCardPrice: { common: 10, rare: 100, epic: 1000 },
  dailyCardQty:   { common: 10, rare: 5, epic: 1 },
  chests: [
    { id: 'shop-gold',  chest: 'gold',  price: 160, currency: 'gems' },
    { id: 'shop-magic', chest: 'magic', price: 500, currency: 'gems' },
  ],
  gold: [
    { id: 'gold-s', qty: 1000,  price: 60,  currency: 'gems', icon: '💰' },
    { id: 'gold-m', qty: 10000, price: 500, currency: 'gems', icon: '💰' },
  ],
  // packs de gemmes : FICTIFS, le bouton crédite gratuitement en démo
  gems: [
    { id: 'gems-s', qty: 80,   label: '0,99 €', icon: '💎' },
    { id: 'gems-m', qty: 500,  label: '4,99 €', icon: '💎' },
    { id: 'gems-l', qty: 1200, label: '9,99 €', icon: '💎' },
  ],
};

export const STARTER = { gold: 200, gems: 100, cardLevel: 1, colorSkin: 'c-gelee', accSkin: 'a-none' };
