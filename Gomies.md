# 🎮 Gomies — Checkpoint de conception

> **Document de référence v0.1**, résumé de la session de brainstorming. À compléter et faire évoluer. Les images d'illustration et le design seront faits avec Gemini à partir de ce résumé.

## 0. Le nom : Gomies ✅

- **Le jeu s'appelle Gomies, et les créatures sont des Gomies** (façon Fall Guys : le jeu porte le nom des personnages).
- Prononciation : "Go-mi" en français, "Go-meez" en anglais (écho volontaire à "homies", atout marketing TikTok US).
- Origine : **gomme** (FR) + **gummy** (EN) = mou, élastique, bonbon. Vend la texture squishy sans l'écrire.
- **Disponibilité vérifiée** (recherches web, stores, registres d'entreprises, réseaux) : aucune collision exacte dans aucun secteur. Noms proins écartés : Squishies (marque déposée + jeu Steam existant), Gomis (patronyme, footballeur célèbre), Gommis (double m jugé long), Gomys (prononciation FR ambiguë).
- **Reste à faire** : recherche formelle INPI/EUIPO (classes 9 et 41), réservation du domaine (gomies.com/.io/.app) et des handles @gomies (TikTok, Insta, YouTube, X).

---

## 1. Le concept en une phrase

Des petits personnages **squishy** et gélatineux tombent en **chute libre dans un grand tube 3D transparent** que le joueur dirige avec un joystick, puis arrivent en bas dans une **arène semi-automatique** où les personnages identiques **fusionnent et évoluent**, sur le principe de Suika Game, dans des **duels synchrones** à la Clash Royale / Fall Guys.

**Deux phases de gameplay :**
1. **La chute** : action / parcours, caméra 3ᵉ personne, éviter les obstacles, viser le bon atterrissage.
2. **L'arène** : puzzle / stratégie, empilement et fusion des personnages, tours et dégâts passifs.

---

## 2. Phase 1 : la chute libre

### Contrôles
- Le personnage **tombe tout seul, à vitesse modérée** (chute libre dans le vide).
- Le joueur contrôle **l'orientation** via un **joystick invisible** sur une partie de l'écran (mobile) ; **clavier/souris** sur la version PC.
- La direction est certaine ; le déplacement libre reste **à évaluer** (voir autres possibilités).
- S'il tombe sur une plateforme ou un obstacle : il est **ralenti ou arrêté** le temps de retomber dans le vide.

### Le tube
- **Rond, grand, transparent** (on peut voir à travers, même si pas indispensable).
- Assez large pour **se déplacer librement** dedans.
- **Les deux joueurs tombent dans le même tube** : interactions physiques possibles (se percuter, se pousser, rebondir).

### Parcours et obstacles
- Obstacles **générés différemment pour chaque joueur** : d'où l'importance de bien se diriger.
- Style de parcours : **réflexes + recherche de la meilleure trajectoire + surtout choix de chemins**.
- Toucher un obstacle : **ralentit, fait rebondir, fait perdre de la vie**.
- Durée d'une chute : **une dizaine de secondes** (à affiner).
- Les joueurs peuvent **arriver en bas à des moments différents**.

### Caméra et visibilité
- Toujours **vue 3ᵉ personne** de son personnage.
- L'adversaire est visible **s'il apparaît dans le champ de vision** (pendant la chute comme en bas).

---

## 3. Phase 2 : l'arène (fusion)

> ⚠️ Partie encore en cours de réflexion, c'est le gros chantier suivant.

- Les personnages atterrissent dans une **arène semi-automatique** (options envisagées : arène circulaire, récipient façon Suika, espace avec obstacles).
- Les personnages déjà en bas deviennent **autonomes** pendant que le joueur continue ses chutes ; le joueur relance ensuite une nouvelle chute.
- **Fusion immédiate au contact** entre deux personnages identiques (principe Suika) : ils "s'accouplent" avec une **animation**.
- Les fusions donnent des **personnages de plus en plus gros**, avec des **facultés différentes selon la taille**.
- Les personnages de **même taille tendent à se rassembler et se déplacer ensemble** (comportement de groupe).
- Le joueur peut **déplacer / fusionner lui-même** ses personnages : il gère le **placement** et un peu les déplacements.
- **Fusions bonus** : selon la taille du personnage et la durée de la partie, une fusion peut aussi donner une **attaque, un sort, une protection ou un bonus** pour la suite.
- **Tours dans l'arène** : dégâts passifs basés sur les capacités, la distance et le placement des personnages.
- **Protection des petits** : un personnage trop petit ne reçoit pas de dégâts, pour éviter l'élimination précoce.
- 🎯 **Insistance forte** : l'aspect **satisfaisant de la fusion** est au cœur du jeu (squishy, gélatineux, animations agréables).

---

## 4. Les sorts

- **Deck de sorts** (esprit Clash Royale), **non utilisables pendant les premières chutes**.
- **Sorts différents pour la chute et pour l'arène**.
- Types de sorts : **offensifs, défensifs, modification de trajectoire**.
- Pas de "tube adverse" : c'est **le même tube pour les deux joueurs**.
- **Rattrapage** : un joueur distancé doit pouvoir revenir au niveau de son adversaire, **sauf si c'est déjà trop tard** (pas de rattrapage artificiel systématique).

---

## 5. Le duel

- **Format : une manche d'environ 3 minutes** (bon format de partie).
- **Synchronisation type Clash Royale / Fall Guys** : les deux joueurs jouent en même temps, dans le même tube.
- **Victoire** : atteinte de la dernière évolution / performance combinée chute + fusion (à définir précisément).
- **Déconnexion** : pause temporaire de 10-15 secondes le temps de la reconnexion, sinon **victoire automatique** de l'autre joueur.
- **Priorité de développement : duel contre une IA** d'abord (prototyper la sensation avant l'infrastructure réseau).
- Le duel synchrone est **réalisable mais exigeant** : synchroniser la physique des deux joueurs, gérer les déconnexions, l'équité des parcours et la latence.

