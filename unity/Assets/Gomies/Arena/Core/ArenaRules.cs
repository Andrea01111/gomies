// ============================================================
// GOMIES — Arène v0.4 · le cœur (port de prototype/js/arenaSim.js).
// Mélange A + D + C validé par le game owner :
//   A) cuvette PARTAGÉE : les deux camps se mélangent, seules les
//      fusions entre Gomies du même camp comptent.
//   D) CIBLE MOBILE : la cuvette tourne (manège) et une chute PILE sur
//      un de ses Gomies le fait monter d'un palier (LandDrop). À côté : rien.
//   C) PRESSION TETRIS : chaque réussite envoie du bruit chez l'adversaire
//      (parasites, gelée), voir ArenaPressure.
//   Victoire : le premier GOMYSSAH (dernier palier).
// Fusions façon Suika : deux Gomies identiques du même camp → palier +1,
// déclenchées par le swipe du joueur (RequestMerge) ou par le filet de
// sécurité (paire collée MergeConfig.AutoAfter secondes).
// Le cœur est en C# pur : la physique (Rigidbody) et le rendu passent
// par IGomieHandle / IGomieSpawner / ArenaFeedback.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;

namespace Gomies.Arena.Core
{
    public sealed class ArenaRules
    {
        public const int TowerMinTier = 2;      // les paliers 0/1 ne tirent pas et ne prennent JAMAIS de dégât

        public readonly ArenaConfig Config;
        public readonly IGomieSpawner Spawner;
        public readonly ArenaFeedback Feedback;
        public readonly IArenaRandom Rng;
        public readonly ArenaPressure Pressure;
        public readonly List<GomieState> Gomies = new List<GomieState>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public PadSpot[] Pads = new PadSpot[0];
        public BarrierSpot[] Barriers = new BarrierSpot[0];

        public float Time { get; private set; }
        public bool HasWinner { get; private set; }
        public Owner Winner { get; private set; }

        readonly float[] _magnetT = new float[2];
        readonly int[] _streak = new int[2];   // chutes PILE d'affilée
        // un glisser par camp (duel en ligne : l'hôte applique aussi celui du joueur distant)
        readonly GomieState[] _drag = new GomieState[2];
        readonly float[] _dragX = new float[2], _dragZ = new float[2];

        public ArenaRules(ArenaConfig config, IGomieSpawner spawner, ArenaFeedback feedback = null, IArenaRandom rng = null)
        {
            Config = config ?? new ArenaConfig();
            Spawner = spawner;
            Feedback = feedback ?? new ArenaFeedback();
            Rng = rng ?? new SystemArenaRandom();
            Pressure = new ArenaPressure(this);
            for (int i = 0; i < 16; i++) Projectiles.Add(new Projectile());
        }

        public float Radius => Config.Radius;
        public int Streak(Owner o) => _streak[(int)o];
        public float MagnetTime(Owner o) => _magnetT[(int)o];
        /// <summary>Gomie glissé par le joueur local (Owner.You).</summary>
        public GomieState Dragged => DraggedBy(Owner.You);
        public GomieState DraggedBy(Owner o) { var d = _drag[(int)o]; return d != null && !d.Dead ? d : null; }
        void Undrag(GomieState g) { for (int i = 0; i < _drag.Length; i++) if (_drag[i] == g) _drag[i] = null; }

        public void SetDecor(PadSpot[] pads, BarrierSpot[] barriers)
        {
            Pads = pads ?? new PadSpot[0];
            Barriers = barriers ?? new BarrierSpot[0];
        }

        internal void Fx(FxKind kind, Vec3 pos, Owner owner, int tier, int candy, float size, float intensity)
        {
            Feedback.Fx(new FxEvent { Kind = kind, Position = pos, Owner = owner, Tier = tier, CandyIndex = candy, Size = size, Intensity = intensity });
        }

        // ---------- registre ----------
        public GomieState Register(IGomieHandle handle, Owner owner, int tier, bool parasite = false)
        {
            var t = Config.Tiers[tier];
            var g = new GomieState
            {
                Handle = handle,
                Owner = owner,
                Tier = tier,
                R = parasite ? Config.Tiers[ArenaConfig.DropTier].Radius * Config.Pressure.ParasiteScale : t.Radius,
                Hp = t.Hp,
                MaxHp = t.Hp,
                CandyIndex = handle.CandyIndex,
                MergeImmunity = Config.Merge.Immunity,
                AttackCooldown = 0.6f + Rng.Value() * 1.2f,
                WanderSeed = Rng.Value() * 100f,
                Parasite = parasite,
                LifeT = parasite ? Config.Pressure.ParasiteLife : 0f,
            };
            handle.Bind(g);
            g.WasAir = handle.Position.y > Config.FloorHeight(handle.Position.HorizontalLength) + g.R + 0.25f;
            var v = handle.Velocity;
            handle.Velocity = v * 0.3f;
            Gomies.Add(g);
            return g;
        }

