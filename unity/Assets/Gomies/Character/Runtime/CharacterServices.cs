// ============================================================
// GOMIES — Enregistre les services du module Character au lancement
// (après Services.Clear de GameBootstrap, avant le chargement de scène) :
//   IGomieViewFactory → GomieView (GLB)
//   IFallMotorFactory → GomieCharacter (Rigidbody + moteur)
//   IGrabService      → GrabSystem, mis à jour après les pilotes
// ============================================================
using Gomies.Core;
using UnityEngine;

namespace Gomies.Character
{
    public static class CharacterServices
    {
        public static GrabSystem Grab { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Register()
        {
            var t = GomieTuning.Default;
            Services.Register<IGomieViewFactory>(new GomieViewFactory());
            Services.Register<IFallMotorFactory>(new FallMotorFactory());
            Grab = new GrabSystem(t.grab, t.fall);
            Services.Register<IGrabService>(Grab);
            var go = new GameObject("[Gomies.Character]");
            go.hideFlags = HideFlags.HideInHierarchy;
            Object.DontDestroyOnLoad(go);
            go.AddComponent<GrabRunner>();
        }
    }

    public sealed class FallMotorFactory : IFallMotorFactory
    {
        public IFallMotor Create(Owner owner, Vector3 pos, float radius, float mass, float angularDamping) =>
            GomieCharacter.Spawn(owner, pos, radius, mass, angularDamping);
    }

    /// <summary>Met la prise à jour après les FixedUpdate des pilotes (ordre 100).</summary>
    [DefaultExecutionOrder(100)]
    sealed class GrabRunner : MonoBehaviour
    {
        void FixedUpdate() => CharacterServices.Grab?.Tick(Time.fixedDeltaTime);
    }
}
