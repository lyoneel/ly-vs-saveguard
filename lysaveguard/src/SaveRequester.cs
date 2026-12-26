using System;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace lysaveguard
{
    /// <summary>
    /// Triggers the vanilla save routine through the built-in /autosavenow command, because no
    /// public API call saves the world. The caller is built exactly the way the server console
    /// builds its own, so the game runs the same code path an operator would. Everything here
    /// runs on the game thread; nothing is awaited.
    /// </summary>
    public sealed class SaveRequester
    {
        public const string RefusalNotReady = "Server not ready to autosave now";
        public const string RefusalBackup = "Server is currently doing a backup";

        readonly ICoreAPI api;
        readonly ILogger logger;

        public SaveRequester(ICoreAPI api, ILogger logger)
        {
            this.api = api;
            this.logger = logger;
        }

        public void Request(string reason, Action<bool> onResult = null)
        {
            TextCommandCallingArgs args = new TextCommandCallingArgs {
                Caller = new Caller {
                    Type = EnumCallerType.Console,
                    CallerRole = "admin",
                    CallerPrivileges = new string[] { "*" },
                    FromChatGroupId = GlobalConstants.ConsoleGroup,
                },
                RawArgs = new CmdArgs(""),
            };

            api.ChatCommands.Execute("autosavenow", args, result => {
                string message = result?.StatusMessage ?? "";

                if (message.Contains("Autosave completed")) {
                    logger.Notification($"lysaveguard: save done, reason: {reason}");
                    onResult?.Invoke(true);
                    return;
                }

                if (message.Contains(RefusalNotReady) || message.Contains(RefusalBackup)) {
                    logger.Notification($"lysaveguard: save refused, reason: {reason}, the game answered: {message}");
                    onResult?.Invoke(false);
                    return;
                }

                logger.Notification($"lysaveguard: save request answered without a known status, reason: {reason}, answer: {message}");
                onResult?.Invoke(false);
            });
        }
    }
}
