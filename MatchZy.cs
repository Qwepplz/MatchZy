using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Modules.Events;


namespace MatchZy
{
    [MinimumApiVersion(227)]
    public partial class MatchZy : BasePlugin
    {

        public override string ModuleName => "MatchZy";

        public override string ModuleVersion => "0.8.15";

        public override string ModuleAuthor => "WD- (https://github.com/shobhit-pathak/)";

        public override string ModuleDescription => "A plugin for single-map CS2 matches";

        public string chatPrefix = $"[{ChatColors.Green}MatchZy{ChatColors.Default}]";
        public string adminChatPrefix = $"[{ChatColors.Red}ADMIN{ChatColors.Default}]";

        // Plugin start phase data
        public bool matchStarted = false;
        public bool isWarmup = false;
        public bool isKnifeRound = false;
        public bool isSideSelectionPhase = false;
        public bool isMatchLive = false;
        public long liveMatchId = -1;
        private (int Team1, int Team2)? lastQueuedRoundScore;


        // Pause Data
        public bool isPaused = false;
        private string pauseTeamName = "";
        private readonly HashSet<ulong> unpausePlayerVotes = new();


        // Knife Data
        public int knifeWinner = 0;
        public string knifeWinnerName = "";

        // Players Data (including admins)
        private Dictionary<int, CCSPlayerController> playerData = new Dictionary<int, CCSPlayerController>();

        // Admin Data
        private Dictionary<string, string> loadedAdmins = new Dictionary<string, string>();

        // Timers
        public CounterStrikeSharp.API.Modules.Timers.Timer? sideSelectionMessageTimer = null;
        public CounterStrikeSharp.API.Modules.Timers.Timer? pausedStateTimer = null;

        private CounterStrikeSharp.API.Modules.Timers.Timer? matchEndTimer;

        // Each message is kept in chat display for ~13 seconds, hence setting default chat timer to 13 seconds.
        // Configurable using matchzy_chat_messages_timer_delay <seconds>
        public int chatTimerDelay = 13;

        // Game Config
        public bool isKnifeRequired = false;


        // User command - action map
        public Dictionary<string, Action<CCSPlayerController?, CommandInfo?>>? commandActions;

        // SQLite database
        private Database database = new();
    