        public GomieState Spawn(Owner owner, int tier, Vec3 pos, float popVy = 0f, int candyIndex = -1)
        {
            float r = Config.BodyRadius(tier);
            float floor = Config.FloorHeight(pos.HorizontalLength);
            pos.y = Math.Max(pos.y, floor + r + 0.05f);
            var h = Spawner.SpawnGomie(owner, tier, pos, popVy, candyIndex);
            if (popVy > 0f) h.Stretch(0.3f);
            var g = Register(h, owner, tier);
            h.Velocity = new Vec3(0f, popVy, 0f);
            return g;
        }

        // PARASITE (bruit reçu) : petit Gomie gris qui ne fusionne jamais
        public GomieState SpawnParasite(Owner owner, Vec3 pos)
        {
            var h = Spawner.SpawnParasite(owner, pos);
            var g = Register(h, owner, ArenaConfig.DropTier, parasite: true);
            h.Velocity = new Vec3(0f, -6f, 0f);
            return g;
        }

        // chute PARFAITE (aucun choc) : un jumeau apparaît à côté
        public GomieState SpawnTwin(Owner owner, Vec3 pos)
        {
            float a = Rng.Value() * (float)Math.PI * 2f;
            float off = Config.Tiers[ArenaConfig.DropTier].Radius * 3.2f;
            float lim = Radius - 1f;
            return Spawn(owner, ArenaConfig.DropTier, new Vec3(
                ArenaMath.Clamp(pos.x + (float)Math.Cos(a) * off, -lim, lim),
                Config.Tiers[ArenaConfig.DropTier].Radius + 0.4f,
                ArenaMath.Clamp(pos.z + (float)Math.Sin(a) * off, -lim, lim)), 5f);
        }

        // ---------- requêtes ----------
        public struct OwnerCounts { public int[] Tiers; public int Total, Parasites; }

        // Total inclut les parasites (ils prennent de la place : cap), Tiers non
        public OwnerCounts Counts(Owner owner)
        {
            var c = new OwnerCounts { Tiers = new int[Config.Tiers.Length] };
            foreach (var g in Gomies)
            {
                if (g.Dead || g.Owner != owner) continue;
                c.Total++;
                if (g.Parasite) c.Parasites++;
                else c.Tiers[g.Tier]++;
            }
            return c;
        }

        public bool AtCap(Owner owner) => Counts(owner).Total >= Config.Bowl.CapPerPlayer;

        public int BestTier(Owner owner)
        {
            int best = -1;
            foreach (var g in Gomies)
                if (!g.Dead && !g.Parasite && g.Owner == owner && g.Tier > best) best = g.Tier;
            return best;
        }

        // plus gros Gomie (à palier égal : le plus central)
        public GomieState Biggest(Owner owner)
        {
            GomieState best = null;
            foreach (var g in Gomies)
            {
                if (g.Dead || g.Parasite || g.Owner != owner) continue;
                if (best == null || g.Tier > best.Tier ||
                    (g.Tier == best.Tier && g.Position.HorizontalLength < best.Position.HorizontalLength)) best = g;
            }
            return best;
        }

        // plus proche Gomie d'un camp à moins de maxDist (aide au pick)
        public GomieState ClosestTo(Owner owner, float x, float z, float maxDist = 3f)
        {
            GomieState best = null;
            float bestD = maxDist * maxDist;
            foreach (var g in Gomies)
            {
                if (g.Dead || g.Parasite || g.Owner != owner) continue;
                float dx = g.Position.x - x, dz = g.Position.z - z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD) { bestD = d2; best = g; }
            }
            return best;
        }

        // ---------- FUSION (Suika) ----------
        bool Mergeable(GomieState a, GomieState b)
        {
            if (a == null || b == null || a == b || a.Dead || b.Dead) return false;
            if (a.Owner != b.Owner || a.Tier != b.Tier) return false;           // A) même camp seulement
            if (a.Parasite || b.Parasite || a.Jelly || b.Jelly) return false;    // englués : bloqués
            if (a.Tier >= Config.FinalTier) return false;                       // deux GOMYSSAH ne fusionnent pas
            if (a.MergeImmunity > 0f || b.MergeImmunity > 0f) return false;
            return true;
        }

        // Fusion DEMANDÉE (swipe qui relie deux jumeaux)
        public bool RequestMerge(GomieState a, GomieState b)
        {
            if (!Mergeable(a, b)) return false;
            Merge(a, b, null);
            return true;
        }

