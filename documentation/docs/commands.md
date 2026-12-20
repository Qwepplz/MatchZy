# MatchZy commands

Use dot commands in chat. Each command also has a `css_` console form, such as `css_start`. CounterStrikeSharp uses its configured public and silent chat prefixes for the console forms.

## Player commands

| Command | Action |
| --- | --- |
| `.start` | Starts one match from pre-match warmup. |
| `.stay` | Keeps the current side after winning the knife round. |
| `.switch`, `.swap` | Switches sides after winning the knife round. |
| `.ct`, `.t` | Selects CT or T after winning the knife round. |
| `.pause`, `.p` | Pauses the live match. |
| `.unpause`, `.up` | Votes to resume a player pause. All online human CT and T players must agree. |
| `.help` | Shows match commands. |

## Admin commands

| Command | Required permission | Action |
| --- | --- | --- |
| `.map <map>` | `@css/map` | Changes to a map name or Workshop ID before the match. |
| `.reloadmap`, `.rmap` | `@css/map` | Reloads the current map before the match. |
| `.roundknife`, `.rk` | `@css/config` | Toggles the knife round. |
| `.settings` | `@css/config` | Shows whether the knife round is enabled. |
| `.restart`, `.rr` | `@css/config` | Cancels the current match and returns to warmup. |
| `.endmatch`, `.forceend` | `@css/config` | Announces the cancellation and returns to warmup. |
| `.forcepause`, `.fp` | `@css/config` | Pauses the match as an administrator. |
| `.forceunpause`, `.fup` | `@css/config` | Resumes the match, including an administrator pause. |
| `.reload_admins` | `@css/config` | Reloads the MatchZy admin file. |
| `.asay <message>` | `@css/chat` | Sends an administrator message to all players. |

The existing console aliases `sm_pause`, `sm_unpause` and `reload_admins` remain available.
