using System.Collections.Generic;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.Spawners;

namespace Towerfall.Tests
{
    /// <summary>Pure respawn bookkeeping: reservations, FIFO queue and the selection rule (no scene, no physics).</summary>
    public class RespawnReservationTests
    {
        sealed class Pad { public readonly string Name; public Pad(string n) => Name = n; public override string ToString() => Name; }

        static readonly Pad A = new("A"), B = new("B"), C = new("C");

        // ------------------------------------------------------------------ reservations

        [Test]
        public void APlayer_CannotReserveTwoPlatforms()
        {
            var r = new SpawnReservations<Pad>();
            Assert.IsTrue(r.TryReserve(1, A, 0f));
            Assert.IsFalse(r.TryReserve(1, B, 0f), "one reservation per player");
            Assert.IsTrue(r.TryReserve(1, A, 5f), "its own platform again: still its own");
            Assert.IsTrue(r.TryGetPlatform(1, out var p)); Assert.AreSame(A, p);
            Assert.IsFalse(r.IsReserved(B));
            Assert.AreEqual(1, r.Count);
        }

        [Test]
        public void TwoPlayers_CannotReserveTheSamePlatform()
        {
            var r = new SpawnReservations<Pad>();
            Assert.IsTrue(r.TryReserve(1, A, 0f));
            Assert.IsFalse(r.TryReserve(2, A, 0f), "one player per platform");
            Assert.IsTrue(r.IsReservedByOther(A, 2));
            Assert.IsFalse(r.IsReservedByOther(A, 1), "not 'other' for its holder");
            Assert.IsTrue(r.TryReserve(2, B, 0f));
            Assert.IsTrue(r.TryGetHolder(A, out ulong h)); Assert.AreEqual(1UL, h);
            Assert.IsFalse(r.TryReserve(0, C, 0f), "0 is not a player");
        }

        [Test]
        public void Release_ByPlayer_FreesItsPlatformOnly()
        {
            var r = new SpawnReservations<Pad>();
            r.TryReserve(1, A, 0f); r.TryReserve(2, B, 0f);
            Assert.IsTrue(r.Release(1));
            Assert.IsFalse(r.Release(1), "already released");
            Assert.IsFalse(r.IsReserved(A));
            Assert.IsTrue(r.IsReserved(B));
            Assert.IsTrue(r.TryReserve(3, A, 1f), "another player can now take it");
        }

        [Test]
        public void Release_ByPlatform_ReportsAndFreesItsHolder()
        {
            var r = new SpawnReservations<Pad>();
            r.TryReserve(7, A, 0f);
            Assert.IsTrue(r.ReleasePlatform(A, out ulong who));
            Assert.AreEqual(7UL, who);
            Assert.IsFalse(r.TryGetPlatform(7, out _));
            Assert.IsFalse(r.ReleasePlatform(A, out _));
            Assert.IsTrue(r.TryReserve(7, B, 0f), "the player is free to reserve again");
        }

        [Test]
        public void SafetyExpiry_ReleasesOnlyTheOldReservations()
        {
            var r = new SpawnReservations<Pad>();
            r.TryReserve(1, A, 0f);
            r.TryReserve(2, B, 15f);
            var expired = new List<ulong>();
            r.ExpireOlderThan(19f, 20f, expired);
            Assert.IsEmpty(expired, "19 s < 20 s: kept, even though it is long");
            r.ExpireOlderThan(21f, 20f, expired);
            CollectionAssert.AreEqual(new ulong[] { 1 }, expired);
            Assert.IsFalse(r.IsReserved(A));
            Assert.IsTrue(r.IsReserved(B));
        }

        // -------------------------------------------------------------------------- queue

        [Test]
        public void Queue_IsFifoPerTeam_AndTeamsAreIndependent()
        {
            var q = new RespawnQueue();
            Assert.IsTrue(q.Enqueue(1, Team.Red));
            Assert.IsTrue(q.Enqueue(2, Team.Blue));
            Assert.IsTrue(q.Enqueue(3, Team.Red));
            Assert.IsFalse(q.Enqueue(1, Team.Red), "already queued: keeps its place");
            Assert.AreEqual(2, q.Count(Team.Red));
            Assert.AreEqual(1, q.Count(Team.Blue));
            Assert.IsTrue(q.TryPeek(Team.Red, out ulong head)); Assert.AreEqual(1UL, head);
            Assert.AreEqual(1, q.PositionOf(3));
            Assert.IsTrue(q.TryPeek(Team.Blue, out head)); Assert.AreEqual(2UL, head);

            q.Remove(1);                                    // served
            Assert.IsTrue(q.TryPeek(Team.Red, out head)); Assert.AreEqual(3UL, head, "next in arrival order");
            Assert.IsTrue(q.TryPeek(Team.Blue, out head)); Assert.AreEqual(2UL, head, "blue line untouched");
        }

        [Test]
        public void Queue_Cancel_RemovesThePlayerAndKeepsTheOthersOrder()
        {
            var q = new RespawnQueue();
            q.Enqueue(1, Team.Red); q.Enqueue(2, Team.Red); q.Enqueue(3, Team.Red);
            Assert.IsTrue(q.Remove(2));
            Assert.IsFalse(q.Remove(2));
            Assert.IsFalse(q.Contains(2));
            Assert.AreEqual(-1, q.PositionOf(2));
            Assert.AreEqual(0, q.PositionOf(1));
            Assert.AreEqual(1, q.PositionOf(3));
        }