---

## 6. Les personnages

- **Créature molle, entièrement soumise à la physique**, texture **squishy gélatineuse** et satisfaisante.
- Fait des **gesticulations drôles** tout au long de la chute (effet comique, bon pour les réseaux).
- **Physique** : réaliste mais **volontairement exagérée**, sans mouvements imprévisibles (la qualité de la physique est critique).
- **Déformation visuelle** au contact (aplati, étiré) puis le personnage **se reforme**, sans effet sur la jouabilité.
- **Évolutions** : les créatures peuvent **changer de forme**, mais la version gratuite reste **simple** (la richesse des formes est un levier de monétisation).
- **Univers** : fantastique, couleurs dans les tons **Fall Guys**.
- **Personnalisation** (couleur, forme, visage, texture, effets) : oui, mais **via la boutique**.

---

## 7. Direction artistique & feel

- 3D, couleurs vives et rondes façon Fall Guys.
- **Le "juice"** : effets satisfaisants, squash & stretch, rebonds, fusions juteuses, sons agréables.
- Les personnages sont la **"vitrine" du jeu** : ils doivent être mignons, drôles et immédiatement reconnaissables (potentiel viral / mème).

---

## 8. Contexte projet & objectifs business

- **Développement solo en vibe coding.**
- **Marketing : réseaux sociaux (TikTok, Instagram, ...)** : le jeu doit générer du contenu tendance et satisfaisant (chutes drôles, fusions juteuses, moments de duel).
- **Priorités de modes** : **duel et partage d'abord**, puis compétition, puis mode solo.
- **Rétention** : mécanismes de rétention des joueurs à construire (progression, quotidien, récompenses).
- **Progression façon Clash of Clans / Clash Royale** : capitaliser sur ses acquis grâce aux parties jouées (méta-jeu, collection, montée en puissance).
- **Monétisation : Gamified Freemium** : version gratuite simple et abordable, boutique de personnalisation, formes et évolutions enrichies payantes.
- **Courbe d'apprentissage** : prise en main simple et réflexion accessible, mais **montée en niveau rapide possible** pour les joueurs investis.
- **Envergure visée** : un jeu de l'échelle de Clash of Clans / Clash Royale.

