# Using Ly's Save Guard

The mod owns one decision: when the world is written to disk. It never changes what a save
contains, because every save it starts is the game's own autosave routine.

## Config

`<dataPath>/ModConfig/lysaveguard.json`. Written with defaults on the first boot, read once at
the start, so a change to most keys needs a restart. Rolling on, off, and keep apply immediately
and write this file. Every key is clamped on load and each clamp logs one
`lysaveguard:` warning line, so a typo is visible instead of silent.

| Key | Default | Range | What it buys | What it costs |
|---|---|---|---|---|
| `save_on_player_leave` | `true` | on/off | One save when the server empties | One save per departure, gated by the two floors |
| `save_only_when_last_player_leaves` | `true` | on/off | Keeps a mid-session departure from saving while others stay online | A departure while others are online leaves that period unsaved until the next trigger |
| `min_player_session_minutes` | `30` | 0-1440, 0 switches the gate off | Blocks a save for a visit too short to matter | A legitimate short session that changed the world rolls back on a crash |
| `min_minutes_between_saves` | `30` | 1-1440 | Stops a flaky client that drops and rejoins from causing a save storm | The last save can be at most this much newer than the floor |
| `player_absent_debounce_seconds` | `30` | 0-600 | Waits out a reconnect, so a quit-and-rejoin saves nothing | A save is late by this much after the last player goes |
| `idle_save` | `true` | on/off | Writes the world on a slow schedule, empty or occupied, so world time persists | Writes over a world nobody changed |
| `idle_save_interval_minutes` | `1440` | 1-10080 | Bounds the crash-loss window | One full save per interval |
| `autosave_while_empty` | `false` | on/off | Restores the vanilla interval autosave while empty | Exactly the wear this mod exists to remove |
| `autosave_while_online` | `false` | on/off | Restores the vanilla interval autosave while players are connected | Tightens the crash-loss window during a session, at the cost of the same wear |
| `chunk_ram_ttl_seconds` | `0` | 0-3600, 0 never touches the game value | Compresses idle loaded chunks in RAM sooner | RAM and CPU only, never a write reduction, see below |
| `rolling_saves` | `false` | on/off | Keeps the previous live save as history before each world write | Extra copies of the world file, up to `rolling_keep` including the live save |
| `rolling_keep` | `3` | 2-10 | Total copies kept, live save plus history | Disk use grows with the world size times `rolling_keep` |

The idle timer's first period starts at the mod start, so every boot logs exactly one
`Autosaving game world` trail a few seconds after the start line. That is the design, not a
leftover vanilla autosave.

A departure that the gates deliberately skip also says so, at the log level, naming the gate:
`lysaveguard: no leave save: the session gate wants 30 occupied minutes, the period reached 4`,
or the `min_minutes_between_saves` form. "Why did nothing get written?" is therefore answerable
from `server-main.log` alone, with no debugging switch to turn on.

## Command

The command is registered at the `chat` privilege, so any player who can talk in chat reaches it.
The read forms stop there. The forms that change something check `controlserver` in the handler
and answer with one refusal line without it, naming the forms that stay open. All forms work from
the server console, which carries no player and holds every privilege.

| Command | Who | Result |
|---|---|---|
| `/saveguard status` | any player | Online count, occupancy clock, autosave value in force, its boot value and who owns it, chunk TTL in force and boot value, every flag, the age of the last save the mod saw, and the reason for the last decision |
| `/saveguard save` | `controlserver` | One save right now through the built-in routine, whatever the policy thinks |
| `/saveguard autosave` | any player | The interval in force, its boot value, and whether an operator value or the config flags own it right now |
| `/saveguard autosave on` | `controlserver` | The vanilla interval, at the value this server booted with, held for this session |
| `/saveguard autosave off` | `controlserver` | Interval 0, held for this session |
| `/saveguard autosave <seconds>` | `controlserver` | Interval set to that value and held there for this session; the game floors a positive value at 15 seconds |
| `/saveguard autosave auto` | `controlserver` | The interval goes back under `autosave_while_empty` and `autosave_while_online` |
| `/saveguard rolling` | `controlserver` | Same as `/saveguard rolling status` |
| `/saveguard rolling status` | `controlserver` | Keep count and each present history file with its write timestamp |
| `/saveguard rolling on` | `controlserver` | Turns rolling on, persists, and starts history copies on the next world save |
| `/saveguard rolling off` | `controlserver` | Turns rolling off, persists, and leaves history files already on disk |
| `/saveguard rolling keep` | `controlserver` | Reports the keep count |
| `/saveguard rolling keep <N>` | `controlserver` | Sets keep to N in 2 to 10, trims extra history files, and persists |
| `/saveguard` | any player | The usage line |

The refusal reads: `lysaveguard: that one needs the server's control rights. /saveguard status and
a bare /saveguard autosave are open to everyone, the rest is for whoever runs the server.` It is
returned as a success, so it costs the console nothing and the game adds no privilege error of its
own. `SaveGuardCommand.RequiresControl` holds the whole table, and every row is pinned by
`make test`.

An operator value outranks both flags until `auto` or a restart. That matters: the mod re-applies the
mapping on its own tick every five seconds, so a value the command only set on the game static would
be back to 0 before the operator finished typing the next command. `/saveguard status` reads the live
value every tick, which makes it the read-back for what the game currently has in force.

