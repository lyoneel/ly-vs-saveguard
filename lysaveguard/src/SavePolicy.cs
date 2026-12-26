using System;

namespace lysaveguard
{
    public enum SaveVerdict
    {
        None,
        RequestSave,
        RetrySave
    }

    /// <summary>
    /// The whole save policy with no game type anywhere in it: the clock arrives as a Func
    /// returning monotonic seconds and the log arrives as an Action, so every rule here runs in
    /// the game-free harness. The log is a required argument on purpose, because an optional one
    /// let the only production call site build a policy that silently swallowed every blocked
    /// verdict reason. SaveGuardSystem holds no policy of its own; it feeds the online count in
    /// and acts on the verdict that comes out.
    /// </summary>
    public sealed class SavePolicy
    {
        public const int RetryAfterSeconds = 10;

        readonly SaveGuardConfig config;
        readonly Func<long> nowSeconds;
        readonly Action<string> logLine;

        int onlineCount;
        long occupiedSeconds;
        long occupiedSinceSeconds = -1;
        long occupiedAtTransition;
        long lastSaveSeconds = long.MinValue;
        long lastIdleSaveSeconds = long.MinValue;
        long quietSinceSeconds = -1;
        bool pendingLeaveSave;
        bool pendingMidSave;
        int retryArmed;
        long retryDueSeconds = -1;
        int saveAttempts;
        long? autosaveOverride;

        public SavePolicy(SaveGuardConfig config, Func<long> nowSeconds, Action<string> logLine)
        {
            this.config = config;
            this.nowSeconds = nowSeconds;
            this.logLine = logLine;
        }

        public int OnlineCount => onlineCount;
        public bool ServerEmpty => onlineCount == 0;
        public long OccupiedSeconds => occupiedSeconds + OccupiedRunSeconds;
        public long LastSaveSecondsAgo => LastSaveKnown ? nowSeconds() - lastSaveSeconds : -1;
        public bool LastSaveKnown => lastSaveSeconds != long.MinValue;
        public string LastVerdictReason { get; private set; } = "";
        public bool PendingLeaveSave => pendingLeaveSave;
        public bool RetryPending => retryArmed > 0;
        public long BootAutosaveSeconds { get; set; }
        public bool AutosaveOverrideActive => autosaveOverride.HasValue;
        public long AutosaveOverrideSeconds => autosaveOverride ?? -1;

        bool IdleSaveKnown => lastIdleSaveSeconds != long.MinValue;

        long OccupiedRunSeconds => occupiedSinceSeconds < 0 ? 0 : nowSeconds() - occupiedSinceSeconds;

        /// <summary>
        /// The operator spoke through /saveguard autosave, so their value outranks the config
        /// mapping until they hand it back or the server restarts. The tick keeps calling
        /// AutosaveSecondsFor, which is exactly what would otherwise undo the override five
        /// seconds after the command ran.
        /// </summary>
        public void SetAutosaveOverride(long seconds)
        {
            autosaveOverride = seconds;
            LastVerdictReason = $"the operator set the autosave interval to {seconds}s for this session";
        }

        public void ClearAutosaveOverride()
        {
            autosaveOverride = null;
            LastVerdictReason = "the autosave interval is back under the config flags";
        }

        public long AutosaveSecondsFor(int atOnlineCount)
        {
            if (autosaveOverride.HasValue) return autosaveOverride.Value;

            return atOnlineCount == 0
                ? (config.autosave_while_empty ? BootAutosaveSeconds : 0)
                : (config.autosave_while_online ? BootAutosaveSeconds : 0);
        }

