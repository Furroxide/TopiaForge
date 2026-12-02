using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Internal
{
    internal sealed partial class RemotePlayer
    {
        private INametagView? nametags;

        public INametagView Nametags
        {
            get
            {
                directory.CheckThread();
                return nametags ??= NametagsFor(new IPlayer[] { this });
            }
        }

        internal static INametagView NametagsFor(IPlayer[] viewers) => new NametagAudience(viewers);

        private sealed class NametagAudience : INametagView
        {
            private static readonly OperationResult<IViewLease> Empty = OperationResult<IViewLease>.Success(new InactiveLease());
            private static readonly OperationResult<IViewLease> Unavailable = OperationResult<IViewLease>.Failure(
                ModErrorCode.Unavailable, "Name-tag controls are unavailable.");
            private static readonly OperationResult<IViewLease> MixedAudience = OperationResult<IViewLease>.Failure(
                ModErrorCode.InvalidArgument, "Name-tag viewers must belong to one player scope.");
            private static readonly OperationResult<IViewLease> MissingViewer = OperationResult<IViewLease>.Failure(
                ModErrorCode.NotFound, "A name-tag viewer has left the session.");
            private static readonly OperationResult<IViewLease> InvalidTarget = OperationResult<IViewLease>.Failure(
                ModErrorCode.InvalidArgument, "Name-tag targets must be player handles from the current scope.");
            private static readonly OperationResult<IViewLease> MissingTarget = OperationResult<IViewLease>.Failure(
                ModErrorCode.NotFound, "A name-tag target has left the session.");
            private static readonly OperationResult<IViewLease> InvalidTargetList = OperationResult<IViewLease>.Failure(
                ModErrorCode.InvalidArgument, "Supply at most 256 non-null name-tag targets.");
            private static readonly OperationResult<IViewLease> MissingDecoration = OperationResult<IViewLease>.Failure(
                ModErrorCode.InvalidArgument, "A name-tag decoration is required.");
            private readonly IPlayer[] viewers;

            internal NametagAudience(IPlayer[] viewers) => this.viewers = viewers;

            public OperationResult<IViewLease> Hide(IEnumerable<IPlayer>? targets = null)
            {
                IPlayer[]? captured = null;
                if (targets != null && !PlayerViewExtensions.TryCaptureNametagPlayers(targets, out captured))
                    return InvalidTargetList;

                var failure = Bind(out var origin, out var provider, out var audience);
                if (failure != null) return failure;

                ParticipantId[]? targetIds = null;
                if (captured != null)
                {
                    targetIds = new ParticipantId[captured.Length];
                    for (var index = 0; index < captured.Length; index++)
                    {
                        failure = GetTarget(origin, captured[index], out targetIds[index]);
                        if (failure != null) return failure;
                    }
                }

                return provider.HideNametags(audience, targetIds);
            }

            public OperationResult<IViewLease> Decorate(IPlayer target, NametagDecoration decoration)
            {
                if (decoration == null) return MissingDecoration;
                var failure = Bind(out var origin, out var provider, out var audience);
                if (failure != null) return failure;
                failure = GetTarget(origin, target, out var targetId);
                return failure ?? provider.DecorateNametags(audience, targetId, decoration);
            }

            private OperationResult<IViewLease>? Bind(out PlayerDirectory origin, out IInternalPlayerNametagBackend provider,
                out ParticipantId[] audience)
            {
                origin = null!;
                provider = null!;
                audience = Array.Empty<ParticipantId>();
                if (viewers.Length == 0) return Empty;
                if (viewers[0] is not RemotePlayer first) return Unavailable;

                origin = first.directory;
                origin.Refresh();
                audience = new ParticipantId[viewers.Length];
                for (var index = 0; index < viewers.Length; index++)
                {
                    if (viewers[index] is not RemotePlayer viewer || !ReferenceEquals(viewer.directory, origin))
                        return MixedAudience;
                    if (!viewer.Present) return MissingViewer;
                    audience[index] = viewer.Id;
                }

                if (first.backend is not IInternalPlayerNametagBackend supported) return Unavailable;
                provider = supported;
                return null;
            }

            private static OperationResult<IViewLease>? GetTarget(PlayerDirectory origin, IPlayer? target, out ParticipantId id)
            {
                id = default;
                if (target is not RemotePlayer current || !ReferenceEquals(current.directory, origin)) return InvalidTarget;
                if (!current.Present) return MissingTarget;
                id = current.Id;
                return null;
            }

            private sealed class InactiveLease : IViewLease
            {
                public bool IsActive => false;
                public void Dispose() { }
            }
        }
    }
}
