// ============================================================
// GOMIES — Arène v0.4 · configuration (port de prototype/js/config.js)
// C# pur (aucune dépendance UnityEngine) : sérialisable par Unity via
// ArenaConfigAsset, et testable hors éditeur.
// Les valeurs par défaut sont EXACTEMENT celles du prototype web.
// ============================================================
using System;
using Gomies.Core;

namespace Gomies.Arena.Core
{
    [Serializable]
    public class ArenaTierAttack
    {
        public float Damage;
        public float Cooldown;
        public float Range;

        public ArenaTierAttack() { }
        public ArenaTierAttack(float dmg, float cd, float range) { Damage = dmg; Cooldown = cd; Range = range; }
    }

    [Serializable]
    public class ArenaTierDef
    {
        public string Name;
        public float Radius;      // échelle VISUELLE (rayon physique = Radius * HitR)
        public float Hp;
        public bool HasAttack;    // les paliers 0 et 1 ne tirent pas
        public ArenaTierAttack Attack = new ArenaTierAttack();
        public int Points;        // points gagnés quand on CRÉE ce palier

        public ArenaTierDef() { }
        public ArenaTierDef(string name, float r, float hp, ArenaTierAttack atk, int pts)
        {
            Name = name; Radius = r; Hp = hp; Points = pts;
            HasAttack = atk != null;
            Attack = atk ?? new ArenaTierAttack();
        }
    }

    [Serializable]
    public class BowlConfig
    {
        public float BaseRadius = 13f;
        public int CapPerPlayer = 12;       // max Gomies par joueur (parasites compris)
        public float FlatFrac = 0.55f;      // rayon du fond plat = radius * FlatFrac
        public float Depth = 2.6f;          // hauteur de la remontée des bords
        public float Pull = 5.0f;           // rappel vers le centre dans la pente (u/s²)
    }

    [Serializable]
    public class MergeConfig
    {
        public bool ContactMerge = false;   // le CONTACT ne fusionne pas (swipe du joueur)
        public float AutoAfter = 8.0f;      // filet : une paire collée ce temps fusionne seule
        public float SuckDuration = 0.30f;  // animation : les parents s'aspirent
        public float ContactFactor = 0.92f; // chevauchement franc si dist < (r1+r2)*factor
        public float Immunity = 0.55f;      // s d'immunité après naissance
        public float PopVy = 7f;
        public int BonusMinTier = 2;
        public float BonusChance = 0.55f;
        public float ShieldDuration = 7f;
        public float DmgDuration = 10f;
        public float DmgFactor = 1.6f;
        public float EnergyGain = 18f;
    }

    // D) chute PILE sur un de ses Gomies = +1 palier
    [Serializable]
    public class LandingConfig
    {
        public float Tolerance = 0.55f;     // marge ajoutée aux deux rayons physiques
        public bool AnyTier = true;         // pile sur n'importe quel Gomie à soi ; false = jumeau (palier 0) seulement
        public int MaxFeedTier = 6;         // palier max qu'une chute peut créer
        public float EnemyPush = 9f;        // chute sur un Gomie adverse : il est repoussé
        public bool MissJelly = true;       // un raté laisse une flaque qui englue TES Gomies
        public float MissJellyRadius = 1.6f;
        public float MissJellyLife = 4.5f;
    }

    // D) la cuvette tourne comme un manège
    [Serializable]
    public class CarouselConfig
    {
        public float Speed = 1.9f;          // vitesse tangentielle au bord du fond plat
        public float Inner = 0.35f;         // fraction de la vitesse au centre
        public float ReverseEvery = 24f;    // s : ralentit puis change de sens
    }

    // C) pression Tetris
    [Serializable]
    public class PressureConfig
    {
        public int PerPreciseHit = 1;
        public int StreakJelly = 2;
        public int MergeSendMinTier = 3;
        public int ParasiteMax = 4;
        public float ParasiteLife = 22f;
        public float ParasiteScale = 0.8f;
        public float ParasitePull = 3.2f;
        public float PopRadius = 4.5f;
        public float JellyRadius = 2.6f;
        public float JellyLife = 9f;
        public int JellyMax = 4;
        public float JellySpeed = 0.6f;
    }

    [Serializable]
    public class WanderConfig
    {
        public float GroupPull = 3.4f;
        public float MagnetPull = 12f;
        public float Jitter = 0.9f;
        public float Upright = 5.5f;
        public float GroundCap = 3.4f;      // vitesse max pilotée au sol
        public float MagnetCap = 8f;
    }

    [Serializable]
    public class SpellConfig
    {
        public float MagnetDuration = 3.0f;
        public float WaveRadius = 8.5f;
        public float WaveDamage = 12f;
        public float WavePush = 22f;
    }

    [Serializable]
    public class PadConfig
    {
        public float Radius = 1.9f;
        public float TowerBuff = 7f;
        public float TowerRange = 13f;
        public float Cooldown = 1.1f;
    }

    [Serializable]
    public class BarrierConfig
    {
        public float Restitution = 1.35f;
        public float Radius = 1.35f;
        public int Count = 4;
    }

    [Serializable]
    public class ScoreConfig
    {
        public int Precise = 2;             // bonus d'une chute pile (en plus des points du palier créé)
        public int DestroyEnemy = 3;
        public int Pad = 2;
    }

