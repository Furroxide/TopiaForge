namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryInteractionPreviewTests
    {
        private const string AssetBoundaries = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using TMPro;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;

            namespace UnityEngine { public sealed class Sprite { } }
            namespace TMPro
            {
                public sealed class TMP_FontAsset { }
                public sealed class TMP_Text : UnityEngine.MonoBehaviour { }
            }

            namespace TopiaForge.ModManager
            {
                internal sealed class UnityUiThemeNativeLoader : IUiThemeNativeLoader
                {
                    internal UnityUiThemeNativeLoader(IHostDispatcher dispatcher, AdmittedUiCatalogue catalogue) { }
                    internal Action LoadSoundAsync => throw new InvalidOperationException("The private previews do not acquire sounds.");

                    public Task<OperationResult<UiThemeRegistration>> LoadAsync(UiThemeDescriptor descriptor, OwnerModLifetime owner)
                    {
                        if (!UiGallerySurvivalTheme.Matches(descriptor))
                            throw new InvalidOperationException("Only the ordinary packaged Survival fixture acquires resources.");
                        var images = new Dictionary<string, object>();
                        foreach (var image in descriptor.Images) images.Add(image.Id, new UnityEngine.Sprite());
                        return Task.FromResult(OperationResult<UiThemeRegistration>.Success(new UiThemeRegistration(
                            images, new Dictionary<UiTextStyle, object>(), new Dictionary<int, long>())));
                    }
                }

                internal sealed class UnityUiSoundAcquisitions
                {
                    internal UnityUiSoundAcquisitions(IHostDispatcher dispatcher, IModLifetime owner, AdmittedUiCatalogue catalogue,
                        Action load, Task preceding, Func<UiThemeSound, bool> retained) =>
                            throw new InvalidOperationException("The private previews do not acquire sounds.");
                    internal bool IsActive => false;
                    internal bool TryPromote(IModLifetime owner) => false;
                    internal Task RetireAsync() => Task.CompletedTask;
                    internal void RetireUnclaimed() { }
                }

                internal sealed partial class OwnerUiService
                {
                    private readonly string? soundOwner;
                    private readonly PreviewSoundHub? soundHub;

                    private sealed class PreviewSoundHub
                    {
                        internal void RegisterPackage(string owner, IModLifetime lifetime) =>
                            throw new InvalidOperationException("This fixture must not register an audio owner.");
                    }

                    private sealed partial class UnityUiSurface
                    {
                        private readonly IModLifetime lifetime;
                        private readonly IModLogger logger;
                        private UiSurfaceArtwork? artwork;
                        private int artworkVersion;

                        private static void PrepareStagedTheme(TopiaForgeContainer stage, UiThemeDescriptor? descriptor,
                            Func<UiTextStyle, TMP_FontAsset?>? fonts = null)
                            => stage.Host.SetSurfaceTheme(stage.Go, descriptor, fonts);
                    }
                }
            }
            """;
    }
}
