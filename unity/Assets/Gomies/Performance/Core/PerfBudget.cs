using System;
using System.Text;
using Gomies.Core;

namespace Gomies.Performance
{
    /// <summary>Mesures d'une fenêtre (PerfMonitor les remplit avec ProfilerRecorder).</summary>
    public struct PerfSample
    {
        public float frameMsAvg;
        public float frameMsP95;
        /// <summary>Négatif = inconnu (compteurs de rendu absents des builds de production).</summary>
        public long drawCalls;
        public long setPassCalls;
        public long triangles;
        public long gcAllocBytesPerFrame;
        public long usedMemoryMB;
    }

    [Flags]
    public enum BudgetFlags
    {
        None = 0,
        FrameTime = 1,
        FrameSpikes = 2,
        DrawCalls = 4,
        SetPass = 8,
        Triangles = 16,
        GcAlloc = 32,
        Memory = 64,
    }

    /// <summary>Budget de performance d'un palier (voir Performance/README.md).</summary>
    public sealed class PerfBudget
    {
        public QualityTier tier;
        public float frameMs;          // moyenne
        public float frameMsP95;       // 95e centile
        public int drawCalls;
        public int setPassCalls;
        public int triangles;
        public int gcAllocBytesPerFrame;
        public int memoryMB;
    }

    public static class PerfBudgets
    {
        public static PerfBudget For(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low:
                    return new PerfBudget
                    {
                        tier = tier, frameMs = 33.4f, frameMsP95 = 40f,
                        drawCalls = 90, setPassCalls = 40, triangles = 100_000,
                        gcAllocBytesPerFrame = 1024, memoryMB = 450,
                    };
                case QualityTier.Medium:
                    return new PerfBudget
                    {
                        tier = tier, frameMs = 16.8f, frameMsP95 = 22f,
                        drawCalls = 120, setPassCalls = 50, triangles = 180_000,
                        gcAllocBytesPerFrame = 1024, memoryMB = 700,
                    };
                default:
                    return new PerfBudget
                    {
                        tier = QualityTier.High, frameMs = 16.8f, frameMsP95 = 20f,
                        drawCalls = 150, setPassCalls = 60, triangles = 250_000,
                        gcAllocBytesPerFrame = 1024, memoryMB = 1000,
                    };
            }
        }

        /// <summary>
        /// Budget adapté au FPS visé (30 en économie de batterie : la durée d'image double,
        /// le reste ne change pas).
        /// </summary>
        public static PerfBudget For(QualityTier tier, int targetFps)
        {
            var b = For(tier);
            if (targetFps > 0)
            {
                float ms = 1000f / targetFps;
                float k = ms / (b.frameMs - 0.1f);
                b.frameMs = ms + 0.1f;
                b.frameMsP95 *= k;
            }
            return b;
        }

        /// <summary>Dépassements (les mesures négatives sont ignorées).</summary>
        public static BudgetFlags Check(in PerfSample s, PerfBudget b)
        {
            var f = BudgetFlags.None;
            if (s.frameMsAvg > b.frameMs) f |= BudgetFlags.FrameTime;
            if (s.frameMsP95 > b.frameMsP95) f |= BudgetFlags.FrameSpikes;
            if (s.drawCalls >= 0 && s.drawCalls > b.drawCalls) f |= BudgetFlags.DrawCalls;
            if (s.setPassCalls >= 0 && s.setPassCalls > b.setPassCalls) f |= BudgetFlags.SetPass;
            if (s.triangles >= 0 && s.triangles > b.triangles) f |= BudgetFlags.Triangles;
            if (s.gcAllocBytesPerFrame >= 0 && s.gcAllocBytesPerFrame > b.gcAllocBytesPerFrame) f |= BudgetFlags.GcAlloc;
            if (s.usedMemoryMB >= 0 && s.usedMemoryMB > b.memoryMB) f |= BudgetFlags.Memory;
            return f;
        }

        /// <summary>Texte lisible des dépassements (journal de développement ; alloue).</summary>
        public static string Describe(BudgetFlags f, in PerfSample s, PerfBudget b)
        {
            if (f == BudgetFlags.None) return "OK";
            var sb = new StringBuilder();
            void Add(string what) { if (sb.Length > 0) sb.Append(" · "); sb.Append(what); }
            if ((f & BudgetFlags.FrameTime) != 0) Add($"image {s.frameMsAvg:0.0} ms > {b.frameMs:0.0}");
            if ((f & BudgetFlags.FrameSpikes) != 0) Add($"p95 {s.frameMsP95:0.0} ms > {b.frameMsP95:0.0}");
            if ((f & BudgetFlags.DrawCalls) != 0) Add($"draw calls {s.drawCalls} > {b.drawCalls}");
            if ((f & BudgetFlags.SetPass) != 0) Add($"SetPass {s.setPassCalls} > {b.setPassCalls}");
            if ((f & BudgetFlags.Triangles) != 0) Add($"triangles {s.triangles} > {b.triangles}");
            if ((f & BudgetFlags.GcAlloc) != 0) Add($"GC {s.gcAllocBytesPerFrame} o/image > {b.gcAllocBytesPerFrame}");
            if ((f & BudgetFlags.Memory) != 0) Add($"mémoire {s.usedMemoryMB} Mo > {b.memoryMB}");
            return sb.ToString();
        }
    }
}
