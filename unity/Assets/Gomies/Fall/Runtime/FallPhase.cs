// ============================================================
// GOMIES — FallPhase : orchestre la phase de chute (partie chute de
// prototype/js/main.js). Construit le tube seedé, crée un FallDriver
// par camp (emplacement 0 = joueur, côté caméra), branche l'entrée du
// joueur, le pilote IA et le bouton Attraper, et cadence les drivers autour du
// pas physique : PreStep dans FixedUpdate, PostStep après la
// simulation et les collisions (WaitForFixedUpdate).
//
// Dépendances trouvées dans Services (Gomies.Core) :
//   IArenaLanding (Arena), IFallMotorFactory + IGomieViewFactory
//   (Character), IFallInput (entrée du joueur, Character),
//   IGrabService (Attraper, Character, optionnel).
// Si l'une manque et que useFallbacks est coché, les remplaçants du
// dossier Sandbox prennent le relais (test de la chute seule).
// ============================================================
using System;
using System.Collections;
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    [DefaultExecutionOrder(-50)]
    public class FallPhase : MonoBehaviour
    {
        [Tooltip("Réglages ; vide = Resources/FallConfig ou valeurs du prototype")]
        public FallConfig config;
        [Tooltip("Tube (créé en enfant si vide)")]
        public FallTube tube;
        [Tooltip("Marqueur d'atterrissage du joueur (créé si vide)")]
        public FallMarker marker;
        [Tooltip("Remplaçants (moteur capsule, arène plate, clavier) si un module manque")]
        public bool useFallbacks = true;
        [Tooltip("Entrée du joueur forcée (MonoBehaviour implémentant IFallInput) ; vide = Services")]
        public MonoBehaviour playerInputOverride;

        public FallDriver You { get; private set; }
        public FallDriver Ai { get; private set; }
        public IReadOnlyList<FallDriver> Drivers => _drivers;
        /// <summary>Service Attraper (module Character), null s'il est absent.</summary>
        public IGrabService Grab { get; private set; }
        public bool Running { get; private set; }
        /// <summary>Plus aucun lâcher et plus personne en chute : la partie est 100 % arène.</summary>
        public bool AllExhausted
        {
            get
            {
                foreach (var d in _drivers)
                    if (d.State != FallState.Exhausted && (d.DropsLeft > 0 || d.Falling || d.State == FallState.Cooldown)) return false;
                return _drivers.Count > 0;
            }
        }

        /// <summary>Tous les événements des drivers (HUD, audio, FX).</summary>
        public event Action<FallEvent> Event;

        /// <summary>
        /// Sorts de l'IA de chute (owner, sort) → lancé ? Branché par le module
        /// Spells (énergie, main figée, niveau de ligue). null = sorts directs,
        /// payés sur l'énergie du flux de match en partie, gratuits dans le bac à sable seul.
        /// </summary>
        public Func<Owner, FallSpell, bool> CastSpell;

        /// <summary>false = l'adversaire ne saute pas (mannequin d'entraînement). À régler avant Begin.</summary>
        public bool AiActive { get; set; } = true;

        readonly List<FallDriver> _drivers = new List<FallDriver>();
        readonly Dictionary<FallDriver, IFallInput> _inputs = new Dictionary<FallDriver, IFallInput>();
        FallAiPilot _aiPilot;
        IFallInput _playerInput;
        Coroutine _post;
        static readonly WaitForFixedUpdate WaitFixed = new WaitForFixedUpdate();

        FallConfig Cfg => config ? config : FallConfig.Active;

        // adaptateur du flux de match (IMatchParticipant), inerte sans MatchDirector
        void Awake()
        {
            if (!TryGetComponent<FallMatchParticipant>(out _)) gameObject.AddComponent<FallMatchParticipant>();
        }

        /// <summary>
        /// Nouvelle partie : (re)construit le tube et place les Gomies sur le
        /// plateau (compte à rebours). Appeler Go() au GO.
        /// </summary>
        public void Begin(uint seed)
        {
            End();
            var cfg = Cfg;
            if (!tube)
            {
                tube = new GameObject("FallTube").AddComponent<FallTube>();
                tube.transform.SetParent(transform, false);
            }
            if (!marker)
            {
                marker = new GameObject("FallMarker").AddComponent<FallMarker>();
                marker.transform.SetParent(transform, false);
            }

            if (useFallbacks) FallFallbacks.EnsureRegistered(cfg);
            Services.TryGet<IArenaLanding>(out var arena);
            Services.TryGet<IGrabService>(out var grab);
            Grab = grab;
            if (!Services.TryGet<IFallMotorFactory>(out var motors) || !Services.TryGet<IGomieViewFactory>(out var views))
            {
                Debug.LogError("[Gomies.Fall] IFallMotorFactory / IGomieViewFactory absents de Services (module Character) et useFallbacks décoché.");
                return;
            }

            var owners = new[] { Owner.You, Owner.Ai };
            var deps = new FallDriver.Deps
            {
                cfg = cfg, arena = arena, motors = motors, views = views,
                viewParent = transform, marker = marker, grab = grab, slotCount = () => owners.Length,
            };
            You = new FallDriver(Owner.You, 0, true, deps);
            Ai = new FallDriver(Owner.Ai, 1, false, new FallDriver.Deps
            {
                cfg = cfg, arena = arena, motors = motors, views = views,
                viewParent = transform, grab = grab, slotCount = () => owners.Length,
            });
            You.Other = Ai;
            Ai.Other = You;
            _drivers.Add(You);
            _drivers.Add(Ai);
            foreach (var d in _drivers) d.Event += Forward;

            tube.Build(seed, owners, cfg);

            _playerInput = playerInputOverride as IFallInput;
            if (_playerInput == null) Services.TryGet(out _playerInput);
            Ai.JumpDelay = cfg.ai.jumpDelay;
            _aiPilot = new FallAiPilot(Ai, cfg, arena, seed ^ 0x9E3779B9u);
            _aiPilot.SetTube(tube);
            _aiPilot.CastSpell = CastForAi;
            _inputs[You] = _playerInput;
            _inputs[Ai] = _aiPilot;
            if (grab != null) { grab.Grabbed += OnGrabbed; grab.Released += OnReleased; }

            foreach (var d in _drivers) if (d != Ai || AiActive) d.Stage();
            Running = true;
            _camMode = CameraMode.Arena;
            _post = StartCoroutine(PostPhysics());
        }

        /// <summary>GO : la trappe s'ouvre et chacun saute de son emplacement.</summary>
        public void Go()
        {
            if (!Running) return;
            tube.OpenGate();
            foreach (var d in _drivers)
            {
                if (d == Ai && !AiActive) d.Exhaust();
                else d.TrySpawn();
            }
        }

        /// <summary>Fin de partie : détruit les Gomies en chute, garde le tube.</summary>
        public void End()
        {
            Running = false;
            if (_post != null) StopCoroutine(_post);
            _post = null;
            if (Grab != null) { Grab.Grabbed -= OnGrabbed; Grab.Released -= OnReleased; Grab.ResetAll(); }
            foreach (var d in _drivers) { d.Event -= Forward; d.Reset(); }
            _drivers.Clear();
            _inputs.Clear();
            You = Ai = null;
            if (marker) marker.Hide();
        }

        CameraMode _camMode = CameraMode.Arena;

        void Forward(FallEvent e)
        {
            // nouveau lâcher du joueur : la caméra repart de derrière le Gomie
            if (e.Kind == FallEventKind.Spawn && e.Owner == Owner.You && _playerInput is IFallCameraControl cam && You.Body)
                cam.ResetFall(You.Body.transform);
            if (e.Kind == FallEventKind.Bounce || e.Kind == FallEventKind.Hit)
                GameFeedback.RaiseImpact(e.Kind == FallEventKind.Hit ? Mathf.Max(0.6f, e.Strength) : e.Strength, e.Position);
            Event?.Invoke(e);
        }

        // Deck sur le plateau, Fall dès le saut (main.js _updateCamera)
        void UpdateCameraMode()
        {
            if (!(_playerInput is IFallCameraControl cam) || You == null) return;
            var m = You.CameraMode;
            if (!You.Falling) m = CameraMode.Arena;
            if (m == _camMode) return;
            _camMode = m;
            cam.SetFallMode(m);
        }

        FallDriver Of(Owner o) => o == Owner.You ? You : Ai;

        bool CastForAi(FallSpell spell)
        {
            if (CastSpell != null) return CastSpell(Owner.Ai, spell);
            if (Ai == null || Ai.State != FallState.Falling) return false;
            if (spell == FallSpell.Shield ? Ai.ShieldT > 0f : Ai.TurboT > 0f) return false;
            // pont des sorts pas encore relié (début de partie) : jamais de sort gratuit
            if (Services.TryGet<ISpellCaster>(out var caster) && caster.Running) return false;
            // en partie sans module Spells : l'IA paie sur l'énergie de secours du flux de match
            if (Services.TryGet<IMatchContext>(out var match) && match.Running && !match.TrySpendSpellEnergy(Owner.Ai)) return false;
            return spell == FallSpell.Shield ? Ai.CastShield() : Ai.CastTurbo();
        }
        void OnGrabbed(Owner by, Owner target) => Of(by)?.RaiseGrab(true);
        void OnReleased(Owner by, Owner target, GrabEnd end) => Of(by)?.RaiseGrab(false);

        float _wind;

        // vent de chute du joueur (0..1) pour l'audio
        void Update()
        {
            float w = 0f;
            if (Running && You != null && You.State == FallState.Falling && You.Body)
                w = Mathf.Clamp01(-You.Body.Vel().y / Mathf.Max(1f, Cfg.fall.maxSpeed));
            if (Mathf.Abs(w - _wind) < 0.02f && (w > 0f || _wind == 0f)) return;
            _wind = w;
            GameFeedback.RaiseWind(w);
        }

        void FixedUpdate()
        {
            if (!Running) return;
            float dt = Time.fixedDeltaTime;
            _aiPilot?.Update(dt);
            foreach (var d in _drivers) d.PreStep(dt, _inputs.TryGetValue(d, out var i) ? i : null);
            // le service Attraper se met à jour seul après ce FixedUpdate (ordre 100)
            if (_playerInput != null && _playerInput.ConsumeGrab()) Grab?.Press(Owner.You);
        }

        IEnumerator PostPhysics()
        {
            while (true)
            {
                yield return WaitFixed;
                if (!Running) continue;
                float dt = Time.fixedDeltaTime;
                foreach (var d in _drivers) d.PostStep(dt);
                UpdateCameraMode();
            }
        }

        void OnDisable() => End();
    }
}
