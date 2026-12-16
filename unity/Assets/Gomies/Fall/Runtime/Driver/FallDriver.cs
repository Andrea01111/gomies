// ============================================================
// GOMIES — FallDriver : un par joueur. Port de prototype/js/fall.js (v0.4).
//  · DÉPART SUR LE PLATEAU : le Gomie apparaît sur son emplacement
//    (tous visibles au compte à rebours), puis saute dans l'ouverture
//    centrale (GO, saut auto après readyHold, ou tap du joueur).
//  · CHUTE : pilotage horizontal, orientation debout (le moteur du
//    module Character ne fait tourner le Gomie que sur un choc), murs
//    mathématiques du tube, dégâts d'obstacles + knockback ∝ impact,
//    plateformes praticables, anti-coincement. RÈGLE : un Gomie n'est
//    JAMAIS éliminé pendant la chute.
//  · ATTERRISSAGE : gros squash, remise du corps et de la vue à l'arène
//    (IArenaLanding.LandDrop). Atterrir PILE sur un de ses Gomies le
//    fait monter d'un palier (fusion automatique, marqueur doré).
//  · ATTRAPER : le Gomie en chute est lié à IGrabService (Character).
//  · FUSION EN VOL : les deux Gomies qui tombent se percutent -> un seul
//    Gomie au palier +1, pour celui qui a initié le contact.
// Le corps physique et l'animation viennent du module Character via
// IFallMotor / IGomieView (Gomies.Core) : ce fichier ne garde que les
// règles de la chute.
// ============================================================
using System;
using System.Collections.Generic;
using Gomies.Core;
using UnityEngine;

namespace Gomies.Fall
{
    public enum FallState { Idle, Ready, Falling, Cooldown, Exhausted }

    public class FallDriver
    {
        /// <summary>Ce dont un driver a besoin ; tout est fourni par FallPhase.</summary>
        public class Deps
        {
            public FallConfig cfg;
            public IArenaLanding arena;
            public IFallMotorFactory motors;
            public IGomieViewFactory views;
            public Transform viewParent;
            public FallMarker marker;           // joueur local seulement
            public IGrabService grab;           // Attraper (Character), optionnel
            public Func<int> slotCount;         // nombre d'emplacements du plateau
        }

        public readonly Owner Owner;
        public readonly int Slot;
        public readonly bool IsLocal;
        public FallDriver Other;                // l'adversaire (fusion en vol, prise)

        public FallState State { get; private set; } = FallState.Idle;
        public IFallMotor Motor { get; private set; }
        public IGomieView View { get; private set; }
        public Rigidbody Body => Motor?.Body;

        public float Hp { get; private set; }
        public int Hits { get; private set; }
        public int DropsLeft { get; private set; }
        public int DropsMax { get; private set; }
        public float ShieldT { get; private set; }
        public float TurboT { get; private set; }
        public float DiveT { get; private set; }
        public float DiveCd { get; private set; }
        /// <summary>Cap (rad, convention main.js). Piloté par l'entrée du joueur ; l'IA regarde où elle va.</summary>
        public float Heading;
        /// <summary>
        /// s sur le plateau avant le saut automatique (au GO et à chaque relance) ;
        /// &lt; 0 = Cfg.tube.readyHold et saut immédiat au GO (joueur). Réglé par FallPhase pour l'IA.
        /// </summary>
        public float JumpDelay = -1f;
        public bool AutoHeading;
        /// <summary>La trajectoire vise un Gomie nourrissable (marqueur doré).</summary>
        public bool LockOn { get; private set; }
        public Vector3 PredictedLanding { get; private set; }

        /// <summary>'Ready' compte comme en chute pour la caméra et le HUD.</summary>
        public bool Falling => State == FallState.Falling || State == FallState.Ready;
        public bool OnDeck => State == FallState.Ready;
        public bool Fused => _fused;
        public float AirTime => _airT;
        public CameraMode CameraMode => State == FallState.Ready ? CameraMode.Deck : CameraMode.Fall;

        public event Action<FallEvent> Event;

        readonly Deps _d;
        FallConfig Cfg => _d.cfg;
        float _readyT, _hopT, _timer, _iframesT, _airT, _sinceContact, _lastCapAnn, _bob;
        bool _landQueued, _fused, _critical;
        int _fuseTargetId = -1, _landOnId = -1;
        bool _landOnHostile;
        Vector3 _slotPos;
        float _stuckY0 = float.NaN, _stuckTime;
        int _stuckN;