        // Le CONTACT ne fusionne pas (sauf MergeConfig.ContactMerge) : filet
        // de sécurité, une paire restée collée AutoAfter s fusionne seule.
        void TryMerges(float dt)
        {
            var M = Config.Merge;
            for (int i = 0; i < Gomies.Count; i++)
            {
                var a = Gomies[i];
                if (a.Dead) continue;
                for (int j = i + 1; j < Gomies.Count; j++)
                {
                    var b = Gomies[j];
                    if (!Mergeable(a, b)) continue;
                    var pa = a.Position; var pb = b.Position;
                    float dx = pa.x - pb.x, dz = pa.z - pb.z, dy = pa.y - pb.y;
                    float ra = a.BodyRadius, rb = b.BodyRadius;
                    float contact = ra + rb;
                    // 1) chevauchement franc (impacts, empilements)
                    float distW2 = dx * dx + dz * dz + dy * dy * 0.35f;
                    float strict = contact * M.ContactFactor;
                    // 2) contact physique réel (paires rassemblées au sol)
                    float distH = ArenaMath.Hypot(dx, dz);
                    bool touching = distH < contact * 1.02f && Math.Abs(dy) < Math.Min(ra, rb) * 0.9f;
                    if (distW2 > strict * strict && !touching)
                    {
                        if (a.NearWith == b.Id) { a.NearWith = 0; a.NearT = 0f; }
                        continue;
                    }
                    if (M.ContactMerge) { Merge(a, b, null); break; }
                    if (a.NearWith == b.Id) a.NearT += dt;
                    else { a.NearWith = b.Id; a.NearT = 0f; }
                    if (a.NearT > M.AutoAfter) { Merge(a, b, null); break; }
                }
            }
        }

        // at : point de naissance (chute pile = sur la cible, sinon milieu)
        GomieState Merge(GomieState a, GomieState b, Vec3? at)
        {
            int newTier = a.Tier + 1;
            var pa = a.Position; var pb = b.Position;
            float mx = at.HasValue ? at.Value.x : (pa.x + pb.x) * 0.5f;
            float mz = at.HasValue ? at.Value.z : (pa.z + pb.z) * 0.5f;
            float my = Math.Max(pa.y, pb.y);
            var mp = new Vec3(mx, my, mz);
            int candy = a.CandyIndex;
            var owner = a.Owner;
            var T = Config.Tiers[newTier];

            Fx(FxKind.MergeBurst, mp, owner, newTier, candy, T.Radius, 0.22f + newTier * 0.13f);

            // ANIMATION : les parents se compriment et s'aspirent vers le point
            Collapse(a, mp);
            Collapse(b, mp);

            var g = Spawn(owner, newTier, new Vec3(mx, Config.FloorHeight(ArenaMath.Hypot(mx, mz)) + T.Radius + 0.1f, mz), Config.Merge.PopVy, candy);
            g.Handle.Stretch(0.5f);
            g.Handle.Wobble(0.9f);
            Feedback.Merged(owner, newTier, mp);

            // PRESSION (C) : la fusion libère la place, les grosses envoient du bruit
            Pressure.OnMerge(owner, mp);
            if (newTier >= Config.Pressure.MergeSendMinTier && newTier < Config.FinalTier)
                Pressure.Send(ArenaMath.Other(owner), NoiseKind.Parasite, owner);

            // FUSION BONUS (aléatoire, paliers élevés)
            if (newTier >= Config.Merge.BonusMinTier && Rng.Value() < Config.Merge.BonusChance)
            {
                var kind = (BonusKind)Math.Min(2, (int)(Rng.Value() * 3f));
                if (kind == BonusKind.Shield) { g.ShieldT = Config.Merge.ShieldDuration; g.Handle.SetShield(true); }
                else if (kind == BonusKind.Damage) g.DamageT = Config.Merge.DmgDuration;
                else Feedback.Energy(owner, Config.Merge.EnergyGain);
                Fx(FxKind.BonusRing, mp, owner, newTier, candy, T.Radius * 4.2f, 0.7f);
                Feedback.Bonus(owner, kind, mp);
            }

            // VICTOIRE : premier GOMYSSAH
            if (newTier >= Config.FinalTier && !HasWinner)
            {
                HasWinner = true;
                Winner = owner;
                Feedback.Gomyssah(owner, mp);
            }
            return g;
        }

        void Collapse(GomieState g, Vec3 to)
        {
            g.Dead = true;
            Undrag(g);
            g.Handle.CollapseTo(to, Config.Merge.SuckDuration);
        }

        internal void Remove(GomieState g)
        {
            if (g.Dead) return;
            g.Dead = true;
            Undrag(g);
            g.Handle.Dispose();
        }

