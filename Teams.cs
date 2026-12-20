namespace MatchZy
{
    public class Team
    {
        public required string teamName;
        public HashSet<ulong> teamPlayers = new();
    }
}
