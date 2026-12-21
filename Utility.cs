using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Admin;
using System.Text.RegularExpressions;


namespace MatchZy
{
    public partial class MatchZy
    {
        public const string warmupCfgPath = "MatchZy/warmup.cfg";
        public const string knifeCfgPath = "MatchZy/knife.cfg";
        public const string liveCfgPath = "MatchZy/live.cfg";
        private const int targetPlayersPerTeam = 5;

        private void PrintToAllChat(string message)
        {
            Server.PrintToChatAll($"{chatPrefix} {message}");
        }

        private void PrintToPlayerChat(CCSPlayerController player, string message)
        {
            player.PrintToChat($"{chatPrefix} {message}");
        }

        private void ReplyToUserCommand(CCSPlayerController? player, string message, bool console = false)
        {
            if (player == null)
            {
                Server.PrintToConsole($"{chatPrefix} {message}");
            }
            else
            {
                if (console)
                {
                    player.PrintToConsole($"{chatPrefix} {message}");
                }
                else
                {
                    player.PrintToChat($"{chatPrefix} {message}");
                }
            }
        }

        private void LoadAdmins()
        {
            string directory = Path.Combine(Server.GameDirectory, "csgo", "cfg", "MatchZy");
            string filePath = Path.Combine(directory, "admins.json");

            try
            {
                if (!File.Exists(filePath))
                {
                    Directory.CreateDirectory(directory);
                    using (var file = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write))
                    using (var writer = new StreamWriter(file))
                    {
                        writer.WriteLine("{}");
                    }
                }

                string json = File.ReadAllText(filePath);
                var options = new JsonSerializerOptions { AllowTrailingCommas = true };
                loadedAdmins = string.IsNullOrWhiteSpace(json)
                    ? new()
                    : JsonSerializer.Deserialize<Dictionary<string, string>>(json, options) ?? new();
            }
            catch (Exception e)
            {
                Log($"[LoadAdmins] Could not load {filePath}: {e.Message}");
            }
        }

        private bool IsPlayerAdmin(CCSPlayerController? player, string command, params string[] permissions)
        {
            if (player == null || everyoneIsAdmin.Value) return true;

            string[] allowed = [.. permissions, "@css/root"];
            var requirement = new RequiresPermissionsOr(allowed) { Command = command };
            if (requirement.CanExecuteCommand(player)) return true;

            if (!loadedAdmins.TryGetValue(player.SteamID.ToString(), out string? roles) || roles == null) return false;
            return string.IsNullOrWhiteSpace(roles) ||
                roles.Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                    .Any(role => allowed.Contains(role, StringComparer.OrdinalIgnoreCase));
        }

        private int GetRealPlayersCount()
        {
            return Utilities.GetPlayers().Count(IsConnectedHumanMatchPlayer);
        }

        private bool IsAutomatedMatchPlayer(CCSPlayerController player)
        {
            return player.IsBot && !player.IsHLTV;
        }

        private void SettleAndLockPugTeams()
        {
            CsTeam GetStartingTeam(CCSPlayerController player) =>
                warmupTeamLock.GetValueOrDefault(player.SteamID, player.Team);

            List<CCSPlayerController> humans = new();
            List<CCSPlayerController> ctHumans = new();
            List<CCSPlayerController> tHumans = new();
            List<CCSPlayerController> spectators = new();
            foreach (var player in Utilities.GetPlayers())
            {
                if (!IsConnectedHumanMatchPlayer(player)) continue;

                humans.Add(player);
                CsTeam startingTeam = GetStartingTeam(player);
                if (startingTeam == CsTeam.CounterTerrorist) ctHumans.Add(player);
                else if (startingTeam == CsTeam.Terrorist) tHumans.Add(player);
                else if (startingTeam is CsTeam.Spectator or CsTeam.None) spectators.Add(player);
            }

            ctHumans.Sort((a, b) => (a.UserId ?? 0).CompareTo(b.UserId ?? 0));
            tHumans.Sort((a, b) => (a.UserId ?? 0).CompareTo(b.UserId ?? 0));

            while (ctHumans.Count > targetPlayersPerTeam)
            {
                var moved = ctHumans[^1];
                ctHumans.RemoveAt(ctHumans.Count - 1);
                if (tHumans.Count < targetPlayersPerTeam) tHumans.Add(moved);
                else spectators.Add(moved);
            }
            while (tHumans.Count > targetPlayersPerTeam)
            {
                var moved = tHumans[^1];
                tHumans.RemoveAt(tHumans.Count - 1);
                if (ctHumans.Count < targetPlayersPerTeam) ctHumans.Add(moved);
                else spectators.Add(moved);
            }

            matchzyTeam1.teamPlayers = ctHumans.Select(player => player.SteamID).ToHashSet();
            matchzyTeam2.teamPlayers = tHumans.Select(player => player.SteamID).ToHashSet();
            pugSpectators = spectators.Select(player => player.SteamID).ToHashSet();
            teamAssignmentVersion++;
            arePugTeamsLocked = true;

            foreach (var player in humans)
            {
                SwitchPlayerTeam(player, GetPlayerTeam(player));
            }

            SetTeamNames(ctHumans, tHumans);
            ClearMatchBots();
            int ctBots = targetPlayersPerTeam - ctHumans.Count;
            int tBots = targetPlayersPerTeam - tHumans.Count;
            for (int i = 0; i < ctBots; i++) Server.ExecuteCommand("bot_add_ct");
            for (int i = 0; i < tBots; i++) Server.ExecuteCommand("bot_add_t");
            Server.ExecuteCommand($"bot_quota {ctBots + tBots}");

            Log($"[SettleAndLockPugTeams] Humans CT/T: {ctHumans.Count}/{tHumans.Count}, spectators: {spectators.Count}, bots CT/T: {ctBots}/{tBots}");
        }