        // ---------- ATTERRISSAGE (D) : la précision compte ----------
        // Gomie de 'owner' sous (x, z) qu'une chute de rayon physique rD
        // toucherait « pile ». Sert au marqueur doré, à l'IA et à LandDrop.
        public GomieState TargetAt(Owner owner, float x, float z, float rD = -1f, GomieState exclude = null)
        {
            if (rD < 0f) rD = Config.BodyRadius(ArenaConfig.DropTier);
            GomieState best = null;
            float bestD = float.MaxValue;
            foreach (var g in Gomies)
            {
                if (g.Dead || g == exclude || g.Owner != owner) continue;
                float d = ArenaMath.Hypot(g.Position.x - x, g.Position.z - z);
                float reach = rD + g.BodyRadius + Config.Landing.Tolerance;
                if (d < reach && d < bestD) { bestD = d; best = g; }
            }
            return best;
        }

        // peut-on nourrir g par une chute ? (pas englué, pas au palier final…)
        public bool CanFeed(GomieState g)
        {
            if (g == null || g.Dead || g.Parasite || g.Jelly) return false;
            if (g.Tier >= Config.FinalTier || g.Tier + 1 > Config.Landing.MaxFeedTier) return false;
            return Config.Landing.AnyTier || g.Tier == ArenaConfig.DropTier;
        }

        // Le Gomie qui finit sa chute entre dans la cuvette. hit = le Gomie
        // percuté par le dessus (collision), sinon on regarde sous lui.
        public DropResult LandDrop(IGomieHandle handle, Owner owner, GomieState hit = null, int tier = ArenaConfig.DropTier)
        {
            var g = Register(handle, owner, tier);
            g.WasAir = true;
            var res = ResolveLanding(g, hit);
            Feedback.Landed(owner, res, handle.Position);
            return res;
        }

        public DropResult ResolveLanding(GomieState g, GomieState hit = null)
        {
            var owner = g.Owner;
            var p = g.Position;
            float rD = g.BodyRadius;
            var L = Config.Landing;
            var target = hit != null && !hit.Dead && hit != g ? hit : null;
            if (target == null)
            {
                // sous lui : à soi d'abord, puis l'adverse
                target = TargetAt(owner, p.x, p.z, rD, g) ?? TargetAt(ArenaMath.Other(owner), p.x, p.z, rD);
            }

            // pile sur un de SES Gomies → +1 palier
            if (target != null && target.Owner == owner && !target.Parasite)
            {
                if (!CanFeed(target))
                {
                    _streak[(int)owner] = 0;
                    return new DropResult { Kind = DropOutcome.Blocked, Tier = target.Tier, Gomie = g };
                }
                var at = new Vec3(target.Position.x, 0f, target.Position.z);
                int created = target.Tier + 1;
                g.MergeImmunity = 0f;
                Merge(target, g, at);
                int s = ++_streak[(int)owner];
                var opp = ArenaMath.Other(owner);
                for (int i = 0; i < Config.Pressure.PerPreciseHit; i++) Pressure.Send(opp, NoiseKind.Parasite, owner);
                if (Config.Pressure.StreakJelly > 0 && s % Config.Pressure.StreakJelly == 0) Pressure.Send(opp, NoiseKind.Jelly, owner);
                return new DropResult { Kind = DropOutcome.Hit, Tier = created, Streak = s, Gomie = null };
            }
            // pile sur un de ses PARASITES → il éclate (la précision nettoie)
            if (target != null && target.Owner == owner && target.Parasite)
            {
                Pressure.Pop(target);
                return new DropResult { Kind = DropOutcome.Pop, Tier = g.Tier, Gomie = g };
            }
            _streak[(int)owner] = 0;
            // sur un Gomie ADVERSE : il est repoussé, aucune fusion (A)
            if (target != null)
            {
                var tp = target.Position;
                float dx = tp.x - p.x, dz = tp.z - p.z;
                float d = ArenaMath.Hypot(dx, dz);
                if (d < 1e-4f) d = 1f;
                var v = target.Handle.Velocity;
                float k = L.EnemyPush / Math.Max(1f, 1f + target.Tier * 0.35f);
                target.Handle.Velocity = new Vec3(v.x + dx / d * k, v.y + 3.5f, v.z + dz / d * k);
                target.Handle.SquashKick(0.8f);
                target.Handle.Wobble(0.6f);
                Fx(FxKind.EnemyBump, tp, owner, target.Tier, target.CandyIndex, target.R, 0.6f);
                if (target.Parasite) Pressure.Pop(target);
                return new DropResult { Kind = DropOutcome.Enemy, Tier = g.Tier, Gomie = g };
            }
            // à côté : rien (et une petite flaque qui englue ses propres Gomies)
            if (L.MissJelly) Pressure.JellyAt(owner, p.x, p.z, L.MissJellyRadius, L.MissJellyLife);
            return new DropResult { Kind = DropOutcome.Miss, Tier = g.Tier, Gomie = g };
        }