---

## 9. Plateforme & technique

- **Départ : PC (clavier/souris)**, objectif : **mobile en portrait**.
- Le jeu doit être pensé pour le **portrait mobile** dès la conception (attention au framing vertical, bon pour TikTok aussi).
- Outil de dev : **le plus adapté à choisir** (Unity, Godot, Three.js... à trancher selon la physique 3D et le déploiement mobile).
- **Prototype prioritaire : duel contre IA** (local / solo) avant tout duel en ligne.

---

## 10. Questions ouvertes (prochaines réflexions)

1. **La phase d'arène en détail** : règles exactes, taille, conditions de victoire, rôle exact de la précision de l'atterrissage (le gros point à co-construire).
2. Le **déplacement libre** dans le tube : garder uniquement la direction ou ajouter d'autres contrôles ?
3. **Condition de victoire précise** du duel : dernière évolution, score, élimination, ou combinaison chute + fusion ?
4. Choix du **moteur / technologie**.
5. Contenu du **deck de sorts** et économie des cartes.
6. **Mécanismes de rétention** concrets (quotidien, saisons, events, passes).
7. **Structure de monétisation** détaillée (boutique, cosmétiques vs gameplay).
8. Périmètre du **premier prototype** réduit (un personnage, un parcours, pas de sorts, IA seulement).

---

## 11. Décisions actées (session de refonte v0.3)

1. **Déplacement** : la chute libre est conservée. Les plateformes sont des
   surfaces où le Gomie se relève, marche tout seul vers l'avant et saute
   automatiquement en fin de plateforme. **Louper une plateforme ne punit pas** :
   il continue de chuter.
2. **Contrôles mobiles — deux doigts** : un doigt **maintenu** pour la direction
   (slide gauche/droite oriente et tourne le personnage ; slide haut/bas oriente
   **uniquement** la caméra), un second doigt qui **tape** = saut. Le joystick
   flottant est abandonné.
3. **Couleur** : un set de couleur **fixe par joueur** pour toute la partie (plus
   de couleur aléatoire à chaque saut). Les skins viendront plus tard.
4. **Personnage** : fidélité prioritaire à `Images/Personnage/image.jpeg`
   (ratio 2,5, bras latéraux, pieds visibles, grande bouche + langue). Physique
   « personnage de GTA6 » : debout, rotation **uniquement sur un choc**.
5. **Tube** : plus large, plus de plateformes, obstacles plus **gros** et plus
   lisibles (un type d'obstacle = une lecture).
6. **Arène** : **dynamique** selon le nombre de joueurs, en **cuvette**. Les
   Gomies se regroupent tout seuls ; la **fusion est déclenchée par le joueur**
   (swipe qui relie deux jumeaux). Une **collision entre les deux Gomies en
   chute** les fusionne immédiatement.
7. **Fusion** : un vrai moment d'animation — c'est la vitrine du jeu.

Points encore ouverts :
- Propriété du Gomie fusionné lors d'une collision en chute (implémenté : le
  joueur qui a initié le contact garde le Gomie au palier +1).
- Seuil qui distingue un swipe de fusion d'un simple glisser de placement.
- Valeurs de la caméra (sensibilité et butées du pitch).

## 12. Prochaines étapes

- ✅ Ce checkpoint (résumé du concept).
- 🎨 Images d'illustration et design des personnages avec **Gemini**.
- 🔁 Retour ici pour continuer la réflexion, surtout sur **la phase d'arène** et **les questions ouvertes**.