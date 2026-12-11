# Pipeline assets Blender — GOMIES v0.2

Les assets 3D du prototype sont de **vrais .glb générés avec Blender**
(headless, rien n'est installé sur la machine) puis habillés au runtime
par three.js (`js/assets.js` : conversion toon, teinte bonbon, outlines,
fusion des géométries statiques).

**26 GLB, ≈ 950 Ko, ≈ 33 k tris** au total (v0.2, régénéré).

## Régénérer les GLB

Blender n'est pas installé : on télécharge le .dmg portable officiel
(LTS 4.5, build arm64 — adapter `x64` sur Mac Intel), on le monte, on
exécute Blender en mode batch. **Rien n'est copié dans /Applications.**

```bash
# 1) télécharger le dmg portable (une seule fois, ~300 Mo)
curl -L -o /tmp/blender.dmg \
  https://download.blender.org/release/Blender4.5/blender-4.5.17-macos-arm64.dmg

# 2) monter (démo : éjecter avec  hdiutil detach /Volumes/Blender )
hdiutil attach -nobrowse /tmp/blender.dmg

# 3) générer tous les GLB dans prototype/assets/
cd /Users/andreadario/Business/Gomies/prototype/tools/blender
BLENDER=/Volumes/Blender/Blender.app/Contents/MacOS/Blender
$BLENDER -b --factory-startup -P make_gomie.py       # gomie + 5 accessoires
$BLENDER -b --factory-startup -P make_obstacles.py   # corail ×4, roche, cristal, cône, disque
$BLENDER -b --factory-startup -P make_arena.py       # kit château (12 pièces)

# 4) éjecter
hdiutil detach /Volumes/Blender
```

Sortir les GLB ailleurs : `GOMIES_ASSETS=/chemin $BLENDER -b ... -P make_*.py`.
Blender 4.5.17 LTS (build du 2026-11-24) a servi à générer la version
courante ; les scripts sont déterministes (seeds fixes) — deux exécutions
donnent des GLB identiques.

### Sans Blender installé (Linux, CI, session cloud)

Le module Python officiel `bpy` suffit (testé avec bpy 5.3.1, Python 3.13) :

```bash
python3 -m venv /tmp/bpyenv && /tmp/bpyenv/bin/pip install bpy
GOMIES_ASSETS=/tmp/glbout /tmp/bpyenv/bin/python make_gomie.py
# le dépôt stocke les .glb en base64 (js/assets.js décode les deux formats)
base64 -w0 /tmp/glbout/gomie.glb > ../../assets/gomie.glb
```

## Assets produits

| Fichier | Contenu (noms d'objets = contrat runtime) | Tris |
|---|---|---|
| `gomie.glb` | v0.4 fidèle à `Images/Personnage/image.jpeg` : Body (pilule-bloc à dessous plat, demi-largeur 0.40, teintée au runtime), EyeL/EyeR (gros, hauts, bombés), PupilL/PupilR, GlintL/GlintR, MouthIn (large sourire en D), Tongue, pivots ArmL/ArmR (+ ArmLMesh, gros boudins), pivots FootL/FootR à la hanche (+ FootLMesh, jambes boudinées) | ≈ 6 k |
| `antenna.glb` `hat.glb` `glasses.glb` `crown.glb` `halo.glb` | accessoires des paliers 1→6 (halo = GOMYSSAH), positions déjà en repère gomie | 244–832 |
| `coral1..4.glb` | branche de corail **ramifiée** (2-4 bras) + bouts **bulbeux** + boutons ; palettes rose/jaune, jaune/orange, violet/rose, orange/menthe ; origine au point d'ancrage paroi | 2444–2836 |
| `rock.glb` | plateforme rocheuse irrégulière aplatie | 80 |
| `crystal.glb` | gemme polyédrale (bumper, recolorée par instance) | 24 |
| `cone.glb` | cône suspendu rose (pointe vers −X, base à la paroi) | 420 |
| `launchpad.glb` | disque de lancement + anneau doré + 4 **câbles de suspension** (26 u) + lumières | 2160 |
| `wall_segment.glb` | arc de rempart pêche + créneaux + herbe (1/18 de tour) | 138 |
| `tower.glb` | fût + anneaux + **toit conique rouge à écailles** + drapeau jaune + cristal | 3286 |
| `podium.glb` | **médaillon plat** central (≤ 0.16 u) + anneau doré + gemmes | 1500 |
| `stairs.glb` | escalier du château (4 marches + palier + poteaux) | 396 |
| `side_platform.glb` | plateforme + marches + pad (recoloré) + poteaux | 1016 |
| `pad.glb` | **pad bonus** : base encrée + jeton lumineux (recoloré) + jonc + chevrons | 932 |
| `barrier.glb` | **barrière rayée** sucre d'orge (8 secteurs) + chapeau | 1072 |
| `banner.glb` | mât + drapeau (BannerFlag/BannerTip, recolorés + shader de vague) | 180 |
| `bush.glb` `crystal_deco.glb` `tree.glb` `island.glb` | buisson, cristal déco, arbre, île flottante | 788/38/616/148 |
| `balloon.glb` | montgolfière (enveloppe + bandes + nacelle + cordes) | 1548 |
| `icon-192.png` `icon-512.png` | icônes PWA (`tools/make_icon.py`, hors Blender) | — |

## Conventions

- **Export VERBATIM** (`export_yup=False`) : les scripts écrivent
  directement les coordonnées **three.js** (Y vers le haut, +Z = face).
  Les nombres du code runtime (positions des yeux, pivots des bras…) sont
  ceux des scripts bpy, sans conversion.
- Échelle : 1 unité Blender = 1 unité three.js. Le gomie.glb est à
  l'échelle unité (bornes ±1), le runtime applique `TIERS[tier].r`
  (0.90 pour le palier lâché).
- **Palette limitée** : les scripts réutilisent une quinzaine de couleurs
  hex (`js/assets.js` met les matériaux en cache par couleur), sinon la
  fusion par matériau ne réduit plus le nombre de draw calls.
- Le corps du gomie est blanc + transmission ~0.45 (intention gummy
  documentée dans le GLB) ; la **couleur bonbon aléatoire**, l'outline
  owner et le rendu gummy (fresnel + paillettes) sont appliqués par
  `js/gomie.js`.
- Corail : origine = ancrage paroi, branches vers **−X** ; colliders
  locaux documentés dans `js/assets.js` (`CORAL_COLLIDERS`).
- Cône : pointe vers **−X**, base à l'origine (posé par `js/tube.js` avec
  `rotation.y = -a`).
- Segment de rempart : origine au CENTRE de l'arène, arc de 20° centré
  sur +X local — posé par `js/arena.js` avec `rotation.y = -angle`.
- Pads / barrières / bannières / cristaux déco sont **recolorés par
  instance** : leurs nœuds ne doivent pas être fusionnés au chargement
  (voir `MERGE_ON_LOAD` dans `js/assets.js`).

## Modifier un asset

Éditer le `make_*.py` correspondant et relancer la commande du point 3.
Si un nom d'objet change, mettre à jour le contrat dans `js/gomie.js`,
`js/assets.js` ou `js/arena.js` (les nœuds sont retrouvés **par nom**).
