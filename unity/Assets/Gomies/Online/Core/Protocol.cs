// ============================================================
// GOMIES — Protocole du duel en ligne (binaire, petit-boutiste).
// Un paquet = [version u8][type u8][champs du type]. Même code côté
// client (Unity), serveur (server/) et serveur simulé : rien d'autre
// ne lit ou n'écrit ces octets.
//   C = client, S = relais (salle du serveur), A = hôte, B = invité.
// ============================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Gomies.Core;

namespace Gomies.Online
{
    public enum PacketKind : byte
    {
        Hello = 1,      // C→S  matchId, roomToken
        Welcome = 2,    // S→C  siège, adversaire présent, heure serveur
        Peer = 3,       // S→C  l'adversaire est (dé)connecté
        Ping = 4,       // C→S  heure client
        Pong = 5,       // S→C  heure client renvoyée + heure serveur
        Ready = 6,      // C→S  scène prête
        Start = 7,      // S→C  heure serveur du GO commun
        Land = 10,      // B→A  atterrissage de la chute de l'invité
        Merge = 11,     // B→A  fusion demandée
        Drag = 12,      // B→A  glisser
        Cast = 13,      // B→A  sort lancé (emplacement)
        Ghost = 14,     // A↔B  position du Gomie en chute (affichage de l'adversaire)
        Snapshot = 20,  // A→B  état de l'arène
        Event = 21,     // A→B  événement de jeu (score, fusion…) : la réplique le rejoue en GameEvents
        End = 22,       // A→B  fin décidée par l'hôte
        Forfeit = 23,   // C→S→pair  abandon
        Report = 30,    // C→S  rapport de fin (anti-triche)
        Verdict = 31,   // S→C  verdict de l'arbitre
        Error = 40,     // S→C  refus (jeton invalide, salle fermée…)
        Bye = 41,
    }

    /// <summary>Types d'événements rejoués chez l'invité (miroir de GameEvents).</summary>
    public enum DuelEventKind : byte
    {
        Landed = 0,
        Spawned = 1,
        Merged = 2,
        Died = 3,
        Score = 4,
        /// <summary>Statistique (value = MatchStat) : chute parfaite, élimination, pad, bonus.</summary>
        Stat = 5,
    }

    public struct V3
    {
        public float x, y, z;
        public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public override string ToString() => $"({x:0.##}, {y:0.##}, {z:0.##})";
    }

    /// <summary>Événement de partie, journalisé par l'hôte et observé par le relais (base de l'arbitrage).</summary>
    public struct DuelEvent
    {
        /// <summary>Temps de partie (s depuis le GO).</summary>
        public float t;
        public DuelEventKind kind;
        public DuelSeat seat;
        public byte tier;
        /// <summary>Points (Score), MatchStat (Stat), quantité (Stat Damage ×10).</summary>
        public int value;
        public V3 pos;
    }

    /// <summary>Paquet décodé. Seuls les champs du type sont significatifs.</summary>
    public sealed class DuelPacket
    {
        public const byte Version = 1;

        public PacketKind kind;
        // Hello / Error / End.reason
        public string matchId = "", token = "", text = "";
        // Welcome / Peer
        public DuelSeat seat;
        public bool flag;
        // horloges (ms)
        public long clientTime, serverTime;
        // Land
        public NetLanding landing;
        // Merge / Drag
        public int idA, idB;
        public NetDragPhase dragPhase;
        public float x, z;
        // Cast
        public byte slot;
        // Ghost
        public V3 pos;
        public float heading;
        public MatchPhase phase;
        // Snapshot
        public uint tick;
        public float arenaTime;
        public readonly List<NetGomie> gomies = new List<NetGomie>();
        // Event
        public DuelEvent ev;
        // End / Verdict
        public int scoreA, scoreB;
        public DuelVerdict verdict;
        // Report
        public DuelReport report;

        public override string ToString() => kind.ToString();