        // ---------- drag (joueur) ----------
        public void DragStart(GomieState g)
        {
            if (g == null || g.Dead || g.Parasite) return;
            int o = (int)g.Owner;
            _drag[o] = g;
            _dragX[o] = g.Position.x; _dragZ[o] = g.Position.z;
            g.Handle.SquashKick(0.55f);
            g.Handle.Wobble(0.55f);
        }

        public void DragMove(float x, float z) => DragMove(Owner.You, x, z);

        public void DragMove(Owner owner, float x, float z)
        {
            var g = DraggedBy(owner);
            if (g == null) return;
            float R = Radius - g.R - 0.1f;
            float d = ArenaMath.Hypot(x, z);
            if (d > R) { x = x / d * R; z = z / d * R; }
            _dragX[(int)owner] = x; _dragZ[(int)owner] = z;
        }

        // relâcher sur un Gomie identique du même camp = FUSION (swipe)
        public bool DragEnd(GomieState releasedOn = null) => DragEnd(Owner.You, releasedOn);

        public bool DragEnd(Owner owner, GomieState releasedOn)
        {
            var g = DraggedBy(owner);
            _drag[(int)owner] = null;
            if (g == null) return false;
            g.Handle.Stretch(0.32f);
            g.Handle.Wobble(0.4f);
            return releasedOn != null && releasedOn != g && RequestMerge(g, releasedOn);
        }

        // ---------- sorts ----------
        public bool Magnet(Owner owner, float duration)
        {
            if (Counts(owner).Total == 0) return false;
            _magnetT[(int)owner] = Math.Max(_magnetT[(int)owner], duration);
            foreach (var g in Gomies)
                if (!g.Dead && g.Owner == owner) Fx(FxKind.MagnetPulse, g.Position, owner, g.Tier, -1, g.R * 2.6f, 0.5f);
            return true;
        }

        public bool Wave(Owner owner)
        {
            var src = Biggest(owner);
            if (src == null) return false;
            var S = Config.Spells;
            var pos = new Vec3(src.Position.x, 0.1f, src.Position.z);
            Fx(FxKind.WaveBlast, pos, owner, src.Tier, -1, S.WaveRadius, 0.5f);
            for (int i = 0; i < Gomies.Count; i++)
            {
                var e = Gomies[i];
                if (e.Dead || e.Owner == owner) continue;
                var ep = e.Position;
                float dx = ep.x - pos.x, dz = ep.z - pos.z;
                float d = ArenaMath.Hypot(dx, dz);
                if (d > S.WaveRadius) continue;
                float nx = d > 0.01f ? dx / d : 1f, nz = d > 0.01f ? dz / d : 0f;
                var v = e.Handle.Velocity;
                e.Handle.Velocity = new Vec3(v.x + nx * S.WavePush, v.y + 5.5f, v.z + nz * S.WavePush);
                e.Handle.AddAngularVelocity(new Vec3(nz * 7f, (Rng.Value() - 0.5f) * 5f, -nx * 7f));
                e.Handle.SquashKick(0.7f);
                if (e.Tier >= TowerMinTier && e.ShieldT <= 0f && !e.Parasite)
                {
                    e.Hp -= S.WaveDamage;
                    e.Handle.SetHp(e.Hp / e.MaxHp);
                    Feedback.Damage(owner, S.WaveDamage);
                    if (e.Hp <= 0f) Destroy(e, owner);
                }
            }
            return true;
        }

        // ---------- tours (palier >= 2) ----------
        void Towers(float dt)
        {
            for (int i = 0; i < Gomies.Count; i++)
            {
                var g = Gomies[i];
                if (g.Dead) continue;
                if (g.PadBuffT > 0f) g.PadBuffT = Math.Max(0f, g.PadBuffT - dt);
                if (g.ShieldT > 0f)
                {
                    g.ShieldT = Math.Max(0f, g.ShieldT - dt);
                    if (g.ShieldT == 0f) g.Handle.SetShield(false);
                }
                if (g.DamageT > 0f) g.DamageT = Math.Max(0f, g.DamageT - dt);
                if (g.Parasite || g.Tier < TowerMinTier || !Config.Tiers[g.Tier].HasAttack) continue;
                g.AttackCooldown -= dt;
                if (g.AttackCooldown > 0f) continue;
                var atk = Config.Tiers[g.Tier].Attack;
                // cible : ennemi évolué le plus proche à portée
                GomieState target = null;
                float bestD = float.MaxValue;
                foreach (var e in Gomies)
                {
                    if (e.Dead || e.Owner == g.Owner || e.Parasite || e.Tier < TowerMinTier) continue;
                    float d = ArenaMath.Hypot(e.Position.x - g.Position.x, e.Position.z - g.Position.z);
                    if (d < atk.Range && d < bestD) { bestD = d; target = e; }
                }
                if (target == null) { g.AttackCooldown = 0.4f; continue; }
                float buff = g.PadBuffT > 0f ? 0.55f : 1f;
                g.AttackCooldown = atk.Cooldown * buff * (0.85f + Rng.Value() * 0.3f);
                Fire(g, target);
            }
        }

