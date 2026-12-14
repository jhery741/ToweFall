using System.Linq;
using NUnit.Framework;
using Towerfall.Gameplay;
using Towerfall.NetGame;

namespace Towerfall.Tests.Menu
{
    /// <summary>Team rules of the waiting room (on top of the slot system: team = slot % 2, four slots per team since 2026-12-13).</summary>
    public class LobbyRulesTests
    {
        // 2026-12-13: 8 players (four slots per team: red 0,2,4,6 / blue 1,3,5,7); these tests follow the new rule
        [Test]
        public void TeamOfSlot_MatchesTheMatchRule()
        {
            for (int s = 0; s < 8; s++)
                Assert.AreEqual(Towerfall.Netcode.NetPlayerLink.TeamOf(s), LobbyRules.TeamOf(s), $"slot {s}");
            CollectionAssert.AreEqual(new[] { 0, 2, 4, 6 }, LobbyRules.SlotsOf(Team.Red));
            CollectionAssert.AreEqual(new[] { 1, 3, 5, 7 }, LobbyRules.SlotsOf(Team.Blue));
        }

        [Test]
        public void SlotForTeam_FreePlace_OrRefusedWhenTheTeamHasFour()
        {
            bool[] taken = new bool[8];
            bool Taken(int s) => taken[s];
            taken[0] = true;                                                           // host red
            Assert.AreEqual(1, LobbyRules.SlotForTeam(0, Team.Blue, Taken), "first blue place");
            Assert.AreEqual(0, LobbyRules.SlotForTeam(0, Team.Red, Taken), "already red: stays");
            taken[1] = taken[3] = taken[5] = taken[7] = true;                          // blue full
            Assert.AreEqual(-1, LobbyRules.SlotForTeam(0, Team.Blue, Taken), "blue full: refused");
            taken[2] = taken[4] = taken[6] = true;                                     // red full
            Assert.AreEqual(1, LobbyRules.SlotForTeam(1, Team.Blue, Taken), "blue player stays blue");
            Assert.AreEqual(-1, LobbyRules.SlotForTeam(1, Team.Red, Taken), "red full: refused");
            taken[5] = false;
            Assert.AreEqual(5, LobbyRules.SlotForTeam(2, Team.Blue, Taken), "free blue place");
        }

        [Test]
        public void NoTeamEverHasMoreThanFour()
        {
            // Every possible occupation of the 8 slots: whatever a player asks, the result never puts a 5th player in a team.
            for (int mask = 0; mask < 256; mask++)
                for (int me = 0; me < 8; me++)
                {
                    if ((mask & (1 << me)) == 0) continue;
                    foreach (var team in new[] { Team.Red, Team.Blue })
                    {
                        int m = mask;
                        int slot = LobbyRules.SlotForTeam(me, team, s => (m & (1 << s)) != 0 && s != me);
                        if (slot < 0) continue;
                        int after = (mask & ~(1 << me)) | (1 << slot);
                        int inTeam = Enumerable.Range(0, 8).Count(s => (after & (1 << s)) != 0 && LobbyRules.TeamOf(s) == team);
                        Assert.LessOrEqual(inTeam, LobbyRules.PlayersPerTeam);
                        Assert.AreEqual(team, LobbyRules.TeamOf(slot));
                    }
                }
        }

        [Test]
        public void NewPlayers_AreBalanced_ExactlyLikeTheTable_2To8()
        {
            // 2 = 1v1, 3 = 2v1, 4 = 2v2, 5 = 3v2, 6 = 3v3, 7 = 4v3, 8 = 4v4; the 9th is refused
            var taken = new System.Collections.Generic.List<int>();
            int[] expectRed = { 1, 1, 2, 2, 3, 3, 4, 4 }, expectBlue = { 0, 1, 1, 2, 2, 3, 3, 4 };
            for (int n = 0; n < 8; n++)
            {
                int slot = Towerfall.Netcode.NetSessionService.BalancedSlot(taken);
                Assert.GreaterOrEqual(slot, 0); Assert.IsFalse(taken.Contains(slot));
                taken.Add(slot);
                int red = taken.Count(s => LobbyRules.TeamOf(s) == Team.Red), blue = taken.Count - red;
                Assert.AreEqual(expectRed[n], red, $"{n + 1} players: red"); Assert.AreEqual(expectBlue[n], blue, $"{n + 1} players: blue");
            }
            Assert.AreEqual(-1, Towerfall.Netcode.NetSessionService.BalancedSlot(taken), "9th player: no slot");
            // a player of the bigger team leaves: the next one goes to that team again
            taken.Remove(6);                                                           // 3 red, 4 blue
            Assert.AreEqual(Team.Red, LobbyRules.TeamOf(Towerfall.Netcode.NetSessionService.BalancedSlot(taken)));
        }

