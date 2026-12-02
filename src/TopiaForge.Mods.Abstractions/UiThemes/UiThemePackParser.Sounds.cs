using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    internal static partial class UiThemePackParser
    {
        internal static readonly string[] SoundCategoryNames = { "feedback", "notification", "alert" };
        private const int MaximumSoundsPerPack = 32;
        private const int MaximumSoundLabel = 48;

        private static UiThemeSound[] ParseSounds(UiThemeJsonObject pack, AssetInputs assets)
        {
            var values = pack.Array("sounds", MaximumSoundsPerPack);
            if (values.Count == 0) return Array.Empty<UiThemeSound>();
            var sounds = new UiThemeSound[values.Count];
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < values.Count; index++)
            {
                var item = UiThemeJsonObject.From(values[index], UiThemeData.Entry(pack.At("sounds"), index));
                item.Allow("id", "bundlePath", "assetName", "licensePath", "category", "label", "volume");
                var id = ParseResourceId(item, ids);
                var (bundle, asset, license) = ParseResourceNames(item);
                var category = (UiSoundCategory)ReadEnum(item, "category", SoundCategoryNames);
                var label = item.RequiredString("label");
                if (label.Length > MaximumSoundLabel || !UiPlainText.IsSingleLine(label))
                    throw UiThemeDataException.Invalid(item.At("label"), "Expected 1–48 plain-text units on one line.");
                sounds[index] = new UiThemeSound(id, bundle, asset, license,
                    assets.BundleDigest(bundle, item.At("bundlePath"), sound: true), category, label, ReadNumber(item, "volume", 1d, 1f));
            }
            return sounds;
        }

        private static string? ReadStingerCue(UiThemeJsonObject style, UiThemeTarget target, UiThemeSound[] sounds)
        {
            var value = style.OptionalString("cue");
            if (value == null) return null;
            var path = style.At("cue");
            if (target != UiThemeTarget.Stinger)
                throw UiThemeDataException.Invalid(path, "Only a stinger style can declare a sound cue.");
            var id = UiThemeData.Id(value, path);
            foreach (var sound in sounds)
                if (string.Equals(sound.Id, id, StringComparison.Ordinal))
                {
                    if (sound.Category == UiSoundCategory.Feedback)
                        throw UiThemeDataException.Invalid(path, "A stinger cue must be a notification or alert.");
                    return id;
                }

            throw UiThemeDataException.Invalid(path, "The stinger cue must name a sound in this pack.");
        }
    }
}
