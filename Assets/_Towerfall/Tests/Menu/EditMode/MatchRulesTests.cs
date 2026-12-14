using NUnit.Framework;
using Towerfall.Netcode;
using Towerfall.NetGame;

namespace Towerfall.Tests.Menu
{
    /// <summary>Elimination / victory rules (NetMatchState decides them on the host) and the announcement texts.</summary>
    public class MatchRulesTests
    {
        [Test]
        public void BothTeamsWithSpawners_NobodyEliminated_EvenWithEveryoneDead()
        {
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 8, 2, true, 8, 2));
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 1, 0, true, 3, 0), "dead players respawn while the team has a spawner");
        }

        [Test]
        public void NoSpawners_ButPlayersAlive_NotEliminated()
        {
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 0, 1, true, 8, 2), "losing every spawner is not losing the match");
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 4, 2, true, 0, 2));
        }

        [Test]
        public void UnevenTeams_1v1_2v1_TheSameRules()
        {
            // 1 vs 1: the only red player dead, red without spawners -> blue wins (and the other way)
            Assert.AreEqual(MatchResult.BlueWins, MatchRules.Evaluate(true, 0, 0, true, 5, 1));
            Assert.AreEqual(MatchResult.RedWins, MatchRules.Evaluate(true, 5, 1, true, 0, 0));
            // 2 vs 1: the single blue player is enough to keep blue in the match while it has spawners or is alive
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 0, 2, true, 0, 1), "2 alive vs 1 alive: nothing decided");
            Assert.AreEqual(MatchResult.RedWins, MatchRules.Evaluate(true, 0, 1, true, 0, 0), "the lone blue dies without spawners: red wins");
            Assert.AreEqual(MatchResult.BlueWins, MatchRules.Evaluate(true, 0, 0, true, 2, 0), "both reds dead without spawners: blue (1 player) wins");
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 3, 0, true, 1, 0), "everyone dead but both have spawners");
            // the time limit compares spawners, then team kills (unchanged)
            Assert.AreEqual(MatchResult.BlueWins, MatchExtrasRules.TimeUpResult(20, 25, 5, 1));
            Assert.AreEqual(MatchResult.RedWins, MatchExtrasRules.TimeUpResult(25, 25, 3, 1));
        }

        [Test]
        public void NoSpawners_AndLastPlayerDead_TheOtherTeamWins()
        {
            Assert.AreEqual(MatchResult.BlueWins, MatchRules.Evaluate(true, 0, 0, true, 8, 1));
            Assert.AreEqual(MatchResult.RedWins, MatchRules.Evaluate(true, 3, 0, true, 0, 0), "red players dead but red keeps spawners: red wins");
            Assert.AreEqual(MatchResult.Draw, MatchRules.Evaluate(true, 0, 0, true, 0, 0), "both eliminated at the same moment");
        }

        [Test]
        public void TeamsWithoutPlayers()
        {
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, 0, 0, false, 8, 0), "real match: needs players in both teams");
            Assert.AreEqual(MatchResult.BlueWins, MatchRules.Evaluate(true, 0, 0, false, 8, 0, requireBothTeams: false));
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(false, 0, 0, true, 8, 1, requireBothTeams: false), "a team that never had players is never eliminated");
        }

        [Test]
        public void MapWithoutSpawners_NeverEliminatesByThatRule()
        {
            // -1 = the map has no platform for the team (fallback respawn points): never "no spawners left".
            Assert.AreEqual(MatchResult.None, MatchRules.Evaluate(true, -1, 0, true, -1, 0));
        }

        [Test]
        public void AnnouncementTexts()
        {
            Assert.AreEqual("¡VICTORIA!", NetMatchHud.ResultTitle(MatchResult.RedWins));
            Assert.AreEqual("¡VICTORIA!", NetMatchHud.ResultTitle(MatchResult.BlueWins));
            Assert.AreEqual("¡GANA EL EQUIPO ROJO!", NetMatchHud.ResultLine(MatchResult.RedWins));
            Assert.AreEqual("¡GANA EL EQUIPO AZUL!", NetMatchHud.ResultLine(MatchResult.BlueWins));
        }
    }
}