        void Fire(GomieState from, GomieState target)
        {
            Projectile p = null;
            foreach (var pr in Projectiles) if (!pr.Active) { p = pr; break; }
            if (p == null) return;
            var atk = Config.Tiers[from.Tier].Attack;
            var src = from.Position; var dst = target.Position;
            float dist = (float)Math.Sqrt((dst.x - src.x) * (dst.x - src.x) + (dst.z - src.z) * (dst.z - src.z) +
                                          (dst.y - src.y) * 0.6f * (dst.y - src.y) * 0.6f);
            p.Active = true;
            p.From = new Vec3(src.x, src.y + from.R * 0.7f, src.z);
            p.To = new Vec3(dst.x, dst.y + target.R * 0.5f, dst.z);
            p.Position = p.From;
            p.T = 0f;
            p.Duration = ArenaMath.Clamp(dist / 24f, 0.32f, 0.95f);
            p.Arc = 1.1f + dist * 0.14f;
            p.Damage = atk.Damage * (from.DamageT > 0f ? Config.Merge.DmgFactor : 1f);
            p.ShooterTier = from.Tier;
            p.Target = target;
            p.Owner = from.Owner;
            Feedback.ProjectileFired(p);
            Fx(FxKind.Projectile, p.From, from.Owner, from.Tier, -1, 0.7f + from.Tier * 0.22f, 0.4f);
        }

        void UpdateProjectiles(float dt)
        {
            foreach (var p in Projectiles)
            {
                if (!p.Active) continue;
                p.T += dt;
                float k = Math.Min(1f, p.T / p.Duration);
                var pos = Vec3.Lerp(p.From, p.To, k);
                pos.y += p.Arc * 4f * k * (1f - k);
                p.Position = pos;
                if (p.T < p.Duration) continue;
                p.Active = false;
                Feedback.ProjectileEnded(p);
                var t = p.Target;
                p.Target = null;
                if (t == null || t.Dead || t.Tier < TowerMinTier || t.Parasite) continue;
                if (t.ShieldT > 0f)
                {
                    Fx(FxKind.ShieldBlock, t.Position, t.Owner, t.Tier, -1, t.R * 2.4f, 0.6f);
                    continue;
                }
                t.Hp -= p.Damage;
                t.Handle.SetHp(t.Hp / t.MaxHp);
                t.Handle.SquashKick(0.5f);
                t.Handle.AddAngularVelocity(new Vec3((Rng.Value() - 0.5f) * 6f, (Rng.Value() - 0.5f) * 4f, (Rng.Value() - 0.5f) * 6f));
                Fx(FxKind.Hit, t.Position, p.Owner, t.Tier, t.CandyIndex, t.R, 0.5f);
                Feedback.Damage(p.Owner, p.Damage);
                if (t.Hp <= 0f) Destroy(t, p.Owner);
            }
        }

        void Destroy(GomieState g, Owner attacker)
        {
            var pos = g.Position;
            Fx(FxKind.Destroy, pos, g.Owner, g.Tier, g.CandyIndex, g.R, 0.55f);
            Remove(g);
            Feedback.Eliminated(attacker, pos);
        }

        // ---------- pads lumineux ----------
        void PadTick(GomieState g, float dt, bool grounded)
        {
            g.OnPad = false;
            if (Pads.Length == 0 || g.Parasite || !grounded) return;
            var p = g.Position;
            for (int i = 0; i < Pads.Length; i++)
            {
                var pad = Pads[i];
                float dx = p.x - pad.x, dz = p.z - pad.z, rr = pad.r + g.R * 0.3f;
                if (dx * dx + dz * dz > rr * rr) continue;
                g.OnPad = true;
                g.PadT -= dt;
                if (g.PadT <= 0f)
                {
                    g.PadT = Config.Pads.Cooldown;
                    foreach (var t in Gomies)
                    {
                        if (t.Dead || t.Owner != g.Owner || t.Parasite || t.Tier < TowerMinTier) continue;
                        if (ArenaMath.Hypot(t.Position.x - p.x, t.Position.z - p.z) < Config.Pads.TowerRange)
                            t.PadBuffT = Config.Pads.TowerBuff;
                    }
                    var pp = new Vec3(pad.x, 0.5f, pad.z);
                    Fx(FxKind.PadPulse, pp, g.Owner, g.Tier, -1, pad.r * 3.2f, 0.6f);
                    Feedback.Pad(g.Owner, i, pp);
                }
                return;
            }
        }

