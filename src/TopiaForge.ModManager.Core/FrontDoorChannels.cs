using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace TopiaForge.ModManager.Core
{
    /// <summary>What happened to Robotopia's save before a launch whose packages change Robotopia's own modes.</summary>
    public enum SaveCopyStatus
    {
        /// <summary>The launcher copied the save just before this launch.</summary>
        Copied = 0,

        /// <summary>The save matched the newest copy, so no new copy was needed.</summary>
        Unchanged = 1,

        /// <summary>There was no save to copy yet.</summary>
        NoSave = 2,

        /// <summary>The player turned save copies off for this profile.</summary>
        Off = 3,

        /// <summary>The launcher cannot find Robotopia's save on this platform.</summary>
        Unsupported = 4,

        /// <summary>The launcher tried and failed to copy the save.</summary>
        Failed = 5,
    }

    /// <summary>
    /// The launcher tells the game it started what it did with Robotopia's save before the launch
    /// (<c>save-copy-&lt;request key&gt;.json</c>, launcher to game). Written only for a launch whose packages change
    /// Robotopia's own modes, before the process is created; the game takes it once at startup. Mirrors
    /// <c>SaveCopyRecord</c> in <c>packages/launcher_domain</c>; <c>tests/fixtures/launch-channels</c> checks both.
    /// </summary>
    public sealed class SaveCopyRecord
    {
        public const int SchemaVersion = 1;

        public SaveCopyRecord(string requestId, SaveCopyStatus status, DateTime? copiedAtUtc)
        {
            RequestId = LaunchContractValues.Token(requestId, nameof(requestId));
            Status = status;
            CopiedAtUtc = copiedAtUtc == null ? (DateTime?)null : WholeSecond(copiedAtUtc.Value);
            if (HasCopy(status) != (CopiedAtUtc != null))
            {
                throw new InvalidDataException("A save copy time belongs to a copied or unchanged save only.");
            }
        }

        /// <summary>Gets the launch request the record belongs to.</summary>
        public string RequestId { get; }

        /// <summary>Gets what happened to the save.</summary>
        public SaveCopyStatus Status { get; }

        /// <summary>Gets when the copy of the current save was made, in UTC, to the second.</summary>
        public DateTime? CopiedAtUtc { get; }

        /// <summary>Whether a copy of the save as it is now exists.</summary>
        public bool CopyExists => HasCopy(Status);

        internal static bool HasCopy(SaveCopyStatus status) => status == SaveCopyStatus.Copied || status == SaveCopyStatus.Unchanged;

        internal static string WireName(SaveCopyStatus status)
        {
            switch (status)
            {
                case SaveCopyStatus.Copied: return "copied";
                case SaveCopyStatus.Unchanged: return "unchanged";
                case SaveCopyStatus.NoSave: return "no-save";
                case SaveCopyStatus.Off: return "off";
                case SaveCopyStatus.Unsupported: return "unsupported";
                case SaveCopyStatus.Failed: return "failed";
                default: throw new InvalidDataException("Unknown save copy status.");
            }
        }

        internal static SaveCopyStatus ParseStatus(string value)
        {
            switch (value)
            {
                case "copied": return SaveCopyStatus.Copied;
                case "unchanged": return SaveCopyStatus.Unchanged;
                case "no-save": return SaveCopyStatus.NoSave;
                case "off": return SaveCopyStatus.Off;
                case "unsupported": return SaveCopyStatus.Unsupported;
                case "failed": return SaveCopyStatus.Failed;
                default: throw new InvalidDataException("Unknown save copy status.");
            }
        }

        private static readonly Regex UtcSecondPattern = new Regex(
            "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$", RegexOptions.CultureInvariant);

        private const string UtcSecondFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        internal static string FormatUtcSecond(DateTime value) =>
            WholeSecond(value).ToString(UtcSecondFormat, CultureInfo.InvariantCulture);

        internal static DateTime ParseUtcSecond(string value)
        {
            if (!UtcSecondPattern.IsMatch(value)
                || !DateTime.TryParseExact(value, UtcSecondFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            {
                throw new InvalidDataException("Expected a UTC time to the second.");
            }

            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        private static DateTime WholeSecond(DateTime value)
        {
            var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
            return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second, DateTimeKind.Utc);
        }
    }

    /// <summary>How the game asks to be started again.</summary>
    public enum RelaunchMode
    {
        /// <summary>Safe Mode: the main menu with no packages loaded.</summary>
        Safe = 0,
    }

    /// <summary>
    /// The game asks the launcher that started it to start it again, as Restart without mods does
    /// (<c>relaunch-request-&lt;request key&gt;.json</c>, game to launcher). The game writes it, then quits as its own Quit
    /// button would; only the launcher that started <see cref="RequestId"/> acts on it, once the process has exited.
    /// <see cref="RelaunchId"/> names this request, so a stale one is never mistaken for a newer one.
    /// </summary>
    public sealed class RelaunchRequest
    {
        public const int SchemaVersion = 1;

        public RelaunchRequest(string requestId, string relaunchId, RelaunchMode mode = RelaunchMode.Safe)
        {
            RequestId = LaunchContractValues.Token(requestId, nameof(requestId));
            RelaunchId = LaunchContractValues.Token(relaunchId, nameof(relaunchId));
            Mode = mode;
        }

        public string RequestId { get; }

        public string RelaunchId { get; }

        public RelaunchMode Mode { get; }

        internal static string WireName(RelaunchMode mode) =>
            mode == RelaunchMode.Safe ? "safe" : throw new InvalidDataException("Unknown relaunch mode.");

        internal static RelaunchMode ParseMode(string value) =>
            value == "safe" ? RelaunchMode.Safe : throw new InvalidDataException("Unknown relaunch mode.");
    }
}
