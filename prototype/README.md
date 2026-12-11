# GOMIES — Prototype v0.2

Prototype jouable 3D web du concept **GOMIES** : des créatures gummy tombent en chute
libre dans un grand tube de verre que le joueur dirige, puis atterrissent dans une arène où
deux Gomies identiques fusionnent et évoluent (principe Suika Game), en duel synchrone ~3 minutes
contre une IA. Le "juice" (squash & stretch, wobble de gelée, culbutes, fusions satisfaisantes,
sons agréables) est au cœur du jeu. Style Fall Guys : toon shading, couleurs **bonbon saturées**,
ciel bleu vif, nuages, île flottante avec château autour de l'arène.

**Nouveautés v0.2** (demande du game owner) : personnage plus grand et plus fidèle à
`Images/Personnage/image.jpeg`, **couleur bonbon aléatoire + anneau owner**, **culbutes
100 % physiques**, obstacles **corail ramifiés** fidèles à `tube2.jpeg`, **8 lâchers par
joueur** puis duel 100 % arène, **7 paliers d'évolution**, **pads lumineux**, **barrières
rayées**, **fusions bonus**, décor vivant (cascades, montgolfières, îles, drapeaux).

## Nouveautés v0.3 (refonte demandée par le game owner)

- **Personnage fidèle à `Images/Personnage/image.jpeg`** : corps en surface de
  révolution, ratio hauteur/largeur **2,5** (mesuré sur la référence, contre 1,37
  avant), bras **sortis latéralement** (ils étaient enfouis de 0,065 sous la
  surface), pieds visibles avec fente en V, grande bouche ouverte avec **langue
  rose**, yeux bombés.
- **Physique « personnage de GTA6 »** : le Gomie tombe **debout**. Plus aucune
  rotation aléatoire au spawn ; il ne tourne sur lui-même **que sur un choc**
  (`CFG.fall.upright`, `angularDamping` 2,4, `hitSpin` 3,2, vitesse angulaire
  plafonnée par `maxSpin`).
- **Tube élargi** : rayon 5,7 → **9,0**, obstacles tous les 18-22 u (10-12
  rangées au lieu de 16-19), corail à **deux gaps opposés** (on choisit un
  chemin au lieu de viser un trou de 60°).
- **Plateformes praticables** : le Gomie s'y pose, se relève, **marche tout seul**
  vers l'avant et **saute automatiquement** en fin de plateforme. En louper une
  ne punit pas : il continue de chuter. Le disque de spawn a un **vrai collider**
  (il était décoratif) : chaque lâcher commence debout dessus.
- **Contrôles 2 doigts** (le joystick flottant disparaît) : un doigt **maintenu**
  pour la direction (gauche/droite = Gomie, haut/bas = caméra **seulement**),
  un second doigt qui **tape** = saut (maintien = saut plus long, appui long =
  plongeon).
- **Fusions** : le contact ne fusionne plus. Les Gomies identiques **se regroupent
  tout seuls**, et le joueur fusionne par un **swipe qui relie deux jumeaux**.
  Une **collision entre les deux Gomies en chute** les fusionne immédiatement.
  Les parents **s'aspirent** (animation 0,3 s) au lieu de disparaître.
- **Arène dynamique en cuvette** : rayon `13 × √(nbJoueurs/2)` (1v1 → 13),
  fond plat à 0,55 R, remontée des bords et rappel vers le centre, cap ramené
  à **12 Gomies/joueur**.
- **Gabarit physique** : `CFG.gomie.hitR` découple le rayon de collision du
  gabarit visuel (`TIERS[tier].r`), sinon l'hitbox restait 2,5× plus large que
  le corps.
- **Assets** : les `.glb`/images du dépôt sont stockés en base64 ; `js/assets.js`
  détecte la signature `glTF` et décode seulement si nécessaire, donc les deux
  conventions (binaire ou base64) se chargent. `js/pwa.js` reconstruit les
  icônes et le manifest.

## Nouveautés v0.4 — phase de chute