Autosave commands stay session-only. A restart returns the interval to the config flags.

## Rolling history

Rolling is off by default. `/saveguard status` stays open to any player and adds one line such as
`rolling: off, keep 3` or `rolling: on, keep 3, history 2 of 2`. Every `/saveguard rolling` form
needs `controlserver`.

The live `.vcdbs` stays in place because the server keeps that SQLite file open for the whole run.
On each world save, with rolling on, the mod snapshots the live file before the write. On Linux it
tries a reflink first and falls back to a copy that opens the live file with sharing. History files
sit beside the live save as `<livePath>.roll2` through `<livePath>.rollN`. Keep 3 means the live
file plus `.roll2` and `.roll3`.

Disk cost is about the world size times `rolling_keep`. Turning rolling off leaves the history
files in place. Restore is manual: stop the server, then copy a `.rollN` file back onto the live
save by hand. This mod has no restore command.

`/saveguard rolling on`, `/saveguard rolling off`, and `/saveguard rolling keep <N>` apply at once
and write `ModConfig/lysaveguard.json`, so the choice survives a restart.

## The loss window, in plain words

A save is the only thing that persists player positions, inventories, land claims, and the
world's own clock. With both autosave flags off, the gap between writes is bounded by the leave
save and the idle save, and a crash rolls everything back to the last one.

A server that runs a 1:1 clock has one minute of real time equal to one in-game minute, and
`PassTimeWhenEmpty` stays on, so the world keeps moving even when nobody is connected. On
that clock the loss window in real time and in game time is the same:

| `idle_save_interval_minutes` | Loss window on a 1:1 server |
|---|---|
| `1440` (default) | 1 in-game day |
| `60` | 1 in-game hour |
| `15` | 15 in-game minutes |

An occupied server is different: while someone is playing, the leave save fires when they stop,
so the window during a session is the time since the last save, and it can reach the full idle
interval if nobody leaves and no idle save is due. Set `idle_save_interval_minutes` to how much
world change the operator is willing to lose. A local test instance may leave
`PassTimeWhenEmpty` off, so its empty world does not keep that clock.

## Coexistence

While this mod runs, it owns the vanilla autosave interval. Another mod that writes the same
value wins by being last, with no arbitration, because both write the same game static on the
same tick. Check an unfamiliar server for it before deploying:

```bash
grep -rl "ServerAutoSave" <dataPath>/Mods
```

If something else owns it, either remove one of them or set both `autosave_while_empty` and
`autosave_while_online` to `true` so this mod stops touching the interval.

## The chunk RAM key, spelled out honestly

`chunk_ram_ttl_seconds` sets the game's `UncompressedChunkTTL`: after that long idle, a loaded
chunk's three `int[]` layers are compressed into byte copies in RAM. It changes nothing about
disk writes. It costs RAM and buys CPU and re-entry speed. At 0 the mod never reads or writes
that game value at all.

The cost is per loaded chunk: 128 KB per live layer (`32768` ints × 4 bytes) and 384 KB with all
three layers live. With a render distance of 12 and a 256-high world that is up to 625 chunk
columns × 8 layers = 5000 chunks, so between 625 MB and 1875 MB. A 64-high test world at the
same distance caps at 1250 chunks, so 156 MB to 468 MB. The mod prints that world's own number
at boot when the key is positive, and the line is the thing to read before raising it:

```text
lysaveguard: chunk TTL 120s, this world can hold up to 1250 chunks, so between 156 MB and 468 MB. Render distance 12, world height 64. This lever costs RAM and CPU only, it changes no disk writes.
```

Leave it at 0 unless that estimate is affordable on the machine that runs the server.

## Escape hatch back to vanilla

1. In the console: `/magicnum autosaveintervall <seconds>` restores vanilla behaviour until this
   mod's next tick, which is within five seconds. Do not use it: the value-setting form calls
   `MagicNum.Save()` and persists whatever the mod currently holds into
   `servermagicnumbers.json`. The argument-free form is read-only and safe, but its answer goes
   to the chat group and never reaches the log, so use `/saveguard status` instead.
2. Permanent, keeping the mod: set `autosave_while_empty` and `autosave_while_online` both to
   `true`, and the mod leaves the interval alone in every state.
3. Permanent, without the mod: remove it (or `make unlink`). The mod restores both game values
   it touched when the server shuts down, so a clean stop leaves the vanilla schedule intact.

## Deploying on the live host

The procedure anyone with access to the live host follows:

1. Find the running server's data path (the folder holding `serverconfig.json` and `Mods`), and
   record `sha256sum <dataPath>/servermagicnumbers.json` and its current `ServerAutoSave` value.
2. `grep -rl "ServerAutoSave" <dataPath>/Mods` to check nothing else owns the interval.
3. `make link MODS_DIR=<dataPath>/Mods DATA_PATH=<dataPath>`, and let the operator restart the
   server. Never copy files into a running instance and never write
   `servermagicnumbers.json`.
4. Read the first boot's log for the start line, the seeded config line, the applied value, and
   the count of `Autosaving game world` lines.
5. Compare one full day before and one after: the count of `Autosaving game world` lines in
   `<dataPath>/Logs/server-main.log`, and `write_bytes` from `/proc/<pid>/io` sampled at the same
   clock times on both days.