        // ---- fabriques ----
        public static DuelPacket Hello(string matchId, string token) => new DuelPacket { kind = PacketKind.Hello, matchId = matchId, token = token };
        public static DuelPacket Ping(long now) => new DuelPacket { kind = PacketKind.Ping, clientTime = now };
        public static DuelPacket Ready() => new DuelPacket { kind = PacketKind.Ready };
        public static DuelPacket Land(NetLanding l) => new DuelPacket { kind = PacketKind.Land, landing = l };
        public static DuelPacket MergeReq(int a, int b) => new DuelPacket { kind = PacketKind.Merge, idA = a, idB = b };
        public static DuelPacket DragReq(NetDragPhase ph, int id, float x, float z, int releasedOn) =>
            new DuelPacket { kind = PacketKind.Drag, dragPhase = ph, idA = id, x = x, z = z, idB = releasedOn };
        public static DuelPacket CastReq(int slot) => new DuelPacket { kind = PacketKind.Cast, slot = (byte)slot };
        public static DuelPacket GhostOf(V3 p, float heading, MatchPhase phase) => new DuelPacket { kind = PacketKind.Ghost, pos = p, heading = heading, phase = phase };
        public static DuelPacket EventOf(DuelEvent e) => new DuelPacket { kind = PacketKind.Event, ev = e };
        public static DuelPacket EndOf(DuelSeat winner, string reason, int a, int b) =>
            new DuelPacket { kind = PacketKind.End, seat = winner, text = reason ?? "", scoreA = a, scoreB = b };
        public static DuelPacket ForfeitNow() => new DuelPacket { kind = PacketKind.Forfeit };
        public static DuelPacket ReportOf(DuelReport r) => new DuelPacket { kind = PacketKind.Report, report = r };
        public static DuelPacket Fail(string why) => new DuelPacket { kind = PacketKind.Error, text = why };
    }

    /// <summary>Encodage/décodage binaire. Lève FormatException sur un paquet invalide (le relais ferme alors la connexion).</summary>
    public static class PacketCodec
    {
        public const int MaxGomies = 64;
        public const int MaxString = 256;
        public const int MaxEvents = 4096;

        public static byte[] Encode(DuelPacket p)
        {
            using var ms = new MemoryStream(64);
            using var w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write(DuelPacket.Version);
            w.Write((byte)p.kind);
            switch (p.kind)
            {
                case PacketKind.Hello: Str(w, p.matchId); Str(w, p.token); break;
                case PacketKind.Welcome: w.Write((byte)p.seat); w.Write(p.flag); w.Write(p.serverTime); break;
                case PacketKind.Peer: w.Write(p.flag); break;
                case PacketKind.Ping: w.Write(p.clientTime); break;
                case PacketKind.Pong: w.Write(p.clientTime); w.Write(p.serverTime); break;
                case PacketKind.Start: w.Write(p.serverTime); break;
                case PacketKind.Land: WriteLanding(w, p.landing); break;
                case PacketKind.Merge: w.Write(p.idA); w.Write(p.idB); break;
                case PacketKind.Drag: w.Write((byte)p.dragPhase); w.Write(p.idA); w.Write(p.x); w.Write(p.z); w.Write(p.idB); break;
                case PacketKind.Cast: w.Write(p.slot); break;
                case PacketKind.Ghost: V(w, p.pos); w.Write(p.heading); w.Write((byte)p.phase); break;
                case PacketKind.Snapshot:
                    w.Write(p.tick); w.Write(p.arenaTime);
                    int n = Math.Min(p.gomies.Count, MaxGomies);
                    w.Write((byte)n);
                    for (int i = 0; i < n; i++) WriteGomie(w, p.gomies[i]);
                    break;
                case PacketKind.Event: WriteEvent(w, p.ev); break;
                case PacketKind.End: w.Write((byte)p.seat); Str(w, p.text); w.Write(p.scoreA); w.Write(p.scoreB); break;
                case PacketKind.Report: WriteReport(w, p.report ?? new DuelReport()); break;
                case PacketKind.Verdict: WriteVerdict(w, p.verdict ?? new DuelVerdict()); break;
                case PacketKind.Error: Str(w, p.text); break;
                case PacketKind.Ready:
                case PacketKind.Forfeit:
                case PacketKind.Bye:
                    break;
                default: throw new ArgumentException("Type de paquet inconnu : " + p.kind);
            }
            w.Flush();
            return ms.ToArray();
        }

        public static DuelPacket Decode(byte[] data) => Decode(data, 0, data?.Length ?? 0);

