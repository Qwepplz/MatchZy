# Building MatchZy

MatchZy targets .NET 8 and CounterStrikeSharp.API 1.0.342. Build from the repository root.

```powershell
dotnet build MatchZy.csproj -c Release -nologo
```

For a base package, publish to `addons/counterstrikesharp/plugins/MatchZy/` in a staging directory. Include the published language files and SQLite runtime assets. Copy `config.cfg`, `warmup.cfg`, `knife.cfg` and `live.cfg` into `cfg/MatchZy/` inside the same staging directory. Archive the `addons/` and `cfg/` directories.

The local engine event handlers are the entry points for match state. They capture scores and player stats on the game thread and queue independent SQLite operations in order. MatchZy exports the completed match from SQLite after the queued writes.
