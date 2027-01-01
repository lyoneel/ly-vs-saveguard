# ly-saveguard

Rules for agents working in this repository. This repository is self-contained:
build, test, and official-template updates are described here.

## Session start

1. Pull first: `git pull --ff-only` inside this folder.
2. The mod id, the project name and `ly-saveguard.sln` keep the older spelling until an
   id change runs as its own change.

## Version

When this repository is updated, bump `version` in `lysaveguard/modinfo.json` by at
least the minor number and reset the patch number to 0. `0.2.1` becomes `0.3.0`.
A major bump is allowed for a major release. A patch-only bump does not satisfy
this rule. Put the new version first in `docs/release-notes.md`. The release zip
name follows the new version.

## Build and verify

1. `make test` first: the game-free harness in `tests/SavePolicyTest` compiles
   `SavePolicy.cs`, `SaveGuardConfig.cs`, `AutoSaveKnob.cs`, `SaveRequester.cs`,
   `SaveGuardCommand.cs` and `RollingSaveStore.cs` straight in and drives them
   with an injected clock. It is the only check that needs no game, and it pins every save
   rule the mod's promise rests on.
2. `make build` next (`./build.sh`, CakeBuild). `make clean` removes `bin`, `obj`,
   `Releases` and the test output.
3. Behaviour behind the game (`SaveGuardSystem`, `SaveRequester`, `SaveGuardCommand`) is
   pinned only by the headless boots in `docs/testing.md`, run against a local dedicated
   server and read back from `data/Logs/server-main.log`. Those two paths, the harness and
   the boots, are the whole verification surface for this repository. Wiring the policy to
   the game logger is in that uncovered band, so a boot must show a blocked leave reason in
   the log, not just in `LastVerdictReason`.
4. Never test against a live production server. The live-host runbook lives in
   `docs/usage.md` for whoever runs it on the live host.
5. `bin/`, `obj/`, `Releases/` and `ModConfig/` are generated or runtime output and are
   never committed. The runtime config lives in `<dataPath>/ModConfig/lysaveguard.json`,
   outside this repository.
6. `make link` and `make test-server` need `MODS_DIR` and `DATA_PATH` for the server under
   test. `VINTAGE_STORY` must point at the game install.
7. CI lives in `ci/build.sh`, with thin wrappers in `.gitlab-ci.yml` and
   `.github/workflows/ci.yml`. Each forge reads its own wrapper.
   `ci/game-version` pins Vintage Story 1.22.7. When `VINTAGE_STORY` is unset, CI
   downloads the official dedicated-server tarball and checks `ci/game-sha256`.
   Pipelines run on merge requests, `master`, `public`, and tags.
   A tag `v` plus the `modinfo.json` version publishes the zip as a forge release.

## Two hard rules

1. Never call `MagicNum.Save()`. It serializes the current statics to
   `<dataPath>/servermagicnumbers.json`, so persisting a mod-applied value moves a value the
   operator set by hand and rewrites a file whose hash the tests use as a baseline. The only
   game statics this mod ever writes are `MagicNum.ServerAutoSave` and
   `MagicNum.UncompressedChunkTTL`, both in memory only, both restored in `Dispose`.
2. Never edit a live server's `servermagicnumbers.json` and never run the value-setting form
   `/magicnum autosaveintervall <n>` while the mod runs: it calls `MagicNum.Save()` and
   persists whatever the mod currently holds. The argument-free `/magicnum autosaveintervall`
   is read-only and safe, but it answers through the chat group, which reaches neither the
   log nor stdout from a piped console, so `/saveguard status` is the read-back used in tests.

## Shape of the mod

1. `SavePolicy` is the whole decision core and names no game type at all: the clock arrives
   as a `Func<long>` and the log sink arrives as a required `Action<string>`. Keep the sink
   required, because an optional one let the only production call site build a policy that
   computed its blocked-verdict reasons and threw them away. The game layer
   (`SaveGuardSystem`) reads the online count on a five second tick and holds no policy of its
   own. New rules go into `SavePolicy` so the harness can pin them.
