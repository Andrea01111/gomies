using System;
using System.Collections.Generic;
using Gomies.Core;
using NUnit.Framework;

namespace Gomies.Online.Tests
{
    public class ProtocolTests
    {
        static DuelPacket RoundTrip(DuelPacket p) => PacketCodec.Decode(PacketCodec.Encode(p));

        [Test]
        public void EveryPacket_RoundTrips()
        {
            var h = RoundTrip(DuelPacket.Hello("m_1", "0.abc"));
            Assert.AreEqual(PacketKind.Hello, h.kind);
            Assert.AreEqual("m_1", h.matchId);
            Assert.AreEqual("0.abc", h.token);

            var l = RoundTrip(DuelPacket.Land(new NetLanding { kind = NetLandingKind.Twin, owner = Owner.Ai, tier = 2, x = 1.5f, y = 2f, z = -3f, vx = 1, vy = -6, vz = 0.5f, hitId = 42, candy = 3 })).landing;
            Assert.AreEqual(NetLandingKind.Twin, l.kind);
            Assert.AreEqual(Owner.Ai, l.owner);
            Assert.AreEqual(2, l.tier);
            Assert.AreEqual(-3f, l.z);
            Assert.AreEqual(42, l.hitId);
            Assert.AreEqual(3, l.candy);

            var snap = new DuelPacket { kind = PacketKind.Snapshot, tick = 9, arenaTime = 12.5f };
            snap.gomies.Add(new NetGomie { id = 7, owner = Owner.You, tier = 3, candy = 2, flags = NetGomieFlags.Shield, x = 1, y = 0.5f, z = -2, vx = 1.234f, hp = 0.5f });
            var s = RoundTrip(snap);
            Assert.AreEqual(9u, s.tick);
            Assert.AreEqual(1, s.gomies.Count);
            Assert.AreEqual(7, s.gomies[0].id);
            Assert.AreEqual(NetGomieFlags.Shield, s.gomies[0].flags);
            Assert.AreEqual(1.23f, s.gomies[0].vx, 0.011f);
            Assert.AreEqual(0.5f, s.gomies[0].hp, 0.01f);

            var e = RoundTrip(DuelPacket.EventOf(new DuelEvent { t = 3.2f, kind = DuelEventKind.Merged, seat = DuelSeat.B, tier = 4, value = 0 })).ev;
            Assert.AreEqual(DuelEventKind.Merged, e.kind);
            Assert.AreEqual(DuelSeat.B, e.seat);
            Assert.AreEqual(4, e.tier);

            var rep = new DuelReport { matchId = "m", seat = DuelSeat.B, winner = DuelSeat.A, reason = "SCORE", scoreA = 10, scoreB = 4, eventCount = 1, eventsHash = 99 };
            rep.events.Add(new DuelEvent { t = 1, kind = DuelEventKind.Score, seat = DuelSeat.A, value = 4 });
            var r = RoundTrip(DuelPacket.ReportOf(rep)).report;
            Assert.AreEqual(10, r.scoreA);
            Assert.AreEqual(99u, r.eventsHash);
            Assert.AreEqual(1, r.events.Count);

            var v = RoundTrip(new DuelPacket { kind = PacketKind.Verdict, verdict = new DuelVerdict { matchId = "m", status = VerdictStatus.Rejected, winner = DuelSeat.B, note = "x" } }).verdict;
            Assert.AreEqual(VerdictStatus.Rejected, v.status);
            Assert.AreEqual("x", v.note);

            foreach (var k in new[] { PacketKind.Ready, PacketKind.Forfeit, PacketKind.Bye })
                Assert.AreEqual(k, RoundTrip(new DuelPacket { kind = k }).kind);
            Assert.AreEqual(123L, RoundTrip(DuelPacket.Ping(123)).clientTime);
            Assert.AreEqual(5, RoundTrip(DuelPacket.CastReq(5)).slot);
            var d = RoundTrip(DuelPacket.DragReq(NetDragPhase.End, 3, 1, 2, 4));
            Assert.AreEqual(NetDragPhase.End, d.dragPhase);
            Assert.AreEqual(4, d.idB);
        }

