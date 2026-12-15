// ============================================================
// GOMIES — Adaptateur arène ↔ flux de match (module Match).
// Vide la cuvette à chaque partie, applique le profil de l'IA d'arène
// (et le mannequin d'entraînement), coupe la pression (bruit) si le
// mode le demande, puis attend le GO. Ajouté tout seul par
// ArenaSimBehaviour (Awake).
// ============================================================
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ArenaSimBehaviour))]
    public sealed class ArenaMatchParticipant : MonoBehaviour, IMatchParticipant
    {
        ArenaSimBehaviour _arena;
        bool _aiDefault;
        int _perPreciseHit, _streakJelly, _mergeSendMinTier;
        bool _captured;

        void Awake() => _arena = GetComponent<ArenaSimBehaviour>();

        void OnEnable() => MatchParticipants.Register(this);

        void OnDisable() => MatchParticipants.Unregister(this);

        public void MatchSetup(MatchSetup s)
        {
            CaptureDefaults();
            _arena.ResetArena();

            var p = s.ai ?? AiProfiles.For(AiDifficulty.Normal);
            var a = _arena.Config.Ai;
            a.DragEvery = p.dragEvery;
            a.PullAccel = p.pullAccel;
            a.SpellEvery = p.spellEvery;
            _arena.AiEnabled = _aiDefault && p.active;

            // pression : sans elle, aucun parasite ni flaque n'est envoyé à l'adversaire
            var pr = _arena.Config.Pressure;
            pr.PerPreciseHit = s.pressure ? _perPreciseHit : 0;
            pr.StreakJelly = s.pressure ? _streakJelly : 0;
            pr.MergeSendMinTier = s.pressure ? _mergeSendMinTier : int.MaxValue;

            _arena.Paused = true; // l'arène attend le GO
        }

        public void MatchGo() => _arena.Paused = false;

        public void MatchPause(bool paused) { } // Time.timeScale = 0 fige déjà la simulation

        public void MatchStop() => _arena.Paused = true;

        // valeurs de la scène, avant toute partie (Config est la copie propre à cette arène)
        void CaptureDefaults()
        {
            if (_captured) return;
            _captured = true;
            _aiDefault = _arena.AiEnabled;
            var pr = _arena.Config.Pressure;
            _perPreciseHit = pr.PerPreciseHit;
            _streakJelly = pr.StreakJelly;
            _mergeSendMinTier = pr.MergeSendMinTier;
        }
    }
}
