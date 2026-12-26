using System;
using Vintagestory.API.Common;

namespace lysaveguard
{
    public class SaveGuardConfig
    {
        public const string ConfigFileName = "lysaveguard.json";

        public const int MaxDebounceSeconds = 600;
        public const int MaxSessionMinutes = 1440;
        public const int MaxFloorMinutes = 1440;
        public const int MaxIdleIntervalMinutes = 10080;
        public const int MaxChunkRamTtlSeconds = 3600;
        public const int MinRollingKeep = 2;
        public const int MaxRollingKeep = 10;

        public bool save_on_player_leave = true;
        public bool save_only_when_last_player_leaves = true;
        public int min_player_session_minutes = 30;
        public int min_minutes_between_saves = 30;
        public int player_absent_debounce_seconds = 30;
        public bool idle_save = true;
        public int idle_save_interval_minutes = 1440;
        public bool autosave_while_empty = false;
        public bool autosave_while_online = false;
        public int chunk_ram_ttl_seconds = 0;
        public bool rolling_saves = false;
        public int rolling_keep = 3;

        public static SaveGuardConfig LoadOrSeed(ICoreAPI api)
        {
            SaveGuardConfig config = null;

            try {
                config = api.LoadModConfig<SaveGuardConfig>(ConfigFileName);
            } catch (Exception e) {
                api.Logger.Error($"lysaveguard: could not read ModConfig/{ConfigFileName}: {e.GetType().Name}: {e.Message}");
            }

            if (config == null) {
                api.Logger.Notification($"lysaveguard: no config at ModConfig/{ConfigFileName}, wrote defaults");
                config = new SaveGuardConfig();

                try {
                    api.StoreModConfig(config, ConfigFileName);
                } catch (Exception e) {
                    api.Logger.Error($"lysaveguard: could not write ModConfig/{ConfigFileName}: {e.GetType().Name}: {e.Message}");
                }
            }

            config.Normalize(api);
            return config;
        }

        public void Normalize(ICoreAPI api)
        {
            SaveGuardConfig defaults = new SaveGuardConfig();

            if (player_absent_debounce_seconds < 0) {
                player_absent_debounce_seconds = defaults.player_absent_debounce_seconds;
                api.Logger.Warning($"lysaveguard: player_absent_debounce_seconds {player_absent_debounce_seconds} is negative, using the default {defaults.player_absent_debounce_seconds}");
            } else if (player_absent_debounce_seconds > MaxDebounceSeconds) {
                api.Logger.Warning($"lysaveguard: player_absent_debounce_seconds above {MaxDebounceSeconds}, using {MaxDebounceSeconds}");
                player_absent_debounce_seconds = MaxDebounceSeconds;
            }

            if (min_player_session_minutes < 0) {
                min_player_session_minutes = defaults.min_player_session_minutes;
                api.Logger.Warning($"lysaveguard: min_player_session_minutes {min_player_session_minutes} is negative, using the default {defaults.min_player_session_minutes}; 0 switches the session gate off");
            } else if (min_player_session_minutes > MaxSessionMinutes) {
                api.Logger.Warning($"lysaveguard: min_player_session_minutes above {MaxSessionMinutes}, using {MaxSessionMinutes}");
                min_player_session_minutes = MaxSessionMinutes;
            }

            if (min_minutes_between_saves < 1) {
                min_minutes_between_saves = defaults.min_minutes_between_saves;
                api.Logger.Warning($"lysaveguard: min_minutes_between_saves {min_minutes_between_saves} is below 1, using the default {defaults.min_minutes_between_saves}");
            } else if (min_minutes_between_saves > MaxFloorMinutes) {
                api.Logger.Warning($"lysaveguard: min_minutes_between_saves above {MaxFloorMinutes}, using {MaxFloorMinutes}");
                min_minutes_between_saves = MaxFloorMinutes;
            }

            if (idle_save_interval_minutes < 1) {
                idle_save_interval_minutes = defaults.idle_save_interval_minutes;
                api.Logger.Warning($"lysaveguard: idle_save_interval_minutes {idle_save_interval_minutes} is below 1, using the default {defaults.idle_save_interval_minutes}");
            } else if (idle_save_interval_minutes > MaxIdleIntervalMinutes) {
                api.Logger.Warning($"lysaveguard: idle_save_interval_minutes above {MaxIdleIntervalMinutes}, using {MaxIdleIntervalMinutes}");
                idle_save_interval_minutes = MaxIdleIntervalMinutes;
            }

            if (chunk_ram_ttl_seconds < 0) {
                chunk_ram_ttl_seconds = defaults.chunk_ram_ttl_seconds;
                api.Logger.Warning($"lysaveguard: chunk_ram_ttl_seconds {chunk_ram_ttl_seconds} is negative, using the default {defaults.chunk_ram_ttl_seconds}; 0 leaves the game value alone");
            } else if (chunk_ram_ttl_seconds > MaxChunkRamTtlSeconds) {
                api.Logger.Warning($"lysaveguard: chunk_ram_ttl_seconds above {MaxChunkRamTtlSeconds}, using {MaxChunkRamTtlSeconds}");
                chunk_ram_ttl_seconds = MaxChunkRamTtlSeconds;
            }

            if (rolling_keep < MinRollingKeep) {
                int asked = rolling_keep;
                rolling_keep = defaults.rolling_keep;
                api.Logger.Warning($"lysaveguard: rolling_keep {asked} is below 2, using the default 3");
            } else if (rolling_keep > MaxRollingKeep) {
                api.Logger.Warning($"lysaveguard: rolling_keep above 10, using 10");
                rolling_keep = MaxRollingKeep;
            }
        }
    }
}
