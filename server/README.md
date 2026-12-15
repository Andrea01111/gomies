# Serveur de jeu Gomies

Serveur .NET 8 (ASP.NET Core, API minimale) : comptes, profil autoritatif, matchmaking, relais des duels et arbitre anti-triche.

**Il ne contient presque pas de logique** : `Gomies.Server.csproj` compile directement les sources C# pur du projet Unity
(`Core/Data`, `Meta/Data`, `Match/Core`, `Online/Core`, `Online/Server`). Les règles de progression, le codec réseau et l'arbitre sont
donc **les mêmes octets** côté client et côté serveur, et le mode simulé du jeu fait tourner exactement ce serveur en mémoire.

```bash
dotnet run --project server          # http://localhost:5080, environnement Development
curl localhost:5080/health           # {"ok":true}
```
Dans Unity : **Gomies > En ligne > Serveur local**, puis Play.

## Architecture

```
 Client Unity (x2)                          Serveur (un processus)
 ┌────────────────────────┐   HTTPS/JSON   ┌───────────────────────────────────────────┐
 │ AccountClient          │ ─────────────► │ ServerAccounts   comptes, jetons           │
 │ OnlineProfileAdapter   │ ─────────────► │ GameServer       profils (Rules), imports, │
 │ OnlineDuelClient       │ ─────────────► │                  matchs émis, récompenses  │
 │                        │                │ ServerMatchmaking file, fenêtre, bots      │
 │ DuelSession / DuelPeer │ ◄── WSS ─────► │ DuelRelay        salles, GO commun,        │
 │  (binaire PacketCodec) │    /duel       │                  journal, grâce, abandon   │
 └────────────────────────┘                │ DuelReferee      rejoue → verdict          │
                                           │ Repositories     comptes / profils (mémoire)│
                                           └───────────────────────────────────────────┘
```

- **Profil = serveur.** Le client n'envoie que des *actions* (`upgradeCard`, `openChest`, `reportMatch`…). Le serveur exécute les mêmes
  fonctions pures `Rules` que le jeu hors ligne et renvoie le profil et ses effets (`RuleResultWire`). Le client ne peut pas écrire son profil.
- **Duel = hôte autoritatif + relais.** Les deux joueurs font leur chute en local. L'arène commune est simulée chez l'hôte (siège A, tiré au
  sort par le serveur) ; l'invité envoie ses gestes et reçoit des instantanés à 10 Hz. Le relais ne simule rien (pas de physique côté
  serveur : coût quasi nul par salle), mais **il voit passer tout** : journal des événements de l'hôte, atterrissages de l'invité, heures.
- **Résultat = arbitre.** À la fin, l'arbitre rejoue le journal observé par le relais et prononce le verdict. Les récompenses classées ne sont
  données que pour un `matchId` émis par le serveur, avec le verdict de l'arbitre, une seule fois.
- **Temps** : boucle `ServerTicker` à 20 Hz (appariements, bots, délais de salle, arbitrage sans rapport).

## Contrat REST

Corps JSON aux noms de champs de `JsonUtility` (champs publics, énumérations en entiers). Authentification : `Authorization: Bearer <token>`.
`401` = session invalide ou expirée (le client renouvelle avec son `refreshToken`), `400` = refus métier lisible dans le corps, `429` = trop de requêtes.

