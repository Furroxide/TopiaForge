using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace TopiaForge.ModManager.Core
{
    /// <summary>
    /// The profiles whose player chose "Don't ask again" on the one-time notice, so Robotopia's own modes start with their
    /// mods without asking again (<c>native-modes-consent-v1.json</c> in the manager's data folder). A choice belongs to a
    /// launcher profile id and to the packages that change Robotopia's own modes in it, so a mod added later asks again. A
    /// game started without the launcher counts as one profile of its own.
    /// </summary>
    public sealed class NativeModesConsentStore
    {
        public const string FileName = "native-modes-consent-v1.json";
        public const string DirectStartProfile = "direct-game";
        internal const int MaxChoices = 256;
        private readonly string path;
        private readonly List<string> choices;

        public NativeModesConsentStore(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("A data folder is required.", nameof(dataDirectory));
            path = Path.Combine(dataDirectory, FileName);
            choices = Read(path);
        }

        /// <summary>
        /// The key a choice is kept under: the profile, then a digest of the sorted ids of the packages behind
        /// <paramref name="decision"/>. The digest keeps the file small however many mods a profile has.
        /// </summary>
        public static string KeyFor(string profileId, NativeModesDecision decision)
        {
            if (decision == null) throw new ArgumentNullException(nameof(decision));
            var profile = string.IsNullOrWhiteSpace(profileId) ? DirectStartProfile : profileId.Trim();
            var packages = string.Join("\n", decision.Reasons
                .Select(package => package.PackageId.ToLowerInvariant())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal));
            using (var sha = SHA256.Create())
            {
                var digest = sha.ComputeHash(Encoding.UTF8.GetBytes(packages));
                var hex = new StringBuilder(profile.Length + 1 + digest.Length * 2).Append(profile).Append('|');
                foreach (var item in digest) hex.Append(item.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        /// <summary>Whether the player already chose "Don't ask again" for this profile and these mods.</summary>
        public bool HasConsented(string profileId, NativeModesDecision decision) => choices.Contains(KeyFor(profileId, decision));

        /// <summary>
        /// Remembers the player's choice. It holds for the rest of this run even when the file cannot be written; the
        /// returned failure, if any, is for the log. Past <see cref="MaxChoices"/>, the oldest choices go first, never this one.
        /// </summary>
        public string? Remember(string profileId, NativeModesDecision decision)
        {
            var key = KeyFor(profileId, decision);
            if (choices.Contains(key)) return null;
            choices.Add(key);
            if (choices.Count > MaxChoices) choices.RemoveRange(0, choices.Count - MaxChoices);
            try
            {
                JsonUtil.SaveFile(path, new ConsentDocument { SchemaVersion = ConsentDocument.CurrentVersion, Profiles = choices.ToList() });
                return null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return "The choice could not be saved: " + error.Message;
            }
        }

        private static List<string> Read(string path)
        {
            try
            {
                var document = JsonUtil.LoadPersistentFile(path, new ConsentDocument());
                if (document.SchemaVersion != ConsentDocument.CurrentVersion || document.Profiles == null) return new List<string>();
                var kept = document.Profiles.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal).ToList();
                // The file lists the oldest choice first, so the newest are the ones kept.
                return kept.Skip(Math.Max(0, kept.Count - MaxChoices)).ToList();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is InvalidDataException || error is SerializationException)
            {
                // An unreadable choice asks again; it never grants consent.
                return new List<string>();
            }
        }

        [DataContract]
        private sealed class ConsentDocument
        {
            internal const int CurrentVersion = 1;

            [DataMember(Name = "schemaVersion", Order = 0)]
            public int SchemaVersion { get; set; } = CurrentVersion;

            [DataMember(Name = "profiles", Order = 1)]
            public List<string>? Profiles { get; set; } = new List<string>();
        }
    }
}