        // ---------- barrières rebondissantes ----------
        void BarrierTick(GomieState g, ref Vec3 p, ref Vec3 v)
        {
            foreach (var bar in Barriers)
            {
                float dx = p.x - bar.x, dz = p.z - bar.z;
                float d = ArenaMath.Hypot(dx, dz);
                float R = bar.r + g.R * 0.85f;
                if (d > R || p.y > Config.FloorHeight(ArenaMath.Hypot(p.x, p.z)) + g.R * 2.4f) continue;
                float nx = d > 1e-3f ? dx / d : 1f, nz = d > 1e-3f ? dz / d : 0f;
                p.x = bar.x + nx * R;
                p.z = bar.z + nz * R;
                float vr = v.x * nx + v.z * nz;
                if (vr < 0f)
                {
                    float k = 1f + Config.Barriers.Restitution;
                    v.x -= vr * nx * k;
                    v.z -= vr * nz * k;
                }
                else { v.x += nx * 6f; v.z += nz * 6f; }
                g.Handle.AddAngularVelocity(new Vec3(nz * 6f, (Rng.Value() - 0.5f) * 4f, -nx * 6f));
                g.Handle.SquashKick(0.5f);
                g.Handle.Wobble(0.35f);
                Fx(FxKind.BarrierBounce, new Vec3(bar.x, 0.2f, bar.z), g.Owner, g.Tier, -1, bar.r * 2.2f, 0.75f);
            }
        }

