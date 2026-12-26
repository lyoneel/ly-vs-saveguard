using System;
using System.Globalization;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace lysaveguard
{
    /// <summary>
    /// The /saveguard command surface. Subcommands are dispatched by hand, because the
    /// subcommand builder sits in VintagestoryLib and not in the API a mod compiles against.
    /// Replies always go out as Success: the console writes the StatusMessage to the log, and an
    /// Error status would spam the console for a bare /saveguard.
    /// Reading is open to anyone who can chat. Only the forms that write a save or move the
    /// interval need the server's control rights, and RequiresControl is the one table that says
    /// which is which.
    /// </summary>
    public static class SaveGuardCommand
    {
        public const string Usage =
            "usage: /saveguard status | /saveguard save | /saveguard autosave on | /saveguard autosave off | /saveguard autosave auto | /saveguard autosave <seconds> | /saveguard rolling status | /saveguard rolling on | /saveguard rolling off | /saveguard rolling keep <N>";

        public const string NeedsRights =
            "lysaveguard: that one needs the server's control rights. /saveguard status and a bare /saveguard autosave are open to everyone, the rest is for whoever runs the server.";

        /// <summary>
        /// The whole permission table for this command. A form that only reports is open, a form
        /// that changes anything is not. A bare `autosave` reports the value in force, so it sits
        /// on the open side, and an unknown word only prints the usage line.
        /// </summary>
        public static bool RequiresControl(string word, string second)
        {
            switch (word) {
            case "save":
                return true;
            case "autosave":
                return !string.IsNullOrEmpty(second);
            case "rolling":
                return true;
            default:
                return false;
            }
        }

        // The console carries no player and holds every privilege, which is the same reading the
        // game's own gate makes, so a console call is never refused by this check.
        static bool IsOperator(TextCommandCallingArgs args)
        {
            if (args.Caller == null || args.Caller.Player == null) return true;

            return args.Caller.HasPrivilege(Privilege.controlserver);
        }

        public static TextCommandResult Handle(
            SavePolicy policy,
            AutoSaveKnob autosaveKnob,
            SaveRequester requester,
            SaveGuardConfig config,
            TextCommandCallingArgs args,
            AutoSaveKnob chunkTtlKnob = null,
            RollingSaveStore rolling = null,
            Action persistConfig = null)
        {
            // No parser is registered on this command, so RawArgs still holds every token the
            // caller typed, including the first word.
            string word = args.RawArgs != null && args.RawArgs.Length > 0 ? args.RawArgs[0].ToLower() : "";
            string second = args.RawArgs != null && args.RawArgs.Length > 1 ? args.RawArgs[1].ToLower() : "";

            // The command is registered at Privilege.chat, so this is the gate that keeps the
            // write side of the surface with the operator. It runs before anything is touched.
            if (RequiresControl(word, second) && !IsOperator(args)) {
                return TextCommandResult.Success(NeedsRights);
            }

            switch (word) {
            case "status":
                return TextCommandResult.Success(Status(policy, autosaveKnob, chunkTtlKnob, config, rolling));

            case "save":
                requester.Request("the operator asked for one through /saveguard save");
                return TextCommandResult.Success("lysaveguard: save requested through the built-in autosave routine, watch the log for the save trail.");

            case "autosave":
                return Autosave(args, policy, autosaveKnob, config);

            case "rolling":
                return Rolling(args, config, rolling, persistConfig);

            case "":
                return TextCommandResult.Success("lysaveguard: " + Usage);

            default:
                return TextCommandResult.Success("lysaveguard: " + Usage);
            }
        }

        static TextCommandResult Autosave(TextCommandCallingArgs args, SavePolicy policy, AutoSaveKnob autosaveKnob, SaveGuardConfig config)
        {
            string second = args.RawArgs != null && args.RawArgs.Length > 1 ? args.RawArgs[1].ToLower() : "";

            switch (second) {
            case "on": {
                policy.SetAutosaveOverride(autosaveKnob.BootValue);
                autosaveKnob.Apply(autosaveKnob.BootValue);
                return TextCommandResult.Success(
                    $"lysaveguard: the vanilla autosave runs again at {autosaveKnob.BootValue}s and the mod holds that value for this session. "
                    + "/saveguard autosave auto hands the interval back to the config flags.");
            }

            case "off":
                policy.SetAutosaveOverride(0);
                autosaveKnob.Apply(0);
                return TextCommandResult.Success(
                    "lysaveguard: the vanilla interval autosave is off for this session, and the config flags cannot raise it until /saveguard autosave auto or a restart.");

            case "auto": {
                policy.ClearAutosaveOverride();
                long back = policy.AutosaveSecondsFor(policy.OnlineCount);
                autosaveKnob.Apply(back);
                return TextCommandResult.Success(
                    $"lysaveguard: the interval is back under the config flags, {back}s in force with "
                    + $"autosave_while_empty={config.autosave_while_empty} and autosave_while_online={config.autosave_while_online}.");
            }

            case "":
                return TextCommandResult.Success(
                    $"lysaveguard: autosave in force {autosaveKnob.CurrentValue}s, boot value {autosaveKnob.BootValue}s, "
                    + (policy.AutosaveOverrideActive
                        ? $"held at the operator value {policy.AutosaveOverrideSeconds}s."
                        : "follows the config flags. ")
                    + "Pass on, off, auto, or a number of seconds.");

            default: {
                if (!long.TryParse(second, NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds) || seconds < 0) {
                    return TextCommandResult.Success("lysaveguard: " + Usage);
                }

                policy.SetAutosaveOverride(seconds);
                autosaveKnob.Apply(seconds);
                string note = seconds > 0 && seconds < 15
                    ? " The game floors a positive interval at 15 seconds, so it may run higher than you asked."
                    : "";
                return TextCommandResult.Success($"lysaveguard: autosave interval set to {seconds}s and held there for this session.{note}");
            }
            }
        }

        static TextCommandResult Rolling(TextCommandCallingArgs args, SaveGuardConfig config, RollingSaveStore rolling, Action persistConfig)
        {
            if (rolling == null) return TextCommandResult.Success("lysaveguard: " + Usage);

            string second = args.RawArgs != null && args.RawArgs.Length > 1 ? args.RawArgs[1].ToLower() : "";
            string third = args.RawArgs != null && args.RawArgs.Length > 2 ? args.RawArgs[2] : "";

            switch (second) {
            case "":
            case "status":
                return TextCommandResult.Success(rolling.StatusBlock());

            case "on":
                config.rolling_saves = true;
                return TextCommandResult.Success(PersistRolling(
                    persistConfig,
                    $"lysaveguard: rolling is on, keep {config.rolling_keep}. History copies start on the next world save."));

            case "off":
                config.rolling_saves = false;
                return TextCommandResult.Success(PersistRolling(
                    persistConfig,
                    "lysaveguard: rolling is off. History files already on disk are left in place."));

            case "keep":
                if (string.IsNullOrEmpty(third)) {
                    return TextCommandResult.Success($"lysaveguard: rolling keep is {config.rolling_keep}");
                }

                if (!int.TryParse(third, NumberStyles.Integer, CultureInfo.InvariantCulture, out int asked)
                    || asked < SaveGuardConfig.MinRollingKeep
                    || asked > SaveGuardConfig.MaxRollingKeep) {
                    return TextCommandResult.Success("lysaveguard: " + Usage);
                }

                config.rolling_keep = asked;
                rolling.TrimToKeep();
                return TextCommandResult.Success(PersistRolling(
                    persistConfig,
                    $"lysaveguard: rolling keep set to {asked}."));

            default:
                return TextCommandResult.Success("lysaveguard: " + Usage);
            }
        }

        static string PersistRolling(Action persistConfig, string ok)
        {
            if (persistConfig == null) return ok;

            try {
                persistConfig();
                return ok;
            } catch (Exception) {
                return ok + " The change is live for this session and the config write failed.";
            }
        }

        static string Status(SavePolicy policy, AutoSaveKnob autosaveKnob, AutoSaveKnob chunkTtlKnob, SaveGuardConfig config, RollingSaveStore rolling)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("lysaveguard: status");
            sb.AppendLine($"  online players: {policy.OnlineCount}, server empty: {policy.ServerEmpty}");
            sb.AppendLine($"  occupied this period: {policy.OccupiedSeconds / 60} minutes, session gate {config.min_player_session_minutes} minutes");
            sb.AppendLine($"  autosave in force: {autosaveKnob.CurrentValue}s, boot value {autosaveKnob.BootValue}s, "
                + (policy.AutosaveOverrideActive
                    ? $"held at the operator value {policy.AutosaveOverrideSeconds}s"
                    : "follows the config flags"));
            sb.AppendLine($"  autosave flags: while_empty={config.autosave_while_empty}, while_online={config.autosave_while_online}");
            sb.AppendLine($"  leave path: save_on_player_leave={config.save_on_player_leave}, only_when_last_player_leaves={config.save_only_when_last_player_leaves}");
            sb.AppendLine($"  floors: session {config.min_player_session_minutes} min, between saves {config.min_minutes_between_saves} min, debounce {config.player_absent_debounce_seconds}s");
            sb.AppendLine($"  idle path: idle_save={config.idle_save}, interval {config.idle_save_interval_minutes} min");

            if (rolling != null) {
                sb.AppendLine(rolling.SummaryLine());
            }

            if (chunkTtlKnob != null) {
                sb.AppendLine($"  chunk RAM TTL in force: {chunkTtlKnob.CurrentValue}ms, boot value {chunkTtlKnob.BootValue}ms, key chunk_ram_ttl_seconds={config.chunk_ram_ttl_seconds}");
            }

            sb.AppendLine(policy.LastSaveKnown
                ? $"  last save seen: {policy.LastSaveSecondsAgo / 60} minutes ago"
                : "  last save seen: none since the mod started");
            sb.Append($"  last decision: {(string.IsNullOrEmpty(policy.LastVerdictReason) ? "nothing yet" : policy.LastVerdictReason)}");

            return sb.ToString();
        }
    }
}
