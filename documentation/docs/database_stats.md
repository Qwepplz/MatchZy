# Match statistics

MatchZy stores stats in `matchzy.db` beside `MatchZy.dll`. It retains the existing SQLite tables.

| Table | Data |
| --- | --- |
| `matchzy_stats_matches` | Match ID, start and end times, team names, winner and BO1 map wins. |
| `matchzy_stats_maps` | Map name, end time and actual round scores. New matches use map number `0`. |
| `matchzy_stats_players` | Player statistics by match, map and player ID. |

A draw stores `Draw` as the winner and leaves both map-win totals at zero. A cancelled match leaves the winner empty and records the end time. The map keeps any round scores already written.

A completed match exports `csgo/MatchZy_Stats/<id>/match_data_map0_<id>.csv` from SQLite after the final writes. The file keeps the same column layout as earlier versions. Human IDs are SteamID64 values. Bot IDs use `9_000_000_000_000_000_000 + UserId` and are match-local identifiers. Import the ID column as text in spreadsheet software to preserve every digit.
