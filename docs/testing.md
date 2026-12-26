# Testing Ly's Save Guard

Two verification surfaces, both recorded here or in `tests/SavePolicyTest/README.md`:

1. `make test` pins every decision rule in `SavePolicy`, `SaveGuardConfig` and `AutoSaveKnob`
   with no game involved. It covers the leave path, both floors, the debounce, the idle timer,
   the autosave mapping, the operator override, the single retry and both knob behaviours.
2. The boots below pin the three files that need a running server: `SaveGuardSystem` (tick,
   events, the start line, the shutdown restore), `SaveRequester` (the console caller and the
   refusal classification) and the live half of `SaveGuardCommand` (the gate reading a real
   caller's rights). The permission table itself, and the two read forms running with no caller at
   all, are pinned by `make test`.

## The instance

Every boot runs against a local dedicated server, never against a live production server.
Pass that server's paths as `MODS_DIR` and `DATA_PATH`.

| | |
|---|---|
| Instance | a local dedicated server data path, boot with the game's `VintagestoryServer` |
| Data path | `DATA_PATH` |
| Log to assert on | `data/Logs/server-main.log` under `DATA_PATH` |
| Mod load path | `MODS_DIR`, which holds the `make link` symlink |
| Port | 42420 (the game default, so `localhost:42420` works), `MaxClients` 4, `AdvertiseServer` and `Upnp` false |
| World | `Saves/saveguard-test.vcdbs`, 512 × 64 × 512 superflat, seed `lysaveguard-test` |
| Calendar | `PassTimeWhenEmpty` false on this instance |
| Magic numbers | `ServerAutoSave` 30, `UncompressedChunkTTL` 15000, sha256 `0009b42944c53d74228bfc018ac8659034518dd34f7059d1c25356f6eff47bce` |

Regenerate the world only by deleting `data/` and re-running with `--genconfig`. The magic-number
baseline was taken by editing `servermagicnumbers.json` to `"ServerAutoSave": 30` by hand, never
with `/magicnum autosaveintervall 30`, because that form calls `MagicNum.Save()` and rewrites the
file. Take the hash at the start of any session and expect it identical after every boot.

## Boot shape

Console commands go in through stdin with sleeps, so the run is unattended and repeatable:

```bash
# from the dedicated server instance folder, with DATA_PATH pointing at its data/
rm -f "$DATA_PATH/Logs/server-main.log" "$DATA_PATH/Logs/server-crash.log"
{ sleep 90
  echo '/saveguard status';                sleep 6
  echo '<next command>';                   sleep 6
  echo '/stop';                            sleep 45
} | "$VINTAGE_STORY/VintagestoryServer" --dataPath "$DATA_PATH" --addModPath "$MODS_DIR" --append \
  > /tmp/vs-boot.log 2>&1
```

Rules that keep the assertions honest:

1. Delete `server-main.log` and `server-crash.log` first, so every counted line belongs to this boot.
2. Never kill the server. Only `/stop` runs the shutdown save and the two knob restores, which is
   what half the assertions are about.
3. Config edits go through a targeted edit of the exact `"key": value` line in
   `data/ModConfig/lysaveguard.json`, never by rewriting the JSON.
4. Never run a value-setting `/magicnum` form: it persists the mod's current value and moves the
   hash baseline. The argument-free form is safe but answers only to the chat group, so its reply
   reaches neither the log nor stdout; `/saveguard status` is the read-back.
5. Stock noise on a world this small is normal: `Server suspend requested, but reached max wait
   time`, and out-of-bounds dungeon warnings during worldgen.

## Boot A, defaults

Pre-edit `data/servermagicnumbers.json` to `"ServerAutoSave": 30`, delete `ModConfig/lysaveguard.json`
once so the seed line can be seen, boot and let it sit empty well past 30 seconds. Commands:
`/saveguard status`, `/saveguard autosave on`, `/saveguard status`, `/saveguard autosave 600`,
`/saveguard status`, `/saveguard autosave auto`, `/saveguard autosave off`, bare `/saveguard`,
`/saveguard save`, `/stop`.

Assertions:

1. `lysaveguard: no config at ModConfig/lysaveguard.json, wrote defaults`, and the written file holds
   all twelve keys.
2. One start line: `lysaveguard: starting on game version 1.22.7. Autosave boot value 30s, in force
   30s. Flags: …` naming every flag.
3. `lysaveguard: autosave interval: 0 now in force, was 30`, and no `Autosaving game world` trail at
   the 30 second cadence afterwards.
4. Exactly one save trail beyond the operator's own commands: the boot-time idle save a few seconds
   after the start line, carrying `idle save: … since the last idle save` and
   `save done, reason: …`.
5. `/saveguard status` answers the live values: `online players: 0, server empty: True`,
   `autosave in force: 0s, boot value 30s, follows the config flags`. With `chunk_ram_ttl_seconds` 0
   the log carries no `chunk RAM TTL … now in force` apply line and no RAM estimate line, while the
   status block still reports the operator's own value read back unchanged: `chunk RAM TTL in force:
   15000ms, boot value 15000ms, key chunk_ram_ttl_seconds=0`.
6. `/saveguard autosave on` answers `the vanilla autosave runs again at 30s and the mod holds that
   value for this session`, and a `/saveguard status` 25 seconds later still reports 30s in force
   with `held at the operator value 30s`. A vanilla save trail in that window is the operator's own
   doing, since the elapsed time already exceeded 30 seconds.
7. `/saveguard autosave 600` answers `set to 600s and held there for this session`, and the value is
   still 600 a further 25 seconds later.
8. `/saveguard autosave auto` answers `back under the config flags, 0s in force …`, and the value
   returns to 0 on the same tick.
9. Bare `/saveguard` answers the usage line and nothing else.
10. `/saveguard save` produces one `Autosaving game world` trail plus
    `lysaveguard: save done, reason: the operator asked for one through /saveguard save`.
11. At `/stop`: `lysaveguard: autosave interval: 30 now in force, was 0` in runphase Shutdown, before
    the shutdown save lines, and the magic-number file hash is unchanged.

## Boot B, idle save at one minute

Set `idle_save_interval_minutes` to 1 and `player_absent_debounce_seconds` to 0, boot, run three
minutes with no commands but `/stop`.

Assertions: exactly one boot trail plus one trail per minute, each carrying the mod's
`idle save: 1 minutes passed since the last idle save` reason, and no trail without a mod reason
line next to it.

## Boot C, the magic-number file and the chunk RAM key

Run twice.

1. Hash `data/servermagicnumbers.json`, boot with the defaults, hash again after `/stop`. The two
   hashes are identical, the autosave restore line names the boot value, and `/saveguard status`
   during the run answers the operator's own 15000 ms chunk TTL.
2. Set `chunk_ram_ttl_seconds` to 120 and boot. The log carries the estimate line naming this world's
   own ceiling (`this world can hold up to 1250 chunks, so between 156 MB and 468 MB. Render distance
   12, world height 64.`), `/saveguard status` answers `chunk RAM TTL in force: 120000ms` next to its
   boot value of 15000 ms, after `/stop` the stock value is back, and the file hash is still the
   baseline. No `/magicnum` form reads the chunk TTL, so the status line is the only read-back.

## Boot D, one real client

Needs a person at the desktop client. Set `min_player_session_minutes` 1, `min_minutes_between_saves`
1, `player_absent_debounce_seconds` 5 and `idle_save` false, boot, then connect to `localhost:42420`.
The two halves are best run as two sittings: scripted clock cues drift, and a
missed cue costs the whole run. State each cue as a rule, then read the occupancy back from the log
rather than assuming the script ran to time.

1. Short session: join, then quit to menu as soon as the player is standing in the world. The log
   shows `lysaveguard: player leave seen: uid …, name '<the player name>'` with the name filled in,
   and `lysaveguard: no leave save: the session gate wants 1 occupied minutes, the period reached 0`,
   and no save trail follows. The matching `player disconnect seen` line names the same player.
2. Long session: join, stay past one minute, quit. Exactly one save trail follows, carrying
   `leave save: the server emptied after an occupied period`.
3. While connected, `/saveguard status` shows the occupancy clock running
   (`occupied this period: N minutes, session gate 1 minutes`) and
   `online players: 1, server empty: False`.
4. `servermagicnumbers.json` hash unchanged after `/stop`, and the autosave restore line present.
5. The privilege gate from a real client: as an ordinary player `/saveguard status` answers the block
   and `/saveguard save` answers `lysaveguard: that one needs the server's control rights. /saveguard
   status and a bare /saveguard autosave are open to everyone, the rest is for whoever runs the
   server.` with no save trail following it. As an OP'd player the same `/saveguard save` produces
   the trail. This half still needs a sitting at the desktop client; the console half is Boot E.

## Boot E, the command gate from the console

Headless, stdin only, defaults untouched, commands `/saveguard status`, bare `/saveguard autosave`,
`/saveguard save`, `/saveguard status`, `/stop`. Measured on the local instance at 1.22.7.

1. `status` answers the whole block with no caller in the args at all:
   `lysaveguard: status  online players: 0, server empty: True`.
2. Bare `/saveguard autosave` answers `autosave in force 0s, boot value 30s, follows the config flags.
   Pass on, off, auto, or a number of seconds.` and moves no value.
3. `/saveguard save` is not refused from the console: `lysaveguard: save requested through the built-in
   autosave routine, watch the log for the save trail.` plus
   `lysaveguard: save done, reason: the operator asked for one through /saveguard save`. The console
   caller carries no player, which is exactly the reading `SaveGuardCommand.IsOperator` treats as an
   operator.
4. The words `control rights` appear nowhere in the log, zero matches, so the gate refused nothing it
   should not have. The second `status` still shows `last save seen: 0 minutes ago` after the manual save.
5. `servermagicnumbers.json` still hashes to the baseline
   `0009b42944c53d74228bfc018ac8659034518dd34f7059d1c25356f6eff47bce`, and the runphase Shutdown line
   `lysaveguard: autosave interval: 30 now in force, was 0` is present.

## Boot F, rolling history

Headless, local instance only, never a live production server. Start from the defaults, with
rolling off. Delete leftover `.roll` files in `data/Saves` first. Commands after the boot idle
save has finished: `/saveguard status`, `/saveguard save`, list `data/Saves`, `/saveguard rolling on`,
`/saveguard save`, list `data/Saves`, `/saveguard save`, list `data/Saves`, `/saveguard rolling status`,
`/stop`.

Assert the `.roll` files before `/stop`, because the shutdown save rotates again.

1. With rolling off, the idle save and the first `/saveguard save` write no `.roll` files.
2. `/saveguard status` shows `rolling: off, keep 3`.
3. `/saveguard rolling on` is not refused from the console and answers
   `lysaveguard: rolling is on, keep 3. History copies start on the next world save.`
4. After the first `/saveguard save` with rolling on, `data/Saves/saveguard-test.vcdbs.roll2` exists
   and the live path is still `data/Saves/saveguard-test.vcdbs`.
5. After the second `/saveguard save` with rolling on, `data/Saves/saveguard-test.vcdbs.roll3` exists.
6. `/saveguard rolling status` lists keep 3 and a write timestamp for each present file.
7. The log carries `lysaveguard: rolling snapshot used reflink` or
   `lysaveguard: rolling snapshot used copy`.
8. `servermagicnumbers.json` still hashes to
   `0009b42944c53d74228bfc018ac8659034518dd34f7059d1c25356f6eff47bce`.
9. `/stop` still restores autosave: `lysaveguard: autosave interval: 30 now in force`.
10. After the boot, restore `data/ModConfig/lysaveguard.json` to the defaults and delete leftover
    `.roll` files.

## Known traps found while testing

1. A code mod whose assembly declares no `ModSystem` cannot boot at all: the loader answers
   `declared as code mod, but there are no .dll files that contain at least one ModSystem or has a
   ModInfo attribute`, so a scaffold-only build cannot be smoke booted.
2. A mod load path that sees `Releases/` logs `Multiple mods share the mod ID 'lysaveguard'
   ('lysaveguard', 'lysaveguard_0.1.0.zip'). Will only load the highest version one - v0.1.0.`,
   because that folder holds both `lysaveguard/` and `lysaveguard_0.1.0.zip`. The boot then runs the
   zip rather than the folder just rebuilt, so the assertion would test a stale copy. Load from the
   instance `mods/` folder, which is why `make test-server` builds, links, and loads from `MODS_DIR`.
3. The game runs the command's argument parsers before the handler and each parser pops the token
   it consumed, so a declared parser hides the first word from a hand written dispatch. `/saveguard`
   is registered with no parser for that reason.
4. The idle timer's first period starts at the mod start, so one save trail per boot is expected and
   must not be counted as a leak.
5. The old tick logger re-announced the previous reason when the verdict dropped back to nothing,
   which reads as a second save; only actionable verdicts are logged there now.