        public FallDriver(Owner owner, int slot, bool isLocal, Deps deps)
        {
            Owner = owner;
            Slot = slot;
            IsLocal = isLocal;
            _d = deps;
            AutoHeading = !isLocal;
            Hp = Cfg.fall.hp;
            DropsLeft = DropsMax = Cfg.match.fallsPerPlayer;
        }

        float DropR => Cfg.fall.dropRadius;

        // ---------- spawn ----------
        /// <summary>Compte à rebours : place le Gomie sur le plateau, il attend le GO.</summary>
        public void Stage()
        {
            if (State != FallState.Idle || DropsLeft <= 0) return;
            SpawnDrop(true);
        }

        /// <summary>Camp inactif (mannequin d'entraînement) : aucun lâcher, signale Exhausted.</summary>
        public void Exhaust()
        {
            if (State != FallState.Idle) return;
            DropsLeft = 0;
            TrySpawn();
        }

        /// <summary>GO (ou relance) : saute s'il attend, sinon fait apparaître le lâcher suivant.</summary>
        public void TrySpawn()
        {
            if (State == FallState.Ready)
            {
                // GO : l'IA attend son délai de réaction sur le plateau (profil de difficulté)
                if (JumpDelay > 0f && float.IsPositiveInfinity(_readyT)) _readyT = JumpDelay;
                else Release();
                return;
            }
            if (State == FallState.Falling || State == FallState.Cooldown) return;
            if (DropsLeft <= 0) { State = FallState.Exhausted; Raise(FallEventKind.Exhausted); return; }
            if (_d.arena != null && _d.arena.TotalCount(Owner) >= Cfg.match.capPerPlayer)
            {
                State = FallState.Cooldown;
                _timer = 0.9f;
                float now = _d.arena.Time;
                if (now - _lastCapAnn > 4f) { _lastCapAnn = now; Raise(FallEventKind.Cap); }
                return;
            }
            SpawnDrop(false);
        }

        /// <summary>
        /// Apparition sur SON emplacement du plateau, debout, immobile.
        /// hold = true : attend le GO ; sinon saute seul après readyHold (ou au premier tap).
        /// </summary>
        void SpawnDrop(bool hold)
        {
            var s = DeckLayout.Slot(Slot, _d.slotCount != null ? _d.slotCount() : 2, Cfg);
            _slotPos = new Vector3(s.x, Cfg.DeckY + DropR + 0.02f, s.z);
            Motor = _d.motors.Create(Owner, _slotPos, DropR, Cfg.fall.mass, Cfg.fall.angularDamping);
            Motor.Body.SetVel(Vector3.zero);
            Motor.Hit += OnCollide;
            int candy = UnityEngine.Random.Range(0, Palette.Candy.Length);
            View = _d.views.Create(Owner, Tiers.DropTier, candy, _d.viewParent);
            View.Stretch(0.5f);
            View.Root.position = _slotPos;
            // regard vers l'ouverture
            Heading = Mathf.Atan2(s.x, s.z);

            DropsLeft = Mathf.Max(0, DropsLeft - 1);
            State = FallState.Ready;
            _readyT = hold ? float.PositiveInfinity : JumpDelay >= 0f ? JumpDelay : Cfg.tube.readyHold;
            _hopT = 0f;
            _fuseTargetId = -1;
            _landOnId = -1;
            Hp = Cfg.fall.hp;
            Hits = 0;
            ShieldT = TurboT = DiveT = DiveCd = 0f;
            _iframesT = 0.2f;
            _landQueued = false;
            _critical = false;
            _stuckY0 = float.NaN;
            _stuckTime = 0f;
            _stuckN = 0;
            _fused = false;
            _airT = 0f;
            Raise(FallEventKind.Spawn, _slotPos);
        }

