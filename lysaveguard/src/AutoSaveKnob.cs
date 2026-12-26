using System;
using Vintagestory.API.Common;

// Vintagestory.Server.MagicNum lives in VintagestoryLib rather than in the mod API, so a game
// update can rename or move it. This file is the only place in the mod that names it, and the mod
// logs both the value it applies and the value it captured at boot, which is what makes a silent
// miss visible in the log. MagicNum.Save() is never called from here or anywhere else in the mod:
// that call would persist the mod's own override into servermagicnumbers.json.

namespace lysaveguard
{
    /// <summary>
    /// One game static behind read and write delegates, so the game-free harness can pin the
    /// mapping without touching VintagestoryLib. The mod instantiates it twice: over
    /// MagicNum.ServerAutoSave (seconds) and over MagicNum.UncompressedChunkTTL (milliseconds,
    /// cast through the delegate pair by the caller).
    /// </summary>
    public sealed class AutoSaveKnob
    {
        readonly Func<long> read;
        readonly Action<long> write;
        readonly ILogger logger;
        readonly string prefix;

        public AutoSaveKnob(Func<long> read, Action<long> write, ILogger logger, string prefix)
        {
            this.read = read;
            this.write = write;
            this.logger = logger;
            this.prefix = prefix;

            BootValue = read();
        }

        public long BootValue { get; }

        public long CurrentValue => read();

        public void Apply(long seconds)
        {
            long current = read();
            if (current == seconds) return;

            write(seconds);
            logger?.Notification($"{prefix}: {seconds} now in force, was {current}");
        }

        public void Restore()
        {
            Apply(BootValue);
        }
    }
}
