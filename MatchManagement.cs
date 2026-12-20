using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace MatchZy
{
    public partial class MatchZy
    {
        private bool arePugTeamsLocked;
        private readonly Dictionary<ulong, CsTeam> warmupTeamLock = new();
        private HashSet<ulong> pugSpectators = new();

        private readonly Team matchzyTeam1 = new() { teamName = "COUNTER-TERRORISTS" };
        private readonly Team matchzyTeam2 = new() { teamName = "TERRORISTS" };
        private readonly Dictionary<Team, string> teamSides = new();
        private readonly Dictionary<string, Team> reverseTeamSides = new();

        public void SwapSidesInTeamData(bool swapTeams)
        {
            (teamSides[matchzyTeam1], teamSides[matchzyTeam2]) = (teamSides[matchzyTeam2], teamSides[matchzyTeam1]);
            (reverseTeamSides["CT"], reverseTeamSides["TERRORIST"]) = (reverseTeamSides["TERRORIST"], reverseTeamSides["CT"]);
        }

        private CsTeam GetPlayerTeam(CCSPlayerController player)
        {
            ulong steamId = player.SteamID;
            if (reverseTeamSides["CT"].teamPlayers.Contains(steamId)) return CsTeam.CounterTerrorist;
            if (reverseTeamSides["TERRORIST"].teamPlayers.Contains(steamId)) return CsTeam.Terrorist;
            return pugSpectators.Contains(steamId) ? CsTeam.Spectator : CsTeam.None;
        }

        private CsTeam GetAssignedTeam(CCSPlayerController player)
        {
            if (arePugTeamsLocked) return GetPlayerTeam(player);
            return isWarmup && !matchStarted ? warmupTeamLock.GetValueOrDefault(player.SteamID) : CsTeam.None;
        }

        private void SetTeamNames(List<CCSPlayerController> ctHumans, List<CCSPlayerController> tHumans)
        {
            if (ctHumans.Count != 0)
            {
                matchzyTeam1.teamName = "team_" + RemoveSpecialCharacters(ctHumans[0].PlayerName.Replace(" ", "_"));
            }
            if (tHumans.Count != 0)
            {
                matchzyTeam2.teamName = "team_" + RemoveSpecialCharacters(tHumans[0].PlayerName.Replace(" ", "_"));
            }

            Server.ExecuteCommand($"mp_teamname_1 {matchzyTeam1.teamName}");
            Server.ExecuteCommand($"mp_teamname_2 {matchzyTeam2.teamName}");
        }

    }
}
