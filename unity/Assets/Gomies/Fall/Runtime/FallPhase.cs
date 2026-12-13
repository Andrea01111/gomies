// ============================================================
// GOMIES — FallPhase : orchestre la phase de chute (partie chute de
// prototype/js/main.js). Construit le tube seedé, crée un FallDriver
// par camp (emplacement 0 = joueur, côté caméra), branche l'entrée du
// joueur, le pilote IA et la prise, et cadence les drivers autour du
// pas physique : PreStep dans FixedUpdate, PostStep après la
// simulation et les collisions (WaitForFixedUpdate).
//
// Dépendances trouvées dans Services (Gomies.Core) :
//   IArenaLanding (Arena), IFallMotorFactory + IGomieViewFactory
//   (Character), IFallInput (entrée du joueur, Character).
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
        public GrabSystem Grab { get; private set; }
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

        readonly List<FallDriver> _drivers = new List<FallDriver>();
        readonly Dictionary<FallDriver, IFallInput> _inputs = new Dictionary<FallDriver, IFallInput>();
        FallAiPilot _aiPilot;
        IFallInput _playerInput;
        Coroutine _post;
        static readonly WaitForFixedUpdate WaitFixed = new WaitForFixedUpdate();

        FallConfig Cfg => config ? config : FallConfig.Active;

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
            if (!Services.TryGet<IFallMotorFactory>(out var motors) || !Services.TryGet<IGomieViewFactory>(out var views))
            {
                Debug.LogError("[Gomies.Fall] IFallMotorFactory / IGomieViewFactory absents de Services (module Character) et useFallbacks décoché.");
                return;
            }

            var owners = new[] { Owner.You, Owner.Ai };
            var deps = new FallDriver.Deps
            {
                cfg = cfg, arena = arena, motors = motors, views = views,
                viewParent = transform, marker = marker, slotCount = () => owners.Length,
            };
            You = new FallDriver(Owner.You, 0, true, deps);
            Ai = new FallDriver(Owner.Ai, 1, false, new FallDriver.Deps
            {
                cfg = cfg, arena = arena, motors = motors, views = views,
                viewParent = transform, slotCount = () => owners.Length,
            });
            You.Other = Ai;
            Ai.Other = You;
            _drivers.Add(You);
            _drivers.Add(Ai);
            foreach (var d in _drivers) d.Event += Forward;

            tube.Build(seed, owners, cfg);

            _playerInput = playerInputOverride as IFallInput;
            if (_playerInput == null) Services.TryGet(out _playerInput);
            _aiPilot = new FallAiPilot(Ai, cfg, arena, seed ^ 0x9E3779B9u);
            _aiPilot.SetTube(tube);
            _inputs[You] = _playerInput;
            _inputs[Ai] = _aiPilot;
            Grab = new GrabSystem(cfg, You, Ai);

            foreach (var d in _drivers) d.Stage();
            Running = true;
            _post = StartCoroutine(PostPhysics());
        }

        /// <summary>GO : la trappe s'ouvre et chacun saute de son emplacement.</summary>
        public void Go()
        {
            if (!Running) return;
            tube.OpenGate();
            foreach (var d in _drivers) d.TrySpawn();
        }

        /// <summary>Fin de partie : détruit les Gomies en chute, garde le tube.</summary>
        public void End()
        {
            Running = false;
            if (_post != null) StopCoroutine(_post);
            _post = null;
            Grab?.Reset();
            foreach (var d in _drivers) { d.Event -= Forward; d.Reset(); }
            _drivers.Clear();
            _inputs.Clear();
            You = Ai = null;
            if (marker) marker.Hide();
        }

        void Forward(FallEvent e) => Event?.Invoke(e);

        void FixedUpdate()
        {
            if (!Running) return;
            float dt = Time.fixedDeltaTime;
            _aiPilot?.Update(dt);
            foreach (var d in _drivers) d.PreStep(dt, _inputs.TryGetValue(d, out var i) ? i : null);
            if (_playerInput != null && _playerInput.ConsumeGrab()) Grab.Press(Owner.You);
            Grab?.PreStep(dt);
        }

        IEnumerator PostPhysics()
        {
            while (true)
            {
                yield return WaitFixed;
                if (!Running) continue;
                float dt = Time.fixedDeltaTime;
                foreach (var d in _drivers) d.PostStep(dt);
            }
        }

        void OnDisable() => End();
    }
}
