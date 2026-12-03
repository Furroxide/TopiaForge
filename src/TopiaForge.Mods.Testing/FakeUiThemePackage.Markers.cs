using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiThemePackage
    {
        private static readonly OperationResult<bool> MarkerIdentity = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "A world marker identity must be declared in the selected palette.");
        private static readonly OperationResult<bool> MarkerMask = OperationResult<bool>.Failure(
            ModErrorCode.InvalidArgument, "A world marker image must be a verified mask.");

        internal OperationResult<bool> PrepareMarker(FakeUiThemeScope scope, UiWorldMarkerRequest request,
            out FakeUiThemeRegistration? imagePack)
        {
            lock (gate)
            {
                imagePack = null;
                var selected = ValidateSurfaceTheme(scope, null, null);
                if (!selected.Succeeded) return selected;
                var descriptor = DescriptorForWire(scope, null) ?? UiThemePackParser.Default;
                if (request.Identity != null && !descriptor.Identities.TryGet(request.Identity.Id, out _))
                    return MarkerIdentity;
                if (request.Image == null) return Success;

                var reference = new UiImage(request.Image, request.Label, width: UiWorldMarkerProjection.GlyphReferenceSize,
                    height: UiWorldMarkerProjection.GlyphReferenceSize);
                var asset = PrepareImage(reference, received: false);
                if (!asset.TryGetValue(out var mask))
                    return OperationResult<bool>.Failure(asset.ErrorCode, asset.ErrorMessage);
                if (!mask.IsMask) return MarkerMask;
                imagePack = mask.Pack;
                return Success;
            }
        }

        internal bool DemandMarker(FakeUiThemeScope scope, FakeWorldMarker marker, FakeUiThemeRegistration? imagePack)
        {
            lock (gate)
            {
                if (scope.Stopped) return false;
                var demands = scope.MarkerPacks ??= new Dictionary<FakeWorldMarker, FakeUiThemeRegistration?>();
                if (!demands.TryGetValue(marker, out var previous) || !ReferenceEquals(previous, imagePack))
                {
                    demands[marker] = imagePack;
                    Reconcile();
                }
                return true;
            }
        }

        internal void ReleaseMarker(FakeUiThemeScope scope, FakeWorldMarker marker)
        {
            lock (gate)
            {
                if (scope.MarkerPacks?.Remove(marker) == true) Reconcile();
            }
        }

        private void DemandMarkerPacks(FakeUiThemeScope scope)
        {
            if (scope.MarkerPacks is not { Count: > 0 } markers) return;
            Demand(EffectiveId(scope, null));
            foreach (var pack in markers.Values)
                if (pack != null) demanded.Add(pack);
        }
    }
}