2. `AutoSaveKnob.cs` owns the knob behaviour: boot value capture, write only on change, and the
   shutdown restore. The `MagicNum` statics themselves are named in exactly two places, the knob
   class (in the comment that explains the risk) and the `SaveGuardSystem` wiring that hands the
   read and write delegates over, because `AutoSaveKnob` is compiled into the game-free harness and
   must never reference `VintagestoryLib`. `MagicNum` sits in that library, not in the mod API, so a
   game update can rename or move it: keep it behind the delegates, and keep the start line logging
   the game version and the value applied. `MagicNum.Save()` stays forbidden.
3. No hook that returns a value to the game may be subscribed (`DidBreakBlock`,
   `CanUseBlock`, `MatchesRecipe` and friends). Nothing in this mod may change gameplay.
4. The online count is read on the tick, never inside `PlayerLeave` or `PlayerDisconnect`:
   `DisconnectPlayer` fires those before removing the client, so counting inside a handler is
   order dependent. Those two events are subscribed for logging only, keyed on the uid.
   `PlayerLeave` often runs after the connection is cleared, so the log line falls back to
   `ServerData.LastKnownPlayername` when `PlayerName` is empty.
5. Every save goes through the built-in `/autosavenow` as a console caller. Never
   reimplement a save and never call a save routine directly.
   Rolling history snapshots the live `.vcdbs` before the write and never renames or moves
   that live file. History files are `<livePath>.roll2` through `<livePath>.rollN`.
6. The `/saveguard` command is registered with no argument parser on purpose: a declared
   parser pops its token out of `RawArgs` before the handler runs, which hides the first word
   from the hand written dispatch. Keep `.IgnoreAdditionalArgs()` so the game's argument count
   gate does not reject `autosave on`.
7. Log and chat replies from this mod start with `lysaveguard: `, carry no curly braces (the
   game formats log lines, and an unexpected `{name}` throws), and go out as
   `TextCommandResult.Success` even for a bad argument, because an Error status is written to
   the console by the command path.
8. Target framework is net10.0, matching the shipped 1.22.7 assemblies. `modinfo.json` keeps
   `side` as `server` and `requiredOnClient` as false, and `ShouldLoad` is true only for the
   server side.

## Editing a test instance

1. Change one config key at a time with a targeted edit of the exact `"key": value` line in
   `ModConfig/lysaveguard.json`; never rewrite the file by hand.
2. Delete `data/Logs/server-main.log` and `data/Logs/server-crash.log` before a boot whose
   log is asserted, and let the server reach `/stop` on its own: killing it mid-run skips the
   shutdown save and the knob restore that the test is about.

## Official template and Cake updates

Run this when Anego publishes a newer Vintage Story mod template, when the game moves to a
new .NET target, or when restore reports a NuGet vulnerability in the Cake host.

Run it when any of these is true:

1. A `make build` restore prints `NU1903` or `NU1904` for a Cake transitive package
   such as `NuGet.Common`, `NuGet.Packaging`, or `NuGet.Protocol`.
2. The installed or published template versions move:
   `VintageStory.Mod.BasicTemplate`, `VintageStory.Mod.Templates`.
3. The game or the wiki says the target framework changed.
4. `dotnet list ZZCakeBuild/CakeBuild.csproj package --outdated` shows a newer
   `Cake.Frosting` than the pin recorded below.

A vulnerability in the Cake host stays in the build tool. It is not copied into the
shipped mod zip. Still refresh it: restore warnings hide real mod warnings, and the
official template is the supported pin.

Read these live. Do not trust a remembered version number.

