# Installation

Use a Counter-Strike 2 dedicated server with Metamod and CounterStrikeSharp already installed. For a Windows server, extract the MatchZy base ZIP into the server's `csgo/` directory. The archive contains `addons/` and `cfg/`.

- The plugin loads from `addons/counterstrikesharp/plugins/MatchZy/MatchZy.dll`.
- MatchZy loads its configuration from `cfg/MatchZy/`.
- Use competitive mode on the server. MatchZy applies its warmup, knife and live rules on the current map.

CS2-Bot-Improver can be installed separately. It controls Bot behavior, including purchases, movement, aim, models and grenade use. MatchZy handles the roster and places Bots into open slots.

For an existing installation, follow [the upgrade steps](configuration.md#upgrading-from-older-matchzy-versions) before replacing the base cfg files.
