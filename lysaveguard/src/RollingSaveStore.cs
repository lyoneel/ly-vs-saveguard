using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace lysaveguard
{
    /// <summary>
    /// Keeps a short history of the live world save. The live path is never renamed or moved:
    /// the server holds that SQLite file open for the whole run. History files sit beside it as
    /// &lt;livePath&gt;.roll2 through &lt;livePath&gt;.rollN. This class names no game type, so the
    /// harness can pin rotation, trim, and the status text without a server.
    /// </summary>
    public sealed class RollingSaveStore
    {
        const ulong Ficlone = 0x40049409;

        readonly string livePath;
        readonly Func<bool> enabled;
        readonly Func<int> keep;
        readonly Action<string> logLine;

        public RollingSaveStore(string livePath, Func<bool> enabled, Func<int> keep, Action<string> logLine)
        {
            if (logLine == null) throw new ArgumentNullException(nameof(logLine));

            this.livePath = livePath ?? "";
            this.enabled = enabled ?? (() => false);
            this.keep = keep ?? (() => 3);
            this.logLine = logLine;
        }

        public void RotateBeforeSave()
        {
            if (!enabled()) return;

            try {
                if (!File.Exists(livePath)) {
                    logLine("lysaveguard: rolling skipped: live save file is missing");
                    return;
                }

                int keepCount = KeepCount();
                string oldest = HistoryPath(keepCount);
                if (File.Exists(oldest)) File.Delete(oldest);

                for (int i = keepCount - 1; i >= 2; i--) {
                    string from = HistoryPath(i);
                    if (!File.Exists(from)) continue;
                    File.Move(from, HistoryPath(i + 1));
                }

                string snapshot = HistoryPath(2);
                SnapshotLive(snapshot);
                File.SetLastWriteTimeUtc(snapshot, File.GetLastWriteTimeUtc(livePath));
            } catch (Exception e) {
                logLine($"lysaveguard: rolling snapshot failed: {e.GetType().Name}: {e.Message}");
            }
        }

        public void TrimToKeep()
        {
            try {
                int keepCount = KeepCount();
                string folder = Path.GetDirectoryName(livePath);
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;

                string prefix = Path.GetFileName(livePath) + ".roll";
                foreach (string path in Directory.GetFiles(folder, Path.GetFileName(livePath) + ".roll*")) {
                    string name = Path.GetFileName(path);
                    if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    string suffix = name.Substring(prefix.Length);
                    if (!int.TryParse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)) continue;
                    if (index > keepCount) File.Delete(path);
                }
            } catch (Exception e) {
                logLine($"lysaveguard: rolling snapshot failed: {e.GetType().Name}: {e.Message}");
            }
        }

        public int HistoryPresentCount()
        {
            int keepCount = KeepCount();
            int present = 0;

            for (int i = 2; i <= keepCount; i++) {
                if (File.Exists(HistoryPath(i))) present++;
            }

            return present;
        }

        public string SummaryLine()
        {
            int keepCount = KeepCount();
            if (!enabled()) return $"  rolling: off, keep {keepCount}";

            int slots = Math.Max(0, keepCount - 1);
            return $"  rolling: on, keep {keepCount}, history {HistoryPresentCount()} of {slots}";
        }

        public string StatusBlock()
        {
            int keepCount = KeepCount();
            StringBuilder sb = new StringBuilder();
            sb.Append(enabled()
                ? $"lysaveguard: rolling on, keep {keepCount}"
                : $"lysaveguard: rolling off, keep {keepCount}");

            sb.AppendLine();
            sb.AppendLine(FileLine("live: ", livePath, livePath));

            for (int i = 2; i <= keepCount; i++) {
                string path = HistoryPath(i);
                if (File.Exists(path)) {
                    sb.AppendLine(FileLine($"roll {i}:", path, path));
                } else {
                    sb.AppendLine($"  roll {i}: empty");
                }
            }

            return sb.ToString().TrimEnd();
        }

        int KeepCount()
        {
            int value = keep();
            if (value < SaveGuardConfig.MinRollingKeep) return SaveGuardConfig.MinRollingKeep;
            if (value > SaveGuardConfig.MaxRollingKeep) return SaveGuardConfig.MaxRollingKeep;
            return value;
        }

        string HistoryPath(int index) => livePath + ".roll" + index.ToString(CultureInfo.InvariantCulture);

        static string FileLine(string label, string displayPath, string diskPath)
        {
            if (!File.Exists(diskPath)) return $"  {label} {displayPath}  missing";

            string written = File.GetLastWriteTime(diskPath).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            return $"  {label} {displayPath}  written {written}";
        }

        void SnapshotLive(string destination)
        {
            if (OperatingSystem.IsLinux() && TryReflink(livePath, destination)) {
                logLine("lysaveguard: rolling snapshot used reflink");
                return;
            }

            CopyLive(livePath, destination);
            logLine("lysaveguard: rolling snapshot used copy");
        }

        static bool TryReflink(string source, string destination)
        {
            try {
                using (FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream dst = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    int result = ioctl(dst.SafeFileHandle.DangerousGetHandle().ToInt32(), Ficlone, src.SafeFileHandle.DangerousGetHandle().ToInt32());
                    return result == 0;
                }
            } catch (Exception) {
                return false;
            }
        }

        static void CopyLive(string source, string destination)
        {
            using (FileStream src = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (FileStream dst = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None)) {
                src.CopyTo(dst);
            }
        }

        [DllImport("libc", SetLastError = true)]
        static extern int ioctl(int destFd, ulong request, int srcFd);
    }
}
