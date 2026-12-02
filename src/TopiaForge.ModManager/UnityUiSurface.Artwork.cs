using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiSurface
        {
            private UiSurfaceArtwork? PrepareArtwork(UiNode content, UiThemeDescriptor? declared) =>
                PrepareArtwork(content, declared, remoteComposition, remoteCatalogue, remoteAcquisitions);

            private UiSurfaceArtwork? PrepareArtwork(UiNode content, UiThemeDescriptor? declared, bool isRemote,
                AdmittedUiCatalogue? catalogue, UiThemeAcquisitions? acquisitions) =>
                UiSurfaceArtwork.Stage(content, isRemote, localThemeScope, catalogue, acquisitions, value =>
                {
                    if (ReferenceEquals(artwork, value) && presence.IsLive) artworkVersion++;
                }, declared);

            private void RetireArtwork(UiSurfaceArtwork? previous)
            {
                try { previous?.Dispose(); }
                catch (Exception error)
                {
                    try { logger.Error(error, "TopiaForgeUi could not retire a surface's artwork."); }
                    catch { }
                }
            }

            private void ReleaseArtwork()
            {
                var previous = artwork;
                artwork = null;
                RetireArtwork(previous);
            }
        }

        /// <summary>Owns the art references of one staged or displayed composition.</summary>
        private sealed class UiSurfaceArtwork : IDisposable
        {
            private readonly Dictionary<UiImage, ImageEntry> images = new Dictionary<UiImage, ImageEntry>();
            private readonly Dictionary<UiActionSlot, UiImage> slotIcons = new Dictionary<UiActionSlot, UiImage>();
            private readonly Dictionary<UiThemeDescriptor, UiThemeDemand?> demands = new Dictionary<UiThemeDescriptor, UiThemeDemand?>();
            private readonly UiThemeScope? scope;
            private readonly UiThemeAcquisitions? acquisitions;
            private readonly Action<UiSurfaceArtwork> changed;
            private readonly bool remote;
            private UiThemeDescriptor? decorationPack;
            private UiThemeDemand? decorationDemand;
            private int motionHolds;
            private bool disposed;

            private UiSurfaceArtwork(bool remote, UiThemeScope? scope, UiThemeAcquisitions? acquisitions, Action<UiSurfaceArtwork> changed)
            {
                this.remote = remote;
                this.scope = scope;
                this.acquisitions = acquisitions;
                this.changed = changed;
            }

            internal Action HoldForOutgoingPaint()
            {
                motionHolds++;
                return ReleaseOutgoingPaint;
            }

            private void ReleaseOutgoingPaint()
            {
                if (--motionHolds == 0 && disposed) DisposeDemands();
            }

            internal bool HasPendingDemand()
            {
                if (decorationDemand is { Outcome: null }) return true;
                foreach (var demand in demands.Values)
                    if (demand != null && demand.Outcome == null) return true;
                return false;
            }

            internal static UiSurfaceArtwork? Stage(UiNode content, bool remote, UiThemeScope? scope,
                AdmittedUiCatalogue? catalogue, UiThemeAcquisitions? acquisitions, Action<UiSurfaceArtwork> changed,
                UiThemeDescriptor? declared = null)
            {
                UiSurfaceArtwork? artwork = null;
                try
                {
                    Visit(content);
                    artwork?.SelectDecorations(content, declared);
                    return artwork;
                }
                catch
                {
                    artwork?.Dispose();
                    throw;
                }

                void Visit(UiNode node)
                {
                    if (DecorationStyle(node) != null) artwork ??= new UiSurfaceArtwork(remote, scope, acquisitions, changed);
                    var image = node as UiImage;
                    if (node is UiActionSlot { Image: not null } slot)
                    {
                        artwork ??= new UiSurfaceArtwork(remote, scope, acquisitions, changed);
                        if (artwork.slotIcons.ContainsKey(slot)) return;
                        image = UiImageProjection.ForActionSlot(slot, remote);
                        artwork.slotIcons.Add(slot, image);
                    }
                    if (image != null)
                    {
                        artwork ??= new UiSurfaceArtwork(remote, scope, acquisitions, changed);
                        if (artwork.images.ContainsKey(image)) return;
                        UiThemeDescriptor? pack = null;
                        if (remote)
                        {
                            if (catalogue != null && catalogue.TryGet(image.Image.PackId, out var found) &&
                                found.Digest.Span.SequenceEqual(image.PackDescriptorDigest.Span)) pack = found;
                        }
                        else scope?.TryDescribe(image.Image.PackId, out pack);

                        if (pack != null && UiImageProjection.Find(pack, image.Image.ImageId) is { } metadata)
                        {
                            var frame = UiImageProjection.ResolveFrame(image, metadata);
                            if (!artwork.demands.ContainsKey(pack)) artwork.demands.Add(pack, artwork.Demand(pack));
                            artwork.images.Add(image, new ImageEntry(pack, frame, metadata.IsMask == true));
                        }
                        else if (!remote) throw new UiImageNotDeclaredException();
                        else if (image.PackDescriptorDigest.Length == 32 && image.Width.HasValue && image.Height.HasValue)
                        {
                            // Without the exact pack there is no sprite to fit or tint. The admitted dimensions still hold.
                            artwork.images.Add(image, new ImageEntry(null, UiImageFrame.Resolve(image, 1, 1, isMask: true)));
                        }
                        else throw new ArgumentException("The image must identify a verified sprite in this package's catalogue.");
                        return;
                    }

                    var children = UiNodeChildren.Of(node);
                    for (var index = 0; index < children.Count; index++) Visit(children[index]);
                }
            }

            internal void SelectDecorations(UiNode content, UiThemeDescriptor? declared)
            {
                var pack = declared != null && HasDecoration(content, declared) ? declared : null;
                if (ReferenceEquals(pack, decorationPack)) return;
                var next = pack != null && !demands.ContainsKey(pack) ? Demand(pack) : null;
                var previous = decorationDemand;
                decorationPack = pack;
                decorationDemand = next;
                previous?.Dispose();
            }

            internal Sprite? ResolveDecoration(UiThemeDescriptor? declared, UiThemeDecoration artwork)
            {
                if (declared == null || !ReferenceEquals(declared, decorationPack)) return null;
                var demand = demands.TryGetValue(declared, out var shared) ? shared : decorationDemand;
                return demand?.Registration?.Image<Sprite>(artwork.Image.Id);
            }

            private UiThemeDemand? Demand(UiThemeDescriptor pack) => remote
                ? acquisitions?.Demand(pack, Settled, retryFailed: false)
                : scope?.DemandSurface(pack, Settled, retryFailed: false);

            private void Settled(OperationResult<bool> _) => changed(this);

            private static UiStyleRef? DecorationStyle(UiNode node) => node switch
            {
                UiCard card => card.Style,
                UiBadge badge => badge.Style,
                UiBox box => box.Style,
                _ => null,
            };

            private static bool HasDecoration(UiNode node, UiThemeDescriptor declared)
            {
                if (DecorationStyle(node) is { } style && declared.Styles.TryGetValue(style.Id, out var definition) &&
                    definition.Decoration != null) return true;
                var children = UiNodeChildren.Of(node);
                for (var index = 0; index < children.Count; index++)
                    if (HasDecoration(children[index], declared)) return true;
                return false;
            }

            internal BoundImage Resolve(UiImage image)
            {
                var entry = images[image];
                var sprite = entry.Pack == null ? null : demands[entry.Pack]?.Registration?.Image<Sprite>(image.Image.ImageId);
                return new BoundImage(entry.Frame, sprite);
            }

            internal (Sprite? Sprite, bool IsMask) Resolve(UiActionSlot slot)
            {
                var image = slotIcons[slot];
                return (Resolve(image).Sprite, images[image].IsMask);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (motionHolds == 0) DisposeDemands();
            }

            private void DisposeDemands()
            {
                decorationDemand?.Dispose();
                decorationDemand = null;
                decorationPack = null;
                foreach (var demand in demands.Values) demand?.Dispose();
                demands.Clear();
                images.Clear();
                slotIcons.Clear();
            }

            private readonly struct ImageEntry
            {
                internal ImageEntry(UiThemeDescriptor? pack, UiImageFrame frame, bool isMask = false)
                {
                    Pack = pack;
                    Frame = frame;
                    IsMask = isMask;
                }
                internal UiThemeDescriptor? Pack { get; }
                internal UiImageFrame Frame { get; }
                internal bool IsMask { get; }
            }
        }

        private sealed class UiImageNotDeclaredException : ArgumentException
        {
            internal UiImageNotDeclaredException() : base("$.images: This package does not declare the requested UI image.") { }
        }

        private readonly struct BoundImage
        {
            internal BoundImage(UiImageFrame frame, Sprite? sprite) { Frame = frame; Sprite = sprite; }
            internal UiImageFrame Frame { get; }
            internal Sprite? Sprite { get; }
        }
    }
}
