using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace TopiaForge.ModManager.Core
{
    /// <summary>
    /// The profiles whose player chose "Don't ask again" on the one-time notice, so Robotopia's own modes start with their
    /// mods without asking again (<c>native-modes-consent-v1.json</c> in the manager's data folder). A profile is named by
    /// its launcher profile id; a game started without the launcher counts as one profile of its own.
    /// </summary>
    public sealed class NativeModesConsentStore
    {
        public const string FileName = "native-modes-consent-v1.json";
        public const string DirectStartProfile = "direct-game";
        private const int MaxProfiles = 256;
        private readonly string path;
        private readonly HashSet<string> profiles;

        public NativeModesConsentStore(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("A data folder is required.", nameof(dataDirectory));
            path = Path.Combine(dataDirectory, FileName);
            profiles = new HashSet<string>(Read(path), StringComparer.Ordinal);
        }

        /// <summary>Whether the player already chose "Don't ask again" for <paramref name="profileId"/>.</summary>
        public bool HasConsented(string profileId) => profiles.Contains(Key(profileId));

        /// <summary>
        /// Remembers the player's choice. It holds for the rest of this run even when the file cannot be written; the
        /// returned failure, if any, is for the log.
        /// </summary>
        public string? Remember(string profileId)
        {
            if (!profiles.Add(Key(profileId))) return null;
            try
            {
                var document = new ConsentDocument
                {
                    SchemaVersion = ConsentDocument.CurrentVersion,
                    Profiles = profiles.OrderBy(item => item, StringComparer.Ordinal).Take(MaxProfiles).ToList(),
                };
                JsonUtil.SaveFile(path, document);
                return null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                return "The choice could not be saved: " + error.Message;
            }
        }

        private static string Key(string profileId) =>
            string.IsNullOrWhiteSpace(profileId) ? DirectStartProfile : profileId.Trim();

        private static IEnumerable<string> Read(string path)
        {
            try
            {
                var document = JsonUtil.LoadPersistentFile(path, new ConsentDocument());
                if (document.SchemaVersion != ConsentDocument.CurrentVersion || document.Profiles == null) return Array.Empty<string>();
                return document.Profiles.Where(item => !string.IsNullOrWhiteSpace(item)).Take(MaxProfiles).ToList();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException
                || error is InvalidDataException || error is SerializationException)
            {
                // An unreadable choice asks again; it never grants consent.
                return Array.Empty<string>();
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