        public static DuelPacket Decode(byte[] data, int offset, int count)
        {
            if (data == null || count < 2) throw new FormatException("Paquet trop court");
            try
            {
                using var ms = new MemoryStream(data, offset, count, false);
                using var r = new BinaryReader(ms, Encoding.UTF8);
                byte version = r.ReadByte();
                if (version != DuelPacket.Version) throw new FormatException("Version de protocole " + version + " (attendue " + DuelPacket.Version + ")");
                var p = new DuelPacket { kind = (PacketKind)r.ReadByte() };
                switch (p.kind)
                {
                    case PacketKind.Hello: p.matchId = Str(r); p.token = Str(r); break;
                    case PacketKind.Welcome: p.seat = Seat(r); p.flag = r.ReadBoolean(); p.serverTime = r.ReadInt64(); break;
                    case PacketKind.Peer: p.flag = r.ReadBoolean(); break;
                    case PacketKind.Ping: p.clientTime = r.ReadInt64(); break;
                    case PacketKind.Pong: p.clientTime = r.ReadInt64(); p.serverTime = r.ReadInt64(); break;
                    case PacketKind.Start: p.serverTime = r.ReadInt64(); break;
                    case PacketKind.Land: p.landing = ReadLanding(r); break;
                    case PacketKind.Merge: p.idA = r.ReadInt32(); p.idB = r.ReadInt32(); break;
                    case PacketKind.Drag:
                        p.dragPhase = (NetDragPhase)r.ReadByte();
                        if (p.dragPhase > NetDragPhase.End) throw new FormatException("Phase de glisser invalide");
                        p.idA = r.ReadInt32(); p.x = F(r); p.z = F(r); p.idB = r.ReadInt32();
                        break;
                    case PacketKind.Cast: p.slot = r.ReadByte(); break;
                    case PacketKind.Ghost: p.pos = V(r); p.heading = F(r); p.phase = (MatchPhase)r.ReadByte(); break;
                    case PacketKind.Snapshot:
                        p.tick = r.ReadUInt32(); p.arenaTime = F(r);
                        int n = r.ReadByte();
                        if (n > MaxGomies) throw new FormatException("Trop de Gomies");
                        for (int i = 0; i < n; i++) p.gomies.Add(ReadGomie(r));
                        break;
                    case PacketKind.Event: p.ev = ReadEvent(r); break;
                    case PacketKind.End: p.seat = Seat(r); p.text = Str(r); p.scoreA = r.ReadInt32(); p.scoreB = r.ReadInt32(); break;
                    case PacketKind.Report: p.report = ReadReport(r); break;
                    case PacketKind.Verdict: p.verdict = ReadVerdict(r); break;
                    case PacketKind.Error: p.text = Str(r); break;
                    case PacketKind.Ready:
                    case PacketKind.Forfeit:
                    case PacketKind.Bye:
                        break;
                    default: throw new FormatException("Type de paquet inconnu : " + (byte)p.kind);
                }
                if (ms.Position != ms.Length) throw new FormatException("Octets en trop");
                return p;
            }
            catch (EndOfStreamException) { throw new FormatException("Paquet tronqué"); }
        }

        // ---- types composés ----
        static void WriteLanding(BinaryWriter w, NetLanding l)
        {
            w.Write((byte)l.kind); w.Write((byte)l.owner); w.Write((byte)l.tier);
            w.Write(l.x); w.Write(l.y); w.Write(l.z); w.Write(l.vx); w.Write(l.vy); w.Write(l.vz);
            w.Write(l.hitId); w.Write((sbyte)Math.Max(-1, Math.Min(127, l.candy)));
        }

        static NetLanding ReadLanding(BinaryReader r) => new NetLanding
        {
            kind = LandingKindOf(r.ReadByte()), owner = OwnerOf(r.ReadByte()), tier = TierOf(r.ReadByte()),
            x = F(r), y = F(r), z = F(r), vx = F(r), vy = F(r), vz = F(r),
            hitId = r.ReadInt32(), candy = r.ReadSByte(),
        };

        static void WriteGomie(BinaryWriter w, NetGomie g)
        {
            w.Write(g.id); w.Write((byte)g.owner); w.Write(g.tier); w.Write(g.candy); w.Write((byte)g.flags);
            w.Write(g.x); w.Write(g.y); w.Write(g.z);
            // vitesses et vie en demi-précision suffisante (centièmes)
            w.Write(Q(g.vx)); w.Write(Q(g.vy)); w.Write(Q(g.vz));
            w.Write((byte)Math.Round(Clamp01(g.hp) * 255f));
        }

        static NetGomie ReadGomie(BinaryReader r) => new NetGomie
        {
            id = r.ReadInt32(), owner = OwnerOf(r.ReadByte()), tier = (byte)TierOf(r.ReadByte()), candy = r.ReadByte(),
            flags = (NetGomieFlags)r.ReadByte(),
            x = F(r), y = F(r), z = F(r),
            vx = r.ReadInt16() / 100f, vy = r.ReadInt16() / 100f, vz = r.ReadInt16() / 100f,
            hp = r.ReadByte() / 255f,
        };