        [Test]
        public void Queue_ReentersAtTheFront_AfterItsReservationWasInvalidated()
        {
            var q = new RespawnQueue();
            q.Enqueue(1, Team.Red); q.Enqueue(2, Team.Red); q.Enqueue(3, Team.Red);
            q.Remove(1);                              // 1 was taken out to be served...
            q.EnqueueFront(1, Team.Red);              // ...but its platform failed the last check
            Assert.AreEqual(0, q.PositionOf(1), "it does not lose its turn");
            Assert.AreEqual(1, q.PositionOf(2));
            q.EnqueueFront(3, Team.Red);              // already queued: moved to the head, not duplicated
            Assert.AreEqual(0, q.PositionOf(3));
            Assert.AreEqual(3, q.Count(Team.Red));
        }

        [Test]
        public void Queue_NoStarvation_EveryWaitingPlayerIsServedInArrivalOrder()
        {
            // One platform freed per round; whoever is served falls again and rejoins at the end.
            var q = new RespawnQueue();
            for (ulong p = 1; p <= 4; p++) q.Enqueue(p, Team.Red);
            var served = new List<ulong>();
            for (int round = 0; round < 12; round++)
            {
                Assert.IsTrue(q.TryPeek(Team.Red, out ulong head));
                q.Remove(head);
                served.Add(head);
                q.Enqueue(head, Team.Red);
            }
            CollectionAssert.AreEqual(new ulong[] { 1, 2, 3, 4, 1, 2, 3, 4, 1, 2, 3, 4 }, served);
        }

        // ---------------------------------------------------------------------- selection

        static SpawnCandidate Cand(Team t, long used, bool usable = true, bool reserved = false) =>
            new() { Team = t, LastUsed = used, Usable = usable, ReservedByOther = reserved };

        // 2026-12-13 (user's request): the platform is RANDOM among the usable ones of the team (the last used one left out
        // when there is another choice). Roll is replaced here to make each case deterministic.
        static int ChooseWith(List<SpawnCandidate> c, Team t, System.Func<int, int> roll, out int options)
        {
            var old = SpawnSelection.Roll; int seen = -1;
            SpawnSelection.Roll = n => { seen = n; return roll(n); };
            try { return SpawnSelection.Choose(c, t); } finally { SpawnSelection.Roll = old; options = seen; }
        }

        [Test]
        public void Selection_IsRandomAmongTheUsable_SkipsUnusableReservedAndTheLastUsed()
        {
            var c = new List<SpawnCandidate> { Cand(Team.Red, 5), Cand(Team.Red, 2), Cand(Team.Red, 9), Cand(Team.Red, 0) };
            Assert.AreEqual(0, ChooseWith(c, Team.Red, n => 0, out int opts)); Assert.AreEqual(3, opts, "the last used (9) left out");
            Assert.AreEqual(3, ChooseWith(c, Team.Red, n => n - 1, out _), "any of them: the roll decides");
            c[1] = Cand(Team.Red, 2, usable: false);
            c[3] = Cand(Team.Red, 0, reserved: true);
            ChooseWith(c, Team.Red, n => 0, out opts);
            Assert.AreEqual(1, opts, "unusable, reserved by another player and the last used are out: only #0 is left");
            Assert.AreEqual(0, ChooseWith(c, Team.Red, n => 0, out _));
            var one = new List<SpawnCandidate> { Cand(Team.Red, 9) };
            Assert.AreEqual(0, SpawnSelection.Choose(one, Team.Red), "the only one, even if it was the last used");
            Assert.AreEqual(-1, SpawnSelection.Choose(new List<SpawnCandidate>(), Team.Red));
        }

        [Test]
        public void Selection_RealRandom_ReachesEveryPlatform_NeverTheSameTwiceInARow()
        {
            var stamps = new long[7]; long counter = 0; var hits = new int[7]; int last = -1;
            for (int i = 0; i < 700; i++)
            {
                var c = new List<SpawnCandidate>();
                for (int k = 0; k < stamps.Length; k++) c.Add(Cand(Team.Red, stamps[k]));
                int pick = SpawnSelection.Choose(c, Team.Red);
                Assert.AreNotEqual(last, pick, "never twice in a row on the same platform");
                hits[pick]++; stamps[pick] = ++counter; last = pick;
            }
            for (int k = 0; k < hits.Length; k++) Assert.Greater(hits[k], 40, $"platform {k} chosen {hits[k]} times of 700 (about 100 expected)");
        }

        [Test]
        public void Selection_NeverOffersAPlatformOfTheOtherTeam()
        {
            var c = new List<SpawnCandidate> { Cand(Team.Blue, 0), Cand(Team.Red, 7), Cand(Team.Blue, 0) };
            for (int i = 0; i < 50; i++)
            {
                Assert.AreEqual(1, SpawnSelection.Choose(c, Team.Red), "the only red one, even if used more");
                Assert.AreNotEqual(1, SpawnSelection.Choose(c, Team.Blue), "a blue one");
            }
            c[1] = Cand(Team.Red, 7, usable: false);
            Assert.AreEqual(-1, SpawnSelection.Choose(c, Team.Red), "no red platform left: nothing, never a blue one");
        }

        [Test]
        public void PlayerId_IsStable_UniquePerPlayer_AndAssignable()
        {
            var a = new UnityEngine.GameObject("A").AddComponent<TeamMember>();
            var b = new UnityEngine.GameObject("B").AddComponent<TeamMember>();
            try
            {
                Assert.AreNotEqual(0UL, a.PlayerId);
                Assert.AreEqual(a.PlayerId, a.PlayerId, "stable");
                Assert.AreNotEqual(a.PlayerId, b.PlayerId, "unique");
                b.AssignPlayerId(1000);                     // e.g. from the network owner later
                Assert.AreEqual(1000UL, b.PlayerId);
                Assert.Throws<System.ArgumentException>(() => b.AssignPlayerId(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(a.gameObject);
                UnityEngine.Object.DestroyImmediate(b.gameObject);
            }
        }
    }
}