        private void ClearMatchBots()
        {
            Server.ExecuteCommand("bot_quota_mode normal;bot_quota 0");
            foreach (var player in Utilities.FindAllEntitiesByDesignerName<CCSPlayerController>("cs_player_controller"))
            {
                if (!player.IsValid || !IsAutomatedMatchPlayer(player) || player.UserId is not int userId) continue;
                Server.ExecuteCommand($"kickid {(ushort)userId}");
                playerData.Remove(userId);
            }
        }

        private bool ShouldTrackPlayer(CCSPlayerController player)
        {
            if (!player.IsValid || player.IsHLTV) return false;
            if (IsAutomatedMatchPlayer(player)) return true;
            return player.Connected == PlayerConnectedState.PlayerConnected;
        }

        private bool IsConnectedHumanMatchPlayer(CCSPlayerController player)
        {
            if (!player.IsValid) return false;
            if (player.IsBot || player.IsHLTV) return false;
            return player.Connected == PlayerConnectedState.PlayerConnected;
        }

        private bool TeamHasHumanPlayer(int team)
        {
            foreach (CCSPlayerController player in playerData.Values)
            {
                if (!IsConnectedHumanMatchPlayer(player)) continue;
                if ((int)GetPlayerTeam(player) == team) return true;
            }
            return false;
        }

        private bool ShouldAutoResolveKnifeSideSelection()
        {
            return (knifeWinner == 2 || knifeWinner == 3) && !TeamHasHumanPlayer(knifeWinner);
        }

        private void SendPausedStateMessage()
        {
            if (isPaused && matchStarted)
            {
                if (pauseTeamName == "Admin")
                {
                    PrintToAllChat(Localizer["matchzy.pause.adminpausedthematch"]);
                }
                else if (unpausePlayerVotes.Count > 0)
                {
                    PrintPendingUnpauseMessage(GetCurrentUnpauseRequesterName());
                }
                else
                {
                    PrintToAllChat(Localizer["matchzy.pause.pausedthematch", pauseTeamName]);
                }
            }
        }

        private void PrintPendingUnpauseMessage(string requesterName)
        {
            string pendingPlayers = GetPendingUnpausePlayerNames();
            if (!string.IsNullOrEmpty(pendingPlayers))
            {
                PrintToAllChat(Localizer["matchzy.pause.waitingforplayers", requesterName, pendingPlayers]);
            }
        }

        private string GetCurrentUnpauseRequesterName()
        {
            foreach (CCSPlayerController player in GetConnectedHumanMatchPlayers())
            {
                if (unpausePlayerVotes.Contains(player.SteamID))
                {
                    return player.PlayerName;
                }
            }
            return Localizer["matchzy.pause.unknownplayer"];
        }

        private string GetPendingUnpausePlayerNames()
        {
            List<string> pendingPlayers = new();
            foreach (CCSPlayerController player in GetConnectedHumanMatchPlayers())
            {
                if (!unpausePlayerVotes.Contains(player.SteamID))
                {
                    pendingPlayers.Add(player.PlayerName);
                }
            }
            return string.Join(", ", pendingPlayers);
        }

        private List<CCSPlayerController> GetConnectedHumanMatchPlayers()
        {
            List<CCSPlayerController> players = new();
            foreach (CCSPlayerController player in playerData.Values)
            {
                if (IsConnectedHumanMatchPlayer(player) && player.TeamNum is 2 or 3)
                {
                    players.Add(player);
                }
            }
            return players;
        }

        private bool HaveAllHumanPlayersVotedToUnpause()
        {
            List<CCSPlayerController> players = GetConnectedHumanMatchPlayers();
            return players.Count > 0 && players.All(player => unpausePlayerVotes.Contains(player.SteamID));
        }

        private bool TryUnpauseIfAllHumanPlayersVoted()
        {
            if (!isMatchLive || !isPaused || pauseTeamName == "Admin" || !HaveAllHumanPlayersVotedToUnpause())
            {
                return false;
            }

            PrintToAllChat(Localizer["matchzy.pause.playersunpausedthematch"]);
            UnpauseMatch();
            return true;
        }

