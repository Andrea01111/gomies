// ============================================================
// GOMIES — Arène · banc d'essai jouable sans les autres modules.
// À poser à côté d'ArenaSimBehaviour (+ ArenaInput) dans une scène vide
// avec une caméra : boutons à l'écran et raccourcis clavier pour
// lâcher des chutes pile / ratées, faire apparaître des Gomies, envoyer
// du bruit, lancer les sorts, et un SCÉNARIO AUTO (équivalent du
// ?auto=1 du prototype) qui vérifie les règles et écrit le bilan dans
// la console (« [ArenaAuto] 9/9 OK »).
// Clavier : 1 chute pile · 2 chute ratée · 3 jumeau · 4 tour IA ·
//           5 parasite → toi · 6 parasite → IA · M aimant · W onde ·
//           A scénario auto · R reset
// ============================================================
using System.Collections;
using System.Collections.Generic;
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Gomies.Arena
{
    public sealed class ArenaDebugHarness : MonoBehaviour
    {
        [SerializeField] ArenaSimBehaviour arena;
        [SerializeField] bool showGui = true;
        [SerializeField] bool runAutoOnStart;
        [SerializeField] bool placeCamera = true;

        readonly List<string> _log = new List<string>();
        bool _auto;

        void Awake()
        {
            if (arena == null) arena = GetComponent<ArenaSimBehaviour>();
            if (arena == null) arena = ArenaSimBehaviour.Instance;
        }

        void Start()
        {
            if (placeCamera && Camera.main != null)
            {
                // cadrage du prototype (CFG.cam.arenaPos / arenaLook)
                var o = arena.transform.position;
                Camera.main.transform.position = o + new Vector3(0f, 28f, -36f);
                Camera.main.transform.LookAt(o + new Vector3(0f, 3f, 5f));
                Camera.main.fieldOfView = 62f;
            }
            arena.Victory += (who, pos) => Log($"VICTOIRE : premier GOMYSSAH pour {who}");
            arena.Landed += (who, r, pos) => Log($"Chute {who} : {r}");
            arena.NoiseReceived += (who, k, pos) => Log($"Bruit reçu par {who} : {k}");
            if (runAutoOnStart) StartCoroutine(AutoScenario());
        }

        void Log(string s)
        {
            _log.Add(s);
            if (_log.Count > 9) _log.RemoveAt(0);
            Debug.Log("[Arena] " + s);
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return;
            if (k.digit1Key.wasPressedThisFrame) DropPrecise(Owner.You);
            if (k.digit2Key.wasPressedThisFrame) DropMiss(Owner.You);
            if (k.digit3Key.wasPressedThisFrame) arena.Spawn(Owner.You, 0, RandomSpot(), 5f);
            if (k.digit4Key.wasPressedThisFrame) arena.Spawn(Owner.Ai, 2, RandomSpot(), 5f);
            if (k.digit5Key.wasPressedThisFrame) arena.Rules.Pressure.Send(Owner.You, NoiseKind.Parasite, Owner.Ai);
            if (k.digit6Key.wasPressedThisFrame) arena.Rules.Pressure.Send(Owner.Ai, NoiseKind.Parasite, Owner.You);
            if (k.mKey.wasPressedThisFrame) arena.Magnet(Owner.You);
            if (k.wKey.wasPressedThisFrame) arena.Wave(Owner.You);
            if (k.aKey.wasPressedThisFrame && !_auto) StartCoroutine(AutoScenario());
            if (k.rKey.wasPressedThisFrame) arena.ResetArena();
#endif
        }

        Vector3 RandomSpot()
        {
            var c = Random.insideUnitCircle * arena.Config.FlatRadius * 0.85f;
            return arena.transform.position + new Vector3(c.x, 3f, c.y);
        }

        // chute visée sur le Gomie nourrissable le plus gros du camp (anticipe le manège)
        public ArenaDropProbe DropPrecise(Owner owner)
        {
            var list = new List<ArenaGomie>();
            ArenaGomie best = null;
            if (arena.FeedTargets(owner, list) > 0)
                foreach (var g in list) if (best == null || g.Tier > best.Tier) best = g;
            if (best == null) { Log("aucune cible : chute au centre"); return ArenaDropProbe.Launch(arena, owner, arena.transform.position); }
            var p = best.Body.position + best.Body.linearVelocity * 0.35f;
            return ArenaDropProbe.Launch(arena, owner, p, 4f);
        }

        public ArenaDropProbe DropMiss(Owner owner)
        {
            for (int i = 0; i < 20; i++)
            {
                var p = RandomSpot();
                var o = arena.transform.position;
                if (arena.Rules.TargetAt(owner, p.x - o.x, p.z - o.z) == null &&
                    arena.Rules.TargetAt(owner.Opponent(), p.x - o.x, p.z - o.z) == null)
                    return ArenaDropProbe.Launch(arena, owner, p);
            }
            return ArenaDropProbe.Launch(arena, owner, RandomSpot());
        }

        // ---------- scénario auto : vérifie les règles dans la vraie scène ----------
        IEnumerator AutoScenario()
        {
            _auto = true;
            int ok = 0, total = 0;
            void Check(bool c, string what) { total++; if (c) ok++; Log($"{(c ? "OK  " : "ÉCHEC")} {what}"); }
            var R = arena.Rules;
            arena.ResetArena();
            var o = arena.transform.position;
            yield return new WaitForSeconds(0.2f);

            // 1) chute pile sur son jumeau → Gomit
            var twin = arena.Spawn(Owner.You, 0, o + new Vector3(2f, 1f, 0f));
            yield return new WaitForSeconds(1.0f);
            DropResult? res = null;
            var probe = ArenaDropProbe.Launch(arena, Owner.You, twin.Body.position, 3f);
            probe.OnLanded = r => res = r;
            yield return new WaitUntil(() => res.HasValue);
            Check(res.Value.Kind == DropOutcome.Hit && R.BestTier(Owner.You) == 1, "chute pile sur son jumeau = Gomit");
            yield return new WaitForSeconds(0.2f);
            Check(R.Counts(Owner.Ai).Parasites >= 1, "C) la réussite envoie un parasite à l'IA");

            // 2) chute ratée → flaque chez soi
            res = null;
            DropMiss(Owner.You).OnLanded = r => res = r;
            yield return new WaitUntil(() => res.HasValue);
            Check(res.Value.Kind == DropOutcome.Miss && R.Pressure.Jellies.Exists(j => j.Owner == Owner.You), "chute ratée = flaque qui englue tes Gomies");

            // 3) chute sur un Gomie adverse → repoussé, pas de fusion
            var enemy = arena.Spawn(Owner.Ai, 2, o + new Vector3(-3f, 1f, 2f));
            yield return new WaitForSeconds(1.0f);
            int merges = 0;
            System.Action<Owner, int, Vector3> onMerge = (w, t, p) => merges++;
            GameEvents.GomieMerged += onMerge;
            res = null;
            ArenaDropProbe.Launch(arena, Owner.You, enemy.Body.position, 3f).OnLanded = r => res = r;
            yield return new WaitUntil(() => res.HasValue);
            Check(res.Value.Kind == DropOutcome.Enemy && merges == 0, "A) chute sur l'adversaire : repoussé, aucune fusion");

            // 4) swipe : deux jumeaux du même camp → fusion
            var a = arena.Spawn(Owner.You, 1, o + new Vector3(4f, 1f, -3f));
            var b = arena.Spawn(Owner.You, 1, o + new Vector3(5.5f, 1f, -3f));
            yield return new WaitForSeconds(0.8f);
            Check(arena.RequestMerge(a, b) && merges >= 1, "fusion Suika par swipe (Gomit + Gomit = Gomie)");
            var c1 = arena.Spawn(Owner.You, 1, o + new Vector3(-4f, 1f, -3f));
            var c2 = arena.Spawn(Owner.Ai, 1, o + new Vector3(-5.5f, 1f, -3f));
            yield return new WaitForSeconds(0.8f);
            Check(!arena.RequestMerge(c1, c2), "A) pas de fusion entre camps");

            // 5) manège : un Gomie posé tourne autour du centre
            var m = arena.Spawn(Owner.Ai, 0, o + new Vector3(5f, 1f, 0f));
            yield return new WaitForSeconds(0.6f);
            float a0 = Mathf.Atan2(m.Body.position.z - o.z, m.Body.position.x - o.x);
            yield return new WaitForSeconds(1.5f);
            float a1 = Mathf.Atan2(m.Body.position.z - o.z, m.Body.position.x - o.x);
            Check(!m.IsDead && Mathf.Abs(Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg)) > 4f, "D) la cuvette tourne (manège)");

            // 6) personne ne sort de la cuvette
            bool inside = true;
            foreach (var g in R.Gomies) if (!g.Dead && g.Position.HorizontalLength > R.Radius + 0.1f) inside = false;
            Check(inside, "tous les Gomies restent dans la cuvette");

            // 7) premier GOMYSSAH = victoire
            Owner? winner = null;
            System.Action<Owner, Vector3> onWin = (w, p) => winner = w;
            arena.Victory += onWin;
            int f = arena.Config.FinalTier;
            var g1 = arena.Spawn(Owner.You, f - 1, o + new Vector3(0f, 2f, 5f));
            var g2 = arena.Spawn(Owner.You, f - 1, o + new Vector3(2.5f, 2f, 5f));
            yield return new WaitForSeconds(0.8f);
            arena.RequestMerge(g1, g2);
            Check(winner == Owner.You, "premier GOMYSSAH = victoire");
            arena.Victory -= onWin;
            GameEvents.GomieMerged -= onMerge;

            Log($"[ArenaAuto] {ok}/{total} {(ok == total ? "OK" : "ÉCHECS")}");
            _auto = false;
        }

        void OnGUI()
        {
            if (!showGui || arena == null || arena.Rules == null) return;
            float s = Mathf.Max(1f, Screen.height / 900f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            GUILayout.BeginArea(new Rect(10, 10, 300, 900));
            var R = arena.Rules;
            var cy = R.Counts(Owner.You); var ca = R.Counts(Owner.Ai);
            GUILayout.Label($"Toi : {cy.Total}/{arena.Config.Bowl.CapPerPlayer} (parasites {cy.Parasites}) · meilleur {Name(R.BestTier(Owner.You))} · série {R.Streak(Owner.You)}");
            GUILayout.Label($"IA : {ca.Total} (parasites {ca.Parasites}) · meilleur {Name(R.BestTier(Owner.Ai))}");
            if (R.HasWinner) GUILayout.Label($"GAGNANT : {R.Winner}");
            if (GUILayout.Button("1 · Chute pile")) DropPrecise(Owner.You);
            if (GUILayout.Button("2 · Chute ratée")) DropMiss(Owner.You);
            if (GUILayout.Button("3 · Jumeau (toi)")) arena.Spawn(Owner.You, 0, RandomSpot(), 5f);
            if (GUILayout.Button("4 · Tour IA (Gomie)")) arena.Spawn(Owner.Ai, 2, RandomSpot(), 5f);
            if (GUILayout.Button("Chute pile IA")) DropPrecise(Owner.Ai);
            if (GUILayout.Button("5 · Parasite → toi")) R.Pressure.Send(Owner.You, NoiseKind.Parasite, Owner.Ai);
            if (GUILayout.Button("6 · Parasite → IA")) R.Pressure.Send(Owner.Ai, NoiseKind.Parasite, Owner.You);
            if (GUILayout.Button("M · Aimant")) arena.Magnet(Owner.You);
            if (GUILayout.Button("W · Onde")) arena.Wave(Owner.You);
            if (!_auto && GUILayout.Button("A · Scénario auto")) StartCoroutine(AutoScenario());
            if (GUILayout.Button("R · Reset")) arena.ResetArena();
            foreach (var l in _log) GUILayout.Label(l);
            GUILayout.EndArea();
        }

        string Name(int t) => t < 0 ? "—" : arena.Config.Tiers[t].Name;
    }
}