        [Test]
        public void HostChecksEveryConnection_Version_Mode_Duplicates_Full()
        {
            var NS = Towerfall.Netcode.NetSessionService.SessionMode.Lan;
            var keys = new System.Collections.Generic.List<string> { "aaa" };
            string ok = Towerfall.Netcode.NetSessionService.Payload(NS, "bbb");
            Assert.IsNull(Towerfall.Netcode.NetSessionService.CheckJoin(ok, NS, keys, 1, out string key)); Assert.AreEqual("bbb", key);
            Assert.IsNotNull(Towerfall.Netcode.NetSessionService.CheckJoin(Towerfall.Netcode.NetSessionService.Payload(NS, "aaa"), NS, keys, 1, out _), "same player twice");
            Assert.IsNotNull(Towerfall.Netcode.NetSessionService.CheckJoin(ok, Towerfall.Netcode.NetSessionService.SessionMode.Internet, keys, 1, out _), "a LAN player cannot enter an Internet session");
            Assert.IsNotNull(Towerfall.Netcode.NetSessionService.CheckJoin(Towerfall.Netcode.NetSessionService.Payload(Towerfall.Netcode.NetSessionService.SessionMode.Internet, "c"), NS, keys, 1, out _), "and the other way round");
            Assert.IsNotNull(Towerfall.Netcode.NetSessionService.CheckJoin("TF|OTRA-VERSION|LAN|ccc", NS, keys, 1, out _), "other game version");
            Assert.IsNotNull(Towerfall.Netcode.NetSessionService.CheckJoin("", NS, keys, 1, out _), "no data");
            StringAssert.Contains("8/8", Towerfall.Netcode.NetSessionService.CheckJoin(ok, NS, keys, 8, out _), "9th player refused");
        }

        [Test]
        public void Disconnections_ArePlainWords_RefusalsKept()
        {
            var lan = Towerfall.Netcode.NetSessionService.SessionMode.Lan;
            string F(string r, bool ever) => Towerfall.Netcode.NetSessionService.FriendlyDisconnect(r, ever, lan, "192.168.1.250:7777");
            StringAssert.Contains("No se pudo conectar con 192.168.1.250:7777", F("[Disconnect Event][Client-0][TransportClientId-1][MaxConnectionAttempts] Connection closed due to maximum connection attempts reached.", false));
            Assert.AreEqual(Towerfall.Netcode.NetSessionService.HostClosedMessage, F("[Disconnect Event][Client-1][TransportClientId-1][ClosedByRemote] Connection was closed by remote endpoint.", true));
            Assert.AreEqual(Towerfall.Netcode.NetSessionService.HostClosedMessage, F("Disconnected due to host shutting down.", true));
            StringAssert.Contains("no responde", F("[Disconnect Event][Client-1][TransportClientId-1][Timeout] Connection timed out.", true));
            Assert.AreEqual(Towerfall.Netcode.NetSessionService.FullReason, F(Towerfall.Netcode.NetSessionService.FullReason, false), "the host's refusal is shown as it is");
            StringAssert.DoesNotContain("[Disconnect Event]", F("[Disconnect Event][Client-1][TransportClientId-1][Something]", true));
        }

        [Test]
        public void LanDiscovery_Messages_AndTypedAddresses()
        {
            var a = Towerfall.Netcode.LanDiscovery.Answer("Sala de Ana|x", "Ana", 3, 8, 7777, true);
            var r = Towerfall.Netcode.LanDiscovery.Parse(a, "192.168.1.20");
            Assert.IsTrue(r.HasValue);
            Assert.AreEqual("Sala de Ana x", r.Value.RoomName, "the separator never breaks the message");
            Assert.AreEqual("Ana", r.Value.HostName); Assert.AreEqual(3, r.Value.Players); Assert.AreEqual(8, r.Value.MaxPlayers);
            Assert.AreEqual(7777, r.Value.GamePort); Assert.IsTrue(r.Value.InMatch); Assert.AreEqual("192.168.1.20", r.Value.Address);
            Assert.IsNull(Towerfall.Netcode.LanDiscovery.Parse("HELLO", "1.2.3.4"), "other programs ignored");
            Assert.IsNull(Towerfall.Netcode.LanDiscovery.Parse(a.Replace(Towerfall.Netcode.LanDiscovery.Protocol, "TFLAN1"), "1.2.3.4"), "other versions ignored");
            Assert.IsTrue(Towerfall.Netcode.LanDiscovery.TryParseAddress(" 192.168.1.20 ", 7777, out var ip, out var port, out _)); Assert.AreEqual("192.168.1.20", ip); Assert.AreEqual(7777, port);
            Assert.IsTrue(Towerfall.Netcode.LanDiscovery.TryParseAddress("10.0.0.5:7790", 7777, out ip, out port, out _)); Assert.AreEqual(7790, port);
            foreach (var bad in new[] { "", "hola", "192.168.1", "300.1.1.1", "192.168.1.20:0", "192.168.1.20:abc" })
                Assert.IsFalse(Towerfall.Netcode.LanDiscovery.TryParseAddress(bad, 7777, out _, out _, out string err), bad);
        }