        /// <summary>Saut du plateau vers l'ouverture (arrive au centre en hopTime). La chute commence.</summary>
        public bool Release()
        {
            if (State != FallState.Ready || Motor == null) return false;
            float T = Cfg.tube.hopTime;
            var p = _slotPos;
            // vise SON côté de l'ouverture : deux Gomies qui sautent ensemble ne se percutent pas
            float ds = new Vector2(p.x, p.z).magnitude;
            if (ds < 1e-3f) ds = 1f;
            float k = 1f - Cfg.tube.deckHoleR * 0.5f / ds;
            Body.position = p;
            Body.SetVel(new Vector3(-p.x * k / T, Cfg.tube.hopVy, -p.z * k / T));
            _airT = 0f;
            State = FallState.Falling;
            _d.grab?.Bind(Owner, Motor, View);
            _hopT = T;
            _iframesT = 0.4f;
            View?.SquashKick(0.6f);
            View?.Stretch(0.45f);
            Raise(FallEventKind.Jump, p, 0.55f, fromDeck: true);
            return true;
        }

        // Sur le plateau : tenu sur son emplacement, trépigne d'impatience.
        void HoldOnDeck(float dt)
        {
            var b = Body;
            b.position = _slotPos;
            b.SetVel(Vector3.zero);
            b.angularVelocity = Vector3.zero;
            b.rotation = Quaternion.Euler(0f, (Heading + Mathf.PI) * Mathf.Rad2Deg, 0f);
            _bob += dt;
            float t = _bob + Slot * 0.37f;
            float bob = Mathf.Max(0f, Mathf.Sin(t * 7f)) * 0.16f;
            if (View != null)
            {
                View.Root.position = _slotPos + Vector3.up * bob;
                if (bob == 0f && UnityEngine.Random.value < dt * 2.5f) View.SquashKick(0.12f);
                var st = new GomieAnimState { Mode = GomieAnimMode.Arena, Rotation = b.rotation, Grounded = true };
                View.Tick(dt, in st);
            }
            if (!float.IsPositiveInfinity(_readyT))
            {
                _readyT -= dt;
                if (_readyT <= 0f) Release();
            }
        }

        // ---------- collisions (pendant le pas physique : flags + vitesses) ----------
        void OnCollide(Collider other, float impact, Vector3 normal)
        {
            if (State != FallState.Falling || Motor == null || other == null) return;
            _sinceContact = 0f;
            float sq = Mathf.Clamp(impact * Cfg.fall.impactSquash, 0.18f, 1.7f);
            float f = Mathf.Clamp(impact / 14f, 0.45f, 1.5f);

            if (other.gameObject.layer == Layers.ArenaFloor) { _landQueued = true; return; }

            if (_d.arena != null && _d.arena.TryGetGomie(other, out var g))
            {
                // PRÉCISION : PILE sur un de ses Gomies = fusion automatique
                if (CanLandFuse(g)) { _fuseTargetId = g.Id; _landQueued = true; return; }
                View?.SquashKick(sq * 0.6f);
                Motor.Flip(normal, f * 0.5f);
                if (Body.position.y < DropR + Cfg.landing.groundContactY)
                {
                    _landQueued = true;
                    if (_landOnId < 0) { _landOnId = g.Id; _landOnHostile = g.Owner != Owner || g.Parasite; }
                }
                else Raise(FallEventKind.Bounce, Body.position, 0.55f);
                return;
            }

            if (Other != null && Other.Motor != null && other.attachedRigidbody == Other.Body)
            {
                // les deux Gomies qui tombent se percutent -> FUSION immédiate
                View?.SquashKick(0.45f);
                Motor.Flip(normal, f * 0.6f);
                Raise(FallEventKind.Bounce, Body.position, 0.9f);
                if (Cfg.match.fuseInAir) FuseWith(Other, Body.position);
                return;
            }

            var tag = other.GetComponentInParent<FallObstacle>();
            if (tag == null) return;
            tag.NotifyHit();

            if (tag.Walkable)
            {
                // surface PRATICABLE : aucun dégât, il se pose et marche
                View?.SquashKick(sq * 0.5f);
                Raise(FallEventKind.Bounce, Body.position, 0.18f);
                if (normal.y > 0.25f && Body.Vel().y < 2f)
                    Motor.SetPlatform(new FallPlatform { center = tag.platformCenter, half = tag.platformHalf });
                return;
            }

            // AU MOINDRE CHOC ça culbute
            Motor.Flip(normal, f);
            View?.SquashKick(sq);
            View?.Wobble(0.35f + f * 0.3f);

            if (tag.kind == ObstacleKind.Bumper)
            {
                // rebond franc (restitution > 1, impossible via PhysicsMaterial)
                var v = Body.Vel();
                float vn = Vector3.Dot(v, normal), want = impact * Cfg.fall.bumperRestitution;
                if (vn < want) Body.SetVel(v + normal * (want - vn));
                Raise(FallEventKind.Bounce, Body.position, 1.25f);
                return;
            }
            if (ShieldT > 0f) { Raise(FallEventKind.Bounce, Body.position, 0.8f); return; }
            if (_iframesT > 0f) return;

            _iframesT = Cfg.fall.iframes;
            Hits++;
            // RÈGLE : jamais d'élimination en chute — dégâts ∝ impact réel
            Hp = Mathf.Max(0f, Hp - Cfg.fall.obstacleDmg * f);

            // knockback : normale de contact (repli radial si dégénérée)
            var p = Body.position;
            var n = new Vector2(normal.x, normal.z);
            if (n.magnitude < 0.05f)
            {
                n = new Vector2(p.x - other.transform.position.x, p.z - other.transform.position.z);
                if (n.magnitude < 0.01f) n = new Vector2(p.x, p.z);
                if (n.magnitude < 0.01f) n = Vector2.right;
            }
            n.Normalize();
            var vel = Body.Vel();
            Body.SetVel(new Vector3(
                vel.x + n.x * Cfg.fall.knockOut * f,
                Cfg.fall.knockUp * (0.65f + f * 0.45f),
                vel.z + n.y * Cfg.fall.knockOut * f));

            Raise(FallEventKind.Hit, p, f);
            if (Hp <= 0f && !_critical) { _critical = true; Raise(FallEventKind.Critical, p); }
        }

