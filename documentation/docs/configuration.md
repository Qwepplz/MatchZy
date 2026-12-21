# Configuration

MatchZy loads these files from `csgo/cfg/MatchZy/`. It executes the optional override once after the corresponding base settings.

| Phase | Base file | Optional override |
| --- | --- | --- |
| Plugin load | `config.cfg` | `config_override.cfg` |
| Warmup and knife side selection | `warmup.cfg` | `warmup_override.cfg` |
| Knife round | `knife.cfg` | `knife_override.cfg` |
| Live match | `live.cfg` | `live_override.cfg` |

Keep server-specific changes in the override files. MatchZy provides code defaults for a missing base file. Its competitive defaults keep friendly fire and automatic team balancing off and retain halftime and overtime. Let MatchZy control Bot counts with `bot_quota_mode normal` and the CT/T vacancy counts established at match start.

Knife rounds are disabled by default. To enable them, set `matchzy_knife_enabled_default` to `true` in `config_override.cfg`, which runs after `config.cfg`. The setting accepts `true`, `false`, `1`, and `0`, with or without quotes. Other settings in `config.cfg` cover chat prefixes, reminder timing, and the optional match-start message.

## Administrators

Use CounterStrikeSharp admin permissions or put SteamID64 keys in `csgo/cfg/MatchZy/admins.json`. MatchZy creates an empty JSON object when the file is missing. An empty role string grants full MatchZy access. A nonempty string grants only the listed permission flags. Separate multiple flags with spaces or commas. See [admin commands](commands.md#admin-commands) for required flags.

Review SteamIDs carried over from older packaged admin lists. MatchZy preserves existing lists and server configuration files.

## Upgrading from older MatchZy versions

Back up the current cfg files, the local admin file, and `matchzy.db`. Install the four new base cfg files, keeping any custom logic in the override files. Remove manual override calls from old base files to avoid executing an override twice. Keep any Bot mod game-mode configuration in its existing server location.

The PvE build retires practice, external match setup, match series, MySQL, remote reports, and automatic Demo recording. Keep historical files as needed. Server-native recording and backup remain available through the server. Existing SQLite matches and CSV files remain in place.