        private void ExecWarmupCfg()
        {
            var absolutePath = Path.Join(Server.GameDirectory, "csgo", "cfg", warmupCfgPath);

            if (File.Exists(absolutePath))
            {
                Log($"[StartWarmup] Starting warmup! Executing Warmup CFG from {warmupCfgPath}");
                Server.ExecuteCommand($"exec {warmupCfgPath}");
            }
            else
            {
                Log($"[StartWarmup] Starting warmup! Warmup CFG not found in {absolutePath}, using default CFG!");
                Server.ExecuteCommand("bot_quota_mode normal;mp_friendlyfire 0;mp_autokick 0;mp_autoteambalance 0;mp_buy_anywhere 0;mp_buytime 15;mp_death_drop_gun 0;mp_free_armor 0;mp_ignore_round_win_conditions 0;mp_limitteams 0;mp_respawn_on_death_ct 0;mp_respawn_on_death_t 0;mp_solid_teammates 0;mp_spectators_max 20;mp_maxmoney 16000;mp_startmoney 16000;mp_timelimit 0;sv_alltalk 0;sv_auto_full_alltalk_during_warmup_half_end 0;sv_deadtalk 1;sv_full_alltalk 0;sv_hibernate_when_empty 0;mp_weapons_allow_typecount -1;sv_infinite_ammo 0;sv_voiceenable 1;sv_cheats 0;mp_ct_default_melee weapon_knife;mp_ct_default_secondary weapon_hkp2000;mp_ct_default_primary \"\";mp_t_default_melee weapon_knife;mp_t_default_secondary weapon_glock;mp_t_default_primary;mp_maxrounds 24;mp_warmup_start;mp_warmup_pausetimer 1;mp_warmuptime 9999;cash_team_bonus_shorthanded 0;");
            }
            Server.ExecuteCommand("execifexists MatchZy/warmup_override.cfg");
        }

        private int teamAssignmentVersion;
        private bool waitingForFirstWarmupHuman;

        private void StartWarmup()
        {
            teamAssignmentVersion++;
            isWarmup = true;
            waitingForFirstWarmupHuman = GetRealPlayersCount() == 0;
            ExecWarmupCfg();
            warmupTeamLock.Clear();
            ClearMatchBots();
        }

        private void StartKnifeRound()
        {
            // Setting match phases bools
            matchStarted = true;
            isKnifeRound = true;
            isWarmup = false;

            var absolutePath = Path.Join(Server.GameDirectory, "csgo", "cfg", knifeCfgPath);

            if (File.Exists(absolutePath))
            {
                Log($"[StartKnifeRound] Starting Knife! Executing Knife CFG from {knifeCfgPath}");
                Server.ExecuteCommand($"exec {knifeCfgPath}");
            }
            else
            {
                Log($"[StartKnifeRound] Starting Knife! Knife CFG not found in {absolutePath}, using default CFG!");
                Server.ExecuteCommand("mp_ct_default_secondary \"\";mp_friendlyfire 0;mp_free_armor 1;mp_freezetime 10;mp_give_player_c4 0;mp_maxmoney 0;mp_respawn_immunitytime 0;mp_respawn_on_death_ct 0;mp_respawn_on_death_t 0;mp_roundtime 1.92;mp_roundtime_defuse 1.92;mp_roundtime_hostage 1.92;mp_t_default_secondary \"\";mp_round_restart_delay 3;mp_team_intro_time 0;mp_solid_teammates 1;");
            }

            Server.ExecuteCommand("execifexists MatchZy/knife_override.cfg");
            Server.ExecuteCommand("mp_restartgame 1;mp_warmup_end;");

            PrintToAllChat(Localizer["matchzy.match.knife"]);
        }

        private void SendSideSelectionMessage()
        {
            if (!isSideSelectionPhase) return;
            PrintToAllChat(Localizer["matchzy.knife.sidedecisionpending", knifeWinnerName]);
            // Server.PrintToChatAll($"{chatPrefix} {ChatColors.Green}{knifeWinnerName}{ChatColors.Default} Won the knife. Waiting for them to type {ChatColors.Green}.stay{ChatColors.Default} or {ChatColors.Green}.switch{ChatColors.Default}");
        }

        private void StartAfterKnifeWarmup()
        {
            isWarmup = true;
            ExecWarmupCfg();
            knifeWinnerName = knifeWinner == 3 ? reverseTeamSides["CT"].teamName : reverseTeamSides["TERRORIST"].teamName;
            if (ShouldAutoResolveKnifeSideSelection())
            {
                HandleKnifeStayDecision();
                return;
            }
            PrintToAllChat(Localizer["matchzy.knife.sidedecisionpending", knifeWinnerName]);
            // Server.PrintToChatAll($"{chatPrefix} {ChatColors.Green}{knifeWinnerName}{ChatColors.Default} Won the knife. Waiting for them to type {ChatColors.Green}.stay{ChatColors.Default} or {ChatColors.Green}.switch{ChatColors.Default}");
            sideSelectionMessageTimer ??= AddTimer(chatTimerDelay, SendSideSelectionMessage, TimerFlags.REPEAT);
        }

        private void HandleKnifeStayDecision()
        {
            PrintToAllChat(Localizer["matchzy.knife.decidedtostay", knifeWinnerName]);
            StartLive();
        }

        private void HandleKnifeSwitchDecision()
        {
            Server.ExecuteCommand("mp_swapteams;");
            SwapSidesInTeamData(true);
            PrintToAllChat(Localizer["matchzy.knife.decidedtoswitch", knifeWinnerName]);
            StartLive();
        }

        private void SetLiveFlags()
        {
            // Setting match phases bools
            isWarmup = false;
            isSideSelectionPhase = false;
            matchStarted = true;
            isMatchLive = true;
            isKnifeRound = false;
        }

        private void StartLive()
        {
            SetLiveFlags();
            KillPhaseTimers();
            ExecLiveCFG();
            PrintToAllChat(Localizer["matchzy.match.live"]);
        }

