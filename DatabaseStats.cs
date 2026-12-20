using System.Globalization;
using Microsoft.Data.Sqlite;
using Dapper;
using CsvHelper;
using CsvHelper.Configuration;

namespace MatchZy
{
    public class Database
    {
        private string connectionString = "";
        private readonly object writeQueueLock = new();
        private Task writeQueueTail = Task.CompletedTask;

        public void InitializeDatabase(string directory)
        {
            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, "matchzy.db"),
                DefaultTimeout = 30
            }.ToString();

            try
            {
                using var connection = new SqliteConnection(connectionString);
                connection.Open();
                connection.ExecuteScalar<string>("PRAGMA journal_mode = WAL");
                CreateRequiredTables(connection);
            }
            catch (Exception ex)
            {
                Log($"[InitializeDatabase] Could not initialize SQLite: {ex.Message}");
            }
        }

        private static void CreateRequiredTables(SqliteConnection connection)
        {
            connection.Execute(@"
            CREATE TABLE IF NOT EXISTS matchzy_stats_matches (
                matchid INTEGER PRIMARY KEY AUTOINCREMENT,
                start_time DATETIME NOT NULL,
                end_time DATETIME DEFAULT NULL,
                winner TEXT NOT NULL DEFAULT '',
                series_type TEXT NOT NULL DEFAULT '',
                team1_name TEXT NOT NULL DEFAULT '',
                team1_score INTEGER NOT NULL DEFAULT 0,
                team2_name TEXT NOT NULL DEFAULT '',
                team2_score INTEGER NOT NULL DEFAULT 0,
                server_ip TEXT NOT NULL DEFAULT '0'
            )");

            connection.Execute(@"
                CREATE TABLE IF NOT EXISTS matchzy_stats_maps (
                    matchid INTEGER NOT NULL,
                    mapnumber INTEGER NOT NULL,
                    start_time DATETIME NOT NULL,
                    end_time DATETIME DEFAULT NULL,
                    winner TEXT NOT NULL DEFAULT '',
                    mapname TEXT NOT NULL DEFAULT '',
                    team1_score INTEGER NOT NULL DEFAULT 0,
                    team2_score INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (matchid, mapnumber),
                    FOREIGN KEY (matchid) REFERENCES matchzy_stats_matches (matchid)
                )");

            connection.Execute(@"
                CREATE TABLE IF NOT EXISTS matchzy_stats_players (
                    matchid INTEGER NOT NULL,
                    mapnumber INTEGER NOT NULL,
                    steamid64 INTEGER NOT NULL,
                    team TEXT NOT NULL DEFAULT '',
                    name TEXT NOT NULL,
                    kills INTEGER NOT NULL,
                    deaths INTEGER NOT NULL,
                    damage INTEGER NOT NULL,
                    assists INTEGER NOT NULL,
                    enemy5ks INTEGER NOT NULL,
                    enemy4ks INTEGER NOT NULL,
                    enemy3ks INTEGER NOT NULL,
                    enemy2ks INTEGER NOT NULL,
                    utility_count INTEGER NOT NULL,
                    utility_damage INTEGER NOT NULL,
                    utility_successes INTEGER NOT NULL,
                    utility_enemies INTEGER NOT NULL,
                    flash_count INTEGER NOT NULL,
                    flash_successes INTEGER NOT NULL,
                    health_points_removed_total INTEGER NOT NULL,
                    health_points_dealt_total INTEGER NOT NULL,
                    shots_fired_total INTEGER NOT NULL,
                    shots_on_target_total INTEGER NOT NULL,
                    v1_count INTEGER NOT NULL,
                    v1_wins INTEGER NOT NULL,
                    v2_count INTEGER NOT NULL,
                    v2_wins INTEGER NOT NULL,
                    entry_count INTEGER NOT NULL,
                    entry_wins INTEGER NOT NULL,
                    equipment_value INTEGER NOT NULL,
                    money_saved INTEGER NOT NULL,
                    kill_reward INTEGER NOT NULL,
                    live_time INTEGER NOT NULL,
                    head_shot_kills INTEGER NOT NULL,
                    cash_earned INTEGER NOT NULL,
                    enemies_flashed INTEGER NOT NULL,
                    PRIMARY KEY (matchid, mapnumber, steamid64),
                    FOREIGN KEY (matchid) REFERENCES matchzy_stats_matches (matchid),
                    FOREIGN KEY (matchid, mapnumber) REFERENCES matchzy_stats_maps (matchid, mapnumber)
                )");
        }

        private Task EnqueueWrite(string name, Func<SqliteConnection, Task> operation)
        {
            lock (writeQueueLock)
            {
                writeQueueTail = writeQueueTail.ContinueWith(async _ =>
                {
                    try
                    {
                        await using var connection = new SqliteConnection(connectionString);
                        await connection.OpenAsync();
                        await operation(connection);
                    }
                    catch (Exception ex)
                    {
                        Log($"[{name}] {ex.Message}");
                    }
                }, TaskScheduler.Default).Unwrap();
                return writeQueueTail;
            }
        }

        public long InitMatch(string team1name, string team2name, string mapName)
        {
            try
            {
                using var connection = new SqliteConnection(connectionString);
                connection.Open();
                using var transaction = connection.BeginTransaction();

                connection.Execute(@"
                    INSERT INTO matchzy_stats_matches (start_time, team1_name, team2_name, series_type, server_ip)
                    VALUES (datetime('now'), @team1name, @team2name, 'BO1', '-')",
                    new { team1name, team2name }, transaction);

                long matchId = connection.ExecuteScalar<long>("SELECT last_insert_rowid()", transaction: transaction);
                connection.Execute(@"
                    INSERT INTO matchzy_stats_maps (matchid, start_time, mapnumber, mapname)
                    VALUES (@matchId, datetime('now'), 0, @mapName)",
                    new { matchId, mapName }, transaction);
                transaction.Commit();
                return matchId;
            }
            catch (Exception ex)
            {
                Log($"[InitMatch] Could not create the match for {mapName}: {ex.Message}");
                return -1;
            }
        }

        public Task SetMapEndData(long matchId, int mapNumber, string winnerName, int t1score, int t2score)
        {
            return EnqueueWrite($"SetMapEndData match={matchId} map={mapNumber}", connection =>
                connection.ExecuteAsync(@"
                    UPDATE matchzy_stats_maps
                    SET winner = @winnerName, end_time = datetime('now'), team1_score = @t1score, team2_score = @t2score
                    WHERE matchid = @matchId AND mapnumber = @mapNumber",
                    new { matchId, mapNumber, winnerName, t1score, t2score }));
        }

        public Task SetMatchEndData(long matchId, string winnerName, int t1score, int t2score)
        {
            return EnqueueWrite($"SetMatchEndData match={matchId}", connection =>
                connection.ExecuteAsync(@"
                    UPDATE matchzy_stats_matches
                    SET winner = @winnerName, end_time = datetime('now'), team1_score = @t1score, team2_score = @t2score
                    WHERE matchid = @matchId",
                    new { matchId, winnerName, t1score, t2score }));
        }

        public Task CancelMatch(long matchId)
        {
            return EnqueueWrite($"CancelMatch match={matchId}", async connection =>
            {
                using var transaction = connection.BeginTransaction();
                await connection.ExecuteAsync(@"
                    UPDATE matchzy_stats_maps SET end_time = datetime('now')
                    WHERE matchid = @matchId AND mapnumber = 0 AND end_time IS NULL",
                    new { matchId }, transaction);
                await connection.ExecuteAsync(@"
                    UPDATE matchzy_stats_matches SET end_time = datetime('now')
                    WHERE matchid = @matchId AND end_time IS NULL",
                    new { matchId }, transaction);
                transaction.Commit();
            });
        }

        public Task UpdateMapStatsAsync(long matchId, int mapNumber, int t1score, int t2score)
        {
            return EnqueueWrite($"UpdateMapStats match={matchId} map={mapNumber}", connection =>
                connection.ExecuteAsync(@"
                    UPDATE matchzy_stats_maps SET team1_score = @t1score, team2_score = @t2score
                    WHERE matchid = @matchId AND mapnumber = @mapNumber",
                    new { matchId, mapNumber, t1score, t2score }));
        }

        public Task UpdatePlayerStatsAsync(long matchId, int mapNumber, Dictionary<ulong, Dictionary<string, object>> playerStatsDictionary)
        {
            const string sql = @"
                INSERT OR REPLACE INTO matchzy_stats_players (
                    matchid, mapnumber, steamid64, team, name, kills, deaths, damage, assists,
                    enemy5ks, enemy4ks, enemy3ks, enemy2ks, utility_count, utility_damage,
                    utility_successes, utility_enemies, flash_count, flash_successes,
                    health_points_removed_total, health_points_dealt_total, shots_fired_total,
                    shots_on_target_total, v1_count, v1_wins, v2_count, v2_wins, entry_count, entry_wins,
                    equipment_value, money_saved, kill_reward, live_time, head_shot_kills,
                    cash_earned, enemies_flashed)
                VALUES (
                    @matchId, @mapNumber, @steamid64, @team, @name, @kills, @deaths, @damage, @assists,
                    @enemy5ks, @enemy4ks, @enemy3ks, @enemy2ks, @utility_count, @utility_damage,
                    @utility_successes, @utility_enemies, @flash_count, @flash_successes,
                    @health_points_removed_total, @health_points_dealt_total, @shots_fired_total,
                    @shots_on_target_total, @v1_count, @v1_wins, @v2_count, @v2_wins, @entry_count,
                    @entry_wins, @equipment_value, @money_saved, @kill_reward, @live_time,
                    @head_shot_kills, @cash_earned, @enemies_flashed)";

            return EnqueueWrite($"UpdatePlayerStats match={matchId} map={mapNumber}", async connection =>
            {
                foreach (var (playerId, playerStats) in playerStatsDictionary)
                {
                    try
                    {
                        long steamid64 = checked((long)playerId);
                        await connection.ExecuteAsync(sql,
                            new
                            {
                                matchId,
                                mapNumber,
                                steamid64,
                                team = playerStats["TeamName"],
                                name = playerStats["PlayerName"],
                                kills = playerStats["Kills"],
                                deaths = playerStats["Deaths"],
                                damage = playerStats["Damage"],
                                assists = playerStats["Assists"],
                                enemy5ks = playerStats["Enemy5Ks"],
                                enemy4ks = playerStats["Enemy4Ks"],
                                enemy3ks = playerStats["Enemy3Ks"],
                                enemy2ks = playerStats["Enemy2Ks"],
                                utility_count = playerStats["UtilityCount"],
                                utility_damage = playerStats["UtilityDamage"],
                                utility_successes = playerStats["UtilitySuccess"],
                                utility_enemies = playerStats["UtilityEnemies"],
                                flash_count = playerStats["FlashCount"],
                                flash_successes = playerStats["FlashSuccess"],
                                health_points_removed_total = playerStats["HealthPointsRemovedTotal"],
                                health_points_dealt_total = playerStats["HealthPointsDealtTotal"],
                                shots_fired_total = playerStats["ShotsFiredTotal"],
                                shots_on_target_total = playerStats["ShotsOnTargetTotal"],
                                v1_count = playerStats["1v1Count"],
                                v1_wins = playerStats["1v1Wins"],
                                v2_count = playerStats["1v2Count"],
                                v2_wins = playerStats["1v2Wins"],
                                entry_count = playerStats["EntryCount"],
                                entry_wins = playerStats["EntryWins"],
                                equipment_value = playerStats["EquipmentValue"],
                                money_saved = playerStats["MoneySaved"],
                                kill_reward = playerStats["KillReward"],
                                live_time = playerStats["LiveTime"],
                                head_shot_kills = playerStats["HeadShotKills"],
                                cash_earned = playerStats["CashEarned"],
                                enemies_flashed = playerStats["EnemiesFlashed"]
                            });
                    }
                    catch (Exception ex)
                    {
                        Log($"[UpdatePlayerStats match={matchId} map={mapNumber} player={playerId}] {ex.Message}");
                    }
                }
            });
        }

        public Task WritePlayerStatsToCsv(string filePath, long matchId, int mapNumber)
        {
            string csvFilePath = Path.Combine(filePath, $"match_data_map{mapNumber}_{matchId}.csv");
            return EnqueueWrite($"WritePlayerStatsToCsv match={matchId} map={mapNumber}", async connection =>
            {
                var rows = (await connection.QueryAsync(
                    "SELECT * FROM matchzy_stats_players WHERE matchid = @MatchId AND mapnumber = @MapNumber ORDER BY team, kills DESC",
                    new { MatchId = matchId, MapNumber = mapNumber }))
                    .Cast<IDictionary<string, object>>().ToList();

                Directory.CreateDirectory(filePath);
                using var writer = new StreamWriter(csvFilePath);
                using var csv = new CsvWriter(writer, new CsvConfiguration(CultureInfo.InvariantCulture));
                if (rows.Count == 0) return;

                foreach (string column in rows[0].Keys) csv.WriteField(column);
                csv.NextRecord();

                foreach (var row in rows)
                {
                    foreach (object value in row.Values) csv.WriteField(value);
                    csv.NextRecord();
                }
            });
        }

        private void Log(string message)
        {
            Console.WriteLine("[MatchZy] " + message);
        }
    }
}
