// ============================================================
// GOMIES — Adaptateur chute ↔ flux de match (module Match).
// Le directeur de match ne connaît pas la chute : il pilote tout
// IMatchParticipant inscrit. Celui-ci règle une copie de FallConfig
// pour la partie (profil IA, nombre de lâchers), démarre le tube au
// compte à rebours et remonte les chutes PILE et la fin des lâchers.
// Ajouté tout seul par FallPhase (Awake).
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(FallPhase))]
    public sealed class FallMatchParticipant : MonoBehaviour, IMatchParticipant
    {
        // MatchSetup.fallsPerPlayer = 0 → lâchers illimités (entraînement)
        const int UnlimitedDrops = 9999;

        FallPhase _fall;
        FallConfig _baseConfig;   // réglages de la scène (ou FallConfig.Active)
        FallConfig _matchConfig;  // copie modifiée pour la partie en cours

        void Awake()
        {
            _fall = GetComponent<FallPhase>();
            _baseConfig = _fall.config;
            _fall.Event += OnFall;
        }

        void OnEnable() => MatchParticipants.Register(this);

        void OnDisable() => MatchParticipants.Unregister(this);

        void OnDestroy()
        {
            if (_fall) _fall.Event -= OnFall;
            DestroyMatchConfig();
        }

        public void MatchSetup(MatchSetup s)
        {
            DestroyMatchConfig();
            var src = _baseConfig ? _baseConfig : FallConfig.Active;
            _matchConfig = Instantiate(src);
            _matchConfig.name = src.name + " (partie)";
            _matchConfig.hideFlags = HideFlags.DontSave;

            var ai = _matchConfig.ai;
            var p = s.ai ?? AiProfiles.For(AiDifficulty.Normal);
            ai.reaction = p.reaction;
            ai.mistake = p.mistake;
            ai.drift = p.drift;
            ai.skill = p.skill;
            ai.landSkill = p.landSkill;
            ai.landError = new Vector2(p.landErrorMin, p.landErrorMax);
            ai.jumpDelay = p.jumpDelay;
            _matchConfig.match.fallsPerPlayer = s.fallsPerPlayer > 0 ? s.fallsPerPlayer : UnlimitedDrops;

            _fall.config = _matchConfig;
            _fall.AiActive = p.active;
            _fall.Begin(s.seed);
        }

        public void MatchGo() => _fall.Go();

        public void MatchPause(bool paused) { } // Time.timeScale = 0 fige déjà la physique

        public void MatchStop()
        {
            _fall.End();
            GameFeedback.RaiseWind(0f);
        }

        void OnFall(FallEvent e)
        {
            if (!Services.TryGet<IMatchContext>(out var m) || !m.Running) return;
            if (e.Kind == FallEventKind.Landed && e.Perfect)
            {
                m.RecordStat(e.Owner, MatchStat.Perfect);
                // moment fort pour le clip de partage (module Clips, via Core)
                if (e.Owner == Owner.You && Services.TryGet<IClipRecorder>(out var clips)) clips.MarkHighlight(HighlightKind.Perfect, e.Tier);
            }
            else if (e.Kind == FallEventKind.Exhausted) m.NotifyDropsExhausted(e.Owner);
        }

        void DestroyMatchConfig()
        {
            if (_fall && _fall.config == _matchConfig) _fall.config = _baseConfig;
            if (_matchConfig) Destroy(_matchConfig);
            _matchConfig = null;
        }
    }
}