        private void ScheduleWarmup(int version, bool lockCurrentTeams = false)
        {
            AddTimer(1.0f, () =>
            {
                if (teamAssignmentVersion != version || matchStarted) return;

                UpdatePlayersMap();
                StartWarmup();

                if (!lockCurrentTeams) return;

                foreach (var player in playerData.Values)
                {
                    if (!IsConnectedHumanMatchPlayer(player)) continue;

                    CsTeam team = player.Team;
                    if (team is CsTeam.CounterTerrorist or CsTeam.Terrorist)
                    {
                        warmupTeamLock.TryAdd(player.SteamID, team);
                    }
                }
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        public override void Load(bool hotReload) {
            
            LoadAdmins();

            database.InitializeDatabase(ModuleDirectory);

            Server.ExecuteCommand("execifexists MatchZy/config.cfg");
            Server.ExecuteCommand("execifexists MatchZy/config_override.cfg");

            teamSides[matchzyTeam1] = "CT";
            teamSides[matchzyTeam2] = "TERRORIST";
            reverseTeamSides["CT"] = matchzyTeam1;
            reverseTeamSides["TERRORIST"] = matchzyTeam2;

            commandActions = new Dictionary<string, Action<CCSPlayerController?, CommandInfo?>>(StringComparer.OrdinalIgnoreCase) {
                { ".stay", OnTeamStay },
                { ".switch", OnTeamSwitch },
                { ".swap", OnTeamSwitch },
                { ".p", OnPauseCommand },
                { ".pause", OnPauseCommand },
                { ".unpause", OnUnpauseCommand },
                { ".up", OnUnpauseCommand },
                { ".forcepause", OnForcePauseCommand },
                { ".fp", OnForcePauseCommand },
                { ".forceunpause", OnForceUnpauseCommand },
                { ".fup", OnForceUnpauseCommand },
                { ".roundknife", OnKnifeCommand },
                { ".rk", OnKnifeCommand },
                { ".start", OnStartCommand },
                { ".restart", OnRestartMatchCommand },
                { ".rr", OnRestartMatchCommand },
                { ".endmatch", OnEndMatchCommand },
                { ".forceend", OnEndMatchCommand },
                { ".reloadmap", OnMapReloadCommand },
                { ".rmap", OnMapReloadCommand },
                { ".settings", OnMatchSettingsCommand },
                { ".reload_admins", OnReloadAdmins },
                { ".help", OnHelpCommand },
                { ".t", OnTCommand },
                { ".ct", OnCTCommand },
            };

            RegisterEventHandler<EventPlayerConnectFull>(EventPlayerConnectFullHandler);
            RegisterEventHandler<EventPlayerDisconnect>(EventPlayerDisconnectHandler);
            RegisterEventHandler<EventCsWinPanelMatch>(EventCsWinPanelMatchHandler);
            RegisterEventHandler<EventPlayerTeam>((@event, info) =>
            {
                var player = @event.Userid;
                if (player == null || !IsConnectedHumanMatchPlayer(player)) return HookResult.Continue;

                CsTeam assignedTeam = GetAssignedTeam(player);
                var newTeam = (CsTeam)@event.Team;
                if (assignedTeam != CsTeam.None)
                {
                    if (newTeam != assignedTeam) SwitchPlayerTeam(player, assignedTeam);
                }
                else if (!arePugTeamsLocked && isWarmup && !matchStarted &&
                    newTeam is CsTeam.Terrorist or CsTeam.CounterTerrorist)
                {
                    warmupTeamLock.TryAdd(player.SteamID, newTeam);
                }

                return HookResult.Continue;
            });

            AddCommandListener("jointeam", (player, info) =>
            {
                if (player == null || !IsConnectedHumanMatchPlayer(player) ||
                    !int.TryParse(info.ArgByIndex(1), out int joiningTeam)) return HookResult.Continue;

                CsTeam assignedTeam = GetAssignedTeam(player);
                if (assignedTeam != CsTeam.None)
                {
                    return joiningTeam == (int)assignedTeam ? HookResult.Continue : HookResult.Stop;
                }

                return arePugTeamsLocked ? HookResult.Stop : HookResult.Continue;
            });

            RegisterEventHandler<EventRoundEnd>((@event, info) => 
            {
                if (!isKnifeRound) return HookResult.Continue;

                DetermineKnifeWinner();
                @event.Winner = knifeWinner;
                int finalEvent = 10;
                if (knifeWinner == 3) {
                    finalEvent = 8;
                } else if (knifeWinner == 2) {
                    finalEvent = 9;
                }
                @event.Reason = finalEvent;
                return HookResult.Changed;
            }, HookMode.Pre);

            RegisterEventHandler<EventRoundEnd>((@event, info) =>
            {
                try
                {
                    if (isKnifeRound)
                    {
                        isKnifeRound = false;
                        isSideSelectionPhase = true;
                        StartAfterKnifeWarmup();
                        return HookResult.Continue;
                    }

                    if (!isMatchLive) return HookResult.Continue;
                    HandlePostRoundEndEvent();
                    return HookResult.Continue;
                }
                catch (Exception e)
                {
                    Log($"[EventRoundEnd FATAL] An error occurred: {e.Message}");
                    return HookResult.Continue;
                }

            }, HookMode.Post);

            RegisterListener<Listeners.OnMapStart>(mapName =>
            {
                ResetMatch(false);
                ScheduleWarmup(teamAssignmentVersion);
            });

            RegisterEventHandler<EventPlayerDeath>((@event, info) => {
                // Setting money back to 16000 when a player dies in warmup
                var player = @event.Userid;
                if (!isWarmup || matchStarted) return HookResult.Continue;
                if (!IsPlayerValid(player)) return HookResult.Continue;
                if (player!.InGameMoneyServices != null) player.InGameMoneyServices.Account = 16000;
                return HookResult.Continue;
            });

            RegisterEventHandler<EventPlayerChat>((@event, info) =>
            {
                string text = @event.Text;
                if (!text.StartsWith('.') ||
                    CoreConfig.PublicChatTrigger.Concat(CoreConfig.SilentChatTrigger)
                        .Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    return HookResult.Continue;
                }

                string[] parts = text.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
                string argument = parts.Length > 1 ? parts[1].Trim() : "";
                var player = Utilities.GetPlayerFromSlot(@event.Userid);
                if (player == null || !IsConnectedHumanMatchPlayer(player)) return HookResult.Continue;

                if (commandActions.TryGetValue(parts[0], out var action))
                {
                    action(player, null);
                }
                else if (parts[0].Equals(".map", StringComparison.OrdinalIgnoreCase))
                {
                    HandleMapChangeCommand(player, argument);
                }
                else if (parts[0].Equals(".asay", StringComparison.OrdinalIgnoreCase))
                {
                    SendAdminMessage(player, argument);
                }

                return HookResult.Continue;
            });

            int version = teamAssignmentVersion;
            Server.NextWorldUpdate(() =>
            {
                if (teamAssignmentVersion != version || matchStarted) return;

                ScheduleWarmup(version, lockCurrentTeams: true);
            });

            Console.WriteLine($"[{ModuleName} {ModuleVersion} LOADED] MatchZy by WD- (https://github.com/shobhit-pathak/)");
        }

        public override void Unload(bool hotReload)
        {
            teamAssignmentVersion++;
        }
    }
}
