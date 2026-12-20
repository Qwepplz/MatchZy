
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace MatchZy;
public partial class MatchZy
{
    public HookResult EventPlayerConnectFullHandler(EventPlayerConnectFull @event, GameEventInfo info)
    {
        try
        {
            CCSPlayerController? player = @event.Userid;

            if (player == null || !ShouldTrackPlayer(player)) return HookResult.Continue;
            Log($"[FULL CONNECT] Player ID: {player.UserId}, Name: {player.PlayerName} has connected!");

            bool isHuman = IsConnectedHumanMatchPlayer(player);
            if (isHuman)
            {
                if (arePugTeamsLocked)
                {
                    CsTeam team = GetPlayerTeam(player);
                    if (team == CsTeam.None)
                    {
                        KickPlayer(player);
                        return HookResult.Continue;
                    }
                    SwitchPlayerTeam(player, team);
                }
                else
                {
                    SwitchPlayerTeam(player, GetAssignedTeam(player));
                }
            }

            if (player.UserId is int userId) playerData[userId] = player;
            if (waitingForFirstWarmupHuman && isWarmup && !matchStarted && isHuman)
            {
                waitingForFirstWarmupHuman = false;
                ExecWarmupCfg();
                ClearMatchBots();
            }

            return HookResult.Continue;

        }
        catch (Exception e)
        {
            Log($"[EventPlayerConnectFull FATAL] An error occurred: {e.Message}");
            return HookResult.Continue;
        }

    }
    public HookResult EventPlayerDisconnectHandler(EventPlayerDisconnect @event, GameEventInfo info)
    {
        try
        {
            if (@event.Userid is { IsValid: true, UserId: int userId })
            {
                playerData.Remove(userId);
            }

            TryUnpauseIfAllHumanPlayersVoted();

            if (isSideSelectionPhase && ShouldAutoResolveKnifeSideSelection())
            {
                HandleKnifeStayDecision();
            }

            return HookResult.Continue;
        }
        catch (Exception e)
        {
            Log($"[EventPlayerDisconnect FATAL] An error occurred: {e.Message}");
            return HookResult.Continue;
        }
    }

    public HookResult EventCsWinPanelMatchHandler(EventCsWinPanelMatch @event, GameEventInfo info)
    {
        try
        {
            HandleMatchEnd();
            // ResetMatch();
            return HookResult.Continue;
        }
        catch (Exception e)
        {
            Log($"[EventCsWinPanelMatch FATAL] An error occurred: {e.Message}");
            return HookResult.Continue;
        }
    }

}