        /// <summary>
        /// Feeds one observation of the online count and returns what the caller must do about
        /// the save: request one, retry a refused request, or wait.
        /// </summary>
        public SaveVerdict Tick(int newOnlineCount)
        {
            long now = nowSeconds();

            if (retryArmed > 0) {
                if (now >= retryDueSeconds) {
                    retryArmed = 0;
                    retryDueSeconds = -1;
                    saveAttempts++;
                    LastVerdictReason = "retrying the save request once, the game refused the first attempt";
                    return SaveVerdict.RetrySave;
                }

                LastVerdictReason = "waiting out the retry window after a refused save request";
                return SaveVerdict.None;
            }

            int previousCount = onlineCount;
            onlineCount = newOnlineCount;

            if (previousCount == 0 && newOnlineCount > 0) occupiedSinceSeconds = now;
            if (previousCount == 0 && newOnlineCount == 0) {
                // A server that has never been occupied has no departure to save for: the leave
                // path only ever arms on a real occupied to empty transition.
            } else if (previousCount > 0 && newOnlineCount == 0) {
                occupiedSeconds += now - occupiedSinceSeconds;
                occupiedSinceSeconds = -1;
                occupiedAtTransition = occupiedSeconds;

                quietSinceSeconds = now;
                pendingLeaveSave = config.save_on_player_leave;
                pendingMidSave = false;
            }

            if (newOnlineCount > 0) {
                if (previousCount == 0 && (pendingLeaveSave || quietSinceSeconds >= 0)) {
                    quietSinceSeconds = -1;
                    pendingLeaveSave = false;
                    Log("a player rejoined inside the debounce window, the pending leave save is dropped");
                }

                if (pendingMidSave && newOnlineCount > previousCount) {
                    pendingMidSave = false;
                    quietSinceSeconds = -1;
                }

                if (!pendingMidSave && previousCount > 0 && newOnlineCount < previousCount
                    && !config.save_only_when_last_player_leaves) {
                    pendingMidSave = true;
                    quietSinceSeconds = now;
                }
            }

            bool candidateDue = (pendingLeaveSave || pendingMidSave) && quietSinceSeconds >= 0
                                && now - quietSinceSeconds >= config.player_absent_debounce_seconds;

            if (candidateDue) {
                bool emptying = pendingLeaveSave;
                pendingLeaveSave = false;
                pendingMidSave = false;
                quietSinceSeconds = -1;
                long occupancy = occupiedSeconds;
                if (emptying) occupiedSeconds = 0;

                if (!config.save_on_player_leave) {
                    LastVerdictReason = "no save: save_on_player_leave is off";
                    Log(LastVerdictReason);
                } else if (emptying && config.min_player_session_minutes > 0
                           && occupiedAtTransition < (long)config.min_player_session_minutes * 60) {
                    LastVerdictReason = $"no leave save: the session gate wants {config.min_player_session_minutes} occupied minutes, the period reached {occupiedAtTransition / 60}";
                    Log(LastVerdictReason);
                } else if (LastSaveKnown && now - lastSaveSeconds < (long)config.min_minutes_between_saves * 60) {
                    LastVerdictReason = $"no save: min_minutes_between_saves wants {config.min_minutes_between_saves} minutes since the last save, only {(now - lastSaveSeconds) / 60} passed";
                    Log(LastVerdictReason);
                } else {
                    saveAttempts++;
                    LastVerdictReason = emptying
                        ? "leave save: the server emptied after an occupied period"
                        : "leave save: a player departed while others stayed online";
                    return SaveVerdict.RequestSave;
                }
            }

            if (config.idle_save
                && (!IdleSaveKnown || now - lastIdleSaveSeconds >= (long)config.idle_save_interval_minutes * 60)) {
                lastIdleSaveSeconds = now;
                saveAttempts++;
                LastVerdictReason = $"idle save: {config.idle_save_interval_minutes} minutes passed since the last idle save";
                return SaveVerdict.RequestSave;
            }

            return SaveVerdict.None;
        }

        /// <summary>
        /// Arms the single retry after the game refused a save request ("Server not ready to
        /// autosave now", or a backup in progress). A second refusal ends the attempt.
        /// </summary>
        public void NoteSaveRefused()
        {
            if (saveAttempts >= 2) {
                retryArmed = 0;
                retryDueSeconds = -1;
                saveAttempts = 0;
                LastVerdictReason = "the save request was refused again, giving up on this attempt";
                Log(LastVerdictReason);
                return;
            }

            retryArmed = 1;
            retryDueSeconds = nowSeconds() + RetryAfterSeconds;
            LastVerdictReason = "the game refused the save request, one retry is armed";
            Log(LastVerdictReason);
        }

        /// <summary>
        /// Stamps a save that really ran, whichever trigger caused it, so both the minutes floor
        /// and the idle timer measure from the last real write to disk.
        /// </summary>
        public void NoteSaveHappened(long atSeconds)
        {
            lastSaveSeconds = atSeconds;
            saveAttempts = 0;
            if (!IdleSaveKnown || atSeconds >= lastIdleSaveSeconds) lastIdleSaveSeconds = atSeconds;
        }

        void Log(string line)
        {
            logLine?.Invoke("lysaveguard: " + line);
        }
    }
}
