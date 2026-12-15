// Tests EditMode de la phase de chute : Window > General > Test Runner > EditMode > Run All.
using System.Linq;
using Gomies.Core;
using NUnit.Framework;
using UnityEngine;

namespace Gomies.Fall.Tests
{
    public class FallTests
    {
        [Test]
        public void SeededRng_MatchesPrototypeMulberry32()
        {
            // valeurs de new Rng(1234).next() dans prototype/js/utils.js (node)
            var expected = new[] { 0.07329497812315822, 0.7034119898453355, 0.9028560190927237, 0.9705493662040681, 0.04096397617831826 };
            var rng = new SeededRng(1234);
            foreach (var e in expected) Assert.AreEqual(e, rng.Next(), 1e-6);
        }

        [Test]
        public void DeckLayout_PlayerSlotFacesCamera()
        {
            var cfg = ScriptableObject.CreateInstance<FallConfig>();
            var s0 = DeckLayout.Slot(0, 2, cfg);
            var s1 = DeckLayout.Slot(1, 2, cfg);
            Assert.AreEqual(0f, s0.x, 1e-4f);
            Assert.AreEqual(cfg.tube.deckSlotR, s0.z, 1e-4f, "joueur 0 côté caméra (+Z)");
            Assert.AreEqual(-cfg.tube.deckSlotR, s1.z, 1e-4f, "adversaire en face");
            Object.DestroyImmediate(cfg);
        }

        [Test]
        public void Tube_SameSeedSameReef_AndCollidersInsideGlass()
        {
            var cfg = ScriptableObject.CreateInstance<FallConfig>();
            var owners = new[] { Owner.You, Owner.Ai };
            var a = new GameObject("TubeA").AddComponent<FallTube>();
            var b = new GameObject("TubeB").AddComponent<FallTube>();
            try
            {
                a.Build(42, owners, cfg);
                b.Build(42, owners, cfg);
                Assert.Greater(a.Rows.Count, 8, "au moins 9 rangées");
                CollectionAssert.AreEqual(a.Rows.Select(r => (r.kind, r.y)).ToList(), b.Rows.Select(r => (r.kind, r.y)).ToList());
                Assert.IsTrue(a.Rows.Any(r => r.kind == ObstacleRow.RowKind.Walk), "au moins un corail-table");
                Assert.AreEqual(ObstacleRow.RowKind.Arc, a.Rows[0].kind, "la première rangée est un corail mural");

                foreach (var col in a.GetComponentsInChildren<Collider>())
                {
                    var p = col.bounds.center;
                    float d = new Vector2(p.x, p.z).magnitude;
                    Assert.LessOrEqual(d, cfg.tube.radius + 0.5f, $"{col.name} hors du verre ({d:0.00})");
                    Assert.IsNotNull(col.GetComponentInParent<FallObstacle>(), $"{col.name} sans FallObstacle");
                }
                foreach (var r in a.Rows)
                {
                    Assert.LessOrEqual(r.y, cfg.tube.top, "rangée au-dessus du tube");
                    Assert.GreaterOrEqual(r.y, cfg.tube.obstacleMinY - 4f, "rangée sous la sortie");
                }
            }
            finally
            {
                Object.DestroyImmediate(a.gameObject);
                Object.DestroyImmediate(b.gameObject);
                Object.DestroyImmediate(cfg);
            }
        }
    }
}