| Source | What it pins |
|--------|----------------|
| NuGet `VintageStory.Mod.BasicTemplate` | `ZZCakeBuild/` layout used by this repository |
| NuGet `VintageStory.Mod.Templates` | `CakeBuild/` layout of the full `vsmod` template |
| GitHub `anegostudios/VSdotnetModTemplates` | source of those NuGet packages |
| GitHub `anegostudios/vsmodtemplate` | older sample repo; confirm it still matches the NuGet package |
| Wiki [Preparing For Code Mods](https://wiki.vintagestory.at/Modding:Preparing_For_Code_Mods) | .NET SDK and target-framework migration notes |

```bash
curl -fsSL https://api.nuget.org/v3-flatcontainer/vintagestory.mod.basictemplate/index.json
curl -fsSL https://api.nuget.org/v3-flatcontainer/vintagestory.mod.templates/index.json
```

Unpack the newest BasicTemplate package into a scratch directory and read the Cake project:

```bash
# replace VERSION with the newest value from the index
curl -fsSL -o /tmp/vs-basic.nupkg \
  "https://api.nuget.org/v3-flatcontainer/vintagestory.mod.basictemplate/VERSION/vintagestory.mod.basictemplate.VERSION.nupkg"
unzip -p /tmp/vs-basic.nupkg content/VintageStoryBasicMod/ZZCakeBuild/CakeBuild.csproj
unzip -p /tmp/vs-basic.nupkg content/VintageStoryBasicMod/ZZCakeBuild/Program.cs
unzip -p /tmp/vs-basic.nupkg README.md
```

Also read the template `*.csproj`, `Properties/launchSettings.json`, `build.sh`,
`build.ps1`, and `modinfo.json`. Take any README or wiki upgrade instruction into
account before editing this repository.

Adopt from the official template:

1. `ZZCakeBuild/CakeBuild.csproj` target framework.
2. Cake package pins: `Cake.Frosting`, `Cake.Json`, `Newtonsoft.Json`.
3. `AppendTargetFrameworkToOutputPath` on the Cake project when the template sets it.
4. `ZZCakeBuild/Program.cs` task graph, after keeping this repository's `ProjectName`.
5. `build.sh` and `build.ps1`, which must stay the standard one-liners.
6. The mod project's `TargetFramework`, matching the shipped game assemblies.
7. `Properties/launchSettings.json` when the template changes the client or server
   launch line.

Keep this repository's own shape even when a fresh template differs:

1. References stay limited to what the mod code imports.
2. `<Private>false</Private>` stays lower case.
3. `modinfo.json` keeps the local key order and the measured game dependency.
4. Do not turn on `<Nullable>enable</Nullable>` as part of a Cake sweep.
5. Makefile, ignore block, tests, and docs stay as they are unless the template
   change actually requires a plumbing edit.
6. A mod id or solution rename stays its own change.

If a vulnerability is reported and the official template has not moved yet, still
raise Cake only as far as a released Cake version whose `NuGet.*` pins clear the
advisory, then record that pin below. Prefer the official template pin when it
already clears the advisory. Do not bump a single transitive package such as
`NuGet.Common` under an older `Cake.Frosting`. `Cake.NuGet` owns that version.

After the pin change:

1. `git pull --ff-only`
2. `make test`
3. `make build`
4. Confirm restore no longer reports the advisory that started the update.
5. Confirm `Releases/lysaveguard/` and `Releases/lysaveguard_<version>.zip` exist.
6. Update the pin table below.

Never test against a live production server as part of this update.

Current recorded pins, last measured against the official 1.22 templates:

| Item | Pin |
|------|-----|
| Template packages | `VintageStory.Mod.BasicTemplate` 1.22.1, `VintageStory.Mod.Templates` 1.22.0 |
| Cake host TFM | `net10.0` |
| `Cake.Frosting` | 6.1.0 |
| `Cake.Json` | 7.0.1 |
| `Newtonsoft.Json` | 13.0.4 |
| Cake `NuGet.*` | 7.3.0 through Cake.Frosting 6.1.0 |
