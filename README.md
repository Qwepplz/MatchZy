# MatchZy PvE

MatchZy runs one 5v5 match at a time on the current map of a Counter-Strike 2 server. Players choose a side and enter `.start` during warmup. MatchZy balances team sizes with Bots, locks the human roster, and returns the server to warmup after the match.

The match supports an optional knife round, halftime, overtime, player pause votes, and admin controls. Player and match statistics are stored in SQLite, with a CSV export after each completed match. CS2-Bot-Improver can run alongside MatchZy and manage Bot behavior.

- [Installation](documentation/docs/installation.md)
- [Commands](documentation/docs/commands.md)
- [Configuration and migration](documentation/docs/configuration.md)
- [SQLite and CSV statistics](documentation/docs/database_stats.md)

## Donation

Buy Me A Coffee:

[!["Buy Me A Coffee"](https://cdn.buymeacoffee.com/buttons/default-blue.png)](https://www.buymeacoffee.com/shobhitwd)

Steam Tradelink: 

https://steamcommunity.com/tradeoffer/new/?partner=194101533&token=1TI76S3p

## License
MIT

## Credits and thanks!
* [Get5](https://github.com/splewis/get5) - A lot of functionalities and workings have been referred from Get5 and they did an amazing job for managing matches in CS:GO. Huge thanks to them!
* [G5V](https://github.com/PhlexPlexico/G5V) and [G5API](https://github.com/PhlexPlexico/G5API) - Amazing work with the web panel for managing the servers!
* [eBot](https://github.com/deStrO/eBot-CSGO) - Amazing job in CS:GO and then provided this great panel again in CS2 which is helping a lot of organizers now. Some logics have been referred from eBot as well!
* [CounterStrikeSharp](https://github.com/roflmuffin/CounterStrikeSharp/) - Amazing job with development of CSSharp which gave us a platform to build our own plugins and also sparked my interest in plugin development!
* [AlliedModders and community](https://alliedmods.net/) - They are the reason this whole plugin was possible! They are very helpful and inspire a lot!
* [LOTGaming](https://lotgaming.xyz/) - Helped me a lot with initial testing and provided servers on different systems and locations!
* [CHR15cs](https://github.com/CHR15cs) - Helped me a lot with the practice mode!
* [K4ryuu](https://github.com/K4ryuu) - Awesome job on damage report!
* [DEAFPS](https://github.com/DEAFPS) - Great contribution for Practice mode!