- **Plateau de départ** suspendu au-dessus du tube (anneau rayé façon manège,
  ampoules, jambes de force sur le bord du verre). Chaque joueur a son
  **emplacement coloré** ; au compte à rebours **tous les Gomies y apparaissent**
  (plan large), puis la **trappe iris** s'ouvre au GO et chacun saute vers *son*
  côté de l'ouverture. À chaque relance, le Gomie réapparaît sur son
  emplacement et saute seul après `CFG.tube.readyHold` (ou au premier tap).
- **Atterrir PILE sur un de ses Gomies** (contact par le dessus ou à l'aplomb)
  déclenche la **fusion automatique** : voir la section arène ci-dessous
  (`CFG.landing`, annonce « PILE DESSUS ! »). Le marqueur d'atterrissage
  devient **doré** quand la trajectoire vise une cible.
- **Récif 100 % corail**, une couleur = une lecture : corail mural et bras
  rotatifs = dégâts ; **corail-cerveau turquoise** = rebond sans dégâts ;
  **corail-table menthe** = sûr, on marche dessus. Les deux passages de chaque
  rangée sont marqués par une **porte lumineuse**. Toutes les pièces sont
  reliées à la paroi (plus d'objets qui flottent).
- **Tube lisible** : colonne d'eau qui s'assombrit avec la profondeur,
  caustiques animées, graduations tous les 12 u, bulles qui remontent. La
  paroi vue de l'extérieur ne garde que son liseré (la caméra de chute peut
  sortir du verre).
- Correctifs : `GLTFLoader.js` était tronqué (le jeu ne démarrait plus),
  `phys.staticCuboid` plantait avec une rotation nulle, les colliders des
  plateformes n'étaient jamais retirés entre deux parties.
## Nouveautés v0.4 — contrôles, physique et animation du personnage

- **Commandes à un doigt** (`js/controls.js`, réglages `CFG.controls`) : **tap = saut**
  (double tap = plongeon) · **slide gauche/droite = le Gomie tourne** et la caméra le suit
  par derrière · **slide haut/bas = la caméra seule** s'incline · doigt maintenu = il avance
  devant lui. Chaque geste est verrouillé sur un axe. Clavier : Q/D ou ←/→ tourner,
  Z/↑ avancer, Espace saut, Maj plongeon, E attraper.
- **Rotation seulement après un contact** : le corps est asservi debout ET sur son cap ;
  un choc (obstacle, mur, adversaire) le fait rouler autour de `n × v_tangentielle`
  (frottement réel, plus de sens aléatoire) pendant `CFG.fall.hitStun`, puis il se
  redresse. Le plongeon et l'atterrissage n'ajoutent plus de rotation gratuite.
- **Squishy dosé** : ressort de squash ζ ≈ 0,42 (~1,7 Hz), amplitude saturée
  (un gros choc écrase à ~0,7, jamais en galette), restitution 0,42.
- **ATTRAPER** (`js/grab.js`, `CFG.grab`) : bouton ✊ (pulse quand l'adversaire est à
  portée). La victime perd le contrôle et suit son capteur (qui peut la traîner dans le
  corail), la paire chute moins vite ; **5 s max**, le capteur peut lâcher, la victime se
  débat (chaque tap retire 0,6 s). Pas de fusion en vol pendant la prise. L'IA attrape
  et se débat aussi.
- **Animation procédurale** (`gomie.js`) : poses mélangées (chute bras écartés qui se
  replient avec la vitesse, plongeon profilé, prise bras tendus vers la cible, victime
  qui se débat), **foulée calée sur la distance** (pas de pieds qui glissent), bras en
  opposition, respiration au repos, **inertie** (le corps penche dans l'accélération via
  un ressort amorti).
- **Test dédié** : `node tools/test_fall_controls.cjs` (Playwright, téléphone 390×844
  tactile) vérifie tap/slides, alignement corps/caméra, absence de rotation sans
  contact, squash borné, prise ≤ 5 s sans fusion et draw calls < 200.
## Méta-progression (comptes, collection, boutique — maquette sans backend)

Accueil façon Clash Royale qui remplace le menu : **Combat**, **Collection**,
**Boutique**, **Profil**, avec le vrai Gomie 3D en vitrine (couleur + accessoire équipés).

- **Compte** : niveau + XP (parties et améliorations), pseudo modifiable, stats, historique.
- **Trophées & ligues** : +30 / −18 par duel, 5 ligues (Prairie Bonbon → Olympe Gomie),
  pas de descente de ligue. Le niveau des sorts de l'IA suit la ligue.
- **Cartes de sorts améliorables** (choix d'Andrea, modèle Clash Royale) : cartes + or,
  **+6 % de puissance par niveau** (durée Bouclier/Turbo/Aimant, dégâts + poussée Onde).
- **Coffres** : 4 emplacements, gagnés en victoire (cycle fixe), un seul déverrouillage
  à la fois, ouverture immédiate en gemmes, coffre gratuit toutes les 4 h.
  Démo : minuteurs accélérés (`DEMO_TIME_SCALE`, 1 h = 1 min).
- **Capitaliser sur ses acquis** : record de palier battu = gemmes bonus.
- **Boutique fictive** (aucun paiement) : offres du jour, coffres, or, packs de gemmes
  crédités gratuitement, cosmétiques.

Code (nouveaux fichiers, `main.js` n'a que 2 points de contact) :

| Fichier | Rôle |
|---|---|
| `js/meta/catalog.js` | contenu statique (cartes, ligues, coffres, boutique, courbes) |
| `js/meta/rules.js` | règles **pures** (exécutables telles quelles côté serveur) |
| `js/meta/store.js` | couche de données : `MetaStore` + `LocalAdapter` (localStorage) ; `RemoteAdapter` prêt pour le backend |
| `js/meta/ui.js`, `css/meta.css` | écrans |
| `js/meta/preview.js` | Gomie 3D de vitrine |
| `js/meta/index.js` | branchement : bonus de sorts + événement `gomies:matchEnd` |

Brancher un backend : `new MetaStore(new RemoteAdapter(url, token))` dans `js/meta/index.js`
(mêmes actions : `reportMatch`, `openChest`, `upgradeCard`, `buyOffer`…). Réinitialiser :
Profil → « Réinitialiser la progression » (clé localStorage `gomies.profile.v1`).

## Nouveautés v0.4 — arène « A + D + C » (choix du game owner)

Règle de victoire inchangée : **le premier GOMYSSAH (7e palier) gagne** ; sinon score à 3:00.

- **A. Cuvette partagée** : les deux camps se mélangent dans la même cuvette. Chaque Gomie
  porte l'anneau et l'outline de son propriétaire, et **seules les fusions entre Gomies du
  même camp comptent**. Les Gomies adverses prennent de la place et gênent les chutes.
- **D. Cible mobile, la précision compte** : la cuvette tourne comme un **manège**
  (`CFG.carousel`, le sens s'inverse toutes les 24 s). Une chute qui tombe **pile sur un de
  tes Gomies** le fait monter **d'un palier** (fusion automatique, `+2` bonus « PILE ! »).
  À côté : rien. Sur un Gomie adverse : il est repoussé, aucune fusion. Le **marqueur
  d'atterrissage devient doré** quand la chute va tomber pile. Réglages : `CFG.landing`
  (`tolerance`, `anyTier` = n'importe quel palier ou jumeau seulement, `maxFeedTier`).
- **C. Pression façon Tetris** (`js/pressure.js`, `CFG.pressure`) :
  - chaque chute pile envoie un **parasite** chez l'adversaire (petit Gomie violet qui ne
    fusionne jamais, compte dans le cap et colle à son plus gros Gomie pour gêner la visée) ;
  - toutes les **2 chutes pile d'affilée**, une **flaque de gelée** sous son plus gros Gomie :
    ses Gomies englués sont ralentis et ne peuvent **ni fusionner ni être nourris** ;
  - une fusion qui crée un **Gomax ou plus** envoie aussi un parasite ;
  - un **raté** remet la série à zéro et laisse une petite flaque qui englue **tes** Gomies ;
  - pour se nettoyer : **fusionner à côté** d'un parasite le fait éclater, une **chute pile**
    dessus aussi, sinon il fond au bout de 22 s.
- **IA** : vise son plus gros Gomie nourrissable en **anticipant le manège** une chute sur
  deux (`CFG.ai.landSkill`), sinon visée décalée (`CFG.ai.landError`). Elle ignore parasites
  et Gomies englués. Match IA complet observé (joueur inactif) : 5 chutes pile sur 7, GOMYSSAH à 2:32.
- **Auto-test** : 27 à 29 assertions selon que ta chute atterrit avant la fin (chute pile, parasite envoyé, série → gelée, raté, manège,
  gelée bloquante ; fusion bonus et victoire passent désormais par le swipe scripté).

![Arène v0.4 : gelée et parasites](screenshots/arene-v04-pression.png)

**Décor v0.4 (fidèle à `Images/jeu/Arène.jpeg`, `js/arenaKit.js`)** : fosse en dalles de grès, gradins en terrasses (pierre corail, margelle dorée, 2 niveaux), escalier central vers le château à arcades, pads des gradins avec chevrons holographiques, bumpers et barrières à rayures bonbon, ruisseau avec pont et piliers à cristaux, îles flottantes à cascades en arrière-plan, ciel plus bleu. Caméra d arène recadrée (`CFG.cam.arenaPos`, `arenaLook.z`).

![Arène v0.4 : décor](screenshots/arene-v04-decor.png)

## Lancer le prototype

```bash
cd prototype
python3 -m http.server 8123
```

Puis ouvrir **http://localhost:8123** dans un navigateur (Chrome/Edge/Safari récents).
Aucun build, aucun npm, **zéro CDN** (obligatoire pour le mobile) : Three.js r160,
**Rapier 0.14 (WASM inliné)** et GLTFLoader sont vendorisés dans `vendor/`, les assets 3D
sont de **vrais .glb générés par Blender en headless** (`assets/`, pipeline `tools/blender/`),
toutes les textures sont générées en canvas, tous les sons en WebAudio.
Captures : `screenshots/` (menu, chute libre avec culbutes, obstacles corail, arène château
multicolore avec pads, GOMYSSAH, fin).

## Règles de match (v0.2)

| Règle | Valeur |
|---|---|
| Durée | 3:00 (`CFG.match.duration`) |
| Lâchers par joueur | **8** (`CFG.match.fallsPerPlayer`) — pips à côté du score |
| Quand un joueur a tout lâché | sa caméra reste sur l'arène, le duel continue (fusions, tours, drags, sorts, pads) |
| Chaîne d'évolution | **7 paliers** — P'tit Gom → Gomit → Gomie → Gomax → Goméga → Gomzilla → **GOMYSSAH** |
| Arène (v0.4) | cuvette partagée et tournante ; chute **pile** sur un de ses Gomies = +1 palier ; chute pile = bruit chez l'adversaire (parasites, gelée) |
| Fin | premier GOMYSSAH = victoire instantanée ; à 3:00 **score cumulé** (fusions + chutes parfaites + éliminations + pads) ; égalité → **prolongation** (la prochaine action qui marque gagne) |

## Pipeline assets 3D (Blender headless, régénéré en v0.2)

Les **26 GLB** de `assets/` sont générés par scripts bpy depuis Blender LTS 4.5 **portable**
(rien n'est installé sur la machine). Commandes exactes et conventions (export verbatim Y-up,
noms d'objets = contrat runtime) : voir **`tools/blender/README.md`**.

Fichiers régénérés en v0.2 : `gomie.glb` (capsule plus grande, **bras boudinés sortis**,
2 pieds, gros yeux bombés, grande bouche ouverte, sans joues ni lèvre — fidèle à
`image.jpeg`), `coral1..4.glb` (branches **ramifiées** à bouts bulbeux, rose/jaune/violet/
orange), `rock.glb`, `crystal.glb` (gemme polyédrale), `cone.glb` (nouveau), `launchpad.glb`
(disque + 4 câbles de suspension 26 u + lumières), `tower.glb` (toit conique **rouge à
écailles**, drapeau jaune, cristal), `wall_segment.glb`, `podium.glb` (**médaillon plat**),
`stairs.glb` (nouveau), `side_platform.glb`, `pad.glb` (nouveau), `barrier.glb` (nouveau),
`banner.glb`, `bush.glb`, `crystal_deco.glb`, `balloon.glb` (nouveau), `island.glb` (nouveau),
`tree.glb` (nouveau), `halo.glb` (nouveau, palier GOMYSSAH), accessoires.

Les matériaux Blender sont convertis en toon three.js au chargement (`js/assets.js`, **cache
par couleur** : beaucoup de meshes partagent un matériau → une seule draw après fusion) ; le
corps du gomie garde son rendu gummy (fresnel + paillettes).

## Personnage : gummy saturé, couleur aléatoire, anneau owner

- **Taille** : `TIERS[0].r = 0.90` dans un tube de rayon 5.7 → le Gomie fait **~1/6 du
  diamètre du tube** comme sur la référence (avant : 0.5 dans 5.5).
- **Couleur bonbon ALÉATOIRE** par Gomie (`CANDY` dans `js/config.js` : bleu, jaune, rose,
  violet, orange, turquoise) : corps, bras et pieds teintés ; la fusion garde la couleur du
  parent.
- **Appartenance lisible** : **anneau coloré sous le Gomie** (cyan = toi, rose = IA) + **outline
  de la couleur owner** (coquille `BackSide` teintée, qui wobble avec le corps). L'anneau reste
  horizontal (il ne tourne pas avec le Gomie) ; l'anneau HP apparaît à l'extérieur quand le
  Gomie est blessé.
- **Rendu candy** : `ACESFilmicToneMapping` exposure **1.22** (le headless paraît plus pâle que
  le GPU réel), lumière neutre-chaude (une hémisphère bleue délavait les jaunes), palette
  saturée.

## Physique — chute libre RÉELLE avec culbutes

- **Rotation libre** : plus de `lockRotations` — le corps Rapier du Gomie tourne librement.
  Au spawn il reçoit une **vitesse angulaire aléatoire** (2.2–6.5 rad/s) : il culbute, peut
  tomber **tête la première**, et **au moindre choc** le couple des contacts le retourne
  (restitution + `angularDamping` 0.06 en chute). Chaque impact ajoute en plus un **flip**
  explicite (`CFG.fall.hitSpin`) pour que ce soit lisible.
- **Le pilotage reste** : on applique une vélocité **horizontale** (lerp vers la direction du
  joystick/souris) ; l'orientation est 100 % physique. Le mesh suit le **quaternion du body**
  (`root` → `spin` → `squash` → modèle) et le squash/wobble s'applique **par-dessus**, dans le
  repère du corps.
- **Impacts** : squash fort ∝ vitesse d'impact, flip, `boing` ; à l'atterrissage **gros squash
  + poussière** puis le Gomie se relève (redressement doux côté arène, `CFG.wander.upright`).
- **Arène** : `angularDamping` modéré (2.6) → il **roule un peu** mais reste lisible.
- **Règles conservées** : dégâts/knockback ∝ impact réel, **jamais d'élimination en chute**,
  palier 0/1 immunisé, murs = clamp mathématique + rebond, anti-coincement par stagnation
  d'altitude.

## Correspondance concept → implémentation

| Concept | Implémentation |
|---|---|
| Gomie gummy (image.jpeg) | `js/gomie.js` habille **gomie.glb** : capsule gummy toon + fresnel + paillettes internes scintillantes (`onBeforeCompile`, un seul programme GPU), gros yeux (**yeux + reflets fusionnés en 1 draw** : clignement = `scale.y` du mesh Eyes, regard = position de Pupils), grande bouche qui crie en chute, **bras boudinés** (pivots animés) et **2 pieds**, accessoires par palier en GLB (antenne, chapeau, lunettes, couronne, **halo** pour GOMYSSAH). Squash & stretch + wobble des sommets, excités à chaque impact/fusion/attraper/lancer. |
| Tube (tube2/3/5.jpeg) | `js/tube.js` : verre **fresnel** avec liserés, anneaux de profondeur, **disque de lancement (launchpad.glb) suspendu par 4 câbles** + halo doré ; obstacles **organiques** : corail ramifié (coral1-4.glb, 4-5 clusters de 60° laissant 1 gap, colliders = sphères le long des branches), bras rotatifs en corail, **plateformes rocheuses** irrégulières, **cristaux gemmes** rebondissants (restitution 1.25), **cônes suspendus**, gems murales. **Îles flottantes avec arbres** + nuages autour du tube, ciel bleu vif. Seed par match. |
| Arène château (Arène.jpeg) | `js/arena.js` avec le **kit GLB** : 18 segments de rempart pêche + créneaux + herbe, 6 tours à **toits coniques rouges à écailles** + drapeaux jaunes + cristaux, **escalier** du château, **médaillon central** doré, 3 plateformes à pads colorés, bannières qui **flottent** (shader de vague), cristaux, buissons, **cascades animées** sur les bords, **montgolfières**, **îles flottantes avec arbres**, **île flottante** (falaise rocheuse sous le plateau). |
| **Pads lumineux** | 4 pads dans l'arène (`js/arena.js` → `this.pads`) : un Gomie posé dessus rapporte **énergie + points à son owner** (`CFG.pads`, `CFG.score.pad`) toutes les ~1.1 s et **booste les tours de l'owner à proximité** (`padBuffT`, cooldown ×0.55 pendant 7 s). Halo + anneaux pulsés. |
| **Barrières rayées** | 4 barrières « sucre d'orge » (`barrier.glb` → `this.barriers`) : collision circulaire, **rebond** (`CFG.barriers.restitution = 1.35`) + flip + `boing` + anneau. |
| **Fusions bonus** | `js/arenaSim.js` `_merge` : à partir du palier 2, une fusion a `CFG.merge.bonusChance` (55 %) de donner un **bonus aléatoire** — **bouclier temporaire** (7 s, absorbe les tirs), **+dégâts** (×1.6, 10 s) ou **+énergie** (+18) — annoncé dans le HUD (`BOUCLIER !`, `DÉGÂTS +`, `ÉNERGIE +`). |
| Même tube pour les 2 joueurs | Les deux Gomies qui tombent partagent le monde/obstacles : collisions mutuelles = rebond + "boing", zéro dégât. |
| Fusion Suika | `js/arenaSim.js` : même propriétaire + même palier au contact (chevauchement `contactFactor` avec verticale atténuée, **ou contact physique réel**), immunité 0.55 s, chaînes, pop vertical + FX + plip grave pour gros palier. |
| Comportement de groupe | Errance + attraction même palier/propriétaire (1.9), violente pendant l'Aimant (12). |
| Tours | Palier ≥ 2 : tirs balistiques automatiques sur les ennemis évolués à portée. **Les paliers 0/1 sont immunisés** (jamais ciblés, jamais blessés, même par l'Onde). |
| Chute parfaite | 0 touche → +3 points, +10 énergie, jingle, anneau doré et **jumeau palier 0** à côté. |
| Sorts | 4 sorts à 35 énergie (Bouclier, Turbo, Aimant, Onde), IA symétrique. |
| Mini-arène PiP | 2ᵉ passe `setScissor/setViewport` (caméra top-down), `clear()` explicite + fond pastel, fond DOM transparent. Drag des Gomies possible pendant la chute (coords client → NDC PiP). |
| Score | Fusion vers palier n : +2/+4/+7/+11/+16/+22 · chute parfaite +3 · élimination +3 · tick de pad +2. |
| IA | `js/ai.js` : vise les gaps du corail, l'écart des bras rotatifs, fuit cristaux/rochers (erreur 14 %), atterrit près de ses fusionnables, rapproche ses paires, sorts contextuels. |
| Rendu candy | `ACESFilmicToneMapping` + ciel bleu vif shader (`colorspace_fragment` obligatoire) + nuages **billboards instanciés** + îles flottantes. |

## Performance (draw calls)

Objectif mobile < 150, plafond dur < 200. Mesuré en auto-test (`perf — N draw calls` logué
dans `#diag` — F3, une ligne `[perf] N draw calls · Nk tris · N gomies` toutes les 5 s — et
assertion `draw calls < 200` en fin d'auto-test) : **~120 max** en partie normale, **~190**
dans le cas stress à 13 Gomies simultanés (chaque Gomie ≈ 11 draws + 1 ombre, l'arène ≈ 35).
Le budget < 200 est tenu ; l'idéal < 150 est atteint tant que l'arène reste sous ~9 Gomies. Optimisations : géométries statiques
**fusionnées par matériau et par bande verticale de 100 u** (le culling frustum exclut les
bandes hors champ), **palette de matériaux limitée** (le cache `toonMat(hex)` fait fusionner
des dizaines de meshes en une draw), paires du gomie fusionnées (yeux + reflets = 1 draw,
pupilles = 1), accessoires/bras rotatifs fusionnés, **InstancedMesh** pour gelée/confettis/
anneaux/nuages, ombre 1024² (4× moins de fill que 2048²), budget `pixelRatio ≤ 2`.

## Contrôles (clavier AZERTY/QWERTY + souris + tactile)

| Action | Clavier | Souris | Tactile |
|---|---|---|---|
| Diriger la chute | <kbd>ZQSD</kbd> / <kbd>WASD</kbd> / flèches | vecteur depuis le centre de l'écran | joystick flottant (moitié gauche) |
| Plongeon (Cooldown 3 s) | <kbd>Espace</kbd> | — | tap moitié droite |
| Bouclier (chute : invincible 3,5 s) | <kbd>1</kbd> | bouton 🛡️ | bouton 🛡️ |
| Turbo (chute : ×2 vitesse, 3 s) | <kbd>2</kbd> | bouton ⚡ | bouton ⚡ |
| Aimant (arène : attire tes Gomies de même palier, 3 s) | <kbd>3</kbd> | bouton 🧲 | bouton 🧲 |
| Onde (arène : repousse + dégâts aux ennemis évolués) | <kbd>4</kbd> | bouton 💥 | bouton 💥 |
| Déplacer ses Gomies dans l'arène | — | cliquer-glisser (vue principale **ou** mini-arène) | glisser dans la vue ou la mini-arène |
| Pause / Son / Plein écran / Diag | <kbd>P</kbd>/<kbd>Échap</kbd>, <kbd>M</kbd>, ⛶, <kbd>F3</kbd> | ⏸ / 🔊 / ⛶ | idem |

Les sorts coûtent 35 énergie (barre de 100, régénère ; rattrapage si l'IA a une meilleure
évolution). Les touches utilisent `e.code` : ZQSD sur AZERTY fonctionne nativement.

## PWA — mobile d'abord

- **`manifest.webmanifest`** + icônes générées (`tools/make_icon.py`, PNG pur Python zéro
  dépendance) + meta `apple-mobile-web-app-capable`/`theme-color` : **installable en app**
  depuis Chrome/Safari (Fichier → Installer).
- **`sw.js`** : service worker minimal network-first (cache de secours hors-ligne).
  Volontairement **sans `skipWaiting`/`clients.claim()`** : le SW ne contrôle la page qu'à la
  navigation suivante (comportement PWA standard) — contrôler la page en cours casse la
  compositing du canvas WebGL dans Chrome headless (captures noires). `?nosw=1` désactive
  l'enregistrement pour déboguer.
- Portrait 9:16 déjà letterboxé, contrôles tactiles déjà complets, **bouton plein écran** ⛶,
  100 % local au runtime (aucun CDN), budgets perf ci-dessus.

### Roadmap mobile (Capacitor)

`prototype/` est déjà une web dir Capacitor prête : zéro dépendance Node côté jeu, importmap
et assets relatifs, SW désactivable. Pour un wrap iOS/Android :

```bash
npm init @capacitor/app gomies-app   # une seule fois, hors du prototype
# copier/servir le contenu de prototype/ comme web dir (capacitor.config: webDir: "www")
#   → y mettre index.html, js/, vendor/, assets/, manifest.webmanifest, sw.js
npx cap add ios && npx cap add android
npx cap sync && npx cap open ios    # Xcode / Android Studio
```

Points d'attention : le plein écran et l'orientation portrait se verrouillent côté natif
(`capacitor.config.json` : `orientation: "portrait"`) ; budgets perf : < 200 draw calls (ok),
pixelRatio ≤ 2 (ok), assets low-poly (26 GLB ≈ 950 Ko au total, gomie 6.3 k tris).

## Où tuner

Tout l'équilibrage est dans **`js/config.js`** : paliers (`TIERS`, 7), palette bonbon
(`CANDY`), chutes et **culbutes** (`CFG.fall`), fusions et **bonus** (`CFG.merge`),
**pads** (`CFG.pads`), **barrières** (`CFG.barriers`), énergie/sorts (`CFG.energy`,
`CFG.spells`), IA (`CFG.ai`), caméras (`CFG.cam`), physique (`CFG.physics` : gravité, pas
fixe 1/120, restitutions/frictions, `angularDamping` chute/arène), rendu (`CFG.render` :
exposition, couleurs de ciel, brouillard).
Les couleurs/vitesses FX sont dans `js/visuals.js`, l'éclairage dans `js/main.js`, les valeurs
par collider Rapier dans `js/phys.js` (`MAT`).

Notes d'implémentation :
- Le shader du ciel est un `ShaderMaterial` : il doit inclure `#include <colorspace_fragment>`
  (sinon les couleurs linéaires s'affichent trop sombres).
- Wobble/paillettes : patchs `onBeforeCompile` (un seul programme GPU), uniforms
  `uTime`/`uWobble`/`uSeed` partagés entre corps et coquille d'outline, **matériau gummy par
  instance** (les wobbles sont individuels).
- Les GLB sont exportés **verbatim** (`export_yup=False`) : les scripts bpy écrivent
  directement les coordonnées three.js (contrat de noms, voir `tools/blender/README.md`).
- Les cascades utilisent une texture animée : **ne pas fusionner** ces meshes (la fusion jette
  les UV).
- L'ancien `vendor/cannon-es.js` a été retiré (migration Rapier complète).

## Mode auto-test (développement)

`http://localhost:8123/?auto=1` scripte une partie complète et affiche le verdict dans `#diag`
(F3) et le titre de la page, **avec les draw calls logés** (`perf — N draw calls, max M`).

Assertions v0.2 (23) : décompte → PLAYING · sorts 1-2 · **8 lâchers max** · **7 paliers
(dernier GOMYSSAH)** · **culbute en chute libre** (rotation physique : Δquaternion et/ou
|ω| > 1.2 rad/s) · atterrissage sans élimination · **compteur de chutes décrémenté** · arène
peuplée · fusion · sorts 3-4 · dégâts onde/tours · tours qui tirent · élimination · **pad
lumineux** (points + énergie) · **barrière rayée** (repoussée hors du rayon) · drag arène ·
**fusion bonus** (hasard forcé sous `bonusChance` le temps du tick de fusion) · **victoire
GOMYSSAH** · REJOUER (reset propre, 8 chutes) · **draw calls < 200**.

Le test se cale sur le **temps de jeu** (`sim.time`) pour la phase arène : en headless
(SwiftShader) le rendu tourne à ~5 fps, le temps réel et le temps de jeu divergent — les
seuils temporels en temps réel donnaient des assertions instables.

Le test force des spawns directs (2 Gomzilla → GOMYSSAH) : c'est voulu, il ne dépend pas du
hasard d'une partie réelle. À lancer **en temps réel** (jamais `--virtual-time-budget`, ses
échecs sont des artefacts).

## Limites connues du prototype

- En Chrome headless + SwiftShader, le jeu tourne à ~4-8 fps : le chrono du match avance donc
  au ralenti pendant l'auto-test (les assertions sont événementielles, pas temporelles). Sur
  GPU réel c'est fluide ; les captures de `screenshots/` ont été prises dans ce contexte.
- Le **nombre de Gomies simultanés** est plafonné par les 8 lâchers (18 max dans l'arène) : plus
  sparse que les références (qui montrent une arène pleine) — les pads, barrières, fusions bonus
  et le décor vivant compensent.
- La translucidité « transmission » du GLB est approximée par fresnel + paillettes (la vraie
  transmission WebGL serait trop coûteuse pour 2 passes × N Gomies).
- Les barrières rayées sont des cylindres rayés (pas des barrières à barre horizontale comme
  sur la référence) : le collider de jeu est un disque rebondissant.
- Le pilotage souris se base sur la position du curseur relative au centre ; sur écran tactile
  très petit, la mini-arène peut chevaucher la zone joystick (le drag PiP est prioritaire).
- L'IA « triche » légèrement pour l'attraction de ses paires en arène (pull virtuel demandé par
  le game design, cf. `ai.js`).
- Pas de réseau, pas de sauvegarde : REJOUER régénère un tube avec un nouveau seed.
- Le SW ne prend effet qu'à la 2ᵉ visite (pas de `claim`, cf. PWA) : comportement standard.
