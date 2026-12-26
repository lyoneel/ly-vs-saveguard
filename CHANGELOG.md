# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 2.0.0](https://keepachangelog.com/en/2.0.0/),
and this project adheres to [Semantic Versioning 2.0.0](https://semver.org/spec/v2.0.0.html).
The version lives in `lysaveguard/modinfo.json`.

## [Unreleased]

## [0.2.1] - 2026-12-26

Patch release. Play and server behaviour are the same as 0.2.0. This version
publishes the downloadable zip from a `v0.2.1` tag.

### Added

- CI on GitLab and GitHub that tests the current tree and builds the mod zip.
  Shared scripts live in `ci/`. Each forge has its own thin wrapper. The job
  downloads the official Vintage Story 1.22.7 dedicated-server tarball.
- Tag releases. A `v` tag that matches `lysaveguard/modinfo.json` publishes the
  versioned zip on GitLab and GitHub.

## [0.2.0] - 2026-12-26

First public release. Everything this mod does is in this version. Earlier private
builds are not published.

Ly's Save Guard is a server-only Vintage Story 1.22.7 mod. It decides when the world
is written to disk. Every save it starts is the game's own autosave, reached through
`/autosavenow`. The mod never changes what a save contains or how it is written.
Players notice no change to play. Clients do not need the mod.

The mod exists for a server whose clock can keep moving when nobody is connected.
A 1:1 clock makes one real minute equal to one in-game minute. A save is what writes
that clock, and the rest of the world, to disk.

### Added

- Leave save. When the last player stops being present, the mod waits
  `player_absent_debounce_seconds` (default 30) and then asks for one save.
  `save_on_player_leave` switches that path off. `save_only_when_last_player_leaves`
  keeps a mid-session departure from saving while other players stay online.
- Two leave-save gates. `min_player_session_minutes` (default 30) refuses a visit
  that was too short. `min_minutes_between_saves` (default 30) stops a flaky client
  from causing a save storm.
- Idle save. `idle_save` with `idle_save_interval_minutes` (default 1440) counts from
  the last real save. The timer runs whether the server is empty or occupied. The
  first period starts at mod start, so every boot logs one save a few seconds after
  the start line.
- Autosave hold. The vanilla interval is 0 by default, both while the server is empty
  and while players are online. `autosave_while_empty` and `autosave_while_online`
  restore the vanilla interval in those states. Both boot values restore when the mod
  unloads, so removing the mod returns stock behaviour.
- Optional `chunk_ram_ttl_seconds`. At the default 0 the mod never touches that game
  value. A positive value costs RAM and CPU and changes no disk writes.
- Optional rolling history, off by default. On each world save the mod snapshots the
  live `.vcdbs` first. History files sit beside it as `<livePath>.roll2` through
  `<livePath>.rollN`. Keep 3 means the live file plus two history files. Keep ranges
  from 2 to 10. The live file is never renamed. Restore is manual. There is no
  restore command.
- Config at `<dataPath>/ModConfig/lysaveguard.json`. First boot writes twelve
  snake_case keys. Every key is clamped on load.
- `/saveguard` command, registered at the `chat` privilege. Any chatting player can
  run `/saveguard`, `/saveguard status`, and a bare `/saveguard autosave`. Save,
  autosave writes, and every rolling form need `controlserver`. The server console
  holds every privilege.
- Operator autosave override. `/saveguard autosave on|off|<seconds>` holds for the
  session and outranks the config flags until `/saveguard autosave auto` or a restart.
- Game-free harness in `tests/SavePolicyTest`. `make test` pins the leave path, both
  gates, the debounce, the idle timer, the autosave mapping, the operator override,
  the command permission table, and rolling history.
- Operator guide in `docs/usage.md`, player notes in `docs/release-notes.md`,
  local dedicated-server boot recipes in `docs/testing.md`, a contributor
  guide in `CONTRIBUTING.md`, and `CODE_OF_CONDUCT.md`.

### Notes

- With both autosave flags off, a crash rolls back to the last leave save or idle
  save. On a 1:1 clock the default idle interval is one real day and one in-game day.
- While this mod runs, it owns the vanilla autosave interval. Another mod that writes
  the same value wins by being last.

### Release statistics

| Measure | Value |
|---------|-------|
| C# source lines | 1123 across 7 files |
| Harness checks | 107 |
| Game | Vintage Story 1.22.7, `net10.0` |
| Direct game references | `VintagestoryAPI`, `VintagestoryLib`, `Newtonsoft.Json` |
| Side | Server only |
| License | MIT |