        private void KillPhaseTimers()
        {
            sideSelectionMessageTimer?.Kill();
            pausedStateTimer?.Kill();
            matchEndTimer?.Kill();
            matchEndTimer = null;
            sideSelectionMessageTimer = null;
            pausedStateTimer = null;
        }

        private (int alivePlayers, int totalHealth) GetAlivePlayers(int team)
        {
            int count = 0;
            int totalHealth = 0;
            foreach (var key in playerData.Keys)
            {
                CCSPlayerController player = playerData[key];
                if (!IsPlayerValid(player)) continue;
                if (player.TeamNum == team)
                {
                    if (player.PlayerPawn.Value!.Health > 0) count++;
                    totalHealth += player.PlayerPawn.Value!.Health;
                }
            }
            return (count, totalHealth);
        }

        private void ResetMatch(bool warmupCfgRequired = true)
        {
            teamAssignmentVersion++;
            KillPhaseTimers();
            matchStarted = false;
            arePugTeamsLocked = false;
            isWarmup = false;
            isKnifeRound = false;
            isSideSelectionPhase = false;
            isMatchLive = false;
            if (liveMatchId >= 0) _ = database.CancelMatch(liveMatchId);
            liveMatchId = -1;
            lastQueuedRoundScore = null;
            knifeWinner = 0;
            knifeWinnerName = "";

            if (isPaused) UnpauseMatch();
            pauseTeamName = "";
            unpausePlayerVotes.Clear();
            warmupTeamLock.Clear();

            matchzyTeam1.teamName = "COUNTER-TERRORISTS";
            matchzyTeam2.teamName = "TERRORISTS";
            matchzyTeam1.teamPlayers.Clear();
            matchzyTeam2.teamPlayers.Clear();
            pugSpectators.Clear();

            teamSides[matchzyTeam1] = "CT";
            teamSides[matchzyTeam2] = "TERRORIST";
            reverseTeamSides["CT"] = matchzyTeam1;
            reverseTeamSides["TERRORIST"] = matchzyTeam2;
            Server.ExecuteCommand($"mp_teamname_1 {matchzyTeam1.teamName}");
            Server.ExecuteCommand($"mp_teamname_2 {matchzyTeam2.teamName}");

            UpdatePlayersMap();
            if (warmupCfgRequired) StartWarmup();
        }

        private void UpdatePlayersMap()
        {
            playerData.Clear();
            foreach (var player in Utilities.FindAllEntitiesByDesignerName<CCSPlayerController>("cs_player_controller"))
            {
                if (!ShouldTrackPlayer(player) || !player.UserId.HasValue) continue;
                if (!IsAutomatedMatchPlayer(player) && !IsConnectedHumanMatchPlayer(player)) continue;
                playerData[player.UserId.Value] = player;
            }
        }

        public void DetermineKnifeWinner()
        {
            // Knife Round code referred from Get5, thanks to the Get5 team for their amazing job!
            (int tAlive, int tHealth) = GetAlivePlayers(2);
            (int ctAlive, int ctHealth) = GetAlivePlayers(3);
            Log($"[KNIFE OVER] CT Alive: {ctAlive} with Total Health: {ctHealth}, T Alive: {tAlive} with Total Health: {tHealth}");
            if (ctAlive > tAlive)
            {
                knifeWinner = 3;
            }
            else if (tAlive > ctAlive)
            {
                knifeWinner = 2;
            }
            else if (ctHealth > tHealth)
            {
                knifeWinner = 3;
            }
            else if (tHealth > ctHealth)
            {
                knifeWinner = 2;
            }
            else
            {
                // Choosing a winner randomly
                Random random = new();
                knifeWinner = random.Next(2, 4);
            }
        }