        // ---------- tick principal (à appeler en FixedUpdate) ----------
        public void Tick(float dt)
        {
            Time += dt;
            float R = Radius;
            var W = Config.Wander;
            var C = Config.Carousel;
            bool magYou = _magnetT[0] > 0f, magAi = _magnetT[1] > 0f;
            _magnetT[0] = Math.Max(0f, _magnetT[0] - dt);
            _magnetT[1] = Math.Max(0f, _magnetT[1] - dt);

            // MANÈGE (D) : le sens s'inverse en douceur toutes les ReverseEvery s
            float spinDir = ArenaMath.Clamp((float)Math.Sin(Time * Math.PI / C.ReverseEvery) * 2.5f, -1f, 1f);
            float flatR = Config.FlatRadius;
            var bigYou = Biggest(Owner.You);
            var bigAi = Biggest(Owner.Ai);

            for (int i = 0; i < Gomies.Count; i++)
            {
                var g = Gomies[i];
                if (g.Dead) continue;
                g.MergeImmunity -= dt;
                var h = g.Handle;
                var p = h.Position;
                var v = h.Velocity;
                bool isDragged = _drag[(int)g.Owner] == g;
                bool magnetOn = g.Owner == Owner.You ? magYou : magAi;
                float rd = ArenaMath.Hypot(p.x, p.z);
                float floor = Config.FloorHeight(rd);

                if (!isDragged)
                {
                    // ---- errance ----
                    float ax = (float)Math.Sin(Time * 0.7f + g.WanderSeed * 3.1f) * W.Jitter;
                    float az = (float)Math.Cos(Time * 0.53f + g.WanderSeed * 7.7f) * W.Jitter;

                    // attraction même palier / même camp (les parasites, eux,
                    // collent AUTOUR du plus gros Gomie de leur victime)
                    GomieState near = null;
                    float nd = float.MaxValue;
                    if (g.Parasite)
                    {
                        near = g.Owner == Owner.You ? bigYou : bigAi;
                        if (near != null)
                        {
                            float dx = near.Position.x - p.x, dz = near.Position.z - p.z;
                            nd = dx * dx + dz * dz;
                            float stick = near.BodyRadius + g.BodyRadius + 0.45f;
                            if (nd < stick * stick) near = null;
                        }
                    }
                    else
                    {
                        foreach (var o in Gomies)
                        {
                            if (o == g || o.Dead || o.Parasite || o.Owner != g.Owner || o.Tier != g.Tier) continue;
                            float dx = o.Position.x - p.x, dz = o.Position.z - p.z;
                            float d2 = dx * dx + dz * dz;
                            if (d2 < nd) { nd = d2; near = o; }
                        }
                    }
                    if (near != null)
                    {
                        float d = (float)Math.Sqrt(nd);
                        if (d < 1e-4f) d = 1f;
                        float pull = g.Parasite ? Config.Pressure.ParasitePull : magnetOn ? W.MagnetPull : W.GroupPull;
                        ax += (near.Position.x - p.x) / d * pull;
                        az += (near.Position.z - p.z) / d * pull;
                    }

                    // ---- manège : vitesse tangentielle (la cible d'une chute bouge) ----
                    if (rd > 0.05f)
                    {
                        float tv = C.Speed * spinDir * (C.Inner + (1f - C.Inner) * Math.Min(1f, rd / flatR));
                        ax += -p.z / rd * tv;
                        az += p.x / rd * tv;
                    }
                    // ---- cuvette : dans la pente, rappel doux vers le centre ----
                    if (rd > flatR && rd > 0.001f)
                    {
                        float k = Math.Min(1f, (rd - flatR) / Math.Max(0.001f, R - flatR));
                        ax -= p.x / rd * Config.Bowl.Pull * (0.35f + k);
                        az -= p.z / rd * Config.Bowl.Pull * (0.35f + k);
                    }

                    // au sol et à basse vitesse on pilote doucement la vélocité
                    bool groundedNow = p.y <= floor + g.R + 0.12f;
                    float hs0 = ArenaMath.Hypot(v.x, v.z);
                    g.Jelly = !g.Parasite && Pressure.InJelly(g);
                    float cap = g.Jelly ? Config.Pressure.JellySpeed : magnetOn ? W.MagnetCap : W.GroundCap;
                    if (groundedNow && hs0 < 4.5f)
                    {
                        float hs = ArenaMath.Hypot(ax, az);
                        if (hs > cap) { ax = ax / hs * cap; az = az / hs * cap; }
                        v.x = ArenaMath.Damp(v.x, ax, 6f, dt);
                        v.z = ArenaMath.Damp(v.z, az, 6f, dt);
                    }
                    else
                    {
                        v.x += ax * dt;
                        v.z += az * dt;
                        float hs = ArenaMath.Hypot(v.x, v.z);
                        if (hs > cap) { v.x *= cap / hs; v.z *= cap / hs; }
                    }
                }
                else
                {
                    // ---- glissé par le joueur ----
                    float dx = _dragX[(int)g.Owner] - p.x, dz = _dragZ[(int)g.Owner] - p.z;
                    float d = ArenaMath.Hypot(dx, dz);
                    float sp = Math.Min(20f, 3f + d * 7f);
                    v.x = d > 0.05f ? dx / d * sp : 0f;
                    v.z = d > 0.05f ? dz / d * sp : 0f;
                    v.y = p.y > floor + g.R + 0.06f ? Math.Min(v.y, -6f) : Math.Min(v.y, 0f);
                }

                // ---- barrières rayées (avant le mur) ----
                if (Barriers.Length > 0) BarrierTick(g, ref p, ref v);

                // ---- clamp au mur de la cuvette (rebond crédible) ----
                float dist = ArenaMath.Hypot(p.x, p.z);
                float maxD = R - g.R - 0.05f;
                if (dist > maxD && dist > 1e-4f)
                {
                    float nx = p.x / dist, nz = p.z / dist;
                    p.x = nx * maxD;
                    p.z = nz * maxD;
                    float vr = v.x * nx + v.z * nz;
                    if (vr > 0f)
                    {
                        v.x -= vr * nx * 1.55f;
                        v.z -= vr * nz * 1.55f;
                        if (vr > 3f)
                        {
                            h.SquashKick(Math.Min(0.9f, vr * 0.07f));
                            h.Wobble(0.4f);
                            h.AddAngularVelocity(new Vec3(nz * 5f, 0f, -nx * 5f));
                            Fx(FxKind.WallBounce, p, g.Owner, g.Tier, -1, g.R, Math.Min(0.9f, vr * 0.06f));
                        }
                    }
                }

                // ---- atterrissage : squash de juice ----
                floor = Config.FloorHeight(ArenaMath.Hypot(p.x, p.z));
                bool grounded = p.y <= floor + g.R + 0.06f;
                if (!g.WasAir && grounded && v.y < -3.5f) h.SquashKick(Math.Min(1.35f, Math.Abs(v.y) * 0.09f));
                g.WasAir = !grounded && p.y > floor + g.R + 0.3f;

                h.Position = p;
                h.Velocity = v;

                PadTick(g, dt, grounded);
                float hsp = ArenaMath.Hypot(v.x, v.z);
                if (grounded && hsp <= 4.5f && !isDragged) h.Upright(W.Upright, dt);
                h.Animate(dt, v, grounded);
            }

            TryMerges(dt);
            Pressure.Tick(dt);
            Towers(dt);
            UpdateProjectiles(dt);

            Gomies.RemoveAll(x => x.Dead);
        }

        public GomieState Find(int id)
        {
            foreach (var g in Gomies) if (g.Id == id && !g.Dead) return g;
            return null;
        }

        public void Reset()
        {
            foreach (var g in Gomies) if (!g.Dead) { g.Dead = true; g.Handle.Dispose(); }
            Gomies.Clear();
            foreach (var p in Projectiles) if (p.Active) { p.Active = false; p.Target = null; Feedback.ProjectileEnded(p); }
            _drag[0] = _drag[1] = null;
            _magnetT[0] = _magnetT[1] = 0f;
            _streak[0] = _streak[1] = 0;
            Pressure.Reset();
            Time = 0f;
            HasWinner = false;
        }
    }
}
