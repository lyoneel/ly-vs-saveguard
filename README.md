# Ly's Save Guard

Ly's Save Guard decides when a Vintage Story dedicated server writes the world to disk.

> Main repository: https://gitlab.com/lyoneel/ly-vs-saveguard
> Any other host that serves this repository is a mirror. Open issues
> and merge requests on GitLab.

## Overview

Some servers keep a 1:1 clock: one real minute is one in-game minute, and the world keeps
moving even when nobody is connected. A save is what writes that clock, and the rest of the
world, to disk. Save Guard exists so that always-running world still gets saved, without the
plain game writing the whole world every five minutes.

Players in the world notice no change to play. The mod never changes what a save contains
or how it is written. Every save it starts is the game's own autosave, reached through the
built-in `/autosavenow` command.

Version 0.2.1 is a server-only code mod for Vintage Story 1.22.7. The mod id is
`lysaveguard`. Clients do not need it.

## Features

1. Leave save. When the last player leaves, the mod waits a short moment, then saves once,
   so the time they just lived through is kept.
2. Idle save. While the server stays up, it still saves on a slow schedule, because time
   never stopped. On the default settings that is about once a day. On a 1:1 clock, one day
   of real time is also one in-game day.
3. Autosave hold. The constant five-minute autosave stays off unless the operator turns it
   back on. That hold applies both while nobody is connected and while people are playing.
4. Rolling history. The operator can keep a few older copies of the world file, in case the
   newest save is the bad one. That extra copy stays off until it is turned on.
5. Chat read-back. Anyone who can chat can look with `/saveguard status`.

If the server dies badly, the world goes back to the last save, including the time that
already passed. On the default settings that gap can be about a day, so logging off cleanly
is the safe save point. The operator can tighten the gap whenever they want.

## Install on the server

Ly's Save Guard goes on the dedicated server only. Players do not install it.

1. Open the latest release and download the attached zip. The file name looks like
   `lysaveguard_<version>.zip`.
   - GitLab: https://gitlab.com/lyoneel/ly-vs-saveguard/-/releases/permalink/latest
   - GitHub: https://github.com/lyoneel/ly-vs-saveguard/releases/latest
2. Copy that zip into the server `Mods` folder, beside `serverconfig.json`. Leave the
   zip packed.
3. Restart the server. The first boot writes `<dataPath>/ModConfig/lysaveguard.json`
   with the default settings.

On GitLab, take the release asset named `lysaveguard_<version>.zip`. The source-code
archives on that page are the repository, and the server cannot load them as a mod.

## Save triggers

1. Leave save: when the last player stops being present, the mod asks for one save after
   `player_absent_debounce_seconds`. `save_on_player_leave` switches that path off.
   `save_only_when_last_player_leaves` keeps a mid-session departure from saving while others
   stay online. Two gates can refuse it: `min_player_session_minutes` and
   `min_minutes_between_saves`.
2. Idle save: `idle_save` with `idle_save_interval_minutes`, counted from the last real save.
   The timer runs whether the server is empty or occupied. The first period starts at mod
   start, so every boot logs one save a few seconds after the start line.
3. Suppression: the vanilla interval is 0 by default, both empty and online, unless
   `autosave_while_empty` or `autosave_while_online` says otherwise. Both boot values restore
   when the mod unloads.

`chunk_ram_ttl_seconds` is off by default. At 0 the mod never touches that game value. A
positive value costs RAM and CPU and changes no disk writes. `docs/usage.md` shows the
arithmetic.

Rolling history is off by default. Keep 3 means the live file plus two history files. The
live `.vcdbs` is never renamed. Restore is manual: stop the server, then copy a `.rollN`
file back onto the live save. This mod has no restore command.

## Config

`<dataPath>/ModConfig/lysaveguard.json`, written with defaults on the first boot. Twelve keys,
all snake_case, every one clamped on load. `docs/usage.md` carries the table, what each flag
buys and what it costs, and the crash-loss window in plain words. `docs/release-notes.md`
carries the same story for a player, with no flag names in it.

## Command

Registered on the server at the `chat` privilege, so every player who can talk gets the read
forms. The forms that change something check `controlserver` inside the handler and answer with
one refusal line without it. Answers go to the caller's chat group and to `server-main.log`:

| Command | Who | What it does |
|---|---|---|
| `/saveguard status` | any player | Occupancy, autosave in force, flags, and the last decision |
| `/saveguard autosave` | any player | Interval in force, boot value, and who owns it |
| `/saveguard save` | `controlserver` | One save now through the built-in autosave routine |
| `/saveguard autosave on` | `controlserver` | Vanilla interval, held for this session |
| `/saveguard autosave off` | `controlserver` | Interval 0, held for this session |
| `/saveguard autosave <seconds>` | `controlserver` | Interval set and held for this session |
| `/saveguard autosave auto` | `controlserver` | Interval back under the config flags |
| `/saveguard rolling` | `controlserver` | Same as `/saveguard rolling status` |
| `/saveguard rolling status` | `controlserver` | Keep count and each history file timestamp |
| `/saveguard rolling on` | `controlserver` | Turns rolling history on and persists |
| `/saveguard rolling off` | `controlserver` | Turns rolling off, leaves existing history files |
| `/saveguard rolling keep` | `controlserver` | Reports the keep count |
| `/saveguard rolling keep <N>` | `controlserver` | Sets keep from 2 to 10, live save included |
| `/saveguard` | any player | Prints the usage line |

