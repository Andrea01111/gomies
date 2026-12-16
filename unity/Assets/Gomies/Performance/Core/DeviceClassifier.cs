using System;
using Gomies.Core;

namespace Gomies.Performance
{
    /// <summary>
    /// Choix du palier de qualité à partir des caractéristiques de l'appareil.
    /// Règles simples et prudentes (mieux vaut 60 FPS en Medium que 40 en High) :
    ///  - Éditeur et ordinateur : High.
    ///  - iOS : génération de puce lue dans le modèle (iPhone13,x = A14 → High ; A12/A13 → Medium).
    ///  - Android : famille de GPU (Adreno, Mali, Immortalis, Xclipse, PowerVR) puis plafond par la RAM.
    /// La régulation à l'exécution (FrameGovernor) rattrape les erreurs de classement.
    /// </summary>
    public static class DeviceClassifier
    {
        public static QualityTier Classify(DeviceSpecs d)
        {
            switch (d.platform)
            {
                case DevicePlatform.Editor:
                case DevicePlatform.Desktop:
                    return QualityTier.High;
                case DevicePlatform.IOS:
                    return Cap(IosTier(d.deviceModel), d);
                default:
                    return Cap(GpuTier(d.gpuName), d);
            }
        }

        /// <summary>Plafond commun : RAM, nombre de cœurs, niveau de shader.</summary>
        static QualityTier Cap(QualityTier t, DeviceSpecs d)
        {
            if (d.shaderLevel > 0 && d.shaderLevel < 35) return QualityTier.Low; // GLES 3.0 seul
            if (d.systemMemoryMB > 0)
            {
                if (d.systemMemoryMB < 3000) return QualityTier.Low;
                if (d.systemMemoryMB < 5000 && t > QualityTier.Medium) t = QualityTier.Medium;
            }
            if (d.processorCount > 0 && d.processorCount < 6 && t > QualityTier.Medium) t = QualityTier.Medium;
            return t;
        }

        // ------------------------------------------------------------------ iOS

        /// <summary>
        /// « iPhoneNN,x » : NN ≥ 13 → A14 et + ; NN 11-12 → A12/A13 ; avant → Low.
        /// « iPadNN,x » : NN ≥ 13 → A14/M1 et + ; NN 8-12 → A12X à A13 ; avant → Low.
        /// Inconnu (nouveau nom) : Medium.
        /// </summary>
        public static QualityTier IosTier(string model)
        {
            if (string.IsNullOrEmpty(model)) return QualityTier.Medium;
            int major;
            if (TryMajor(model, "iPhone", out major))
                return major >= 13 ? QualityTier.High : major >= 11 ? QualityTier.Medium : QualityTier.Low;
            if (TryMajor(model, "iPad", out major))
                return major >= 13 ? QualityTier.High : major >= 8 ? QualityTier.Medium : QualityTier.Low;
            if (TryMajor(model, "iPod", out major)) return QualityTier.Low;
            return QualityTier.Medium;
        }

        static bool TryMajor(string model, string prefix, out int major)
        {
            major = 0;
            if (!model.StartsWith(prefix, StringComparison.Ordinal)) return false;
            return ReadInt(model, prefix.Length, out major);
        }

        // ------------------------------------------------------------------ Android

        /// <summary>Palier d'après le nom du GPU (avant le plafond RAM). Inconnu : Medium.</summary>
        public static QualityTier GpuTier(string gpu)
        {
            if (string.IsNullOrEmpty(gpu)) return QualityTier.Medium;
            string g = gpu.ToLowerInvariant();

            if (g.Contains("immortalis") || g.Contains("xclipse")) return QualityTier.High;

            int i = g.IndexOf("adreno", StringComparison.Ordinal);
            if (i >= 0)
            {
                // « Adreno (TM) 650 » : premier nombre après le nom
                if (!FindInt(g, i + 6, out int n)) return QualityTier.Medium;
                if (n >= 700) return QualityTier.High;           // Adreno 7xx / 8xx
                if (n >= 640) return QualityTier.High;           // 640, 650, 660, 680, 690
                if (n >= 610) return QualityTier.Medium;         // 610 à 630
                if (n >= 540) return QualityTier.Medium;         // 540
                return QualityTier.Low;                          // 5xx anciens, 4xx, 3xx
            }

            i = g.IndexOf("mali-g", StringComparison.Ordinal);
            if (i >= 0)
            {
                if (!ReadInt(g, i + 6, out int n)) return QualityTier.Medium;
                if (n >= 76) return QualityTier.High;            // G76, G77, G78, G710, G715, G720…
                if (n <= 51) return QualityTier.Low;             // G31, G51
                return QualityTier.Medium;                       // G52, G57, G68, G71, G72
            }
            if (g.Contains("mali")) return QualityTier.Low;      // Mali-T, Mali-400

            if (g.Contains("powervr"))
                return g.Contains("bxm") || g.Contains("dxt") ? QualityTier.Medium : QualityTier.Low; // GE8320… = Low

            return QualityTier.Medium;
        }

        // ------------------------------------------------------------------ utilitaires

        static bool ReadInt(string s, int start, out int value)
        {
            value = 0;
            int i = start, digits = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9' && digits < 6)
            {
                value = value * 10 + (s[i] - '0');
                i++; digits++;
            }
            return digits > 0;
        }

        static bool FindInt(string s, int start, out int value)
        {
            for (int i = start; i < s.Length; i++)
                if (s[i] >= '0' && s[i] <= '9') return ReadInt(s, i, out value);
            value = 0;
            return false;
        }
    }
}