        private void HandleMapChangeCommand(CCSPlayerController? player, string mapName)
        {
            if (!IsPlayerAdmin(player, "css_map", "@css/map"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }

            if (matchStarted)
            {
                // ReplyToUserCommand(player, $"Map cannot be changed once the match is started!");
                ReplyToUserCommand(player, Localizer["matchzy.utility.matchstarted"]);
                return;
            }

            if (!long.TryParse(mapName, out _) && !mapName.Contains('_'))
            {
                mapName = "de_" + mapName;
            }

            if (long.TryParse(mapName, out _) || Server.IsMapValid(mapName))
            {
                ChangeMap(mapName, 0);
            }
            else
            {
                ReplyToUserCommand(player, Localizer["matchzy.cc.invalidmap"]);
            }
        }

        private void HandleMatchStart()
        {
            liveMatchId = database.InitMatch(matchzyTeam1.teamName, matchzyTeam2.teamName, Server.MapName);

            if (isKnifeRequired) StartKnifeRound();
            else StartLive();

            if (showCreditsOnMatchStart.Value)
            {
                Server.PrintToChatAll($"{chatPrefix} {ChatColors.Green}MatchZy{ChatColors.Default} Plugin by {ChatColors.Green}WD-{ChatColors.Default}");
            }
            string startMessage = matchStartMessage.Value.Trim();
            if (startMessage.Length == 0 || startMessage == "\"\"") return;

            foreach (string message in FormatCvarValue(startMessage).Split("$$", StringSplitOptions.RemoveEmptyEntries))
            {
                PrintToAllChat(GetColorTreatedString(message.Trim()));
            }
        }

        private void HandleMatchEnd()
        {
            if (!isMatchLive) return;
            isMatchLive = false;

            (int t1score, int t2score) = GetTeamsScore();
            int team1Wins = t1score > t2score ? 1 : 0;
            int team2Wins = t2score > t1score ? 1 : 0;
            string winnerName = team1Wins == 1 ? matchzyTeam1.teamName : team2Wins == 1 ? matchzyTeam2.teamName : "Draw";
            long matchId = liveMatchId;
            if (matchId >= 0)
            {
                string statsPath = Path.Combine(Server.GameDirectory, "csgo", "MatchZy_Stats", matchId.ToString());
                if (lastQueuedRoundScore != (t1score, t2score))
                {
                    QueueRoundStats(t1score, t2score);
                }
                _ = database.SetMapEndData(matchId, 0, winnerName, t1score, t2score);
                _ = database.SetMatchEndData(matchId, winnerName, team1Wins, team2Wins);
                _ = database.WritePlayerStatsToCsv(statsPath, matchId, 0);
            }
            liveMatchId = -1;

            if (t1score == t2score)
            {
                PrintToAllChat(Localizer["matchzy.match.draw", matchzyTeam1.teamName, matchzyTeam2.teamName]);
            }
            else
            {
                PrintToAllChat(Localizer["matchzy.match.winner", winnerName]);
            }

            int delay = ConVar.Find("mp_match_restart_delay")!.GetPrimitiveValue<int>();
            if (delay <= 0) ResetMatch();
            else matchEndTimer = AddTimer(delay, () =>
            {
                matchEndTimer = null;
                ResetMatch();
            });
        }

        private void ChangeMap(string mapName, float delay)
        {
            void ExecuteChange()
            {
                if (long.TryParse(mapName, out _))
                {
                    Server.ExecuteCommand($"host_workshop_map \"{mapName}\"");
                }
                else
                {
                    Server.ExecuteCommand($"changelevel \"{mapName}\"");
                }
            }

            if (delay > 0) AddTimer(delay, ExecuteChange, TimerFlags.STOP_ON_MAPCHANGE);
            else ExecuteChange();
        }

        private (int t1score, int t2score) GetTeamsScore()
        {
            var teamEntities = Utilities.FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager");
            int t1score = 0;
            int t2score = 0;
            foreach (var team in teamEntities)
            {
                if (team.Teamname == teamSides[matchzyTeam1])
                {
                    t1score = team.Score;
                }
                else if (team.Teamname == teamSides[matchzyTeam2])
                {
                    t2score = team.Score;
                }
            }
            return (t1score, t2score);
        }

        private void HandlePostRoundEndEvent()
        {
            (int t1score, int t2score) = GetTeamsScore();
            PrintToAllChat($"{ChatColors.Green}{matchzyTeam1.teamName} [{t1score} - {t2score}] {matchzyTeam2.teamName}");

            if (liveMatchId >= 0) QueueRoundStats(t1score, t2score);

            if (IsTeamSwapRequired()) SwapSidesInTeamData(false);
        }

        private void QueueRoundStats(int t1score, int t2score)
        {
            long matchId = liveMatchId;
            var playerStats = GetPlayerStatsDict();
            _ = database.UpdatePlayerStatsAsync(matchId, 0, playerStats);
            _ = database.UpdateMapStatsAsync(matchId, 0, t1score, t2score);
            lastQueuedRoundScore = (t1score, t2score);
        }

        public bool IsTeamSwapRequired()
        {
            if (!ConVar.Find("mp_halftime")!.GetPrimitiveValue<bool>()) return false;

            int roundsPlayed = GetGameRules().TotalRoundsPlayed;
            int roundsPerHalf = ConVar.Find("mp_maxrounds")!.GetPrimitiveValue<int>() / 2;
            if (roundsPlayed == roundsPerHalf) return true;
            if (roundsPlayed <= 2 * roundsPerHalf || !ConVar.Find("mp_overtime_enable")!.GetPrimitiveValue<bool>())
            {
                return false;
            }

            int roundsPerOvertime = ConVar.Find("mp_overtime_maxrounds")!.GetPrimitiveValue<int>();
            int overtimeRoundsPlayed = roundsPlayed - 2 * roundsPerHalf;
            return roundsPerOvertime >= 2 && overtimeRoundsPlayed % roundsPerOvertime == roundsPerOvertime / 2;
        }

        private void PauseMatch(CCSPlayerController? player, CommandInfo? command)
        {
            if (!isMatchLive || player == null || !IsConnectedHumanMatchPlayer(player) ||
                player.Team is not (CsTeam.Terrorist or CsTeam.CounterTerrorist)) return;
            if (!CanPauseMatch(player)) return;

            pauseTeamName = reverseTeamSides[player.Team == CsTeam.CounterTerrorist ? "CT" : "TERRORIST"].teamName;
            unpausePlayerVotes.Clear();
            PrintToAllChat(Localizer["matchzy.pause.pausedthematch", pauseTeamName]);
            SetMatchPausedFlags();
        }

        private bool CanPauseMatch(CCSPlayerController? player)
        {
            if (isPaused)
            {
                ReplyToUserCommand(player, Localizer["matchzy.utility.paused"]);
                return false;
            }
            if (IsHalfTimePhase())
            {
                ReplyToUserCommand(player, Localizer["matchzy.utility.duringhalftime"]);
                return false;
            }
            if (IsPostGamePhase())
            {
                ReplyToUserCommand(player, Localizer["matchzy.utility.matchended"]);
                return false;
            }
            if (IsTacticalTimeoutActive())
            {
                ReplyToUserCommand(player, Localizer["matchzy.utility.tacticaltimeout"]);
                return false;
            }
            return true;
        }

        private void ForcePauseMatch(CCSPlayerController? player, CommandInfo? command)
        {
            if (!matchStarted) return;
            if (!IsPlayerAdmin(player, "css_forcepause", "@css/config"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }
            if (!CanPauseMatch(player)) return;

            pauseTeamName = "Admin";
            unpausePlayerVotes.Clear();
            PrintToAllChat(Localizer["matchzy.pause.adminpausedthematch"]);
            // Server.PrintToChatAll($"{chatPrefix} {ChatColors.Green}Admin{ChatColors.Default} has paused the match.");
            if (player == null)
            {
                Server.PrintToConsole($"[MatchZy] {Localizer["matchzy.pause.adminpausedthematch"]}");
            }
            SetMatchPausedFlags();
        }

        private void ForceUnpauseMatch(CCSPlayerController? player, CommandInfo? command)
        {
            if (matchStarted && isPaused)
            {
                if (!IsPlayerAdmin(player, "css_forceunpause", "@css/config"))
                {
                    SendPlayerNotAdminMessage(player);
                    return;
                }
                PrintToAllChat(Localizer["matchzy.pause.adminunpausedthematch"]);
                UnpauseMatch();

                if (player == null)
                {
                    Server.PrintToConsole("[MatchZy] Admin has unpaused the match, resuming the match!");
                }
            }
        }

        private void UnpauseMatch()
        {
            Server.ExecuteCommand("mp_unpause_match");
            isPaused = false;
            pauseTeamName = "";
            unpausePlayerVotes.Clear();
            pausedStateTimer?.Kill();
            pausedStateTimer = null;
        }

        private void SetMatchPausedFlags()
        {
            Server.ExecuteCommand("mp_pause_match;");
            isPaused = true;

            pausedStateTimer ??= AddTimer(chatTimerDelay, SendPausedStateMessage, TimerFlags.REPEAT);
        }

        private void ExecLiveCFG()
        {
            var absolutePath = Path.Join(Server.GameDirectory, "csgo", "cfg", liveCfgPath);
            if (File.Exists(absolutePath))
            {
                Server.ExecuteCommand($"exec {liveCfgPath}");
            }
            else
            {
                Server.ExecuteCommand("ammo_grenade_limit_default 1;ammo_grenade_limit_flashbang 2;ammo_grenade_limit_total 4;bot_quota_mode normal;cash_player_bomb_defused 300;cash_player_bomb_planted 300;cash_player_damage_hostage -30;cash_player_interact_with_hostage 300;cash_player_killed_enemy_default 300;cash_player_killed_enemy_factor 1;cash_player_killed_hostage -1000;cash_player_killed_teammate -300;cash_player_rescued_hostage 1000;cash_team_elimination_bomb_map 3250;cash_team_elimination_hostage_map_ct 3000;cash_team_elimination_hostage_map_t 3000;cash_team_hostage_alive 0;cash_team_hostage_interaction 600;cash_team_loser_bonus 1400;cash_team_loser_bonus_consecutive_rounds 500;cash_team_planted_bomb_but_defused 600;cash_team_rescued_hostage 600;cash_team_terrorist_win_bomb 3500;cash_team_win_by_defusing_bomb 3500;");
                Server.ExecuteCommand("cash_team_win_by_hostage_rescue 2900;cash_team_win_by_time_running_out_bomb 3250;cash_team_win_by_time_running_out_hostage 3250;ff_damage_reduction_bullets 0.33;ff_damage_reduction_grenade 0.85;ff_damage_reduction_grenade_self 1;ff_damage_reduction_other 0.4;mp_afterroundmoney 0;mp_autokick 0;mp_autoteambalance 0;mp_buy_anywhere 0;mp_buy_during_immunity 0;mp_buytime 20;mp_c4timer 40;mp_ct_default_melee weapon_knife;mp_ct_default_primary \"\";mp_ct_default_secondary weapon_hkp2000;mp_death_drop_defuser 1;mp_death_drop_grenade 2;mp_death_drop_gun 1;mp_defuser_allocation 0;mp_display_kill_assists 1;mp_endmatch_votenextmap 0;mp_forcecamera 1;mp_free_armor 0;mp_freezetime 18;mp_friendlyfire 0;mp_give_player_c4 1;mp_halftime 1;mp_halftime_duration 15;mp_halftime_pausetimer 0;mp_ignore_round_win_conditions 0;mp_limitteams 0;mp_match_can_clinch 1;mp_match_end_restart 1;mp_match_end_changelevel 0;mp_maxmoney 16000;mp_maxrounds 24;mp_overtime_enable 1;mp_overtime_halftime_pausetimer 0;mp_overtime_maxrounds 6;mp_overtime_startmoney 10000;mp_playercashawards 1;mp_randomspawn 0;mp_respawn_immunitytime 0;mp_respawn_on_death_ct 0;mp_respawn_on_death_t 0;mp_round_restart_delay 5;mp_roundtime 1.92;mp_roundtime_defuse 1.92;mp_roundtime_hostage 1.92;mp_solid_teammates 1;mp_starting_losses 1;mp_startmoney 800;mp_t_default_melee weapon_knife;mp_t_default_primary \"\";mp_t_default_secondary weapon_glock;mp_teamcashawards 1;mp_timelimit 0;mp_weapons_allow_map_placed 1;mp_weapons_allow_zeus 1;mp_win_panel_display_time 3;spec_freeze_deathanim_time 0;spec_freeze_time 2;spec_freeze_time_lock 2;spec_replay_enable 0;sv_allow_votes 1;sv_auto_full_alltalk_during_warmup_half_end 0;sv_damage_print_enable 0;sv_deadtalk 1;sv_hibernate_postgame_delay 300;sv_ignoregrenaderadio 0;sv_infinite_ammo 0;sv_talk_enemy_dead 0;sv_talk_enemy_living 0;sv_voiceenable 1;sv_vote_command_delay 0;cash_team_bonus_shorthanded 0;mp_spectators_max 20;mp_team_intro_time 0;mp_disconnect_kills_players 0;");
            }
            Server.ExecuteCommand("execifexists MatchZy/live_override.cfg");
            Server.ExecuteCommand("mp_restartgame 1;mp_warmup_end;");
        }

        private void SendPlayerNotAdminMessage(CCSPlayerController? player)
        {
            // ReplyToUserCommand(player, "You do not have permission to use this command!");
            ReplyToUserCommand(player, Localizer["matchzy.utility.dontpermission"]);
        }

        private string GetColorTreatedString(string message)
        {
            // Adding extra space before args if message starts with a color name
            // This is because colors cannot be applied from 1st character, hence we make first character as an empty space
            if (message.StartsWith('{')) message = " " + message;

            foreach (var field in typeof(ChatColors).GetFields())
            {
                string pattern = $"{{{field.Name}}}";
                string? replacement = field.GetValue(null)?.ToString();

                if (replacement is null) return message;

                // Create a case-insensitive regular expression pattern for the color name
                string patternIgnoreCase = Regex.Escape(pattern);
                message = Regex.Replace(message, patternIgnoreCase, replacement, RegexOptions.IgnoreCase);
            }

            return message;
        }

        private void SendAvailableCommandsMessage(CCSPlayerController? player)
        {
            ReplyToUserCommand(player, Localizer["matchzy.help.commands"]);
            if (isSideSelectionPhase) ReplyToUserCommand(player, Localizer["matchzy.help.knife"]);
            if (IsPlayerAdmin(player, "css_map", "@css/map"))
            {
                ReplyToUserCommand(player, Localizer["matchzy.help.map"]);
            }
            if (IsPlayerAdmin(player, "css_restart", "@css/config"))
            {
                ReplyToUserCommand(player, Localizer["matchzy.help.admin"]);
            }
        }

        public string FormatCvarValue(string value)
        {
            string formattedTime = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
            (int team1Score, int team2Score) = GetTeamsScore();

            var formattedValue = value
                .Replace("{TIME}", formattedTime.Replace(" ", "_"))
                .Replace("{MATCH_ID}", $"{liveMatchId}")
                .Replace("{MAP}", Server.MapName)
                .Replace("{MAPNUMBER}", "0")
                .Replace("{TEAM1}", matchzyTeam1.teamName.Replace(" ", "_"))
                .Replace("{TEAM2}", matchzyTeam2.teamName.Replace(" ", "_"))
                .Replace("{TEAM1_SCORE}", team1Score.ToString())
                .Replace("{TEAM2_SCORE}", team2Score.ToString());
            return formattedValue;
        }

        public CCSGameRules GetGameRules()
        {
            return Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").First().GameRules!;
        }

        public int GetGamePhase()
        {
            return GetGameRules().GamePhase;
        }

        public bool IsHalfTimePhase()
        {
            try
            {
                return GetGamePhase() == 4;
            }
            catch (Exception e)
            {
                Log($"[IsHalfTime FATAL] An error occurred: {e.Message}");
                return false;
            }

        }

        public bool IsPostGamePhase()
        {
            try
            {
                return GetGamePhase() == 5;
            }
            catch (Exception e)
            {
                Log($"[IsPostGamePhase FATAL] An error occurred: {e.Message}");
                return false;
            }

        }

        public bool IsTacticalTimeoutActive()
        {
            var gameRules = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").First().GameRules!;

            return (gameRules.CTTimeOutActive || gameRules.TerroristTimeOutActive) && gameRules.FreezePeriod;
        }

        public Dictionary<ulong, Dictionary<string, object>> GetPlayerStatsDict()
        {
            Dictionary<ulong, Dictionary<string, object>> snapshot = new();
            foreach (var player in Utilities.FindAllEntitiesByDesignerName<CCSPlayerController>("cs_player_controller"))
            {
                int? userId = null;
                try
                {
                    if (!player.IsValid)
                    {
                        Log($"[GetPlayerStatsDict match={liveMatchId}] Invalid controller");
                        continue;
                    }
                    if (!ShouldTrackPlayer(player)) continue;
                    userId = player.UserId;

                    ulong steamid64 = player.SteamID;
                    bool isBot = IsAutomatedMatchPlayer(player);
                    if (isBot)
                    {
                        if (userId is not int botUserId || botUserId < 0)
                        {
                            Log($"[GetPlayerStatsDict match={liveMatchId} user={userId}] Missing Bot UserId");
                            continue;
                        }
                        steamid64 = 9_000_000_000_000_000_000UL + (ulong)botUserId;
                    }

                    if (steamid64 == 0 || steamid64 > long.MaxValue)
                    {
                        Log($"[GetPlayerStatsDict match={liveMatchId} user={userId}] Invalid stats ID {steamid64}");
                        continue;
                    }
                    if (snapshot.ContainsKey(steamid64))
                    {
                        Log($"[GetPlayerStatsDict match={liveMatchId} user={userId}] Duplicate stats ID {steamid64}");
                        continue;
                    }
                    if (player.ActionTrackingServices is not { } tracking)
                    {
                        Log($"[GetPlayerStatsDict match={liveMatchId} player={steamid64}] Stats services unavailable");
                        continue;
                    }

                    var playerStats = tracking.MatchStats;
                    Dictionary<string, object> stats = new Dictionary<string, object>
                    {
                        { "PlayerName", player.PlayerName },
                        { "Kills", playerStats.Kills },
                        { "Deaths", playerStats.Deaths },
                        { "Assists", playerStats.Assists },
                        { "Damage", playerStats.Damage },
                        { "Enemy2Ks", playerStats.Enemy2Ks },
                        { "Enemy3Ks", playerStats.Enemy3Ks },
                        { "Enemy4Ks", playerStats.Enemy4Ks },
                        { "Enemy5Ks", playerStats.Enemy5Ks },
                        { "EntryCount", playerStats.EntryCount },
                        { "EntryWins", playerStats.EntryWins },
                        { "1v1Count", playerStats.I1v1Count },
                        { "1v1Wins", playerStats.I1v1Wins },
                        { "1v2Count", playerStats.I1v2Count },
                        { "1v2Wins", playerStats.I1v2Wins },
                        { "UtilityCount", playerStats.Utility_Count },
                        { "UtilitySuccess", playerStats.Utility_Successes },
                        { "UtilityDamage", playerStats.UtilityDamage },
                        { "UtilityEnemies", playerStats.Utility_Enemies },
                        { "FlashCount", playerStats.Flash_Count },
                        { "FlashSuccess", playerStats.Flash_Successes },
                        { "HealthPointsRemovedTotal", playerStats.HealthPointsRemovedTotal },
                        { "HealthPointsDealtTotal", playerStats.HealthPointsDealtTotal },
                        { "ShotsFiredTotal", playerStats.ShotsFiredTotal },
                        { "ShotsOnTargetTotal", playerStats.ShotsOnTargetTotal },
                        { "EquipmentValue", playerStats.EquipmentValue },
                        { "MoneySaved", playerStats.MoneySaved },
                        { "KillReward", playerStats.KillReward },
                        { "LiveTime", playerStats.LiveTime },
                        { "HeadShotKills", playerStats.HeadShotKills },
                        { "CashEarned", playerStats.CashEarned },
                        { "EnemiesFlashed", playerStats.EnemiesFlashed }
                    };
                    CsTeam team = isBot ? player.Team : GetPlayerTeam(player);
                    stats["TeamName"] = team switch
                    {
                        CsTeam.CounterTerrorist => reverseTeamSides["CT"].teamName,
                        CsTeam.Terrorist => reverseTeamSides["TERRORIST"].teamName,
                        _ => "Spectator"
                    };
                    snapshot.Add(steamid64, stats);
                }
                catch (Exception ex)
                {
                    Log($"[GetPlayerStatsDict match={liveMatchId} user={userId}] {ex.Message}");
                }
            }
            return snapshot;
        }

        static string RemoveSpecialCharacters(string input)
        {
            Regex regex = new("[^\\p{L}0-9 _-]");
            return regex.Replace(input, "");
        }

        private void Log(string message)
        {
            Console.WriteLine("[MatchZy] " + message);
        }

        public void KickPlayer(CCSPlayerController player)
        {
            if (player.UserId.HasValue)
            {
                Server.ExecuteCommand($"kickid {(ushort)player.UserId}");
            }
        }

        public bool IsPlayerValid(CCSPlayerController? player)
        {
            return (
                player != null &&
                player.IsValid &&
                player.PlayerPawn.IsValid &&
                player.PlayerPawn.Value != null
            );
        }

        public void SwitchPlayerTeam(CCSPlayerController player, CsTeam team)
        {
            if (team == CsTeam.None || !IsConnectedHumanMatchPlayer(player) || player.Team == team) return;
            int version = teamAssignmentVersion;
            ulong steamId = player.SteamID;
            int? userId = player.UserId;

            bool ShouldSwitch() =>
                teamAssignmentVersion == version && IsConnectedHumanMatchPlayer(player) &&
                player.SteamID == steamId && player.UserId == userId &&
                player.Team != team && GetAssignedTeam(player) == team;

            Server.NextFrame(() =>
            {
                if (!ShouldSwitch()) return;

                if (team == CsTeam.Spectator)
                {
                    if (player.PawnIsAlive && player.PlayerPawn.Value is { IsValid: true } pawn)
                    {
                        pawn.CommitSuicide(false, true);
                        Server.NextFrame(() =>
                        {
                            if (ShouldSwitch()) player.ChangeTeam(team);
                        });
                    }
                    else
                    {
                        player.ChangeTeam(team);
                    }
                    return;
                }

                player.SwitchTeam(team);
                if (GetGameRules().WarmupPeriod) player.Respawn();
            });
        }

    }
}
