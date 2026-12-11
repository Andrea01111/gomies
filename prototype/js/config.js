// ============================================================
// GOMIES — Prototype v0.2 · Configuration & équilibrage
// Tous les chiffres du jeu sont ici : facile à tuner.
// ============================================================

export const COLORS = {
  you:      0x35E0FF, // cyan (anneau + outline owner)
  youDeep:  0x0FA6D6,
  ai:       0xFF6FB5, // rose/corail (anneau + outline owner)
  aiDeep:   0xD2418B,
  gold:     0xFFC93C,
  ink:      0x2B2140,
  cream:    0xFFF6E9,
  mint:     0x4FE08A,
  lemon:    0xFFD400,
  orange:   0xFF8A1F,
  grape:    0x9B5BFF,
  sky:      0x9ED8FF,
};

// Palette BONBON saturée : chaque Gomie reçoit une couleur ALÉATOIRE
// (comme l'arène de référence), l'appartenance se lit à l'anneau.
export const CANDY = [
  { name: 'bleu',      hex: 0x2FA8FF },
  { name: 'jaune',     hex: 0xFFD400 },
  { name: 'rose',      hex: 0xFF5FA8 },
  { name: 'violet',    hex: 0x9B5BFF },
  { name: 'orange',    hex: 0xFF8A1F },
  { name: 'turquoise', hex: 0x21E0CE },
];

// Chaine d'évolution — 7 paliers (v0.2 : +2 intermédiaires).
// points gagnés quand on CRÉE ce palier.
// Palier 0 = le Gomie lâché dans le tube (immunisé aux tours).
export const TIERS = [
  { name: "P'tit Gom", r: 0.90, hp: 9999, atk: null,                          pts: 0  },
  { name: "Gomit",     r: 1.02, hp: 70,   atk: null,                          pts: 2  },
  { name: "Gomie",     r: 1.18, hp: 110,  atk: { dmg: 9,  cd: 4.2, range: 10.5 }, pts: 4  },
  { name: "Gomax",     r: 1.38, hp: 160,  atk: { dmg: 12, cd: 3.9, range: 12.0 }, pts: 7  },
  { name: "Goméga",    r: 1.62, hp: 220,  atk: { dmg: 16, cd: 3.6, range: 13.5 }, pts: 11 },
  { name: "Gomzilla",  r: 1.90, hp: 300,  atk: { dmg: 21, cd: 3.2, range: 15.0 }, pts: 16 },
  { name: "GOMYSSAH",  r: 2.25, hp: 400,  atk: { dmg: 27, cd: 2.8, range: 16.5 }, pts: 22 },
];
// Rayon de COLLISION = TIERS[tier].r * CFG.gomie.hitR.
// Le modèle mesure 2.07 de haut pour 0.81 de large (ratio 2.5 mesuré sur
// Images/Personnage/image.jpeg) : TIERS[tier].r reste l'échelle VISUELLE,
// hitR ramène le gabarit physique sur la largeur réelle du corps.
export const FINAL_TIER = TIERS.length - 1; // index du GOMYSSAH
export const DROP_TIER = 0;                 // palier lâché dans le tube

// Rayon d'arène en fonction du nombre de joueurs : 1v1 -> 13, 2v2 -> 18.4.
// L'aire doit croître avec le nombre de Gomies pour que les fusions
// restent possibles.
export function arenaRadius(nbPlayers) {
  const n = Math.max(2, nbPlayers);
  return CFG.arena.baseRadius * Math.sqrt(n / 2);
}

