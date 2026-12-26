# Save policy harness

`make test` is the layer that pins the save rules the mod's whole promise rests on. It
needs no game, no world and no network: it compiles the production files straight into the
test project and drives them with a fake clock, so a rule change that breaks a checked
behaviour breaks the run instead of the next server boot.

```bash
export VINTAGE_STORY=/path/to/vintagestory   # for the assembly references, not for a running game
make test
```

The target is `dotnet run --project tests/SavePolicyTest` and it refuses to start when
`VINTAGE_STORY` is unset, because the project resolves `VintagestoryAPI.dll` and
`Newtonsoft.Json.dll` out of that install.

## Production files compiled in

| File | What the harness can therefore pin |
|---|---|
| `lysaveguard/src/SaveGuardConfig.cs` | the twelve keys, their defaults, and the `Normalize` clamps |
| `lysaveguard/src/SavePolicy.cs` | every decision rule: debounce, session gate, minutes floor, the last-player-only branch, the idle timer, the autosave mapping and the single retry |
| `lysaveguard/src/AutoSaveKnob.cs` | boot value capture, write only on change, and the shutdown restore |
| `lysaveguard/src/SaveGuardCommand.cs` | the `/saveguard` permission table, and the two read forms answering with no caller in the args at all |
| `lysaveguard/src/SaveRequester.cs` | the type `SaveGuardCommand.Handle` takes, compiled in so the command file can be built here |
| `lysaveguard/src/RollingSaveStore.cs` | snapshot, rotate, trim, and the rolling status text, with no game type in the file |

The project references `VintagestoryAPI.dll` and `Newtonsoft.Json.dll` only, never
`VintagestoryLib.dll`. That is the proof that `SavePolicy`, `SaveGuardConfig`,
`AutoSaveKnob`, `SaveRequester`, `SaveGuardCommand` and `RollingSaveStore` hold no dependency on the game's
server internals: `MagicNum` is reached only through the injected read and write delegates,
and the harness hands it lambdas over plain fields.

## The two seams `SavePolicy` takes

`SavePolicy` is built from a clock and a log sink, and both are required arguments:

| Seam | Type | Harness side | Server side |
|---|---|---|---|
| clock | `Func<long>` of monotonic seconds | advanced by hand, tick by tick | `DateTimeOffset.UtcNow.ToUnixTimeSeconds()` |
| log sink | `Action<string>` | a list the checks read back | `api.Logger.Notification` |

The sink is required rather than optional because a blocked verdict reason the operator never
sees is a defect, not a quiet run: the only production construction once left the sink out and
every `no leave save: …` reason was computed and discarded. `BlockedLeaveReasonsReachTheLog`
reads the sink back and pins the session gate, the minutes floor and the debounce rejoin lines.

## Boundary discipline

Every window is aligned on the five second tick and ends at the tick its rule is meant to
fire, so a check breaks when its own rule flips and not only when behaviour drifts far. The
five timing rules are each pinned at the boundary, with the blocked case one tick short and
the passing case exactly on it:

| Rule | Check that owns the boundary |
|---|---|
| `player_absent_debounce_seconds` | `the leave save fires at the debounce window` |
| `idle_save_interval_minutes` | `the idle save fires at the interval while empty`, plus `no idle save between the intervals` |
| `min_player_session_minutes` | `a session at the gate threshold does save on leave` |
| `min_minutes_between_saves` | `the same shape at the minutes floor boundary does save` |
| the single retry window | `the retry fires once the window has passed` |
| the operator autosave override | `an operator override outranks the flags while empty` |

Each of those six comparisons was inverted by hand in `SavePolicy` and every inversion
failed its own labelled check, which is the proof `make test` is worth keeping. The log sink
was neutered the same way and failed exactly the three reason-line checks.

## The command permission table

The command is registered at the `chat` privilege, so `SaveGuardCommand.RequiresControl` is the
only thing separating a player's read forms from an operator's write forms. Every form the mod
answers is pinned on one side of that line or the other:

| Form | Pinned as |
|---|---|
| `/saveguard status`, bare `/saveguard`, bare `/saveguard autosave`, an unknown word | open to any player |
| `/saveguard save`, `autosave on`, `autosave off`, `autosave auto`, `autosave <seconds>` | needs `controlserver` |
| `/saveguard rolling`, `/saveguard rolling status`, `/saveguard rolling on`, `/saveguard rolling off`, `/saveguard rolling keep`, `/saveguard rolling keep <N>` | needs `controlserver` |

Two checks go further than the table and drive `Handle` itself with a `TextCommandCallingArgs`
carrying no `Caller` at all: the status block still answers and a bare `autosave` still reports,
which is the proof the gate never runs on a read form. The same pair asserts that a read form
moves no autosave value, and one check pins that the refusal line names the forms that stay open.

## What sits behind the game instead

`SaveGuardSystem` needs a running server (a `ModSystem`), and the privilege objects the command
gate reads (`Caller.HasPrivilege` for a real player, the console caller that `SaveRequester`
builds) cannot be fabricated without one. So the live half of `SaveGuardCommand` and everything
in `SaveRequester` stay pinned by the local-instance boots and their log assertions in
`docs/testing.md`, not here.
The clock is the one seam both sides share: `SavePolicy` takes a `Func<long>` of monotonic
seconds, so the harness advances it by hand and the system injects the wall clock.