        /// <summary>Contact par le dessus (ou à l'aplomb) d'un Gomie nourrissable du même camp.</summary>
        bool CanLandFuse(in ArenaGomieInfo g)
        {
            if (g.Owner != Owner || !g.CanFeed || Motor == null) return false;
            var a = Body.position;
            float sum = DropR + (g.Radius > 0f ? g.Radius : DropR);
            float dh = new Vector2(a.x - g.Position.x, a.z - g.Position.z).magnitude;
            return a.y - g.Position.y > sum * 0.25f && dh < sum + Cfg.landing.tolerance;
        }

        // ---------- commandes ----------
        public void Dive()
        {
            if (State != FallState.Falling || DiveCd > 0f || Motor == null) return;
            DiveT = Cfg.fall.diveDuration;
            DiveCd = Cfg.fall.diveCooldown;
            Motor.Dive();
            var v = Body.Vel();
            Body.SetVel(new Vector3(v.x, -Cfg.fall.diveSpeed * 0.85f, v.z));
            View?.Stretch(0.5f);
            Raise(FallEventKind.Jump, Body.position, 0.4f);
        }

        /// <summary>Tap : sur le plateau, saute tout de suite (hors compte à rebours) ; en chute, saut.</summary>
        public bool Jump(float charge = 0f)
        {
            if (State == FallState.Ready) return !float.IsPositiveInfinity(_readyT) && Release();
            if (State != FallState.Falling || Motor == null) return false;
            if (!Motor.Jump(charge, false)) return false;
            Motor.SetPlatform(null);
            View?.SquashKick(0.55f);
            Raise(FallEventKind.Jump, Body.position, 0.5f);
            return true;
        }

        public bool CastShield()
        {
            if (State != FallState.Falling || ShieldT > 0f) return false;
            ShieldT = Cfg.match.shieldDuration;
            return true;
        }

        public bool CastTurbo()
        {
            if (State != FallState.Falling || TurboT > 0f) return false;
            TurboT = Cfg.match.turboDuration;
            return true;
        }

        // ---------- fusion EN VOL ----------
        // Le Gomie né appartient à celui qui a initié le contact ; l'autre
        // perd son lâcher (règle du prototype, à trancher avec le game owner).
        void FuseWith(FallDriver other, Vector3 pos)
        {
            if (other == null || _fused || other._fused) return;
            if (_d.grab != null && (_d.grab.FuseLocked(Owner) || _d.grab.FuseLocked(other.Owner))) return;   // prise en cours
            if (State != FallState.Falling || other.State != FallState.Falling) return;
            // pas pendant le saut du plateau : il faut s'être déjà croisé en chute
            if (_hopT > 0f || other._hopT > 0f || _airT < 1f || other._airT < 1f) return;
            _fused = other._fused = true;
            var at = new Vector3(pos.x, 6f, pos.z);
            int candy = View != null ? View.CandyIndex : -1;
            _d.arena?.Spawn(Owner, Tiers.DropTier + 1, at, Cfg.match.popVy, candy);
            GameEvents.RaiseCameraShake(0.35f);
            Raise(FallEventKind.Fuse, at, 1f, other: other.Owner);
            other.EndFall();
            EndFall();
        }

