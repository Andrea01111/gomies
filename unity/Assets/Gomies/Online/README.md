# Module `Online` — comptes et duel en ligne

Remplace les services fictifs de la couche de données (`RemoteProfileAdapter`, `RemoteMatchmaker`) par de vrais contrats Core,
avec trois modes interchangeables (`OnlineConfig.mode`, menu **Gomies > En ligne**) :

| Mode | Comptes / profil | Duel | Usage |
|---|---|---|---|
| `Offline` | profil local (`LocalProfileAdapter`) | bots du `LocalMatchmaker` | comportement d'avant, aucun asset `GomiesOnline` |
| `Simulated` | vrai `GameServer` **en mémoire** | relais en mémoire (`LoopbackNetwork`, 60 ± 20 ms) + rival sans tête (`SimulatedRival`) | tout tester seul dans l'éditeur, sans serveur ni réseau |
| `Server` | HTTP vers `server/` | WebSocket vers `server/` (`/duel`) | vrai jeu en ligne |

Le code de jeu ne voit que les contrats de `Core/Data/OnlineContracts.cs` et `NetArenaContracts.cs`, trouvés via `Services` :
`IAccountService`, `IProfileBackend`, `IOnlineDuelService`, `IJsonCodec`, `INetArena` (implémenté par l'arène).

## Assemblies

| Dossier | asmdef | Contenu |
|---|---|---|
| `Core/` | `Gomies.Online.Core` (C# pur) | protocole binaire (`PacketCodec`), `DuelSession` (connexion, ping, reconnexion), `DuelPeer` (synchro hôte/invité), `NetSync` (horloge commune, miroir 180°, tampon d'instantanés), `DuelReferee` (arbitre), `AccountClient`, `OnlineDuelClient`, transports (`INetTransport`, `LoopbackNetwork`) |
| `Server/` | `Gomies.Online.Server` (C# pur) | **le serveur lui-même** : `GameServer` (profils, actions, imports), `ServerAccounts`, `ServerMatchmaking`, `DuelRelay` ; `SimulatedOnline` (mode simulé). Compilé tel quel par `server/` |
| `Runtime/` | `Gomies.Online` | `OnlineConfig`, `OnlineBootstrap` (enregistre les services avant la 1re scène, crée `[Online]`), `OnlineDuelBridge` (participant de match : session, arène réseau, fantôme adverse, bandeau d'état du lien), clients HTTP (`UnityWebRequest`), `WebSocketTransport` |
| `Editor/` | `Gomies.Online.Editor` | menu **Gomies > En ligne** (mode simulé, serveur local, hors ligne, oublier la session) |
| `Tests/EditMode/` | `Gomies.Online.Tests.EditMode` | 36 tests : protocole, synchro, arbitre, serveur, duels de bout en bout (dont triche, reconnexion, abandon) |

## Déroulé d'un duel classé en ligne

1. **Compte** : au lancement, `AccountClient.EnsureSignedIn` restaure la session ou crée un compte invité (identifiant d'appareil).
   `Link("apple"|"google", jeton)` rattache le compte (même progression sur un autre appareil). Jeton d'accès 1 h, jeton de renouvellement 30 j tournant.
2. **Profil** : `MetaStore` passe sur `OnlineProfileAdapter` : chaque action (`upgradeCard`, `openChest`…) part au serveur qui exécute les mêmes
   `Rules` et renvoie le profil à jour. Hors ligne : dernier profil en cache, actions refusées proprement. Au 1er passage en ligne, le profil
   invité local est importé **une fois**, borné (`ImportPolicy`).
3. **Recherche** : COMBAT → `OnlineMatchmaker` → file du serveur (fenêtre ±60 trophées, +30/s, trophées lus dans le profil serveur).
   Personne après ~20 s : bot calé sur les trophées (ticket émis par le serveur, partie jouée en local puis rejouée par l'arbitre).
4. **Salle** : les deux joueurs se connectent au relais avec un jeton de siège signé (HMAC). Siège A = hôte (tiré au sort par le serveur).
   GO commun : le relais fixe l'heure de départ, chaque client la convertit avec son horloge synchronisée (`ClockSync`).
5. **Partie** : chacun fait **sa** chute en local (l'adversaire est vu en fantôme). L'arène commune est simulée **chez l'hôte** ;
   l'invité envoie ses gestes (atterrissages, glisser, sorts) et affiche une réplique interpolée (100 ms) des instantanés à 10 Hz.
   Chaque joueur voit son camp au premier plan (miroir 180° chez l'invité). Coupure : bandeau « reconnexion », 15 s de grâce puis abandon.
6. **Fin** : l'hôte décide (temps, GOMYSSAH, abandon), l'invité suit. Les deux envoient leur rapport ; l'**arbitre du serveur** rejoue le
   journal et rend le verdict. Les récompenses viennent ensuite du serveur (`reportMatch` avec le `matchId` émis), une seule fois par partie.

Anti-triche et architecture côté serveur : `server/README.md`.

## Valider dans l'éditeur

1. **Gomies > En ligne > Mode simulé** (crée `Online/Resources/GomiesOnline.asset`), puis la partie complète comme d'habitude
   (README Unity, « Partie complète »).
2. Play sur `Main.unity` : console `[Gomies.Online] Mode Simulated`, profil neuf côté serveur (le profil invité local est importé au 1er lancement).
3. COMBAT : recherche, adversaire « rival simulé », GO. Bandeau de lien en haut (état + ping ~60 ms).
4. Pendant la partie : le rival lâche un Gomie toutes les ~4,5 s dans son camp et fusionne ses paires ; son fantôme tombe à côté.
5. Fin : écran de fin avec les trophées décidés par le serveur. Le serveur simulé vit en mémoire : il repart de zéro à chaque Play.
6. Couper `simRival` dans l'asset : après l'attente, partie contre un bot émis par le serveur, verdict de l'arbitre puis récompenses.
7. **Serveur réel** : `dotnet run --project server` à la racine, puis **Gomies > En ligne > Serveur local** et Play (deux éditeurs ou un build
   + l'éditeur pour un vrai duel à deux).
8. Test Runner > EditMode : `Gomies.Online.Tests.EditMode` au vert.

## Reste à brancher

- Bouton « Lier Apple / Google » dans l'écran profil de l'interface (`IAccountService.Link`) et vraie vérification des jetons côté serveur.
- Sessions dans le trousseau iOS / Keystore Android (aujourd'hui `PlayerPrefs`).
- Duel amical en ligne (invitation d'un ami) : le serveur sait déjà compter un duel amical (sans trophées, avec délai), il manque l'invitation.