export const CFG = {
  // ---- gabarit physique ----
  gomie: {
    hitR: 0.42,             // rayon de collision = TIERS.r * hitR
  },
  match: {
    duration: 180,          // secondes
    respawnAtSameTime: true,// les deux joueurs lâchent ensemble au GO
    fallsPerPlayer: 8,      // lâchers MÁX par joueur, ensuite 100 % arène
    players: 2,             // nombre de joueurs du match (pilote le rayon d'arène)
  },
  tube: {
    radius: 9.0,            // élargi (5.7 avant) : place pour 2 Gomies + plateformes
    top: 300,               // y du haut du tube
    exit: 70,               // y de la sortie du tube (le reste = air libre pour viser)
    obstacleMinY: 88,       // plus bas obstacle
    obstacleStep: [18, 22], // désencombré : ~10-12 rangées lisibles
    platformStep: [20, 30], // espacement des plateformes PRATICABLES
    // ---- PLATEAU DE DÉPART au-dessus du tube (v0.4) ----
    // Anneau suspendu : tous les Gomies y apparaissent (un emplacement
    // par joueur), puis sautent dans l'ouverture centrale (trappe iris
    // ouverte au GO). Aucun collider : le Gomie est tenu sur son
    // emplacement tant qu'il n'a pas sauté.
    deckRise: 4.0,          // hauteur du plateau au-dessus de tube.top
    deckR: 8.2,             // rayon extérieur du plateau
    deckHoleR: 3.1,         // rayon de l'ouverture (trappe)
    deckSlotR: 5.6,         // rayon des emplacements de départ
    readyHold: 0.9,         // s sur le plateau avant le saut auto (respawn)
    hopTime: 0.6,           // durée du saut plateau -> ouverture
    hopVy: 9.0,
    bubbles: 260,           // bulles qui remontent dans le tube (décor)
  },
  arena: {
    // ARÈNE DYNAMIQUE : le rayon dépend du nombre de joueurs (voir
    // arenaRadius ci-dessous). Valeur courante = celle du match en cours.
    baseRadius: 13,
    radius: 13,
    capPerPlayer: 12,       // max Gomies par joueur (18 rendait l'arène bouchée)
    bowlFlatFrac: 0.55,     // rayon du fond plat = radius * cette fraction
    bowlDepth: 2.6,         // hauteur de la remontée des bords
    bowlPull: 5.0,          // rappel vers le centre dans la pente (u/s²)
  },
  fall: {
    maxSpeed: 27,           // vitesse de chute de croisière
    turboSpeed: 42,
    diveSpeed: 58,
    diveDuration: 0.38,
    diveCooldown: 3.0,
    steerSpeed: 15,         // vitesse horizontale
    steerLerp: 11,
    hp: 100,
    obstacleDmg: 35,
    iframes: 0.65,
    knockUp: 7.5,
    knockOut: 8,
    startDelay: 1.7,        // délai après atterrissage avant nouvelle chute
    deadDelay: 2.6,         // délai après Gomie écrasé
    minGapWall: 0.15,
    // ---- orientation : DEBOUT, réaliste (type personnage GTA6) ----
    // Le Gomie tombe debout. Il ne tourne sur lui-même QUE sur un choc :
    // aucune rotation aléatoire au spawn, retour vertical amorti, vitesse
    // angulaire plafonnée pour ne jamais partir en toupie.
    upright: 7.5,           // couple de redressement (retour debout)
    angularDamping: 2.4,    // amortissement angulaire de croisière
    hitSpin: 3.2,           // couple de rotation ajouté par un choc
    maxSpin: 9.0,           // rad/s — plafond absolu de vitesse angulaire
    // ---- marche sur les plateformes (il avance seul, saute seul) ----
    walkSpeed: 3.4,         // vitesse de marche sur une plateforme
    jumpVy: 11.5,           // impulsion de saut (auto ou joueur)
    jumpCooldown: 0.5,
    jumpCharge: 0.25,       // maintien max avant un saut plus long
    impactSquash: 0.075,    // squash ∝ vitesse d'impact
    landSquash: 0.045,      // squash ∝ vitesse verticale à l'atterrissage
    // précision d'atterrissage (chute PILE) : voir CFG.landing (arène v0.4)
    // ---- cap (rotation en lacet) piloté par le joueur ----
    yawGain: 9,             // rad/s par rad d'écart au cap voulu
    yawMax: 5.5,            // rad/s — vitesse de virage max
    hitStun: 0.55,          // s de rotation LIBRE après un contact
  },
  // ---- commandes tactiles de la chute (js/controls.js) ----
  controls: {
    slop: 12,               // px : en dessous, le geste est un tap
    tapMax: 0.28,           // s : durée max d'un tap
    doubleTap: 0.32,        // s : 2 taps rapprochés = plongeon
    holdToGo: 0.16,         // s : doigt maintenu → il avance
    turnPerPx: 0.0105,      // rad par px de slide horizontal
    pitchPerPx: 1 / 300,    // rad par px de slide vertical
    pitchMax: 0.45,
    keyTurnSpeed: 2.8,      // rad/s au clavier
    forward: 0.8,           // fraction de steerSpeed en marche avant
  },
  // ---- ATTRAPER l'adversaire en chute (js/grab.js) ----
  grab: {
    range: 3.4,             // distance max (centre à centre) pour attraper
    maxTime: 5.0,           // durée max d'une prise
    cooldown: 3.0,          // s avant de pouvoir ré-attraper
    hold: 1.35,             // distance tenue = (r1 + r2) × hold (bras tendus)
    follow: 0.8,            // la victime suit le capteur (0..1, par 1/60 s)
    slowFall: 0.65,         // chute max de la paire agrippée × maxSpeed
    struggle: 0.6,          // s retirées à la prise par tap de la victime
    fuseImmunity: 0.8,      // s sans fusion en vol après la prise
    aiRate: 0.9,            // tentatives IA / s quand à portée
  },
  merge: {
    contactMerge: false,   // le CONTACT ne fusionne plus (swipe du joueur)
    fuseInAir: true,       // collision des 2 Gomies en chute = fusion immédiate
    autoAfter: 8.0,        // filet : une paire collée ce temps fusionne seule
    suckDuration: 0.30,    // animation : les parents s'aspirent
    contactFactor: 0.92,   // fusion si dist < (r1+r2)*factor
    immunity: 0.55,         // seconde d'immunité après naissance
    popVy: 7,
    points: null,          // dans TIERS[*].pts
    // ---- fusions bonus (doc : "fusions bonus") ----
    bonusMinTier: 2,        // à partir de ce palier créé…
    bonusChance: 0.55,      // …une fusion sur deux environ donne un bonus
    shieldDuration: 7,
    dmgDuration: 10,
    dmgFactor: 1.6,
    energyGain: 18,
  },
  // ============================================================
  // ARÈNE v0.4 — mélange A + D + C (validé par le game owner)
  // A) cuvette PARTAGÉE : les deux camps se mélangent, chaque Gomie
  //    porte la couleur de son propriétaire, seules les fusions entre
  //    Gomies du même camp comptent.
  // D) CIBLE MOBILE : la cuvette tourne comme un manège, et une chute
  //    PILE sur un de ses Gomies le fait monter d'un palier. À côté : rien.
  // C) PRESSION TETRIS : chaque chute pile (et chaque grosse fusion)
  //    envoie du bruit chez l'adversaire (parasites, gelée).
  // Victoire : le premier GOMYSSAH (7e palier) gagne.
  // ============================================================
  landing: {
    tolerance: 0.55,        // marge (u) ajoutée aux deux rayons physiques pour un « pile »
    anyTier: true,          // pile sur N'IMPORTE quel Gomie à soi → +1 palier ; false = même palier seulement
    maxFeedTier: 6,         // palier max qu'une chute peut créer (6 = GOMYSSAH autorisé)
    enemyPush: 9,           // chute sur un Gomie adverse : il est repoussé (pas de fusion)
    missJelly: true,        // un raté laisse une petite flaque qui englue TES Gomies
    missJellyR: 1.6,
    missJellyLife: 4.5,
  },
  carousel: {
    speed: 1.9,             // vitesse tangentielle (u/s) au bord du fond plat
    inner: 0.35,            // fraction de la vitesse au centre (la cible bouge partout)
    reverseEvery: 24,       // s : le manège ralentit puis change de sens
  },
  pressure: {
    perPreciseHit: 1,       // parasites envoyés par chute pile
    streakJelly: 2,         // toutes les N chutes pile d'affilée : + une flaque de gelée
    mergeSendMinTier: 3,    // une fusion qui crée ce palier ou plus envoie 1 parasite
    parasiteMax: 4,         // par victime ; au-delà le bruit devient de la gelée
    parasiteLife: 22,       // s avant qu'un parasite fonde seul
    parasiteScale: 0.8,    // taille relative au P'tit Gom
    parasitePull: 3.2,      // attirance vers le plus gros Gomie de la victime (il le colle)
    parasiteColor: 0x6B5E86,
    popRadius: 4.5,         // une fusion de la victime fait éclater ses parasites dans ce rayon
    jellyRadius: 2.6,
    jellyLife: 9,
    jellyMax: 4,            // flaques simultanées (perf)
    jellySpeed: 0.6,        // vitesse max d'un Gomie englué
    jellyColor: 0x8CFF3C,
  },
  wander: {
    speed: 1.1,             // vitesse d'errance de base
    groupPull: 3.4,         // attraction même palier même propriétaire (regroupement visible)
    magnetPull: 12,         // attraction pendant le sort Aimant
    jitter: 0.9,
    upright: 5.5,           // rappel de redressement au sol (arène)
    rollDamping: 2.6,       // angularDamping en arène (roule un peu)
  },
  energy: {
    max: 100,
    start: 50,
    regen: 3.6,
    regenCatchup: 6.0,      // si l'IA a une meilleure évolution que toi
    fromMerge: 12,
    fromPerfect: 10,
    fromPad: 7,
    spellCost: 35,
  },
  spells: {
    shieldDuration: 3.5,
    turboDuration: 3.0,
    magnetDuration: 3.0,
    ondeRadius: 8.5,
    ondeDmg: 12,
    ondePush: 22,
  },
  score: {
    perfectFall: 3,
    twinBonus: 0,           // les jumeaux sont déjà un bonus de tempo
    destroyEnemy: 3,
    precise: 2,             // bonus d'une chute pile (en plus des points du palier créé)
    pad: 2,                 // points par tick de pad bonus
    padTick: 1.1,           // s entre deux ticks de pad
  },
  // ---- pads lumineux des plateformes latérales (arène) ----
  pads: {
    radius: 1.9,
    energy: 7,
    towerBuff: 7,           // s de boost des tours de l'owner à proximité
    towerRange: 13,
    cooldown: 1.1,
  },
  // ---- barrières rayées (obstacles rebondissants de l'arène) ----
  barriers: {
    restitution: 1.35,
    radius: 1.35,
    count: 4,
  },
  ai: {
    reaction: 0.22,        // délai de recalcul de cible
    mistake: 0.14,         // proba d'erreur de trajectoire par obstacle
    drift: 0.55,
    dragEvery: 4.5,        // s entre deux manipulations d'arène
    skill: 0.85,           // 0..1 précision du pilotage
    landSkill: 0.5,        // proba de viser juste (anticipe la cible mobile) ; sinon erreur
    landError: [1.2, 2.8], // u : écart d'une visée ratée
  },
  cam: {
    fallOff: { y: 5.6, z: 7.6 },
    fallLook: { y: -2.2, z: 0 },
    aimOff: { y: 10, z: 15.5 },
    aimLook: { y: -13, z: 0 },
    arenaPos: { y: 28, z: 36 },     // v0.4 : cadrage de Arène.jpeg (château + ciel)
    arenaLook: { y: 3, z: -5 },
    fov: 62,
    followLerp: 6.5,
    posLerp: 3.2,
  },
  pip: { sizeFrac: 0.31, maxPx: 180 },
  physics: {
    gravity: -30,
    fixedStep: 1/120,
    maxSub: 8,
    gomieRestitution: 0.52,
    gomieFriction: 0.08,
    bumperRestitution: 1.25,
    floorFriction: 0.6,
    platformFriction: 0.02,
    fallAngularDamping: 0.06,
    arenaAngularDamping: 2.6,
  },
  render: {
    exposure: 1.22,         // vif, candy (références saturées)
    skyTop: 0x2F8FDD,
    skyMid: 0x63BDF2,
    skyBot: 0x86CDF6,
    fog: 0xA9D5F2,
    fogNear: 90,
    fogFar: 620,
  },
};