        /// <summary>Sortie de chute sans atterrissage (fusion en vol, fin de partie).</summary>
        void EndFall()
        {
            _d.grab?.Unbind(Owner);
            if (Motor != null)
            {
                Motor.Hit -= OnCollide;
                var go = Motor.Body ? Motor.Body.gameObject : null;
                Motor.Release();
                if (go) FallTube.DestroySafe(go);
            }
            View?.Dispose();
            View = null;
            Motor = null;
            State = FallState.Cooldown;
            _timer = Cfg.fall.startDelay;
            if (IsLocal && _d.marker) _d.marker.Hide();
        }

        // ---------- mise à jour ----------
        /// <summary>Avant le pas physique (FixedUpdate).</summary>
        public void PreStep(float dt, IFallInput input)
        {
            _iframesT = Mathf.Max(0f, _iframesT - dt);
            ShieldT = Mathf.Max(0f, ShieldT - dt);
            TurboT = Mathf.Max(0f, TurboT - dt);
            DiveT = Mathf.Max(0f, DiveT - dt);
            DiveCd = Mathf.Max(0f, DiveCd - dt);
            _hopT = Mathf.Max(0f, _hopT - dt);
            if (State == FallState.Falling) _airT += dt;
            _sinceContact = Motor != null && Motor.Walking ? 0f : _sinceContact + dt;

            // commandes ponctuelles (tap, double tap)
            if (input != null)
            {
                if (input.ConsumeJump(out float charge)) Jump(charge);
                if (input.ConsumeDive()) Dive();
            }

            if (State != FallState.Falling || Motor == null) return;
            var b = Body;
            var v = b.Vel();
            if (AutoHeading)
            {
                if (new Vector2(v.x, v.z).magnitude > 2f) Heading = Mathf.Atan2(-v.x, -v.z);
            }
            else if (input != null) Heading = input.Heading;

            // pendant le saut du plateau : trajectoire balistique, pas de pilotage
            if (_hopT <= 0f)
            {
                var s = input != null ? input.Steer : Vector2.zero;
                Motor.SetSteer(new Vector3(Mathf.Clamp(s.x, -1f, 1f), 0f, Mathf.Clamp(s.y, -1f, 1f)), dt);
            }
        }

