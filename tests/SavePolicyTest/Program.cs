using System;
using System.Collections.Generic;
using System.IO;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using lysaveguard;

namespace lysaveguard.tests
{
    public static class Program
    {
        static int checks;
        static int failures;
        static long now;

        static void Check(bool condition, string label)
        {
            checks++;

            if (condition) {
                Console.WriteLine($"ok   {label}");
                return;
            }

            failures++;
            Console.WriteLine($"FAIL {label}");
        }

        static long Clock() => now;

        static readonly List<string> logLines = new List<string>();

        static void RecordedLog(string line) => logLines.Add(line);

        static bool LoggedLine(string fragment) => logLines.Exists(line => line.Contains(fragment));

        static SavePolicy Policy(SaveGuardConfig config) => new SavePolicy(config, Clock, RecordedLog);

        // Runs the policy over every tick from 'from' to 'to' and reports the first verdict that
        // asks for something, or None when the whole window stays quiet. Later verdicts are
        // ignored on purpose, so a window cannot hide the moment a save was first requested.
        static SaveVerdict RunWindow(SavePolicy policy, long from, long to, int count)
        {
            SaveVerdict first = SaveVerdict.None;

            for (long at = from; at <= to; at += 5) {
                now = at;
                SaveVerdict verdict = policy.Tick(count);

                if (first == SaveVerdict.None && verdict != SaveVerdict.None) first = verdict;
            }

            return first;
        }

        static SaveVerdict Empty(SavePolicy policy, long from, long to) => RunWindow(policy, from, to, 0);

        static SaveVerdict Online(SavePolicy policy, long from, long to, int count = 1) => RunWindow(policy, from, to, count);

        public static int Main()
        {
            LeaveOutsideDebounceSaves();
            RejoinInsideDebounceCancels();
            ShortSessionGateBlocksLeaveSave();
            MinutesFloorBlocksLeaveSave();
            LastPlayerOnlyFlagStaysSilentWhileOthersRemain();
            AnyPlayerFlagSavesMidDeparture();
            IdleSaveRespectsInterval();
            IdleSaveFlagOffNeverFires();
            AutosaveSuppressedWhileEmpty();
            AutosaveOffWhileOnlineByDefault();
            AutosaveBootValueWhenFlagOn();
            OperatorOverrideHoldsAgainstTheFlags();
            KnobRestoreReturnsBootValue();
            RefusedSaveRetriesOnceThenStops();
            BlockedLeaveReasonsReachTheLog();
            ChunkTtlZeroNeverWritesStatic();
            ChunkTtlAppliedAndRestored();
            CommandPermissionTable();
            RollingSavesChecks();

            Console.WriteLine($"{checks - failures}/{checks} checks passed");
            return failures == 0 ? 0 : 1;
        }

        static void LeaveOutsideDebounceSaves()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);

            Check(Empty(policy, 0, 0) == SaveVerdict.None, "a server that was never occupied asks for no leave save");

            Online(policy, 1000, 3995);
            now = 4000;
            policy.Tick(0);
            SaveVerdict inside = Empty(policy, 4005, 4025);
            now = 4030;
            SaveVerdict atWindow = policy.Tick(0);
            now = 4035;
            SaveVerdict after = policy.Tick(0);