        [Test]
        public void HostileBytes_AreRejected()
        {
            var good = PacketCodec.Encode(DuelPacket.Land(new NetLanding { tier = 0, hitId = -1 }));
            // NaN dans une coordonnée
            var nan = (byte[])good.Clone();
            BitConverter.GetBytes(float.NaN).CopyTo(nan, 5);
            Assert.Throws<FormatException>(() => PacketCodec.Decode(nan));
            // palier hors barème
            var tier = (byte[])good.Clone();
            tier[4] = 9;
            Assert.Throws<FormatException>(() => PacketCodec.Decode(tier));
            // tronqué, version inconnue, type inconnu, octets en trop
            Assert.Throws<FormatException>(() => PacketCodec.Decode(good, 0, good.Length - 3));
            var ver = (byte[])good.Clone(); ver[0] = 99;
            Assert.Throws<FormatException>(() => PacketCodec.Decode(ver));
            Assert.Throws<FormatException>(() => PacketCodec.Decode(new byte[] { DuelPacket.Version, 200 }));
            var extra = new byte[good.Length + 1]; good.CopyTo(extra, 0);
            Assert.Throws<FormatException>(() => PacketCodec.Decode(extra));
        }
    }

    public class SyncToolsTests
    {
        [Test]
        public void ClockSync_KeepsLowestRttSample()
        {
            var c = new ClockSync();
            // serveur en avance de 5000 ms ; aller-retour 100 puis 20 puis 300 ms
            c.OnPong(1000, 1000 + 5000 + 50, 1100);
            c.OnPong(2000, 2000 + 5000 + 10, 2020);
            c.OnPong(3000, 3000 + 5000 + 250, 3300);
            Assert.AreEqual(5000, c.Offset, 1);
            Assert.AreEqual(300, c.RttMs);
            Assert.AreEqual(9000 - 5000, c.ToLocal(9000), 1);
        }

        [Test]
        public void SeatMap_MirrorsGuestAndMapsOwners()
        {
            var host = new SeatMap(DuelSeat.A);
            var guest = new SeatMap(DuelSeat.B);
            Assert.AreEqual(DuelSeat.A, host.SeatOf(Owner.You));
            Assert.AreEqual(DuelSeat.B, guest.SeatOf(Owner.You));
            Assert.AreEqual(Owner.Ai, guest.OwnerOf(DuelSeat.A));
            var p = guest.ToWire(new V3(1, 2, 3));
            Assert.AreEqual(-1f, p.x); Assert.AreEqual(2f, p.y); Assert.AreEqual(-3f, p.z);
            Assert.AreEqual(1f, guest.FromWire(p).x);
            Assert.AreEqual(1f, host.ToWire(new V3(1, 2, 3)).x);
            // un Gomie de l'hôte (son camp You = siège A) est un Gomie adverse chez l'invité
            var g = guest.FromWire(host.ToWire(new NetGomie { owner = Owner.You, x = 2 }));
            Assert.AreEqual(Owner.Ai, g.owner);
            Assert.AreEqual(-2f, g.x);
        }

        [Test]
        public void SnapshotBuffer_InterpolatesInThePast_ThenExtrapolatesBriefly()
        {
            var b = new SnapshotBuffer { DelayMs = 100, MaxExtrapolationMs = 100 };
            var outList = new List<NetGomie>();
            Assert.IsFalse(b.Sample(0, outList, out _));
            b.Add(1, 1000, 0f, new[] { new NetGomie { id = 1, x = 0f } });
            b.Add(2, 1100, 0.1f, new[] { new NetGomie { id = 1, x = 10f, vx = 100f }, new NetGomie { id = 2, x = 5f } });
            Assert.IsFalse(b.Add(2, 1150, 0.1f, new NetGomie[0]), "doublon ignoré");
            Assert.IsTrue(b.Sample(1150, outList, out float t)); // affiche l'état de 1050 : moitié du chemin
            Assert.AreEqual(2, outList.Count);
            Assert.AreEqual(5f, outList.Find(g => g.id == 1).x, 1e-3);
            Assert.AreEqual(0.05f, t, 1e-4);
            b.Sample(1300, outList, out _); // 1200 : 100 ms après le dernier → extrapolation bornée
            Assert.AreEqual(10f + 100f * 0.1f, outList.Find(g => g.id == 1).x, 1e-3);
            b.Sample(5000, outList, out _);
            Assert.AreEqual(20f, outList.Find(g => g.id == 1).x, 1e-3, "extrapolation plafonnée");
        }
    }
}