        /// <summary>Après le pas physique et les collisions (WaitForFixedUpdate).</summary>
        public void PostStep(float dt)
        {
            if (State == FallState.Ready && Motor != null) { HoldOnDeck(dt); return; }

            if (State == FallState.Falling && Motor != null)
            {
                var b = Body;
                var p = b.position;
                var v = b.Vel();
                var T = Cfg.tube;

                // plafond de vitesse verticale
                float cap = DiveT > 0f ? Cfg.fall.diveSpeed : TurboT > 0f ? Cfg.fall.turboSpeed : Cfg.fall.maxSpeed;
                if (v.y < -cap) v.y = -cap;

                // murs : plateau / ouverture, tube au-dessus de la sortie, arène dessous
                float r = DropR, deckTop = Cfg.DeckY;
                float d = new Vector2(p.x, p.z).magnitude;
                float holeIn = T.deckHoleR - r - 0.15f;
                bool deckBand = p.y < deckTop + r && p.y > deckTop - 1.2f;
                if (d > holeIn && deckBand && _hopT > 0f && d > T.deckHoleR)
                {
                    // saut en cours, encore au-dessus du plateau : il marche dessus
                    p.y = deckTop + r;
                    if (v.y < 0f) v.y = 0f;
                }
                float maxD = p.y > deckTop - 1.2f && d < T.deckHoleR && _hopT <= 0f
                    ? holeIn
                    : p.y > T.exit
                        ? (p.y > deckTop - 1.2f ? T.deckR : T.radius - r - Cfg.fall.minGapWall)
                        : ArenaRadius - r - 0.15f;
                if (d > maxD && d > 1e-4f)
                {
                    float nx = p.x / d, nz = p.z / d;
                    p.x = nx * maxD;
                    p.z = nz * maxD;
                    float vr = v.x * nx + v.z * nz;
                    if (vr > 0f)
                    {
                        v.x -= vr * nx * Cfg.fall.wallBounce;
                        v.z -= vr * nz * Cfg.fall.wallBounce;
                        if (vr > 3.5f)
                        {
                            View?.SquashKick(Mathf.Min(0.9f, vr * 0.06f));
                            View?.Wobble(0.35f);
                            Motor.Flip(new Vector3(-nx, 0f, -nz), Mathf.Min(1.2f, vr * 0.08f));
                            Raise(FallEventKind.Bounce, p, Mathf.Min(0.8f, vr * 0.05f));
                        }
                    }
                }

                // garde-fou altitude (jamais au-dessus du plateau + saut)
                if (p.y > deckTop + 3f) { p.y = deckTop + 3f; if (v.y > 0f) v.y = 0f; }

                AntiStuck(dt, ref p, ref v);

                // orientation : debout, rotation SEULEMENT sur un choc (moteur Character)
                Motor.StandUp(Heading, dt);

                b.position = p;
                b.SetVel(v);

                if (_landQueued) { Land(); return; }

                if (View != null)
                {
                    View.Root.position = p;
                    View.SetShield(ShieldT > 0f);
                    var st = new GomieAnimState
                    {
                        Mode = GomieAnimMode.Fall,
                        Velocity = v,
                        Speed01 = Mathf.Clamp01(Mathf.Abs(v.y) / Cfg.fall.diveSpeed),
                        Rotation = b.rotation,
                        Dive = DiveT > 0f,
                        Walking = Motor.Walking,
                        Hit = Motor.HitStunned,
                    };
                    View.Tick(dt, in st);
                }

                UpdateMarker(p, v, r);
                return;
            }

            // cooldown : relance (jamais d'état « mort »)
            if (State == FallState.Cooldown)
            {
                _timer -= dt;
                if (_timer <= 0f) { State = FallState.Idle; TrySpawn(); }
            }
        }

        float ArenaRadius => _d.arena != null ? _d.arena.Radius : 13f;

        // anti-coincement : stagnation d'ALTITUDE
        void AntiStuck(float dt, ref Vector3 p, ref Vector3 v)
        {
            if (float.IsNaN(_stuckY0) || p.y < _stuckY0 - 2.5f)
            {
                _stuckY0 = p.y;
                _stuckTime = 0f;
                _stuckN = 0;
                return;
            }
            _stuckTime += dt;
            if (_stuckTime <= 1.5f) return;
            _stuckTime = 0f;
            _stuckN++;
            if (_stuckN >= 2)
            {
                // éjection franche : 5 u sous le dernier point de progrès
                _stuckN = 0;
                p.y = Mathf.Max(Cfg.tube.obstacleMinY - 2f, _stuckY0 - 5f);
                v = new Vector3(0f, -Cfg.fall.maxSpeed, 0f);
                Motor.SetPlatform(null);
                Raise(FallEventKind.Hit, p, 0.5f);
            }
            else
            {
                float rl = new Vector2(p.x, p.z).magnitude;
                if (rl > 0.4f) { v.x = p.x / rl * 8f; v.z = p.z / rl * 8f; }
                else
                {
                    float aa = UnityEngine.Random.value * Mathf.PI * 2f;
                    v.x = Mathf.Cos(aa) * 8f; v.z = Mathf.Sin(aa) * 8f;
                }
                if (v.y > -7f) v.y = -7f;
            }
        }

        // marqueur d'atterrissage (joueur) : doré si la trajectoire vise une cible
        void UpdateMarker(Vector3 p, Vector3 v, float r)
        {
            float g = -Physics.gravity.y;
            if (g < 1f) g = 30f;
            float disc = v.y * v.y + 2f * g * Mathf.Max(0f, p.y - r);
            float t = disc > 0f ? (v.y + Mathf.Sqrt(disc)) / g : 0f;
            float mx = p.x + v.x * t, mz = p.z + v.z * t;
            float md = new Vector2(mx, mz).magnitude, lim = ArenaRadius - r;
            if (md > lim) { mx = mx / md * lim; mz = mz / md * lim; }
            PredictedLanding = new Vector3(mx, 0f, mz);
            LockOn = _d.arena != null && _d.arena.TargetAt(Owner, mx, mz, r, out _);
            if (IsLocal && _d.marker)
            {
                if (LockOn) _d.marker.Set(PredictedLanding, r * 3.6f, Cfg.gold);
                else _d.marker.Set(PredictedLanding, r * 2.6f, Cfg.youColor);
            }
        }