    // IA d'arène (prototype/js/ai.js : rapprocher deux Gomies de même palier, sorts)
    [Serializable]
    public class ArenaAiConfig
    {
        public float DragEvery = 4.5f;      // s entre deux manipulations d'arène
        public float PullAccel = 7f;        // u/s² de rapprochement d'une paire
        public float PullTime = 1.3f;
        public float SpellEvery = 0.7f;
    }

    [Serializable]
    public class ArenaConfig
    {
        public float HitR = Gomies.Core.Tiers.HitR;   // rayon de collision = Tiers[t].Radius * HitR
        public int Players = 2;

        public ArenaTierDef[] Tiers = DefaultTiers();
        public BowlConfig Bowl = new BowlConfig();
        public MergeConfig Merge = new MergeConfig();
        public LandingConfig Landing = new LandingConfig();
        public CarouselConfig Carousel = new CarouselConfig();
        public PressureConfig Pressure = new PressureConfig();
        public WanderConfig Wander = new WanderConfig();
        public SpellConfig Spells = new SpellConfig();
        public PadConfig Pads = new PadConfig();
        public BarrierConfig Barriers = new BarrierConfig();
        public ScoreConfig Score = new ScoreConfig();
        public ArenaAiConfig Ai = new ArenaAiConfig();

        public const int DropTier = Gomies.Core.Tiers.DropTier;
        public int FinalTier => Tiers.Length - 1;

        // Rayon d'arène selon le nombre de joueurs : 1v1 -> 13, 2v2 -> 18.4
        public float Radius => Bowl.BaseRadius * (float)Math.Sqrt(Math.Max(2, Players) / 2.0);
        public float FlatRadius => Radius * Bowl.FlatFrac;

        public float BodyRadius(int tier) => Tiers[tier].Radius * HitR;
        public float BodyMass(int tier) => 1.2f + tier * 1.3f;

        // hauteur du sol de la cuvette à la distance rd du centre
        // (fond plat puis remontée douce, en cosinus, jusqu'au bord)
        public float FloorHeight(float rd)
        {
            float flat = FlatRadius, R = Radius;
            if (rd <= flat) return 0f;
            float k = Math.Min(1f, (rd - flat) / Math.Max(0.001f, R - flat));
            return Bowl.Depth * (1f - (float)Math.Cos(k * Math.PI * 0.5));
        }

        // Décor de gameplay (positions de prototype/js/arena.js)
        public PadSpot[] DefaultPads()
        {
            var res = new PadSpot[4];
            for (int i = 0; i < 4; i++)
            {
                double a = i / 4.0 * Math.PI * 2 + 0.55;
                res[i] = new PadSpot((float)Math.Cos(a) * (Radius - 3.4f), (float)Math.Sin(a) * (Radius - 3.4f), Pads.Radius);
            }
            return res;
        }

        public BarrierSpot[] DefaultBarriers()
        {
            var res = new BarrierSpot[Barriers.Count];
            for (int i = 0; i < res.Length; i++)
            {
                double a = (double)i / res.Length * Math.PI * 2 + 1.35;
                res[i] = new BarrierSpot((float)Math.Cos(a) * (Radius - 5.8f), (float)Math.Sin(a) * (Radius - 5.8f), Barriers.Radius);
            }
            return res;
        }

        // copie profonde (le ScriptableObject reste intact pendant le Play)
        public ArenaConfig Clone()
        {
            var c = (ArenaConfig)MemberwiseClone();
            c.Tiers = new ArenaTierDef[Tiers.Length];
            for (int i = 0; i < Tiers.Length; i++)
            {
                var t = Tiers[i];
                c.Tiers[i] = new ArenaTierDef(t.Name, t.Radius, t.Hp, t.HasAttack ? new ArenaTierAttack(t.Attack.Damage, t.Attack.Cooldown, t.Attack.Range) : null, t.Points);
            }
            c.Bowl = (BowlConfig)Copy(Bowl); c.Merge = (MergeConfig)Copy(Merge); c.Landing = (LandingConfig)Copy(Landing);
            c.Carousel = (CarouselConfig)Copy(Carousel); c.Pressure = (PressureConfig)Copy(Pressure); c.Wander = (WanderConfig)Copy(Wander);
            c.Spells = (SpellConfig)Copy(Spells); c.Pads = (PadConfig)Copy(Pads); c.Barriers = (BarrierConfig)Copy(Barriers);
            c.Score = (ScoreConfig)Copy(Score); c.Ai = (ArenaAiConfig)Copy(Ai);
            return c;
        }

        static object Copy(object o) => o.GetType().GetMethod("MemberwiseClone",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(o, null);

        // Copie modifiable de la table partagée Gomies.Core.Tiers (Core.Data)
        public static ArenaTierDef[] DefaultTiers()
        {
            var all = Gomies.Core.Tiers.All;
            var res = new ArenaTierDef[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                res[i] = new ArenaTierDef(t.Name, t.R, t.Hp,
                    t.Attack.HasValue ? new ArenaTierAttack(t.Attack.Value.Damage, t.Attack.Value.Cooldown, t.Attack.Value.Range) : null,
                    t.Points);
            }
            return res;
        }
    }
}
