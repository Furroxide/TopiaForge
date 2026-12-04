using System;
using System.Collections.Generic;
using System.Linq;

namespace TopiaForge.ModManager.Core
{
    /// <summary>The launch targets a profile declares, as the front door offers them to a player.</summary>
    public static class FrontDoorGames
    {
        public static IReadOnlyList<FrontDoorGame> From(
            IReadOnlyList<LaunchTargetPreview> previews,
            IReadOnlyDictionary<string, string> worldNames)
        {
            if (previews == null) throw new ArgumentNullException(nameof(previews));
            if (worldNames == null) throw new ArgumentNullException(nameof(worldNames));
            return previews.Select(preview =>
            {
                var plan = preview.Declared.Plan;
                var worldId = plan?.WorldId ?? preview.Choices.FirstOrDefault()?.WorldId ?? string.Empty;
                var block = preview.Declared.Blocks.Count == 0 ? string.Empty : LaunchBlockText.Describe(preview.Declared.Blocks[0]);
                return new FrontDoorGame(
                    preview.Id,
                    preview.Title,
                    preview.Description ?? string.Empty,
                    WorldName(worldId, worldNames),
                    canPlay: plan != null,
                    canHost: plan != null && plan.Transition == ModTransitions.SceneReplacement,
                    blockText: block, packageId: preview.OwnerPackageId, packageName: preview.OwnerPackageName);
            }).ToList();
        }

        private static string WorldName(string worldId, IReadOnlyDictionary<string, string> worldNames) =>
            worldId.Length != 0 && worldNames.TryGetValue(worldId, out var name) && !string.IsNullOrWhiteSpace(name) ? name : worldId;
    }

    /// <summary>What a player can do about a launch target that cannot start, in their words.</summary>
    public static class LaunchBlockText
    {
        public static string Describe(LaunchBlock block)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));
            string repair;
            switch (block.Code)
            {
                case LaunchBlockCode.TargetPackageDisabled:
                case LaunchBlockCode.GamemodePackageDisabled:
                case LaunchBlockCode.WorldPackageDisabled:
                    repair = "Enable the required package and restart"; break;
                case LaunchBlockCode.TargetNotDeclared:
                case LaunchBlockCode.GamemodeNotDeclared:
                case LaunchBlockCode.WorldNotDeclared:
                    repair = "Install the required package or choose another target"; break;
                case LaunchBlockCode.GamemodeUnbound:
                case LaunchBlockCode.WorldUnbound:
                case LaunchBlockCode.WorldUnavailable:
                case LaunchBlockCode.NoAvailableTarget:
                    repair = "Required content is unavailable; check package errors in Mods"; break;
                case LaunchBlockCode.WorldConsentMissing:
                case LaunchBlockCode.WorldNotAdmittedByPolicy:
                case LaunchBlockCode.WorldNotStaticallyDeclared:
                    repair = "Choose a world permitted by this target"; break;
                case LaunchBlockCode.TransitionNotOffered:
                case LaunchBlockCode.TransitionUnsatisfiable:
                case LaunchBlockCode.SpawnRequirementUnsatisfied:
                    repair = "Choose a compatible world and transition"; break;
                case LaunchBlockCode.TargetPlatformUnsupported:
                case LaunchBlockCode.GamemodePlatformUnsupported:
                case LaunchBlockCode.WorldPlatformUnsupported:
                    repair = "This package does not support the current installation"; break;
                case LaunchBlockCode.PlanPackageSetMismatch:
                case LaunchBlockCode.PlanResolutionMismatch:
                    repair = "The package selection changed; restart and choose again"; break;
                default:
                    repair = "Repair package dependencies or select a compatible package version"; break;
            }

            return repair + ": " + block.Subject + (block.SubjectVersion.Length == 0 ? string.Empty : " " + block.SubjectVersion) + ".";
        }
    }
}
