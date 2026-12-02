using System;
using TopiaForge.ModManager.Sessions;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Presence labels with a bounded, persistent kit pool independent of interactive overlays.</summary>
    internal sealed class NametagOverlay : IDisposable
    {
        private const string Owner = "io.github.furroxide.topiaforge.modmanager.nametags";
        private readonly Func<IPresenceNametagSource?> source;
        private readonly Func<bool> visible;
        private readonly ScoreboardNametagFeed feed = new ScoreboardNametagFeed();
        private readonly LiveAnchor[] anchors = new LiveAnchor[ScoreboardNametagFeed.Capacity];
        private readonly TopiaForgeNametag?[] tags = new TopiaForgeNametag?[ScoreboardNametagFeed.Capacity];
        private readonly NametagSightSchedule sight = new NametagSightSchedule(ScoreboardNametagFeed.Capacity);
        private readonly NametagSightTarget[] targets = new NametagSightTarget[ScoreboardNametagFeed.Capacity];
        private UiHost? host;
        private TopiaForgeHudLayer? names;
        private IPresenceNametagSource? frameSource;
        private int frameVersion;
        private bool disposed;

        internal NametagOverlay(Func<IPresenceNametagSource?> source, Func<bool> visible)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.visible = visible ?? throw new ArgumentNullException(nameof(visible));
        }

        internal void Tick()
        {
            if (disposed) return;
            // A failed frame must never expose an old label through a newly sampled source.
            frameSource = null;
            var current = source();
            var version = current?.NametagVersion ?? 0;
            feed.Tick(current, visible());
            var any = false;
            for (var i = 0; i < feed.Active.Length; i++) any |= feed.Active[i];
            if (!any) RevokeSight(Time.unscaledTimeAsDouble);
            if (host == null && any) Build();
            if (host == null) return;
            names!.SetShown(any);
            for (var i = 0; i < anchors.Length; i++)
            {
                anchors[i].Active = feed.Active[i];
                if (!feed.Active[i]) continue;
                tags[i]?.SetName(feed.Names[i]);
            }
            frameVersion = version;
            frameSource = current;
        }

        private IPresenceNametagSource? CurrentSource()
        {
            if (disposed || frameSource == null || !visible()) return null;
            var current = source();
            return ReferenceEquals(current, frameSource) && current!.NametagVersion == frameVersion ? current : null;
        }

        private void PrepareSight(Vec3? camera, int frame, double now, float fadeSeconds)
        {
            try
            {
                var current = CurrentSource();
                if (camera is not { IsFinite: true } eye || current == null)
                {
                    RevokeSight(now);
                    return;
                }

                for (var slot = 0; slot < targets.Length; slot++)
                {
                    var anchor = anchors[slot];
                    targets[slot] = anchor.TryRead(current, out var tag) && Position(tag.Head) is { IsFinite: true } head
                        ? new NametagSightTarget(anchor.IdentityOf(tag), head, tag.Avatar)
                        : default;
                }
                if (current.NametagVersion != frameVersion)
                {
                    RevokeSight(now);
                    return;
                }

                sight.Update(targets, eye, UnityNametagSight.ColliderRoot(current.ViewerAvatar), frame, now, fadeSeconds);
            }
            catch
            {
                RevokeSight(now);
                throw;
            }
        }

        private void RevokeSight(double now)
        {
            Array.Clear(targets, 0, targets.Length);
            sight.Revoke(now);
        }

        private static Vec3 Position(TopiaForge.ModManager.Core.Multiplayer.NetVector3 point) => new Vec3(point.X, point.Y, point.Z);

        // The kit queries these after avatar interpolation, rather than retaining Update's pose.
        private sealed class LiveAnchor : ITopiaForgeNametagAnchor, ITopiaForgeNametagPresentation, ITopiaForgeNametagSightOpacity
        {
            private readonly NametagOverlay owner;
            private readonly int slot;
            internal bool Active;
            private object? identity;

            internal LiveAnchor(NametagOverlay owner, int slot) { this.owner = owner; this.slot = slot; }

            public TopiaForgeNametagFalloff Falloff => TopiaForgeNametagFalloff.Default;
            public float SightOpacity => owner.sight.Opacity(slot, identity);
            public bool CanShow(Vec3 cameraPosition, Vec3 anchorPosition) => SightOpacity > 0f;
            internal object IdentityOf(PresenceNametag tag) => tag.Avatar ?? (object)this;

            internal bool TryRead(IPresenceNametagSource? current, out PresenceNametag tag)
            {
                tag = default;
                // Late reads are valid only for the roster whose text was committed in Update.
                return Active && current != null && current.NametagVersion == owner.frameVersion &&
                    slot < current.NametagCount && current.TryGetNametag(slot, out tag) &&
                    current.NametagVersion == owner.frameVersion;
            }

            public bool TryGetPosition(out Vec3 position)
            {
                position = Vec3.Zero;
                identity = null;
                if (!Active || !TryRead(owner.CurrentSource(), out var tag)) return false;
                identity = IdentityOf(tag);
                var decoration = tag.Presentation.Decoration;
                owner.tags[slot]?.SetKitDecoration(decoration?.Badge, decoration?.BadgeTone ?? UiTone.Accent,
                    decoration?.Identity != null, tag.Presentation.Identity, decoration?.Marker);
                position = Position(tag.Anchor);
                return true;
            }
        }

        private void Build()
        {
            var created = TopiaForgeUi.Create(new TopiaForgeUiOptions { OwnerId = Owner });
            try
            {
                var layer = created.HudLayer("player-names", persistent: true);
                var labels = layer.Nametags(anchors.Length);
                labels.PrepareSight = PrepareSight;
                for (var i = 0; i < anchors.Length; i++)
                {
                    anchors[i] = new LiveAnchor(this, i);
                    tags[i] = labels.Track(anchors[i], "", verticalOffset: 0f);
                }
                names = layer;
                host = created;
                created.LayerLost += Lost;
            }
            catch
            {
                created.Dispose();
                throw;
            }
        }

        private void Lost(UnityEngine.GameObject lost) => DropHost();

        private void DropHost()
        {
            var previous = host;
            host = null; names = null; frameSource = null;
            RevokeSight(Time.unscaledTimeAsDouble);
            if (previous != null) { previous.LayerLost -= Lost; previous.Dispose(); }
            Array.Clear(anchors, 0, anchors.Length);
            Array.Clear(tags, 0, tags.Length);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DropHost();
        }
    }
}
