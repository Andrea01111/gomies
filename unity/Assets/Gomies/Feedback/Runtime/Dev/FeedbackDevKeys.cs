using Gomies.Core;
using Gomies.Feedback.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Gomies.Feedback
{
    /// <summary>
    /// Touches de validation des sons et effets (scène Showcase, éditeur ou
    /// build de dev uniquement). Elles émettent les VRAIS événements, donc
    /// testent aussi le branchement :
    /// 1–7 fusion du palier 0..6 · L atterrissage · K mort · P tir + impact ·
    /// B rebond · G sort · T compte à rebours · W victoire · X défaite ·
    /// U son d'interface suivant · M musique menu/partie/aucune · V vent (maintenir) ·
    /// tap à 3 doigts : fusion aléatoire.
    /// </summary>
    public sealed class FeedbackDevKeys : MonoBehaviour
    {
        int _ui;
        int _music;
        int _count = -1;
        float _countT;

        static Vector3 RandomSpot() => new Vector3(Random.Range(-6f, 6f), 0.6f, Random.Range(-4f, 4f));
        static Owner RandomOwner() => Random.value < 0.5f ? Owner.You : Owner.Ai;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                for (int t = 0; t < 7; t++)
                    if (kb[Key.Digit1 + t].wasPressedThisFrame) Merge(t);

                if (kb.lKey.wasPressedThisFrame) GameEvents.RaiseGomieLanded(RandomOwner(), 0, RandomSpot());
                if (kb.kKey.wasPressedThisFrame) GameEvents.RaiseGomieDied(RandomOwner(), Random.Range(0, 4), RandomSpot());
                if (kb.pKey.wasPressedThisFrame)
                {
                    var p = RandomSpot();
                    GameFeedback.RaiseProjectileFired(p);
                    GameFeedback.RaiseProjectileHit(p + Vector3.right * 2f, Palette.Ai);
                }
                if (kb.bKey.wasPressedThisFrame) GameFeedback.RaiseImpact(Random.Range(0.2f, 1.4f), RandomSpot());
                if (kb.gKey.wasPressedThisFrame) GameFeedback.RaiseSpellCast(RandomSpot(), Palette.You);
                if (kb.tKey.wasPressedThisFrame) { _count = 3; _countT = 0f; }
                if (kb.wKey.wasPressedThisFrame) EndMatch(true);
                if (kb.xKey.wasPressedThisFrame) EndMatch(false);
                if (kb.uKey.wasPressedThisFrame) GameFeedback.RaiseUi((UiSound)(_ui++ % 6));
                if (kb.mKey.wasPressedThisFrame)
                {
                    _music = (_music + 1) % 3;
                    AudioManager.Instance?.PlayMusic(_music == 1 ? MusicTrack.Menu : _music == 2 ? MusicTrack.Match : MusicTrack.None);
                }
                GameFeedback.RaiseWind(kb.vKey.isPressed ? 1f : 0f);
            }

            var ts = Touchscreen.current;
            if (ts != null && ts.touches.Count > 2 && ts.touches[2].press.wasPressedThisFrame)
                Merge(Random.Range(1, 7));

            // compte à rebours 3, 2, 1, GO (une seconde par pas)
            if (_count >= 0)
            {
                _countT -= Time.deltaTime;
                if (_countT <= 0f)
                {
                    GameFeedback.RaiseCountdown(_count);
                    _count--;
                    _countT = 1f;
                }
            }
        }

        static void Merge(int tier)
        {
            var o = RandomOwner();
            var p = RandomSpot();
            GameEvents.RaiseGomieMerged(o, tier, p);
            GameEvents.RaiseCameraShake(0.22f + tier * 0.13f); // comme arenaSim.js
        }

        static void EndMatch(bool win)
        {
            GameEvents.RaiseMatchEnded(new MatchResult { win = win, reason = "test" });
            GameEvents.RaiseCameraShake(0.6f);
        }
    }
}
