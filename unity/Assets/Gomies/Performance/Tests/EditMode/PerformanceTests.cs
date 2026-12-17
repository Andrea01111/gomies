using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Performance.Tests
{
    public class DeviceClassifierTests
    {
        static DeviceSpecs Android(string gpu, int ramMB = 8000, int cores = 8, int sm = 50, int shortSide = 1080) => new DeviceSpecs
        {
            platform = DevicePlatform.Android, gpuName = gpu, deviceModel = "test",
            systemMemoryMB = ramMB, processorCount = cores, shaderLevel = sm, screenShortSide = shortSide,
        };

        static DeviceSpecs Ios(string model, int ramMB = 6000) => new DeviceSpecs
        {
            platform = DevicePlatform.IOS, deviceModel = model, gpuName = "Apple GPU",
            systemMemoryMB = ramMB, processorCount = 6, shaderLevel = 50, screenShortSide = 1170,
        };

        [Test] public void EditorEtOrdinateurSontHigh()
        {
            Assert.AreEqual(QualityTier.High, DeviceClassifier.Classify(new DeviceSpecs { platform = DevicePlatform.Editor }));
            Assert.AreEqual(QualityTier.High, DeviceClassifier.Classify(new DeviceSpecs { platform = DevicePlatform.Desktop, systemMemoryMB = 2000 }));
        }

        [TestCase("Adreno (TM) 740", QualityTier.High)]
        [TestCase("Adreno (TM) 650", QualityTier.High)]
        [TestCase("Adreno (TM) 619", QualityTier.Medium)]
        [TestCase("Adreno (TM) 540", QualityTier.Medium)]
        [TestCase("Adreno (TM) 506", QualityTier.Low)]
        [TestCase("Mali-G78 MP20", QualityTier.High)]
        [TestCase("Mali-G715-Immortalis MC11", QualityTier.High)]
        [TestCase("Mali-G710 MC10", QualityTier.High)]
        [TestCase("Mali-G72 MP3", QualityTier.Medium)]
        [TestCase("Mali-G57 MC2", QualityTier.Medium)]
        [TestCase("Mali-G52 MC2", QualityTier.Medium)]
        [TestCase("Mali-G51", QualityTier.Low)]
        [TestCase("Mali-T830", QualityTier.Low)]
        [TestCase("Samsung Xclipse 920", QualityTier.High)]
        [TestCase("PowerVR Rogue GE8320", QualityTier.Low)]
        [TestCase("PowerVR B-Series BXM-8-256", QualityTier.Medium)]
        [TestCase("GPU inconnu", QualityTier.Medium)]
        [TestCase("", QualityTier.Medium)]
        public void GpuAndroid(string gpu, QualityTier expected)
        {
            Assert.AreEqual(expected, DeviceClassifier.Classify(Android(gpu)));
        }

        [Test] public void LaRamPlafonneLePalier()
        {
            Assert.AreEqual(QualityTier.Medium, DeviceClassifier.Classify(Android("Adreno (TM) 650", ramMB: 4000)));
            Assert.AreEqual(QualityTier.Low, DeviceClassifier.Classify(Android("Adreno (TM) 650", ramMB: 2800)));
        }

        [Test] public void PeuDeCoeursOuGles30PlafonnentAussi()
        {
            Assert.AreEqual(QualityTier.Medium, DeviceClassifier.Classify(Android("Adreno (TM) 650", cores: 4)));
            Assert.AreEqual(QualityTier.Low, DeviceClassifier.Classify(Android("Adreno (TM) 650", sm: 30)));
        }

        [TestCase("iPhone15,2", QualityTier.High)]   // iPhone 14 Pro
        [TestCase("iPhone13,1", QualityTier.High)]   // iPhone 12 mini (A14)
        [TestCase("iPhone12,1", QualityTier.Medium)] // iPhone 11 (A13)
        [TestCase("iPhone11,8", QualityTier.Medium)] // iPhone XR (A12)
        [TestCase("iPhone10,4", QualityTier.Low)]    // iPhone 8 (A11)
        [TestCase("iPad13,4", QualityTier.High)]     // iPad Pro M1
        [TestCase("iPad11,6", QualityTier.Medium)]   // iPad 8e gén. (A12)
        [TestCase("iPad7,5", QualityTier.Low)]
        [TestCase("iPhone99,1", QualityTier.High)]
        [TestCase("Vision1,1", QualityTier.Medium)]
        public void ModelesIos(string model, QualityTier expected)
        {
            Assert.AreEqual(expected, DeviceClassifier.Classify(Ios(model)));
        }

        [Test] public void IosAvecPeuDeRamResteMedium()
        {
            Assert.AreEqual(QualityTier.Medium, DeviceClassifier.Classify(Ios("iPhone13,1", ramMB: 4000)));
        }
    }

    public class QualityProfileTests
    {
        [Test] public void LesPaliersVontDuPlusLegerAuPlusBeau()
        {
            var lo = QualityProfiles.For(QualityTier.Low);
            var me = QualityProfiles.For(QualityTier.Medium);
            var hi = QualityProfiles.For(QualityTier.High);
            Assert.Less(lo.maxShortSidePx, me.maxShortSidePx);
            Assert.Less(me.maxShortSidePx, hi.maxShortSidePx);
            Assert.LessOrEqual(lo.msaa, me.msaa);
            Assert.LessOrEqual(me.msaa, hi.msaa);
            Assert.LessOrEqual(lo.particleScale, me.particleScale);
            Assert.AreEqual(1f, hi.particleScale);
            Assert.IsFalse(lo.bloom);
            Assert.IsTrue(hi.softShadows);
            Assert.AreEqual(QualityTier.Low, lo.tier);
        }

        [Test] public void EchelleDeDepartPlafonneLePetitCote()
        {
            var hi = QualityProfiles.For(QualityTier.High);
            Assert.AreEqual(0.75f, QualityProfiles.StartRenderScale(hi, 1440), 1e-4f); // 1440p → 1080
            Assert.AreEqual(1f, QualityProfiles.StartRenderScale(hi, 1080), 1e-4f);
            Assert.AreEqual(1f, QualityProfiles.StartRenderScale(hi, 720), 1e-4f);    // jamais au-dessus de 1
            Assert.AreEqual(1f, QualityProfiles.StartRenderScale(hi, 0), 1e-4f);
            var lo = QualityProfiles.For(QualityTier.Low);
            Assert.AreEqual(lo.minRenderScale, QualityProfiles.StartRenderScale(lo, 4000), 1e-4f);
        }

        [Test] public void ChaqueAppelRenvoieUneCopie()
        {
            var a = QualityProfiles.For(QualityTier.High);
            a.msaa = 1;
            Assert.AreEqual(4, QualityProfiles.For(QualityTier.High).msaa);
        }
    }

    public class FrameGovernorTests
    {
        const float Dt60 = 1f / 60f;

        static int Run(FrameGovernor g, float seconds, float frameMs, float workMs)
        {
            int changes = 0;
            for (float t = 0f; t < seconds; t += Dt60)
                if (g.Step(Dt60, frameMs, workMs)) changes++;
            return changes;
        }

        [Test] public void BaisseQuandLesImagesSontEnRetard()
        {
            var g = new FrameGovernor(1f, 0.6f, 1f, 60);
            Run(g, 5f, 22f, -1f); // ~45 FPS
            Assert.Less(g.Scale, 1f);
            Assert.GreaterOrEqual(g.Scale, 0.6f);
        }

        [Test] public void NeDescendJamaisSousLeMinimumEtProposeUnPalierPlusBas()
        {
            var g = new FrameGovernor(1f, 0.6f, 1f, 60);
            Run(g, 60f, 40f, -1f);
            Assert.AreEqual(0.6f, g.Scale, 1e-4f);
            Assert.IsTrue(g.WantsLowerTier);
            g.AcknowledgeTierDrop();
            Assert.IsFalse(g.WantsLowerTier);
        }

        [Test] public void UnPicIsoleNeChangeRien()
        {
            var g = new FrameGovernor(1f, 0.6f, 1f, 60);
            int changes = 0;
            for (int i = 0; i < 600; i++)
                if (g.Step(Dt60, i == 300 ? 250f : 16.6f, -1f)) changes++;
            Assert.AreEqual(0, changes);
            Assert.AreEqual(1f, g.Scale, 1e-4f);
        }

        [Test] public void RemonteAvecLaMesureCpuGpu()
        {
            var g = new FrameGovernor(0.7f, 0.6f, 1f, 60);
            Run(g, 50f, 16.6f, 8f); // beaucoup de marge : +0,05 toutes les ~7 s
            Assert.AreEqual(1f, g.Scale, 1e-4f);
        }

        [Test] public void SansMesureRemonteParEssaisEtRecule()
        {
            var g = new FrameGovernor(0.7f, 0.6f, 1f, 60);
            Run(g, 12f, 16.6f, -1f);   // calme assez long pour un essai
            Assert.AreEqual(0.75f, g.Scale, 1e-4f);
            Run(g, 4f, 20f, -1f);      // l'essai échoue : on redescend
            Assert.Less(g.Scale, 0.75f);
            float after = g.Scale;
            Run(g, 12f, 16.6f, -1f);   // attente doublée : pas de nouvel essai si tôt
            Assert.AreEqual(after, g.Scale, 1e-4f);
        }

        [Test] public void LaPlageEstRespectee()
        {
            var g = new FrameGovernor(2f, 0.6f, 0.9f, 60);
            Assert.AreEqual(0.9f, g.Scale, 1e-4f);
            g.Reset(0.1f, 0.6f, 0.9f, 30);
            Assert.AreEqual(0.6f, g.Scale, 1e-4f);
            Assert.AreEqual(1000f / 30f, g.TargetMs, 1e-3f);
        }

        [Test] public void A30FpsUneImageDe30msEstNormale()
        {
            var g = new FrameGovernor(1f, 0.5f, 1f, 30);
            Assert.AreEqual(0, Run(g, 20f, 33.3f, -1f));
            Assert.AreEqual(1f, g.Scale, 1e-4f);
        }
    }

    public class FrameStatsTests
    {
        [Test] public void MoyenneCentileEtSaccades()
        {
            var s = new FrameStats(100);
            for (int i = 0; i < 95; i++) s.Add(16f);
            for (int i = 0; i < 5; i++) s.Add(50f);
            Assert.AreEqual(17.7f, s.Average, 1e-3f);
            Assert.AreEqual(16f, s.Percentile(0.95f), 1e-4f);
            Assert.AreEqual(50f, s.Percentile(0.99f), 1e-4f);
            Assert.AreEqual(50f, s.Max, 1e-4f);
            Assert.AreEqual(5, s.CountAbove(33f));
        }

        [Test] public void FenetreGlissante()
        {
            var s = new FrameStats(8);
            for (int i = 0; i < 8; i++) s.Add(100f);
            for (int i = 0; i < 8; i++) s.Add(10f);
            Assert.AreEqual(8, s.Count);
            Assert.AreEqual(10f, s.Average, 1e-4f);
            s.Clear();
            Assert.AreEqual(0, s.Count);
            Assert.AreEqual(0f, s.Average);
        }
    }

    public class PerfBudgetTests
    {
        [Test] public void DansLeBudget()
        {
            var b = PerfBudgets.For(QualityTier.High);
            var s = new PerfSample { frameMsAvg = 16f, frameMsP95 = 18f, drawCalls = 100, setPassCalls = 30, triangles = 100_000, gcAllocBytesPerFrame = 0, usedMemoryMB = 500 };
            Assert.AreEqual(BudgetFlags.None, PerfBudgets.Check(s, b));
            Assert.AreEqual("OK", PerfBudgets.Describe(BudgetFlags.None, s, b));
        }

        [Test] public void DepassementsSignales()
        {
            var b = PerfBudgets.For(QualityTier.Low);
            var s = new PerfSample { frameMsAvg = 40f, frameMsP95 = 60f, drawCalls = 200, setPassCalls = 10, triangles = -1, gcAllocBytesPerFrame = 4096, usedMemoryMB = 600 };
            var f = PerfBudgets.Check(s, b);
            Assert.AreEqual(BudgetFlags.FrameTime | BudgetFlags.FrameSpikes | BudgetFlags.DrawCalls | BudgetFlags.GcAlloc | BudgetFlags.Memory, f);
            StringAssert.Contains("draw calls 200 > 90", PerfBudgets.Describe(f, s, b));
        }

        [Test] public void MesuresInconnuesIgnorees()
        {
            var b = PerfBudgets.For(QualityTier.Medium);
            var s = new PerfSample { frameMsAvg = 10f, frameMsP95 = 12f, drawCalls = -1, setPassCalls = -1, triangles = -1, gcAllocBytesPerFrame = -1, usedMemoryMB = -1 };
            Assert.AreEqual(BudgetFlags.None, PerfBudgets.Check(s, b));
        }

        [Test] public void EconomieDeBatterieDoubleLeBudgetDImage()
        {
            var b = PerfBudgets.For(QualityTier.High, 30);
            Assert.AreEqual(33.43f, b.frameMs, 0.05f);
            Assert.Greater(b.frameMsP95, 35f);
            Assert.AreEqual(PerfBudgets.For(QualityTier.High).drawCalls, b.drawCalls);
        }

        [Test] public void LesBudgetsSeResserrentVersLeBas()
        {
            var lo = PerfBudgets.For(QualityTier.Low);
            var hi = PerfBudgets.For(QualityTier.High);
            Assert.Less(lo.drawCalls, hi.drawCalls);
            Assert.Less(lo.triangles, hi.triangles);
            Assert.Less(lo.memoryMB, hi.memoryMB);
        }
    }
}
