// ============================================================
// GOMIES — Participant simulé (banc d'essai de la boucle de match).
// Quand ni la chute ni l'arène ne sont dans la scène, MatchDirector
// l'ajoute : un HeadlessDuel joue les deux camps (le joueur avec un
// profil IA réglable) et émet les vrais GameEvents (atterrissages,
// fusions, points) aux positions de la cuvette. Le HUD, le flux, la
// méta et l'écran de fin se testent ainsi sans les autres modules.
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Match
{
    public sealed class SimulatedMatchParticipant : MonoBehaviour, IMatchParticipant
    {
        const float BowlRadius = 9f;

        public AiProfile PlayerProfile = AiProfiles.For(AiDifficulty.Normal);

        HeadlessDuel _duel;
        bool _running, _paused;

        void OnEnable() => MatchParticipants.Register(this);
        void OnDisable() => MatchParticipants.Unregister(this);

        public void MatchSetup(MatchSetup setup)
        {
            _duel = new HeadlessDuel(PlayerProfile, setup.ai, setup.seed, setup.fallsPerPlayer);
            var rng = new MatchRng(setup.seed ^ 0x5EEDu);
            Vector3 Spot() { float a = rng.Range(0f, 6.2832f), r = rng.Range(0f, BowlRadius); return new Vector3(Mathf.Cos(a) * r, 1f, Mathf.Sin(a) * r); }
            _duel.Landed += (o, t, hit) => GameEvents.RaiseGomieLanded(o, t, Spot());
            _duel.Merged += (o, t) => { var p = Spot(); GameEvents.RaiseGomieMerged(o, t, p); GameEvents.RaiseCameraShake(t >= 3 ? 0.5f : 0.2f); };
            _duel.Scored += (o, pts) => GameEvents.RaiseScoreAdded(o, pts, Spot());
            _duel.Stat += (o, k) => { if (Services.TryGet<IMatchContext>(out var m)) m.RecordStat(o, k); };
            _duel.Exhausted += o => { if (Services.TryGet<IMatchContext>(out var m)) m.NotifyDropsExhausted(o); };
            _running = false;
            _paused = false;
        }

        public void MatchGo()
        {
            _duel?.Go();
            _running = true;
        }

        public void MatchPause(bool paused) => _paused = paused;

        public void MatchStop() => _running = false;

        void Update()
        {
            if (!_running || _paused || _duel == null) return;
            // temps de jeu (ralenti de fin compris), comme la physique de la vraie partie
            _duel.Step(Time.deltaTime);
        }
    }
}