        static void WriteEvent(BinaryWriter w, DuelEvent e)
        {
            w.Write(e.t); w.Write((byte)e.kind); w.Write((byte)e.seat); w.Write(e.tier); w.Write(e.value); V(w, e.pos);
        }

        static DuelEvent ReadEvent(BinaryReader r)
        {
            var e = new DuelEvent { t = F(r), kind = (DuelEventKind)r.ReadByte(), seat = Seat(r), tier = (byte)TierOf(r.ReadByte()), value = r.ReadInt32(), pos = V(r) };
            if (e.kind > DuelEventKind.Stat) throw new FormatException("Événement inconnu");
            return e;
        }

        static void WriteReport(BinaryWriter w, DuelReport rep)
        {
            Str(w, rep.matchId); w.Write((byte)rep.seat); w.Write((byte)rep.winner); Str(w, rep.reason);
            w.Write(rep.scoreA); w.Write(rep.scoreB); w.Write(rep.duration); w.Write(rep.eventCount); w.Write(rep.eventsHash);
            w.Write(rep.perfects); w.Write(rep.kills); w.Write(rep.dmg); w.Write(rep.pads); w.Write(rep.bonus);
            int n = Math.Min(rep.events.Count, MaxEvents);
            w.Write((ushort)n);
            for (int i = 0; i < n; i++) WriteEvent(w, rep.events[i]);
        }

        static DuelReport ReadReport(BinaryReader r)
        {
            var rep = new DuelReport
            {
                matchId = Str(r), seat = Seat(r), winner = Seat(r), reason = Str(r),
                scoreA = r.ReadInt32(), scoreB = r.ReadInt32(), duration = F(r), eventCount = r.ReadInt32(), eventsHash = r.ReadUInt32(),
                perfects = r.ReadInt32(), kills = r.ReadInt32(), dmg = F(r), pads = r.ReadInt32(), bonus = r.ReadInt32(),
            };
            int n = r.ReadUInt16();
            if (n > MaxEvents) throw new FormatException("Journal trop long");
            for (int i = 0; i < n; i++) rep.events.Add(ReadEvent(r));
            return rep;
        }

        static void WriteVerdict(BinaryWriter w, DuelVerdict v)
        {
            Str(w, v.matchId); w.Write((byte)v.status); w.Write((byte)v.winner); Str(w, v.reason);
            w.Write(v.scoreA); w.Write(v.scoreB); Str(w, v.note);
        }

        static DuelVerdict ReadVerdict(BinaryReader r) => new DuelVerdict
        {
            matchId = Str(r), status = (VerdictStatus)r.ReadByte(), winner = Seat(r), reason = Str(r),
            scoreA = r.ReadInt32(), scoreB = r.ReadInt32(), note = Str(r),
        };

        // ---- primitives ----
        static void Str(BinaryWriter w, string s)
        {
            s ??= "";
            if (s.Length > MaxString) s = s.Substring(0, MaxString);
            w.Write(s);
        }

        static string Str(BinaryReader r)
        {
            var s = r.ReadString();
            if (s.Length > MaxString) throw new FormatException("Texte trop long");
            return s;
        }

        static void V(BinaryWriter w, V3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static V3 V(BinaryReader r) => new V3(F(r), F(r), F(r));

        /// <summary>Flottant fini obligatoire (un NaN pourrait faire sortir un Gomie de la cuvette chez l'hôte).</summary>
        static float F(BinaryReader r)
        {
            float f = r.ReadSingle();
            if (float.IsNaN(f) || float.IsInfinity(f)) throw new FormatException("Nombre invalide");
            return f;
        }

        static short Q(float v) => (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, Math.Round(v * 100f)));
        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static DuelSeat Seat(BinaryReader r)
        {
            byte b = r.ReadByte();
            if (b > 1) throw new FormatException("Siège invalide");
            return (DuelSeat)b;
        }

        static Owner OwnerOf(byte b)
        {
            if (b > 1) throw new FormatException("Camp invalide");
            return (Owner)b;
        }

        static NetLandingKind LandingKindOf(byte b)
        {
            if (b > (byte)NetLandingKind.Twin) throw new FormatException("Atterrissage inconnu");
            return (NetLandingKind)b;
        }

        static int TierOf(byte b)
        {
            if (b >= Tiers.Count) throw new FormatException("Palier invalide");
            return b;
        }
    }
}