The server console holds every privilege, so a console call is never refused. An operator
autosave value outranks both `autosave_while_*` flags until `auto` or a restart.

## Architecture

`SavePolicy` is the decision core. It names no game type. The clock arrives as a function,
and the log sink is required. New save rules go there so the game-free harness can pin them.

`SaveGuardSystem` is the composition root. It reads the online count on a five-second tick
and asks the policy what to do. It holds no policy of its own, and it changes no gameplay.

The other production files each own one job:

| File | Job |
|---|---|
| `SaveGuardConfig.cs` | Twelve snake_case keys, clamped on load |
| `AutoSaveKnob.cs` | Capture the boot value, write only on change, restore on shutdown |
| `SaveRequester.cs` | Ask for one save through `/autosavenow` as a console caller |
| `SaveGuardCommand.cs` | Chat and console command surface |
| `RollingSaveStore.cs` | Snapshot the live `.vcdbs` before a write, never rename it |

The two game statics this mod writes are `MagicNum.ServerAutoSave` and
`MagicNum.UncompressedChunkTTL`. Both stay in memory. Both restore when the mod unloads.
The mod never calls `MagicNum.Save()`.

## Quick start

Install the built folder or zip on the dedicated server only. Point the game at that Mods
folder, then restart the server. The first boot writes the config with the defaults above.

To build from source:

```bash
git clone https://gitlab.com/lyoneel/ly-vs-saveguard.git
cd ly-vs-saveguard
export VINTAGE_STORY=/path/to/vintagestory      # the game install, for the assembly references
make build                                     # Releases/lysaveguard and Releases/lysaveguard_0.2.1.zip
make test                                      # the save policy checks: no game, no network
make link MODS_DIR=/path/to/dataPath/Mods DATA_PATH=/path/to/dataPath
```

`make link` is the deploy step for any host. `make test-server` builds, links, and boots a
local dedicated server. The boot recipes and every log assertion live in `docs/testing.md`.
`make clean` removes `bin`, `obj`, and `Releases`.

## Technology stack

| Item | Value |
|---|---|
| Game | Vintage Story 1.22.7 dedicated server |
| Language | C# on .NET 10 (`net10.0`) |
| Build | CakeBuild from the official BasicTemplate layout |
| Tests | `tests/SavePolicyTest`, game-free, injected clock |
| Side | Server only (`requiredOnClient` is false) |

The shipped zip contains `lysaveguard.dll`, `modinfo.json`, and the matching debug files.
Game assemblies stay on the server install and are not copied into the zip.

## Dependencies

Builds need Vintage Story 1.22.7 and the .NET 10 SDK. CI fetches the official server tarball.

| Dependency | Where it comes from | Role |
|---|---|---|
| `VintagestoryAPI` | game install | Mod API |
| `VintagestoryLib` | game install | Server types the knob wiring uses |
| `Newtonsoft.Json` | game `Lib/` | Config JSON |
| Cake.Frosting 6.1.0 | NuGet, Cake host only | Build tool, not shipped in the zip |
| Cake.Json 7.0.1 | NuGet, Cake host only | Build tool |
| Newtonsoft.Json 13.0.4 | NuGet, Cake host only | Build tool |

The Cake host pins live in `AGENTS.md`. Cake packages stay in the build tool.

## Extensibility

Add a save rule in `SavePolicy` and pin it in `tests/SavePolicyTest`. Keep game types out of
that file. Wire a new game read or write in `SaveGuardSystem` through delegates, the same way
`AutoSaveKnob` stays game-free. Do not reimplement a save. Do not call a save routine
directly. Every save still goes through `/autosavenow`.

While this mod runs, it owns the vanilla autosave interval. Another mod that writes the same
value wins by being last. Check an unfamiliar server with
`grep -rl "ServerAutoSave" <dataPath>/Mods` before deploying.

## Read this before turning anything off

With both autosave flags off, a crash rolls back to the last leave save or idle save. On a
1:1 clock the default idle interval of 1440 minutes is one real day and one in-game day.
`docs/usage.md` states the window. Tighten it with `autosave_while_online` or
`/saveguard autosave on`.

## Documentation

| File | Audience |
|---|---|
| `docs/usage.md` | Operator: every config key, command, rolling history, and the loss window |
| `docs/release-notes.md` | Player: what changed, with no flag names |
| `docs/testing.md` | Developer: game-free harness and local dedicated-server boots |
| `CHANGELOG.md` | Public version history |
| `CONTRIBUTING.md` | Contributor setup, tests, and merge requests |
| `CODE_OF_CONDUCT.md` | States that this repository has no code of conduct |
| `AGENTS.md` | Developer: architecture rules, hard rules, and official template updates |
| `LICENSE` | MIT |

## License

MIT. See [LICENSE](LICENSE).