        [Test]
        public void Name_Cleaned_Limited_NoTags_DefaultWhenEmpty()
        {
            Assert.AreEqual("Ana María", LobbyRules.SanitizeName("   Ana    María  "), "spaces collapsed and trimmed, accents kept");
            Assert.AreEqual("bBobb", LobbyRules.SanitizeName("<b>Bob</b>"), "no rich-text tag can survive");
            Assert.AreEqual("Zed_7.x-y", LobbyRules.SanitizeName("\n\tZed_7.x-y!?#$%&/()=*{}[]"), "control characters and symbols removed");
            Assert.AreEqual("", LobbyRules.SanitizeName("!!! ### <<>>"), "nothing usable left");
            Assert.AreEqual("", LobbyRules.SanitizeName(null));
            Assert.AreEqual("Ok", LobbyRules.SanitizeName("O\uD83D\uDE00k"), "emoji removed");
            string longName = LobbyRules.SanitizeName("Abcdefghijklmnopqrstuvwxyz");
            Assert.AreEqual(LobbyRules.MaxNameLength, longName.Length, "limited to 16 characters");
            Assert.AreEqual("Abcdefghijklmnop", longName);
            Assert.LessOrEqual(LobbyRules.SanitizeName("aaaaaaaaaaaaaaa bbbb").Length, LobbyRules.MaxNameLength);
            Assert.IsFalse(LobbyRules.SanitizeName("aaaaaaaaaaaaaaa bbbb").EndsWith(" "), "never ends with a space");
            Assert.AreEqual("Jugador 3", LobbyRules.DisplayName("", 3), "default name");
            Assert.AreEqual("Jugador 2", LobbyRules.DisplayName("  <>  ", 2), "only invalid characters -> default name");
            Assert.AreEqual("Luis", LobbyRules.DisplayName("Luis", 4));
            // the clean name always fits the network field (64 bytes, UTF-8)
            Assert.Less(System.Text.Encoding.UTF8.GetByteCount(LobbyRules.SanitizeName("ÁÉÍÓÚáéíóúÑñÜüÇç")), 61);
        }

        [Test]
        public void Start_2To4Players_1Or2PerTeam_EveryoneReady()
        {
            // 1 player: never
            Assert.IsNull(LobbyRules.StartBlocker(1, 1, 0, 0), "host alone: PRACTICE");
            Assert.IsTrue(LobbyRules.IsPractice(1)); Assert.IsFalse(LobbyRules.IsPractice(2));
            Assert.IsNotNull(LobbyRules.StartBlocker(0, 0, 0, 0));
            // 2 players: 1 vs 1
            Assert.IsNull(LobbyRules.StartBlocker(2, 1, 1, 2), "1 vs 1, both ready");
            Assert.IsNotNull(LobbyRules.StartBlocker(2, 2, 0, 2), "2 vs 0: no rival");
            Assert.IsNotNull(LobbyRules.StartBlocker(2, 0, 2, 2), "0 vs 2: no rival");
            Assert.IsNotNull(LobbyRules.StartBlocker(2, 1, 1, 1), "one not ready");
            // 3 players: 2 vs 1 (either side)
            Assert.IsNull(LobbyRules.StartBlocker(3, 2, 1, 3), "2 vs 1");
            Assert.IsNull(LobbyRules.StartBlocker(3, 1, 2, 3), "1 vs 2");
            Assert.IsNotNull(LobbyRules.StartBlocker(3, 3, 0, 3), "3 vs 0");
            Assert.IsNotNull(LobbyRules.StartBlocker(3, 2, 1, 2), "one not ready");
            // 4 players: 2 vs 2
            Assert.IsNull(LobbyRules.StartBlocker(4, 2, 2, 4), "2 vs 2, all ready");
            Assert.IsNotNull(LobbyRules.StartBlocker(4, 3, 1, 4), "3 vs 1: unbalanced");
            Assert.IsNotNull(LobbyRules.StartBlocker(4, 2, 2, 3), "one not ready");
            Assert.IsNotNull(LobbyRules.StartBlocker(4, 2, 2, 0), "nobody ready");
            Assert.IsNull(LobbyRules.StartBlocker(5, 3, 2, 5), "3 vs 2 (2026-12-13: up to 8)");
            Assert.IsNull(LobbyRules.StartBlocker(6, 3, 3, 6), "3 vs 3");
            Assert.IsNull(LobbyRules.StartBlocker(7, 4, 3, 7), "4 vs 3");
            Assert.IsNull(LobbyRules.StartBlocker(8, 4, 4, 8), "4 vs 4");
            Assert.IsNotNull(LobbyRules.StartBlocker(8, 5, 3, 8), "5 in a team");
            Assert.IsNotNull(LobbyRules.StartBlocker(6, 4, 2, 6), "4 vs 2: unbalanced");
            Assert.IsNotNull(LobbyRules.StartBlocker(9, 5, 4, 9), "too many");
            Assert.IsNotNull(LobbyRules.StartBlocker(8, 4, 4, 7), "one not ready");
            StringAssert.Contains("al menos 2", LobbyRules.StartBlocker(0, 0, 0, 0));
            StringAssert.Contains("2/3", LobbyRules.StartBlocker(3, 2, 1, 2));
            StringAssert.Contains("al menos un jugador", LobbyRules.StartBlocker(2, 2, 0, 2));
        }
    }
}
