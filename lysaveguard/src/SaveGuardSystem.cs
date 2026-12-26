using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace lysaveguard
{
    /// <summary>
    /// Composition root. It reads the online count on a five second game tick, feeds it to
    /// SavePolicy, applies whatever autosave value the policy asks for, and runs the save request
    /// the policy asks for. No policy lives here, and no hook that returns a value to the game is
    /// subscribed, so nothing in this mod can change gameplay.
    /// </summary>
    public class SaveGuardSystem : ModSystem
    {
        const int TickMs = 5000;
        const int ChunkLayerSize = 32;
        const int BytesPerChunkLayer = 32768 * 4;

        ICoreServerAPI api;
        SaveGuardConfig config;
        SavePolicy policy;
        SaveRequester requester;
        AutoSaveKnob autosaveKnob;
        AutoSaveKnob chunkTtlKnob;
        RollingSaveStore rolling;

        SaveVerdict lastLoggedVerdict = SaveVerdict.None;
        string lastLoggedReason = "";

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI serverApi)
        {
            api = serverApi;
            autosaveKnob = new AutoSaveKnob(
                () => Vintagestory.Server.MagicNum.ServerAutoSave,
                value => Vintagestory.Server.MagicNum.ServerAutoSave = value,
                api.Logger,
                "lysaveguard: autosave interval");
            chunkTtlKnob = new AutoSaveKnob(
                () => Vintagestory.Server.MagicNum.UncompressedChunkTTL,
                value => Vintagestory.Server.MagicNum.UncompressedChunkTTL = (int)value,
                api.Logger,
                "lysaveguard: chunk RAM TTL");

            config = SaveGuardConfig.LoadOrSeed(api);
            requester = new SaveRequester(api, api.Logger);
            rolling = new RollingSaveStore(
                ResolveLiveSavePath(),
                () => config.rolling_saves,
                () => config.rolling_keep,
                line => api.Logger.Notification(line));

            api.Logger.Notification(
                $"lysaveguard: starting on game version {GameVersion()}. "
                + $"Autosave boot value {autosaveKnob.BootValue}s, in force {autosaveKnob.CurrentValue}s. "
                + $"Flags: autosave_while_empty={config.autosave_while_empty}, autosave_while_online={config.autosave_while_online}, "
                + $"save_on_player_leave={config.save_on_player_leave}, save_only_when_last_player_leaves={config.save_only_when_last_player_leaves}, "
                + $"idle_save={config.idle_save} every {config.idle_save_interval_minutes}min, session gate {config.min_player_session_minutes}min, "
                + $"floor {config.min_minutes_between_saves}min, debounce {config.player_absent_debounce_seconds}s, "
                + $"rolling_saves={config.rolling_saves}, rolling_keep={config.rolling_keep}.");

            if (config.chunk_ram_ttl_seconds > 0) {
                chunkTtlKnob.Apply(config.chunk_ram_ttl_seconds * 1000L);
                LogChunkRamEstimate(config.chunk_ram_ttl_seconds);
            }

            policy = new SavePolicy(config, () => DateTimeOffset.UtcNow.ToUnixTimeSeconds(), line => api.Logger.Notification(line)) {
                BootAutosaveSeconds = autosaveKnob.BootValue,
            };
            autosaveKnob.Apply(policy.AutosaveSecondsFor(0));

            api.Event.GameWorldSave += OnWorldSave;
            api.Event.PlayerLeave += OnPlayerLeave;
            api.Event.PlayerDisconnect += OnPlayerDisconnect;
            api.Event.RegisterGameTickListener(OnTick, TickMs);

            // No parser is declared on purpose: a declared parser pops its token out of RawArgs
            // before the handler runs (CmdArgs.PopWord removes it), which would hide the first
            // word of `autosave on` from the hand written dispatch. IgnoreAdditionalArgs keeps
            // the game's own argument count gate from rejecting the two token forms.
            // The gate is chat, not controlserver: reading the policy is open to any player who
            // can talk. SaveGuardCommand.RequiresControl is what keeps the write side of the
            // surface with an operator, and it is checked before anything is touched.
            api.ChatCommands.GetOrCreate("saveguard")
                .WithDescription("Save policy: status, save now, take over the autosave interval, or keep rolling world-save history.")
                .IgnoreAdditionalArgs()
                .RequiresPrivilege(Privilege.chat)
                .HandleWith(args => SaveGuardCommand.Handle(policy, autosaveKnob, requester, config, args, chunkTtlKnob, rolling, PersistConfig));

            base.StartServerSide(serverApi);
        }

        void OnTick(float dt)
        {
            int online = OnlineCount();
            SaveVerdict verdict = policy.Tick(online);

            autosaveKnob.Apply(policy.AutosaveSecondsFor(online));

            // Only an actionable verdict is logged here. A blocked leave already logs its own
            // reason inside SavePolicy, and re-logging a stale reason when the verdict drops back
            // to None reads as a save that never happened.
            bool actionable = verdict == SaveVerdict.RequestSave || verdict == SaveVerdict.RetrySave;

            if (actionable && (verdict != lastLoggedVerdict || policy.LastVerdictReason != lastLoggedReason)
                && !string.IsNullOrEmpty(policy.LastVerdictReason)) {
                api.Logger.Notification("lysaveguard: " + policy.LastVerdictReason);
            }

            lastLoggedVerdict = verdict;
            lastLoggedReason = policy.LastVerdictReason;

            if (verdict == SaveVerdict.RequestSave) {
                requester.Request(policy.LastVerdictReason, ok => {
                    if (!ok) api.Logger.Notification("lysaveguard: the game refused this save attempt and no retry is armed for it, /saveguard save runs it by hand");
                });
            } else if (verdict == SaveVerdict.RetrySave) {
                requester.Request(policy.LastVerdictReason, ok => {
                    if (!ok) {
                        policy.NoteSaveRefused();
                        api.Logger.Notification("lysaveguard: giving up on this save attempt: " + policy.LastVerdictReason);
                    }
                });
            }
        }

        int OnlineCount()
        {
            int count = 0;
            IPlayer[] players = api.World.AllOnlinePlayers ?? new IPlayer[0];

            foreach (IPlayer candidate in players) {
                IServerPlayer player = candidate as IServerPlayer;
                if (player == null) continue;

                EnumClientState state = player.ConnectionState;
                if (state == EnumClientState.Admitted || state == EnumClientState.Connected || state == EnumClientState.Playing) count++;
            }

            return count;
        }

        void OnWorldSave()
        {
            rolling.RotateBeforeSave();
            policy.NoteSaveHappened(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }

        void PersistConfig()
        {
            try {
                api.StoreModConfig(config, SaveGuardConfig.ConfigFileName);
            } catch (Exception e) {
                api.Logger.Error($"lysaveguard: could not write ModConfig/{SaveGuardConfig.ConfigFileName}: {e.GetType().Name}: {e.Message}");
                throw;
            }
        }

        string ResolveLiveSavePath()
        {
            string fallback = Path.Combine(api.DataBasePath, "Saves", "default.vcdbs");
            string configPath = Path.Combine(api.DataBasePath, "serverconfig.json");

            try {
                JObject root = JObject.Parse(File.ReadAllText(configPath));
                string location = (string)root["WorldConfig"]?["SaveFileLocation"];
                if (!string.IsNullOrEmpty(location)) return location;
            } catch (Exception e) {
                api.Logger.Error($"lysaveguard: rolling could not read serverconfig.json: {e.GetType().Name}: {e.Message}");
            }

            return fallback;
        }

        // Log only, never keyed on the name: a clean quit fires both PlayerLeave and
        // PlayerDisconnect, and the leaving player is still in the online list inside these
        // handlers, so counting here would be order dependent. PlayerLeave itself often runs
        // after DisconnectPlayer has already cleared the connection, and PlayerName then
        // returns null, so the log reads LastKnownPlayername when the live name is gone.
        void OnPlayerLeave(IServerPlayer byPlayer)
        {
            api.Logger.Notification($"lysaveguard: player leave seen: {Describe(byPlayer)}");
        }

        void OnPlayerDisconnect(IServerPlayer byPlayer)
        {
            api.Logger.Notification($"lysaveguard: player disconnect seen: {Describe(byPlayer)}");
        }

        static string Describe(IServerPlayer byPlayer)
        {
            if (byPlayer == null) return "an unknown client, no player object";

            string name = byPlayer.PlayerName;
            if (string.IsNullOrEmpty(name)) name = byPlayer.ServerData?.LastKnownPlayername;
            if (string.IsNullOrEmpty(name)) name = "unknown";

            return $"uid {byPlayer.PlayerUID}, name '{name}'";
        }

        void LogChunkRamEstimate(int ttlSeconds)
        {
            int renderDistance = api.Server.Config.MaxChunkRadius;
            int worldHeight = api.WorldManager.MapSizeY;
            int layers = Math.Max(1, (worldHeight + ChunkLayerSize - 1) / ChunkLayerSize);
            long ceiling = (long)(2 * renderDistance + 1) * (2 * renderDistance + 1) * layers;
            long lowMb = ceiling * BytesPerChunkLayer / 1048576;
            long highMb = ceiling * 3 * BytesPerChunkLayer / 1048576;

            api.Logger.Notification(
                $"lysaveguard: chunk TTL {ttlSeconds}s, this world can hold up to {ceiling} chunks, "
                + $"so between {lowMb} MB and {highMb} MB. Render distance {renderDistance}, world height {worldHeight}. "
                + "This lever costs RAM and CPU only, it changes no disk writes.");
        }

        string GameVersion()
        {
            try {
                string version = api.WorldManager.SaveGame?.CreatedGameVersion;
                return string.IsNullOrEmpty(version) ? "unknown" : version;
            } catch (Exception) {
                return "unknown";
            }
        }

        public override void Dispose()
        {
            try {
                if (api != null) {
                    api.Event.GameWorldSave -= OnWorldSave;
                    api.Event.PlayerLeave -= OnPlayerLeave;
                    api.Event.PlayerDisconnect -= OnPlayerDisconnect;
                }
            } catch (Exception e) {
                api?.Logger.Warning($"lysaveguard: unsubscribing events failed: {e.GetType().Name}: {e.Message}");
            }

            try {
                autosaveKnob?.Restore();
            } catch (Exception e) {
                api?.Logger.Warning($"lysaveguard: restoring the autosave interval failed: {e.GetType().Name}: {e.Message}");
            }

            try {
                chunkTtlKnob?.Restore();
            } catch (Exception e) {
                api?.Logger.Warning($"lysaveguard: restoring the chunk RAM TTL failed: {e.GetType().Name}: {e.Message}");
            }

            base.Dispose();
        }
    }
}