        void Land()
        {
            var b = Body;
            bool perfect = Hits == 0;
            _d.grab?.Unbind(Owner);
            Motor.Hit -= OnCollide;
            var pos = b.position;
            var vel = b.Vel();
            float landVy = Mathf.Abs(vel.y);

            // juice : GROS squash ∝ vitesse, il trébuche DANS le sens de sa course
            View?.SquashKick(Mathf.Min(2.2f, 0.9f + landVy * Cfg.fall.landSquash * 6f));
            View?.Wobble(0.8f);
            float hs = new Vector2(vel.x, vel.z).magnitude;
            float k = Mathf.Min(4f, hs * 0.3f) / (hs > 1e-4f ? hs : 1f);
            b.angularVelocity = new Vector3(vel.z * k, 0f, -vel.x * k);
            GameEvents.RaiseCameraShake(perfect ? 0.3f : 0.16f);
            View?.SetShield(false);
            View?.SetHp(1f);

            // chute PILE (contact par le dessus) ou contact latéral adverse/parasite
            int hitId = _fuseTargetId >= 0 ? _fuseTargetId : (_landOnId >= 0 && _landOnHostile ? _landOnId : -1);
            var motor = Motor;
            var view = View;
            motor.SetPlatform(null);
            motor.Release();
            var landing = _d.arena != null
                ? _d.arena.LandDrop(Owner, b, view, hitId)
                : new LandingResult { Kind = LandingKind.Miss, Tier = Tiers.DropTier };
            bool fused = landing.Kind == LandingKind.Hit;
            if (fused) GameEvents.RaiseCameraShake(0.3f);
            if (perfect) _d.arena?.SpawnTwin(Owner, pos);

            GameEvents.RaiseGomieLanded(Owner, landing.Tier, pos);
            var e = Make(FallEventKind.Landed, pos, Mathf.Clamp01(landVy / Cfg.fall.diveSpeed));
            e.Perfect = perfect;
            e.Fused = fused;
            e.Landing = landing.Kind;
            e.Tier = landing.Tier;
            e.Streak = landing.Streak;
            Event?.Invoke(e);

            _fuseTargetId = _landOnId = -1;
            Motor = null;
            View = null;
            State = FallState.Cooldown;
            // pénalité de récupération si l'intégrité a atteint zéro
            _timer = Hp <= 0f ? Cfg.fall.deadDelay : Cfg.fall.startDelay;
            if (IsLocal && _d.marker) _d.marker.Hide();
        }

        /// <summary>Nouvelle partie : détruit le Gomie en cours, remet les lâchers à zéro.</summary>
        public void Reset()
        {
            _d.grab?.Unbind(Owner);
            if (Motor != null)
            {
                Motor.Hit -= OnCollide;
                var go = Motor.Body ? Motor.Body.gameObject : null;
                Motor.Release();
                if (go) FallTube.DestroySafe(go);
            }
            View?.Dispose();
            Motor = null;
            View = null;
            State = FallState.Idle;
            _timer = _readyT = _hopT = 0f;
            _fuseTargetId = _landOnId = -1;
            DropsLeft = DropsMax = Cfg.match.fallsPerPlayer;
            if (IsLocal && _d.marker) _d.marker.Hide();
        }

        // ---------- événements ----------
        FallEvent Make(FallEventKind kind, Vector3 pos, float strength = 1f) => new FallEvent
        {
            Kind = kind, Owner = Owner, Position = pos, Strength = strength, Hp = Hp, DropsLeft = DropsLeft,
        };

        void Raise(FallEventKind kind, Vector3 pos = default, float strength = 1f, bool fromDeck = false, Owner other = default)
        {
            if (Event == null) return;
            var e = Make(kind, pos, strength);
            e.FromDeck = fromDeck;
            e.Other = other;
            Event(e);
        }

        internal void RaiseGrab(bool start) => Raise(start ? FallEventKind.Grab : FallEventKind.GrabRelease, Body ? Body.position : default);
    }
}
