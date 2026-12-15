// Tests EditMode du cœur de l'arène v0.4 (règles A + D + C et fusions Suika).
// Window > General > Test Runner > EditMode > Gomies.Arena.Tests.EditMode.
using System.Linq;
using Gomies.Arena.Core;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Arena.Tests
{
    public class ArenaRulesTests
    {
        // ---------- D) chute PILE ----------
        [Test]
        public void ChutePileSurSonJumeau_DonneUnGomit_EtEnvoieUnParasite()
        {
            var h = new ArenaHarness();
            var target = h.Put(Owner.You, 0, 2f, 1f);
            var res = h.Drop(Owner.You, 2.2f, 1.1f);

            Assert.AreEqual(DropOutcome.Hit, res.Kind);
            Assert.AreEqual(1, res.Tier);
            Assert.AreEqual(1, res.Streak);
            Assert.IsTrue(target.Dead);
            var born = h.Rules.Gomies.Single(g => !g.Dead && g.Owner == Owner.You && !g.Parasite);
            Assert.AreEqual(1, born.Tier);
            Assert.AreEqual(2f, born.Position.x, 1e-3f, "le nouveau palier naît sur la cible");
            Assert.AreEqual(1, h.Rules.Counts(Owner.Ai).Parasites, "C) une réussite envoie du bruit");
        }

        [Test]
        public void ChutePile_NImporteQuelPalier_MonteDUnPalier()
        {
            var h = new ArenaHarness();
            h.Put(Owner.You, 3, 0f, 0f);
            var res = h.Drop(Owner.You, 0.3f, 0f);
            Assert.AreEqual(DropOutcome.Hit, res.Kind);
            Assert.AreEqual(4, res.Tier);
        }

        [Test]
        public void ChutePile_JumeauSeulement_BloqueSurUnGrosPalier()
        {
            var cfg = new ArenaConfig();
            cfg.Landing.AnyTier = false;
            var h = new ArenaHarness(cfg);
            h.Put(Owner.You, 3, 0f, 0f);
            Assert.AreEqual(DropOutcome.Blocked, h.Drop(Owner.You, 0f, 0f).Kind);
        }

        [Test]
        public void ChuteSurUnGomieAdverse_LeRepousse_SansFusion()
        {
            var h = new ArenaHarness();
            var enemy = h.Put(Owner.Ai, 2, 1f, 0f);
            var res = h.Drop(Owner.You, 0.5f, 0f);
            Assert.AreEqual(DropOutcome.Enemy, res.Kind);
            Assert.IsFalse(enemy.Dead);
            Assert.Greater(enemy.Handle.Velocity.x, 1f, "repoussé loin du point d'impact");
            Assert.IsEmpty(h.Feedback.Merges);
        }

        [Test]
        public void ChuteRatee_LaisseUneFlaqueQuiEngluSesPropresGomies()
        {
            var h = new ArenaHarness();
            var res = h.Drop(Owner.You, 4f, 4f);
            Assert.AreEqual(DropOutcome.Miss, res.Kind);
            Assert.AreEqual(1, h.Rules.Pressure.Jellies.Count);
            Assert.AreEqual(Owner.You, h.Rules.Pressure.Jellies[0].Owner);
            Assert.AreEqual(0, h.Rules.Streak(Owner.You));
        }

        [Test]
        public void ChutePileSurSonParasite_LeFaitEclater()
        {
            var h = new ArenaHarness();
            var para = h.Rules.SpawnParasite(Owner.You, new Vec3(3f, 0.3f, 0f));
            var res = h.Drop(Owner.You, 3f, 0f);
            Assert.AreEqual(DropOutcome.Pop, res.Kind);
            Assert.IsTrue(para.Dead);
        }

        [Test]
        public void SerieDeDeuxChutesPile_EnvoieUneGelee()
        {
            var h = new ArenaHarness();
            h.Put(Owner.Ai, 2, -5f, 0f);              // ancre de la gelée chez l'adversaire
            h.Put(Owner.You, 0, 4f, 0f);
            h.Put(Owner.You, 0, 0f, 4f);
            h.Drop(Owner.You, 4f, 0f);
            var res = h.Drop(Owner.You, 0f, 4f);
            Assert.AreEqual(2, res.Streak);
            Assert.IsTrue(h.Feedback.Noises.Any(n => n.victim == Owner.Ai && n.kind == NoiseKind.Jelly));
        }

        [Test]
        public void GomieEnglue_NePeutPasEtreNourri()
        {
            var h = new ArenaHarness();
            var g = h.Put(Owner.You, 1, 0f, 0f);
            h.Rules.Pressure.JellyAt(Owner.You, 0f, 0f, 2f, 5f);
            h.Step(0.05f);
            Assert.IsTrue(g.Jelly);
            Assert.IsFalse(h.Rules.CanFeed(g));
            Assert.AreEqual(DropOutcome.Blocked, h.Drop(Owner.You, g.Position.x, g.Position.z).Kind);
        }

        [Test]
        public void TargetAt_TrouveLeGomieSousLaChute_EtIgnoreLAdversaire()
        {
            var h = new ArenaHarness();
            var mine = h.Put(Owner.You, 1, 5f, 0f);
            h.Put(Owner.Ai, 1, -5f, 0f);
            Assert.AreSame(mine, h.Rules.TargetAt(Owner.You, 5.5f, 0f));
            Assert.IsNull(h.Rules.TargetAt(Owner.You, -5f, 0f));
            Assert.IsNull(h.Rules.TargetAt(Owner.You, 9f, 0f));
        }

        // ---------- fusions (Suika) ----------
        [Test]
        public void RequestMerge_DeuxJumeauxDuMemeCamp_PalierSuivant()
        {
            var h = new ArenaHarness();
            var a = h.Put(Owner.You, 1, 0f, 0f, candy: 3);
            var b = h.Put(Owner.You, 1, 1f, 0f);
            Assert.IsTrue(h.Rules.RequestMerge(a, b));
            Assert.AreEqual((Owner.You, 2), h.Feedback.Merges.Single());
            var born = h.Rules.Gomies.Single(g => !g.Dead);
            Assert.AreEqual(2, born.Tier);
            Assert.AreEqual(3, born.CandyIndex, "la couleur bonbon est conservée");
            Assert.IsTrue(((FakeHandle)a.Handle).Collapsed && ((FakeHandle)b.Handle).Collapsed);
        }

        [Test]
        public void RequestMerge_Refuse_CampsDifferents_PaliersDifferents_Immunite_Final()
        {
            var h = new ArenaHarness();
            Assert.IsFalse(h.Rules.RequestMerge(h.Put(Owner.You, 1, 0f, 0f), h.Put(Owner.Ai, 1, 1f, 0f)), "A) même camp seulement");
            Assert.IsFalse(h.Rules.RequestMerge(h.Put(Owner.You, 1, 3f, 0f), h.Put(Owner.You, 2, 4f, 0f)));
            var fresh = h.Rules.Spawn(Owner.You, 1, new Vec3(6f, 0f, 0f));
            Assert.IsFalse(h.Rules.RequestMerge(fresh, h.Put(Owner.You, 1, 7f, 0f)), "immunité de naissance");
            int f = h.Config.FinalTier;
            Assert.IsFalse(h.Rules.RequestMerge(h.Put(Owner.You, f, -3f, 0f), h.Put(Owner.You, f, -6f, 0f)), "deux GOMYSSAH ne fusionnent pas");
        }

        [Test]
        public void DragEnd_RelacheSurUnJumeau_Fusionne()
        {
            var h = new ArenaHarness();
            var a = h.Put(Owner.You, 0, -3f, 0f);
            var b = h.Put(Owner.You, 0, 3f, 0f);
            h.Rules.DragStart(a);
            h.Rules.DragMove(3f, 0f);
            h.Step(0.3f);
            Assert.IsTrue(h.Rules.DragEnd(b));
            Assert.AreEqual(1, h.Feedback.Merges.Single().tier);
        }

        [Test]
        public void GrosseFusion_EnvoieUnParasiteALAdversaire()
        {
            var h = new ArenaHarness();
            h.Rules.RequestMerge(h.Put(Owner.Ai, 2, 0f, 0f), h.Put(Owner.Ai, 2, 1f, 0f));
            Assert.AreEqual(1, h.Rules.Counts(Owner.You).Parasites);
        }

        [Test]
        public void PremierGomyssah_GagneLaPartie()
        {
            var h = new ArenaHarness();
            int f = h.Config.FinalTier;
            h.Rules.RequestMerge(h.Put(Owner.Ai, f - 1, 0f, 0f), h.Put(Owner.Ai, f - 1, 2f, 0f));
            Assert.IsTrue(h.Rules.HasWinner);
            Assert.AreEqual(Owner.Ai, h.Rules.Winner);
            Assert.AreEqual(Owner.Ai, h.Feedback.Winner);
        }

        [Test]
        public void PaireCollee_FusionneSeuleApresLeFilet()
        {
            var cfg = new ArenaConfig();
            cfg.Carousel.Speed = 0f;
            var h = new ArenaHarness(cfg);
            float r = cfg.BodyRadius(1);
            h.Put(Owner.You, 1, 0f, 0f);
            h.Put(Owner.You, 1, r * 1.6f, 0f);
            h.Step(cfg.Merge.AutoAfter * 0.5f);
            Assert.IsEmpty(h.Feedback.Merges, "le contact seul ne fusionne pas tout de suite");
            h.Step(cfg.Merge.AutoAfter * 0.6f + 0.2f);
            Assert.AreEqual(2, h.Feedback.Merges.Single().tier);
        }

        [Test]
        public void ContactMerge_Active_FusionneAuContact()
        {
            var cfg = new ArenaConfig();
            cfg.Merge.ContactMerge = true;
            var h = new ArenaHarness(cfg);
            h.Put(Owner.You, 0, 0f, 0f);
            h.Put(Owner.You, 0, cfg.BodyRadius(0) * 1.5f, 0f);
            h.Step(0.05f);
            Assert.AreEqual(1, h.Feedback.Merges.Count);
        }

        [Test]
        public void FusionDeLaVictime_FaitEclaterSesParasitesProches()
        {
            var h = new ArenaHarness();
            var para = h.Rules.SpawnParasite(Owner.You, new Vec3(1.5f, 0.3f, 0f));
            h.Rules.RequestMerge(h.Put(Owner.You, 0, 0f, 0f), h.Put(Owner.You, 0, 1f, 0f));
            Assert.IsTrue(para.Dead);
        }

        // ---------- C) pression ----------
        [Test]
        public void TropDeParasites_LeBruitDevientDeLaGelee()
        {
            var h = new ArenaHarness();
            h.Put(Owner.Ai, 2, 0f, 0f);
            for (int i = 0; i < h.Config.Pressure.ParasiteMax; i++) h.Rules.Pressure.Send(Owner.Ai, NoiseKind.Parasite, Owner.You);
            Assert.AreEqual(h.Config.Pressure.ParasiteMax, h.Rules.Counts(Owner.Ai).Parasites);
            h.Rules.Pressure.Send(Owner.Ai, NoiseKind.Parasite, Owner.You);
            Assert.AreEqual(h.Config.Pressure.ParasiteMax, h.Rules.Counts(Owner.Ai).Parasites);
            Assert.AreEqual(1, h.Rules.Pressure.Jellies.Count);
            Assert.AreEqual(5, h.Rules.Pressure.Sent(Owner.You));
        }

        [Test]
        public void Parasite_FondSeulApresSaDureeDeVie()
        {
            var cfg = new ArenaConfig();
            cfg.Pressure.ParasiteLife = 1f;
            var h = new ArenaHarness(cfg);
            var p = h.Rules.SpawnParasite(Owner.You, new Vec3(0f, 0.3f, 0f));
            h.Step(1.1f);
            Assert.IsTrue(p.Dead);
            Assert.AreEqual(0, h.Rules.Counts(Owner.You).Total);
        }

        [Test]
        public void LesParasitesComptentDansLeCap()
        {
            var h = new ArenaHarness();
            for (int i = 0; i < h.Config.Bowl.CapPerPlayer; i++) h.Rules.SpawnParasite(Owner.You, new Vec3(i * 0.5f - 3f, 0.3f, 0f));
            Assert.IsTrue(h.Rules.AtCap(Owner.You));
            Assert.AreEqual(0, h.Rules.Counts(Owner.You).Tiers.Sum());
        }

        // ---------- D) manège ----------
        [Test]
        public void Manege_FaitTournerLaCuvette_PuisChangeDeSens()
        {
            var cfg = new ArenaConfig();
            cfg.Wander.Jitter = 0f;
            var h = new ArenaHarness(cfg);
            var g = h.Put(Owner.You, 0, 5f, 0f);
            h.Step(1f);
            Assert.Greater(Spin(g), 0.3f, "sens direct au début");
            h.Step(cfg.Carousel.ReverseEvery);
            Assert.Less(Spin(g), -0.3f, "le manège tourne dans l'autre sens");
        }

        // vitesse de rotation autour du centre (> 0 = sens direct vu du dessus, x→z)
        static float Spin(GomieState g)
        {
            var p = g.Position; var v = g.Handle.Velocity;
            return (p.x * v.z - p.z * v.x) / System.Math.Max(0.01f, p.HorizontalLength);
        }

        [Test]
        public void LesGomiesRestentDansLaCuvette()
        {
            var h = new ArenaHarness();
            var g = h.Put(Owner.You, 2, 0f, 0f);
            g.Handle.Velocity = new Vec3(40f, 0f, 0f);
            h.Step(2f);
            Assert.LessOrEqual(g.Position.HorizontalLength, h.Rules.Radius - g.R + 0.01f);
        }

        // ---------- tours ----------
        [Test]
        public void Tours_TirentSurLesEvolues_EtJamaisSurLesPetits()
        {
            var cfg = new ArenaConfig();
            cfg.Carousel.Speed = 0f;
            cfg.Wander.GroupPull = 0f;
            var h = new ArenaHarness(cfg);
            h.Put(Owner.You, 2, -2f, 0f);
            var small = h.Put(Owner.Ai, 1, 2f, 0f);
            h.Step(2.5f);
            Assert.IsEmpty(h.Feedback.Fired, "les paliers 0/1 ne sont jamais ciblés");
            var big = h.Put(Owner.Ai, 2, 3f, 2f);
            h.Step(6f);
            Assert.IsNotEmpty(h.Feedback.Fired);
            Assert.Less(big.Hp, big.MaxHp);
            Assert.AreEqual(small.MaxHp, small.Hp);
        }

        [Test]
        public void Reset_VideTout()
        {
            var h = new ArenaHarness();
            h.Put(Owner.You, 1, 0f, 0f);
            h.Drop(Owner.Ai, 6f, 6f);
            h.Rules.Reset();
            Assert.IsEmpty(h.Rules.Gomies);
            Assert.IsEmpty(h.Rules.Pressure.Jellies);
            Assert.IsFalse(h.Rules.HasWinner);
            Assert.IsTrue(h.Spawner.All.All(x => x.Disposed || x.Collapsed));
        }
    
        // ---------- IA d'arène ----------
        [Test]
        public void IA_RapprocheSaPaire_QuiFinitFusionnee()
        {
            var cfg = new ArenaConfig();
            cfg.Carousel.Speed = 0f;
            var h = new ArenaHarness(cfg);
            h.Put(Owner.Ai, 1, -4f, 0f);
            h.Put(Owner.Ai, 1, 4f, 0f);
            var ai = new ArenaAi(h.Rules);
            for (int i = 0; i < 60 * 20; i++) { ai.Tick(1f / 60f); h.Step(1f / 60f); }
            Assert.AreEqual((Owner.Ai, 2), h.Feedback.Merges.Single());
        }

        [Test]
        public void IA_LanceAimantAvecDeuxPaires_EtOndeSiMenacee()
        {
            var h = new ArenaHarness();
            h.Put(Owner.Ai, 0, -6f, 0f); h.Put(Owner.Ai, 0, -6f, 3f);
            h.Put(Owner.Ai, 1, 6f, 0f); h.Put(Owner.Ai, 1, 6f, 3f);
            var cast = new System.Collections.Generic.List<ArenaSpell>();
            var ai = new ArenaAi(h.Rules) { CastSpell = s => { cast.Add(s); return true; } };
            ai.Tick(1.6f);
            Assert.AreEqual(ArenaSpell.Magnet, cast.Single());

            var h2 = new ArenaHarness();
            h2.Put(Owner.Ai, 2, 0f, 0f);
            h2.Put(Owner.You, 2, 3f, 0f);
            cast.Clear();
            var ai2 = new ArenaAi(h2.Rules) { CastSpell = s => { cast.Add(s); return true; } };
            ai2.Tick(1.6f);
            Assert.AreEqual(ArenaSpell.Wave, cast.Single());
        }

        [Test]
        public void ConfigClone_EstIndependante()
        {
            var a = new ArenaConfig();
            var b = a.Clone();
            b.Landing.AnyTier = false;
            b.Tiers[2].Hp = 1f;
            Assert.IsTrue(a.Landing.AnyTier);
            Assert.AreEqual(110f, a.Tiers[2].Hp);
            Assert.AreEqual(4, a.DefaultPads().Length);
        }
}
}