| Méthode | Route | Corps | Réponse |
|---|---|---|---|
| POST | `/auth/guest` | `{deviceId}` | `AuthReply` (compte invité, créé ou retrouvé par appareil) |
| POST | `/auth/signin` | `{provider, credential}` | `AuthReply` (`provider` = `apple` / `google`, `credential` = jeton d'identité) |
| POST | `/auth/link` 🔒 | `{provider, credential}` | `AuthReply` (rattache l'identité au compte courant) |
| POST | `/auth/refresh` | `{refreshToken}` | `AuthReply` (nouveau couple de jetons, l'ancien refresh est révoqué) |
| GET | `/me` 🔒 | — | `RuleResultWire` (profil, `revision`, `fresh`) |
| POST | `/me/actions/{action}` 🔒 | `ActionArgs` | `RuleResultWire` (profil + coffre, butin, récompenses, événements) |
| POST | `/me/import` 🔒 | `PlayerProfile` | `RuleResultWire` (une seule fois, profil borné par `ImportPolicy`) |
| POST | `/matchmaking/queue` 🔒 | `DuelRequest` | `{ticketId}` |
| GET | `/matchmaking/tickets/{id}` 🔒 | — | `PollReply` (`searching` / `matched` + `DuelTicket` / `cancelled` / `expired`) |
| DELETE | `/matchmaking/tickets/{id}` 🔒 | — | `204` |
| POST | `/duels/solo-report` 🔒 | `{data}` = paquet `Report` en base64 | `{data}` = paquet `Verdict` en base64 |
| GET (WS) | `/duel` | messages binaires `PacketCodec` | relais (1er paquet `Hello` = `matchId` + jeton de siège) |
| GET | `/health` | — | `{ok:true}` |

`DuelTicket` : `matchId`, `seed` (même récif et mêmes tirages des deux côtés), `seat`, `opponent`, `relayUrl`, `roomToken`, durée, nombre de chutes ;
`botRating` et `aiSpellLevel` quand l'adversaire est un bot (après `DuelRequest.botAfter` s, 5 à 60, défaut 20).

Protocole du relais (`Online/Core/Protocol.cs`, octet de version en tête, décodage strict : longueur, NaN, paliers, sièges, octets en trop) :
`Hello → Welcome`, `Ping ↔ Pong` (synchro d'horloge), `Ready → Start` (heure serveur du GO, 4 s après le 2e prêt), puis
`Land / Merge / Drag / Cast` (invité → hôte), `Snapshot / Event / End` (hôte → invité), `Ghost` (les deux), `Forfeit`, `Report → Verdict`.

## Anti-triche (de base)

| Menace | Parade |
|---|---|
| Modifier son profil (or, gemmes, cartes) | impossible : le profil n'existe que sur le serveur, le client n'envoie que des actions que le serveur rejoue avec `Rules` |
| Déclarer une victoire | `reportMatch` classé ignoré sans `matchId` émis par le serveur ; issue lue dans le verdict de l'arbitre, pas dans la déclaration ; une seule fois par partie |
| Gonfler ses trophées pour le matchmaking | trophées lus dans le profil serveur, pas dans la requête |
| Rejouer un duel amical en boucle | statistiques bornées, ni trophées ni coffre, délai minimal entre deux (`FriendlyCooldownMs`, 20 s) |
| Importer un faux profil invité | import unique, seulement sur un compte neuf, valeurs bornées (`ImportPolicy` : 1 500 trophées, 20 000 or, 500 gemmes, niveaux de cartes plafonnés) |
| Hôte qui truque l'arène | l'arbitre rejoue son journal : horodatage croissant et dans la durée (+ prolongation 90 s max), quota de chutes, paliers qui montent un par un, ≤ 30 points par événement, ≤ 4 fusions/s, apparitions ≤ 200, GOMYSSAH réel ; atterrissages de l'invité vus par le relais réellement joués (tolérance 1). Journal faux → **rejeté**, l'invité gagne, l'hôte est signalé |
| Client qui annonce un autre score | scores et vainqueur des rapports comparés au rejeu : le rejeu fait foi, désaccord noté |
| Partie contre un bot trafiquée | le client envoie son journal (`/duels/solo-report`), l'arbitre le rejoue avec les mêmes limites, score annoncé ≠ rejeu → rejeté |
| Usurper un siège / une salle | jeton de siège HMAC-SHA256 (`matchId`, siège, compte), clé `GOMIES_SECRET` |
| Inonder le relais | 120 paquets/s par connexion, paquets ≤ 256 Kio, décodage strict ; HTTP : 300 req/min par IP, 20/min sur `/auth/*` |
| Couper le réseau pour éviter une défaite | 15 s de grâce pour revenir, puis abandon = défaite ; aucun joueur → partie annulée |
| Jetons volés | accès 1 h, renouvellement 30 j **tournant** (réutiliser un ancien refresh échoue) |

Comptes signalés (`AccountRecord.flags`) : à brancher sur un bannissement automatique ou une file de modération.
Limite connue : l'hôte peut encore jouer « parfaitement » dans les règles (pas de détection statistique) et voit l'arène un peu avant l'invité.
Pour l'éliminer : simulation de l'arène côté serveur (le `Arena/Core` C# pur est un début, la physique Unity ne l'est pas).

## Configuration

| Variable | Rôle | Défaut |
|---|---|---|
| `ASPNETCORE_URLS` | écoute | `http://0.0.0.0:5080` |
| `ASPNETCORE_ENVIRONMENT` | `Development` = essai local | `Production` |
| `GOMIES_SECRET` | clé des jetons de salle (≥ 32 caractères) | obligatoire hors `Development` (sinon clé aléatoire) |
| `GOMIES_PUBLIC_URL` | adresse publique, sert à annoncer `wss://…/duel` | `http://localhost:5080` |
| `GOMIES_RELAY_URL` | relais sur d'autres nœuds | `<public>/duel` |
| `GOMIES_DEV_IDENTITY` | accepte `sim:<sujet>` comme jeton Apple/Google | vrai en `Development` seulement |

## Pour la production (à faire)

1. **Identité** : remplacer `UnconfiguredIdentityVerifier` (`Hosting.cs`) par la vérification des JWT *Sign in with Apple* et *Google Sign-In*
   (clés JWKS, `iss`, `aud` = identifiant de l'app, `exp`), côté client : plugins natifs qui fournissent le jeton à `IAccountService.Link`.
2. **Stockage** : implémenter `IAccountRepository` et `IProfileRepository` sur une base (PostgreSQL : une ligne JSON par profil + `revision`
   pour l'écriture optimiste). Aujourd'hui tout est en mémoire et perdu au redémarrage.
3. **Jetons** : sessions en mémoire aujourd'hui → table des refresh tokens (hachés) ou JWT signés sans état pour l'accès.
4. **TLS** : derrière un proxy (Caddy, nginx, load balancer) en HTTPS / WSS ; `GOMIES_PUBLIC_URL=https://…`.
5. **Montée en charge** : HTTP sans état une fois les dépôts en base. Le relais garde l'état des salles en mémoire : plusieurs nœuds de relais,
   le matchmaking choisit le nœud et met son adresse dans `relayUrl` (le jeton de siège HMAC est vérifiable par tous les nœuds qui partagent la clé).
   Le matchmaking passe alors dans un stockage partagé (Redis).
6. **Observabilité** : verdicts rejetés et comptes signalés vers des journaux structurés / un tableau de bord.

## Vérifié hors éditeur

- `dotnet build server` : 0 erreur.
- Fumée contre le serveur lancé (HTTP + WebSocket réels) : 2 comptes invités, liaison Google (identité de dev), `GET /me`, 401 sur jeton faux,
  appariement, connexion des deux clients au relais, GO commun, gestes de l'invité joués chez l'hôte, instantanés, fantômes,
  verdict confirmé par l'arbitre, trophées décidés par le serveur malgré une fausse déclaration, partie comptée une seule fois, jeton de salle forgé refusé.
