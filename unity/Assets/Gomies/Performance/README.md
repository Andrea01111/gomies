# Gomies.Performance — qualité adaptative mobile

Module autonome : rien à placer dans les scènes. `PerformanceDirector` se crée tout seul avant la
première scène (`[Performance]`, persistant) et s'enregistre comme `IPerformanceInfo`.
Les autres modules lisent la façade **`Perf`** (Gomies.Core) : `Perf.Tier`, `Perf.ParticleScale`,
`Perf.Count(n)`, `Perf.FrameRate(fallback)`. Sans ce module, `Perf` renvoie les valeurs High.

| asmdef | Rôle |
|---|---|
| `Gomies.Performance.Core` (C# pur) | `DeviceClassifier`, `QualityProfiles`, `FrameGovernor`, `FrameStats`, `PerfBudgets` |
| `Gomies.Performance` | `PerformanceDirector`, `UrpQuality`, `MenuCameraSleep`, `PerfMonitor`, `DeviceProbe` |
| `Gomies.Performance.Editor` | menu **Gomies > Performance** |

## Ce que fait le module

1. **Palier de l'appareil** (`DeviceClassifier`) : éditeur/PC = High ; iOS d'après la puce (iPhone13,x = A14 → High,
   A12/A13 → Medium, avant → Low) ; Android d'après le GPU (Adreno 640+, Mali-G76+, Immortalis, Xclipse → High ;
   Adreno 540-630, Mali-G52 à G72 → Medium ; plus ancien → Low), puis plafond par la RAM (< 3 Go → Low, < 5 Go → Medium),
   les cœurs (< 6 → Medium) et GLES 3.0 seul (→ Low). Le joueur peut forcer un palier (`SetTierOverride`, PlayerPrefs).
2. **Application** sur une **copie** de l'asset URP (l'asset du projet n'est jamais modifié, même en Play) :

   | | Low | Medium | High |
   |---|---|---|---|
   | Petit côté du rendu 3D (max) | 720 px | 900 px | 1080 px |
   | Échelle mini (régulation) | 0,50 | 0,60 | 0,70 |
   | MSAA | aucun | 2× | 4× |
   | HDR | non | oui | oui |
   | Bloom | coupé | ¼ de résolution, 4 itérations | normal |
   | Ombres du soleil | dures, 512, 55 m | dures, 1024, 70 m | douces, 1024, 90 m |
   | FPS visé | 30 | 60 | 60 |
   | Particules | 50 % | 75 % | 100 % |
   | LUT / LOD bias | 16 / 0,6 | 32 / 0,8 | 32 / 1 |

   L'UI (UI Toolkit, uGUI) reste à la résolution native : seule la 3D est réduite.
   **Économie de batterie** (`SetBatterySaver`) : 30 FPS quel que soit le palier.
3. **Résolution dynamique** (`FrameGovernor`) : baisse de 0,1 après 1,5 s d'images en retard (chauffe, scène chargée),
   remonte de 0,05 après 5 s de marge (temps CPU/GPU de `FrameTimingManager`), ou par essais espacés si l'appareil
   ne donne pas ces temps. Bloqué au minimum pendant 8 s → palier inférieur (seulement en automatique).
   Désactivée dans l'éditeur (temps bruités) sauf via le menu.
4. **Menus** (`MenuCameraSleep`) : tant que l'interface méta opaque couvre l'écran (`IMenuHost.Visible`),
   la caméra 3D ne dessine plus rien (masque vide, sans ombres ni post-process).
5. **Mémoire et GC** : `Application.lowMemory` → événement `LowMemory` + `Resources.UnloadUnusedAssets` + GC ;
   GC complet aux moments calmes (fin de partie ; + déchargement des assets au retour à l'accueil).
   GC incrémental activé par le menu Setup.

## Budgets (par partie, vérifiés toutes les 5 s par `PerfMonitor`)

| | Low | Medium | High |
|---|---|---|---|
| Image (moyenne / p95) | 33,4 / 40 ms | 16,8 / 22 ms | 16,8 / 20 ms |
| Draw calls | 90 | 120 | 150 |
| SetPass | 40 | 50 | 60 |
| Triangles | 100 k | 180 k | 250 k |
| GC alloué par image | 1 Ko | 1 Ko | 1 Ko |
| Mémoire totale | 450 Mo | 700 Mo | 1 000 Mo |

En économie de batterie, le budget d'image passe à 33,4 ms. Dépassement → avertissement `[Gomies] Budget … dépassé`
dans la console (une fois par type et par partie). Compteurs de rendu disponibles dans l'éditeur et les builds
de développement seulement.

## Optimisations faites ailleurs dans le projet

- **Gomies/Jelly instancié** : les valeurs par Gomie (couleur, camp, wobble, graine, flash, outline) sont dans un
  tableau d'instancing GPU et `Jelly_Shared` a l'instancing activé → tous les corps de Gomies (même maillage)
  partent en **un draw call par passe** (avant : 3 à 4 par Gomie). Le shader n'est plus compatible SRP Batcher,
  ce qui ne change rien : les `MaterialPropertyBlock` l'en excluaient déjà.
- **HUD de match** (`MatchUi`) : textes réécrits seulement quand la valeur change (plus d'allocation ni de
  reconstruction du canvas à chaque image).
- **Particules** (`ParticleFx`) : nombre d'émissions × `Perf.ParticleScale`.
- **Menu Setup** : asset URP (ombres douces qualité basse, HDR 32 bits, lumières additionnelles coupées, SRP Batcher,
  pas de batching dynamique, pas de lens flare / light layers / LOD cross-fade, store actions auto), renderer
  (Forward, pas de depth priming, texture intermédiaire auto), Player (GC incrémental, Frame Timing Stats,
  Vulkan + GLES3, frame pacing Android, ASTC, IL2CPP Release, strip des composants de mesh et des mips).

## Valider dans l'éditeur

1. **Gomies > Setup > Tout configurer** (relance les étapes 1 et 3 avec les nouveaux réglages).
2. Play sur `Main.unity` (partie complète) : console `[Gomies] Performance : palier High (détecté High)…`.
3. **F3** (ou menu **Gomies > Performance > Afficher les mesures**) : palier, FPS, draw calls, SetPass, GC, mémoire.
   En arène avec ~20 Gomies, les draw calls ne doivent plus grimper de 3-4 par Gomie (Frame Debugger :
   « Draw Mesh (instanced) Body »).
4. **Gomies > Performance > Forcer Low / Medium / High** pendant le Play : la résolution, le bloom, les ombres et
   les particules changent tout de suite. **Palier automatique** pour revenir.
5. Accueil / collection : Frame Debugger → la caméra principale ne dessine plus que le clear.
6. Sur appareil (build de développement) : appui à 4 doigts pour le panneau. Laisser chauffer 10 min en arène :
   l'échelle de rendu doit baisser plutôt que le FPS.

## Reste à brancher

- Réglages joueur dans l'écran Options (Gomies.UI) : « Qualité graphique : Auto / Basse / Moyenne / Haute »
  et « Économie de batterie » → `Services.Get<IPerformanceInfo>().SetTierOverride(...)` / `SetBatterySaver(...)`
  (+ clés de traduction).
- Modules qui gardent des caches (ClipBank audio, capture de clips) : s'abonner à `IPerformanceInfo.LowMemory`.
- Seuils GPU et budgets à recaler après mesures sur 3 appareils réels (un par palier).
