using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Staged palette and separately admitted mask for a single world marker lease.</summary>
    internal sealed class UnityWorldMarkerAppearance : IDisposable
    {
        private static readonly Action<OperationResult<bool>> IgnoreSettled = static _ => { };
        private static readonly OperationResult<UnityWorldMarkerAppearance> InvalidIdentity =
            OperationResult<UnityWorldMarkerAppearance>.Failure(ModErrorCode.InvalidArgument,
                "The selected theme does not declare this marker identity.");
        private static readonly OperationResult<UnityWorldMarkerAppearance> InvalidMask =
            OperationResult<UnityWorldMarkerAppearance>.Failure(ModErrorCode.InvalidArgument,
                "A world marker image needs a verified package mask.");

        private readonly UiMarkerPresentation? remote;
        private readonly UiThemeAcquisitions? remoteAssets;
        private UiThemeDemand? theme;
        private UiThemeDemand? image;
        private readonly string? imageId;

        private UnityWorldMarkerAppearance(UiMarkerPresentation? remote, UiThemeAcquisitions? remoteAssets, string? imageId)
        {
            this.remote = remote;
            this.remoteAssets = remoteAssets;
            this.imageId = imageId;
        }

        internal static OperationResult<UnityWorldMarkerAppearance> Stage(UiWorldMarkerRequest request, UiThemeScope? scope,
            UiMarkerPresentation? remote, UnityUiThemePackages packages, IModLifetime lifetime)
        {
            var selection = remote?.Declared;
            if (!remote.HasValue)
            {
                if (scope != null && !scope.TryDescribe((UiThemeRef?)null, out selection))
                    return OperationResult<UnityWorldMarkerAppearance>.Failure(ModErrorCode.NotFound,
                        "This scope does not declare the selected marker theme.");
            }
            if (request.Identity is { } identity && (selection != null || remote?.HasDeclaredTheme != true) &&
                !(selection ?? UiThemePackParser.Default).Identities.TryGet(identity.Id, out _))
                return InvalidIdentity;

            UiThemeDescriptor? imagePack = null;
            if (request.Image is { } mask)
            {
                if (remote is { } delivery)
                {
                    if (delivery.Catalogue != null && delivery.Catalogue.TryGet(mask.PackId, out var candidate) &&
                        candidate.Digest.Span.SequenceEqual(delivery.ImagePackDigest.Span))
                        imagePack = candidate;
                }
                else if (scope == null || !scope.TryDescribe(mask.PackId, out imagePack) || imagePack == null)
                {
                    return OperationResult<UnityWorldMarkerAppearance>.Failure(ModErrorCode.NotFound,
                        "This package does not declare the requested UI image.");
                }
                if (imagePack != null && UiImageProjection.Find(imagePack, mask.ImageId)?.IsMask != true) return InvalidMask;
            }

            var assets = remote?.Catalogue is { } catalogue ? packages.ForPackage(lifetime, catalogue) : null;
            var appearance = new UnityWorldMarkerAppearance(remote, assets, request.Image?.ImageId);
            try
            {
                if (remote.HasValue && selection != null && UiThemeAcquisitions.HasNativeResources(selection))
                    appearance.theme = assets?.Demand(selection, IgnoreSettled, retryFailed: false);
                if (imagePack != null)
                    appearance.image = remote.HasValue ? assets?.Demand(imagePack, IgnoreSettled, retryFailed: false)
                        : scope?.DemandSurface(imagePack, IgnoreSettled, retryFailed: false);
                return OperationResult<UnityWorldMarkerAppearance>.Success(appearance);
            }
            catch
            {
                appearance.Dispose();
                throw;
            }
        }

        internal void Paint(UiThemeScope? scope, out UiThemeDescriptor descriptor, out TMP_FontAsset? font, out Sprite? mask)
        {
            UiThemeDescriptor? effective;
            UiThemeRegistration? fonts;
            if (remote is { } delivery)
            {
                effective = UiThemeScope.Ready(delivery.Declared, remoteAssets);
                fonts = theme?.Registration;
            }
            else
            {
                UiThemeDescriptor? declared = null;
                if (scope != null) scope.TryDescribe((UiThemeRef?)null, out declared);
                effective = scope?.ReadyDescriptor(declared);
                fonts = scope?.Registration(effective);
            }
            descriptor = effective ?? UiThemePackParser.Default;
            font = fonts?.Font<TMP_FontAsset>(UiTextStyle.Label);
            mask = imageId == null ? null : image?.Registration?.Image<Sprite>(imageId);
        }

        public void Dispose()
        {
            var themeDemand = theme;
            var imageDemand = image;
            theme = image = null;
            try { imageDemand?.Dispose(); }
            finally { themeDemand?.Dispose(); }
        }
    }
}
