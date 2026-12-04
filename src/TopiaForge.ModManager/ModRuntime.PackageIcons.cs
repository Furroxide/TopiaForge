using System;

namespace TopiaForge.ModManager
{
    public sealed partial class ModRuntime
    {
        /// <summary>
        /// The icon source of the package that actually loaded. A registry refresh may select a newer installed version
        /// for the next start; that selection must not replace this process's root or icon declaration.
        /// </summary>
        internal (string Root, string? Icon)? LoadedPackageIcon(string packageId)
        {
            foreach (var loaded in loadedMods)
                if (string.Equals(loaded.Manifest.Id, packageId, StringComparison.OrdinalIgnoreCase))
                    return (loaded.PackagePath, loaded.IconPath);
            return null;
        }
    }
}