            Check(inside == SaveVerdict.None, "the leave save waits while the debounce window is still open");
            Check(atWindow == SaveVerdict.RequestSave, "the leave save fires at the debounce window");
            Check(after == SaveVerdict.None, "the leave save fires exactly once per emptying");
            Check(policy.LastVerdictReason.Contains("leave save"), "the reason names the leave save");
        }

        static void RejoinInsideDebounceCancels()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 3995);
            now = 4000;
            policy.Tick(0);
            Check(policy.PendingLeaveSave, "the emptying arms the pending leave save at once");
            Check(Empty(policy, 4005, 4025) == SaveVerdict.None, "nothing is asked for while the debounce window is open");
            Check(policy.PendingLeaveSave, "the pending leave save is still armed inside the debounce window");

            Check(Online(policy, 4029, 4395) == SaveVerdict.None, "a rejoin inside the window asks for no save");
            now = 4400;
            policy.Tick(1);
            Check(!policy.PendingLeaveSave, "the rejoin drops the pending leave save");
            Check(policy.OccupiedSeconds == 3371, "the occupancy clock keeps running instead of restarting");

            now = 5000;
            policy.Tick(0);
            SaveVerdict later = Empty(policy, 5005, 5099);

            Check(later == SaveVerdict.RequestSave, "the later emptying still saves once the debounce closes");
        }

        static void ShortSessionGateBlocksLeaveSave()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 2735);
            now = 2740;
            policy.Tick(0);
            SaveVerdict blocked = Empty(policy, 2745, 2899);

            Check(blocked == SaveVerdict.None, "a session shorter than the gate never saves on leave");
            Check(policy.LastVerdictReason.Contains("session gate"), "the blocked leave names the session gate as the reason");

            Online(policy, 3000, 4795);
            now = 4800;
            policy.Tick(0);
            SaveVerdict allowed = Empty(policy, 4805, 4899);

            Check(allowed == SaveVerdict.RequestSave, "a session at the gate threshold does save on leave");
        }

        static void MinutesFloorBlocksLeaveSave()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            config.min_player_session_minutes = 0;
            config.min_minutes_between_saves = 30;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 4595);
            now = 4600;
            policy.Tick(0);
            SaveVerdict first = Empty(policy, 4605, 4699);
            policy.NoteSaveHappened(4630);

            Online(policy, 5000, 6195);
            now = 6200;
            policy.Tick(0);
            SaveVerdict blocked = Empty(policy, 6205, 6299);

            Check(first == SaveVerdict.RequestSave, "the first emptying saves once the floors are clear");
            Check(blocked == SaveVerdict.None, "a second emptying inside the minutes floor does not save");
            Check(policy.LastVerdictReason.Contains("min_minutes_between_saves"), "the blocked leave names the minutes floor as the reason");

            Online(policy, 6300, 6395);
            now = 6400;
            policy.Tick(0);
            SaveVerdict allowed = Empty(policy, 6405, 6499);

            Check(allowed == SaveVerdict.RequestSave, "the same shape at the minutes floor boundary does save");
        }

        static void LastPlayerOnlyFlagStaysSilentWhileOthersRemain()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            config.save_only_when_last_player_leaves = true;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 3995);
            now = 4000;
            policy.Tick(2);
            SaveVerdict mid = Online(policy, 4005, 4995, 1);

            Check(mid == SaveVerdict.None, "a departure that leaves players online never saves while the flag is on");
            Check(policy.AutosaveSecondsFor(1) == 0, "the vanilla autosave stays off while players remain online");

            now = 5000;
            policy.Tick(0);
            SaveVerdict emptied = Empty(policy, 5005, 5099);

            Check(emptied == SaveVerdict.RequestSave, "the emptying itself still takes the leave path with the flag on");
        }

        static void AnyPlayerFlagSavesMidDeparture()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            config.save_only_when_last_player_leaves = false;
            config.min_player_session_minutes = 0;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 3995);
            now = 4000;
            policy.Tick(2);
            now = 4005;
            policy.Tick(1);
            SaveVerdict inside = Online(policy, 4010, 4030, 1);
            SaveVerdict mid = Online(policy, 4040, 4099, 1);
            SaveVerdict again = Online(policy, 4105, 4199, 1);

            Check(inside == SaveVerdict.None, "the mid session save waits for its own debounce window");
            Check(mid == SaveVerdict.RequestSave, "with the flag off a departure that leaves players online saves once");
            Check(policy.LastVerdictReason.Contains("others stayed online"), "the reason names a mid session departure");
            Check(again == SaveVerdict.None, "the mid session save fires exactly once per departure");
        }

        static void IdleSaveRespectsInterval()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = true;
            config.idle_save_interval_minutes = 1;
            SavePolicy policy = Policy(config);

            now = 0;
            SaveVerdict boot = policy.Tick(0);
            SaveVerdict before = Empty(policy, 5, 55);
            SaveVerdict atInterval = Empty(policy, 60, 60);
            SaveVerdict inTheGap = Empty(policy, 65, 115);
            SaveVerdict second = Empty(policy, 120, 120);

            Check(boot == SaveVerdict.RequestSave, "the idle timer starts its first period at the mod start");
            Check(before == SaveVerdict.None, "no idle save before the interval has passed");
            Check(atInterval == SaveVerdict.RequestSave, "the idle save fires at the interval while empty");
            Check(inTheGap == SaveVerdict.None, "no idle save between the intervals");
            Check(second == SaveVerdict.RequestSave, "the idle save fires again one interval later");
            Check(policy.LastVerdictReason.Contains("idle save"), "the reason names the idle save");
        }

        static void IdleSaveFlagOffNeverFires()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);

            now = 0;
            SaveVerdict first = policy.Tick(0);
            SaveVerdict late = Empty(policy, 5, 100005);

            Check(first == SaveVerdict.None, "no idle save with the flag off at the mod start");
            Check(late == SaveVerdict.None, "no idle save with the flag off after many hours empty");
            Check(!policy.RetryPending, "nothing is queued while the idle path is off");
        }

        static void AutosaveSuppressedWhileEmpty()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            SavePolicy policy = Policy(config);
            policy.BootAutosaveSeconds = 300;

            Check(policy.AutosaveSecondsFor(0) == 0, "with both autosave flags off the interval is 0 while empty");

            config.autosave_while_empty = false;
            config.autosave_while_online = true;
            Check(policy.AutosaveSecondsFor(0) == 0, "the empty state ignores the online flag");

            config.autosave_while_empty = true;
            config.autosave_while_online = false;
            Check(policy.AutosaveSecondsFor(0) == 300, "the empty flag alone puts the boot interval back while empty");
        }

        static void AutosaveOffWhileOnlineByDefault()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            SavePolicy policy = Policy(config);
            policy.BootAutosaveSeconds = 300;

            Check(policy.AutosaveSecondsFor(1) == 0, "with both autosave flags off the interval is 0 while players are online");
            Check(policy.AutosaveSecondsFor(4) == 0, "the online interval stays 0 whatever the player count");

            config.autosave_while_empty = true;
            Check(policy.AutosaveSecondsFor(1) == 0, "the empty flag never leaks into the online state");
        }

        static void AutosaveBootValueWhenFlagOn()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            SavePolicy policy = Policy(config);
            policy.BootAutosaveSeconds = 30;

            config.autosave_while_online = true;
            Check(policy.AutosaveSecondsFor(1) == 30, "the online flag returns the captured boot value");

            config.autosave_while_online = false;
            config.autosave_while_empty = true;
            Check(policy.AutosaveSecondsFor(0) == 30, "the empty flag returns the same boot value");

            config.autosave_while_empty = false;
            Check(policy.AutosaveSecondsFor(0) == 0, "switching the flag back off returns to suppression");
        }

        static void OperatorOverrideHoldsAgainstTheFlags()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);
            policy.BootAutosaveSeconds = 300;

            Check(policy.AutosaveSecondsFor(0) == 0 && policy.AutosaveSecondsFor(2) == 0, "the flag mapping suppresses the interval in both states");

            policy.SetAutosaveOverride(600);
            Check(policy.AutosaveSecondsFor(0) == 600, "an operator override outranks the flags while empty");
            Check(policy.AutosaveSecondsFor(2) == 600, "an operator override outranks the flags while online");

            now = 1000;
            policy.Tick(0);
            now = 1005;
            policy.Tick(1);
            Check(policy.AutosaveSecondsFor(0) == 600 && policy.AutosaveSecondsFor(1) == 600, "the override survives the tick and a state change");

            policy.SetAutosaveOverride(0);
            Check(policy.AutosaveSecondsFor(0) == 0, "the off form is an override to zero, not the absence of one");
            Check(policy.AutosaveOverrideActive, "an override of zero is still reported as an override");

            policy.ClearAutosaveOverride();
            config.autosave_while_empty = true;
            Check(!policy.AutosaveOverrideActive, "handing it back clears the override");
            Check(policy.AutosaveSecondsFor(0) == 300, "the flags decide again once the override is handed back");
        }

        static void KnobRestoreReturnsBootValue()
        {
            long value = 300;
            int writes = 0;
            AutoSaveKnob knob = new AutoSaveKnob(() => value, written => { value = written; writes++; }, null, "lysaveguard: autosave interval");

            Check(knob.BootValue == 300, "the knob captures the boot value before any write");
            knob.Apply(0);
            Check(value == 0 && writes == 1, "applying 0 writes the suppression value once");
            knob.Apply(0);
            Check(writes == 1, "applying the value already in force writes nothing");
            knob.Apply(30);
            Check(value == 30 && writes == 2, "the command path can set a new interval");
            knob.Restore();
            Check(value == 300 && writes == 3, "the shutdown restore writes the boot value back");
        }

        static void RefusedSaveRetriesOnceThenStops()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 3995);
            now = 4000;
            policy.Tick(0);
            SaveVerdict requested = Empty(policy, 4005, 4030);

            policy.NoteSaveRefused();
            now = 4035;
            SaveVerdict waiting = policy.Tick(0);

            Check(requested == SaveVerdict.RequestSave, "the leave path asks for a save");
            Check(waiting == SaveVerdict.None && policy.RetryPending, "a refusal waits out the retry window");

            now = 4040;
            SaveVerdict retried = policy.Tick(0);
            Check(retried == SaveVerdict.RetrySave, "the retry fires once the window has passed");

            policy.NoteSaveRefused();
            Check(policy.LastVerdictReason.Contains("giving up"), "the second refusal logs the give up reason");

            now = 4045;
            SaveVerdict quiet = policy.Tick(0);
            Check(!policy.RetryPending && quiet == SaveVerdict.None, "a second refusal ends the attempt for good");
        }

        // The blocked verdicts are the answers an operator asks for: why nothing was written. A
        // policy built without a log sink used to compute them and throw them away, so each of
        // the four block reasons is asserted to arrive at the sink here.
        static void BlockedLeaveReasonsReachTheLog()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.idle_save = false;
            config.min_player_session_minutes = 1;
            config.min_minutes_between_saves = 1;
            config.player_absent_debounce_seconds = 5;
            SavePolicy policy = Policy(config);

            Online(policy, 1000, 1040);
            now = 1045;
            policy.Tick(0);
            SaveVerdict gated = Empty(policy, 1050, 1060);

            Check(gated == SaveVerdict.None, "a session shorter than the gate asks for nothing");
            Check(LoggedLine("no leave save: the session gate"), "the session gate block reaches the log");

            logLines.Clear();
            Online(policy, 2000, 2695);
            now = 2700;
            policy.NoteSaveHappened(2700);
            policy.Tick(1);
            now = 2705;
            policy.Tick(0);
            SaveVerdict floored = Empty(policy, 2710, 2740);

            Check(floored == SaveVerdict.None, "the minutes floor asks for nothing");
            Check(LoggedLine("min_minutes_between_saves wants"), "the minutes floor block reaches the log");

            logLines.Clear();
            SaveGuardConfig offConfig = new SaveGuardConfig();
            offConfig.idle_save = false;
            offConfig.save_on_player_leave = false;
            offConfig.player_absent_debounce_seconds = 5;
            SavePolicy offPolicy = Policy(offConfig);

            Online(offPolicy, 1000, 1095);
            now = 1100;
            offPolicy.Tick(0);
            Empty(offPolicy, 1105, 1140);

            Check(!offPolicy.PendingLeaveSave, "with the leave flag off a departure never arms a pending save");
            Check(logLines.Count == 0, "a flag that is off stays silent rather than logging every departure");

            logLines.Clear();
            SaveGuardConfig debounceConfig = new SaveGuardConfig();
            debounceConfig.idle_save = false;
            debounceConfig.player_absent_debounce_seconds = 30;
            SavePolicy debouncePolicy = Policy(debounceConfig);

            Online(debouncePolicy, 1000, 1995);
            now = 2000;
            debouncePolicy.Tick(0);
            Online(debouncePolicy, 2005, 2025);

            Check(LoggedLine("rejoined inside the debounce window"), "the dropped pending leave save reaches the log");
        }

        static void ChunkTtlZeroNeverWritesStatic()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            int value = 15000;
            int writes = 0;
            AutoSaveKnob knob = new AutoSaveKnob(() => value, written => { value = (int)written; writes++; }, null, "lysaveguard: chunk RAM TTL");

            Check(config.chunk_ram_ttl_seconds == 0, "the chunk RAM key is off by default");

            if (config.chunk_ram_ttl_seconds > 0) knob.Apply(config.chunk_ram_ttl_seconds * 1000L);
            knob.Restore();

            Check(writes == 0 && value == 15000, "with the key at 0 the game chunk TTL is never written at all");
            Check(knob.BootValue == 15000, "the untouched knob still reports the operator value as its boot value");
        }

        static void ChunkTtlAppliedAndRestored()
        {
            SaveGuardConfig config = new SaveGuardConfig();
            config.chunk_ram_ttl_seconds = 120;
            int value = 15000;
            AutoSaveKnob knob = new AutoSaveKnob(() => value, written => value = (int)written, null, "lysaveguard: chunk RAM TTL");

            if (config.chunk_ram_ttl_seconds > 0) knob.Apply(config.chunk_ram_ttl_seconds * 1000L);
            Check(value == 120000, "a positive key applies the value in milliseconds");

            knob.Restore();
            Check(value == 15000, "the chunk TTL boot value is written back on shutdown");
        }

        // The command surface is registered at the chat privilege, so this table is the only
        // thing that keeps the write side with an operator. Every form the mod can be asked for
        // is pinned here, plus the proof that a read form runs with no caller rights at all.
        static void CommandPermissionTable()
        {
            Check(!SaveGuardCommand.RequiresControl("status", ""), "a player may read the status");
            Check(!SaveGuardCommand.RequiresControl("", ""), "a bare /saveguard prints the usage line for anyone");
            Check(!SaveGuardCommand.RequiresControl("autosave", ""), "a bare autosave only reports the value in force");
            Check(!SaveGuardCommand.RequiresControl("somethingelse", ""), "an unknown word asks for nothing");

            Check(SaveGuardCommand.RequiresControl("save", ""), "asking for a save needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("autosave", "on"), "autosave on needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("autosave", "off"), "autosave off needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("autosave", "auto"), "autosave auto needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("autosave", "300"), "autosave with a number needs the server's control rights");

            SaveGuardConfig config = new SaveGuardConfig();
            SavePolicy policy = Policy(config);
            int autosave = 300;
            AutoSaveKnob knob = new AutoSaveKnob(() => autosave, written => autosave = (int)written, null, "lysaveguard: autosave interval");

            TextCommandCallingArgs statusArgs = new TextCommandCallingArgs { RawArgs = new CmdArgs("status") };
            TextCommandResult status = SaveGuardCommand.Handle(policy, knob, null, config, statusArgs);

            Check(status.Status == EnumCommandStatus.Success, "the status path runs with no caller in it at all");
            Check(status.StatusMessage != null && status.StatusMessage.Contains("lysaveguard: status"), "a caller holding no rights still gets the status block");

            TextCommandCallingArgs bareArgs = new TextCommandCallingArgs { RawArgs = new CmdArgs("autosave") };
            TextCommandResult bare = SaveGuardCommand.Handle(policy, knob, null, config, bareArgs);

            Check(bare.StatusMessage != null && bare.StatusMessage.Contains("autosave in force 300s"), "a bare autosave reports instead of refusing");
            Check(!bare.StatusMessage.Contains("control rights"), "a read form is never answered with the rights refusal");
            Check(autosave == 300, "a read form never moves the autosave value");
            Check(SaveGuardCommand.NeedsRights.Contains("/saveguard status"), "the refusal names the forms that stay open");
        }

        static void RollingSavesChecks()
        {
            SaveGuardConfig defaults = new SaveGuardConfig();
            Check(!defaults.rolling_saves, "rolling is off by default");
            Check(defaults.rolling_keep == 3, "rolling keep defaults to 3");

            Check(SaveGuardCommand.RequiresControl("rolling", ""), "a bare rolling form needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("rolling", "status"), "rolling status needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("rolling", "on"), "rolling on needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("rolling", "off"), "rolling off needs the server's control rights");
            Check(SaveGuardCommand.RequiresControl("rolling", "keep"), "rolling keep needs the server's control rights");

            string folder = Path.Combine(Path.GetTempPath(), "lysaveguard-rolling-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string live = Path.Combine(folder, "world.vcdbs");

            try {
                File.WriteAllText(live, "P");
                bool on = false;
                int keep = 3;
                RollingSaveStore store = new RollingSaveStore(live, () => on, () => keep, RecordedLog);

                store.RotateBeforeSave();
                Check(!File.Exists(live + ".roll2") && !File.Exists(live + ".roll3"), "RotateBeforeSave writes nothing when disabled");

                on = true;
                store.RotateBeforeSave();
                Check(File.ReadAllText(live + ".roll2") == "P" && !File.Exists(live + ".roll3"), "the first snapshot keeps the pre-save live file as roll2");

                File.WriteAllText(live, "A");
                store.RotateBeforeSave();
                Check(File.ReadAllText(live + ".roll2") == "A" && File.ReadAllText(live + ".roll3") == "P", "the second snapshot rotates the previous history into roll3");

                File.WriteAllText(live, "B");
                store.RotateBeforeSave();
                Check(File.ReadAllText(live + ".roll2") == "B" && File.ReadAllText(live + ".roll3") == "A", "the third snapshot drops the oldest history when keep is 3");

                File.WriteAllText(live, "C");
                store.RotateBeforeSave();
                Check(File.ReadAllText(live) == "C" && File.ReadAllText(live + ".roll2") == "C" && File.ReadAllText(live + ".roll3") == "B", "the fourth snapshot leaves live, roll2, and roll3");

                keep = 4;
                File.WriteAllText(live, "D");
                store.RotateBeforeSave();
                Check(File.Exists(live + ".roll4"), "raising keep lets a later save fill the new slot");

                keep = 3;
                store.TrimToKeep();
                Check(!File.Exists(live + ".roll4") && File.Exists(live + ".roll2") && File.Exists(live + ".roll3"), "trim when keep drops from 4 to 3 deletes the extra history file");

                SaveGuardConfig config = new SaveGuardConfig();
                SavePolicy policy = Policy(config);
                int autosave = 300;
                AutoSaveKnob knob = new AutoSaveKnob(() => autosave, written => autosave = (int)written, null, "lysaveguard: autosave interval");
                int persisted = 0;
                RollingSaveStore commandStore = new RollingSaveStore(live, () => config.rolling_saves, () => config.rolling_keep, RecordedLog);

                TextCommandCallingArgs statusArgs = new TextCommandCallingArgs { RawArgs = new CmdArgs("status") };
                TextCommandResult status = SaveGuardCommand.Handle(policy, knob, null, config, statusArgs, null, commandStore);
                Check(status.StatusMessage != null && status.StatusMessage.Contains("rolling: off, keep 3"), "status text can contain rolling: off, keep 3");

                TextCommandCallingArgs onArgs = new TextCommandCallingArgs { RawArgs = new CmdArgs("rolling on") };
                TextCommandResult turnedOn = SaveGuardCommand.Handle(policy, knob, null, config, onArgs, null, commandStore, () => persisted++);
                Check(config.rolling_saves, "rolling on sets the config flag");
                Check(persisted == 1, "the persist callback runs on rolling on");
                Check(turnedOn.StatusMessage != null && turnedOn.StatusMessage.Contains("rolling is on"), "rolling on answers that history starts on the next save");
            } finally {
                try {
                    Directory.Delete(folder, true);
                } catch (Exception) {
                }
            }
        }
    }
}
