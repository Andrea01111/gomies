// ============================================================
// GOMIES — Arène · chute de test (remplace le module Fall en solo).
// Un P'tit Gom lâché au-dessus de la cuvette : au premier contact avec
// le sol d'arène (couche ArenaFloor) ou un Gomie d'arène, il est remis
// à l'arène via LandDrop — exactement le chemin que prendra le module
// Fall. Contact PAR LE DESSUS avec un de ses Gomies = fusion « pile ».
// ============================================================
using Gomies.Arena.Core;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Arena
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ArenaDropProbe : MonoBehaviour
    {
        public ArenaSimBehaviour Arena;
        public Owner Owner;
        public System.Action<DropResult> OnLanded;
        bool _done;

        public static ArenaDropProbe Launch(ArenaSimBehaviour arena, Owner owner, Vector3 worldXZ, float height = 7f)
        {
            var cfg = arena.Config;
            float r = cfg.BodyRadius(ArenaConfig.DropTier);
            float floor = cfg.FloorHeight(new Vector2(worldXZ.x - arena.transform.position.x, worldXZ.z - arena.transform.position.z).magnitude);
            var go = new GameObject($"Drop_{owner}");
            go.transform.position = new Vector3(worldXZ.x, arena.transform.position.y + floor + height, worldXZ.z);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = cfg.BodyMass(0);
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = Vector3.down * 12f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = r * 0.7f;
            cap.height = r * 2f;
            var view = go.AddComponent<ArenaGomieView>();
            view.Setup(owner, 0, Random.Range(0, Palette.Candy.Length), false, cfg.Tiers[0].Radius, r);
            var probe = go.AddComponent<ArenaDropProbe>();
            probe.Arena = arena;
            probe.Owner = owner;
            return probe;
        }

        void OnCollisionEnter(Collision c)
        {
            if (_done || Arena == null) return;
            ArenaGomie hit = null;
            bool floor = c.collider.gameObject.layer == Layers.ArenaFloor;
            if (!floor && !Arena.TryGetArenaGomie(c.collider, out hit)) return;
            // « pile » = contact par le dessus (normale vers le haut) ; un choc latéral
            // avec un de ses Gomies ne compte pas, l'arène regarde alors sous lui
            if (hit != null && hit.Owner == Owner && !hit.IsParasite && c.GetContact(0).normal.y < 0.35f) hit = null;
            _done = true;
            var rb = GetComponent<Rigidbody>();
            rb.constraints = RigidbodyConstraints.None;
            var res = Arena.LandDrop(Owner, rb, hit);
            OnLanded?.Invoke(res);
            Destroy(this);
        }
    }
}
