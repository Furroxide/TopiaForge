using System;
using System.Collections.Generic;
using System.Text;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class RuntimeWorldViews
    {
        private static readonly UTF8Encoding NametagText = new UTF8Encoding(false, true);
        private static readonly OperationResult<IViewLease> NametagsUnavailable =
            OperationResult<IViewLease>.Failure(ModErrorCode.Unavailable, "The player's name-tag view is unavailable.");
        private static readonly OperationResult<IViewLease> NametagsGone =
            OperationResult<IViewLease>.Failure(ModErrorCode.NotFound, "A name-tag viewer or target has left the session.");
        private ReceivedWorldNametags nametagsReceived = ReceivedWorldNametags.Empty;

        internal OperationResult<IViewLease> ChangeNametags(PlayerContext owner, IReadOnlyList<ParticipantId> viewers,
            IReadOnlyList<ParticipantId>? targets, ParticipantId target, NametagDecoration? decoration)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (owner.Lifetime.IsStopping)
                return OperationResult<IViewLease>.Failure(ModErrorCode.Cancelled, "The name-tag scope is stopping.");
            var profile = owner.AppearanceProfile;
            if (Client || profile.Context == ModExecutionContext.Participant ||
                services.Runtime.Realm != NetRealm.Offline &&
                (profile.NetworkClass == ModNetworkClass.ClientLocal || profile.NetworkClass == ModNetworkClass.Standalone))
                return OperationResult<IViewLease>.Failure(ModErrorCode.NotAuthoritative, "Only the host can change name tags for a viewer.");
            if (binding is not { } active || !active.Renderer.IsAlive ||
                !worlds.TryGetValue(active.Renderer, out var world) ||
                owner.Runtime.Snapshot is not { } roster || !roster.Id.IsValid ||
                session.IsValid && !session.Equals(roster.Id)) return NametagsUnavailable;
            if (viewers.Count == 0 || viewers.Count > NametagLimits.MaximumPlayers || targets?.Count > NametagLimits.MaximumPlayers ||
                target.IsValid != (decoration != null) || decoration != null && targets != null)
                return OperationResult<IViewLease>.Failure(ModErrorCode.InvalidArgument, "The name-tag audience or target is invalid.");

            var state = world.Nametags;
            state.Refresh(roster, channel);
            var rows = new MultiplayerParticipant[viewers.Count];
            var links = new ulong[rows.Length];
            var remote = false;
            for (var index = 0; index < viewers.Count; index++)
            {
                if (!TryFindNametagPlayer(roster, viewers[index], out var viewer)) return NametagsGone;
                if (Array.IndexOf(rows, viewer, 0, index) >= 0)
                    return OperationResult<IViewLease>.Failure(ModErrorCode.InvalidArgument, "A name-tag viewer was repeated.");
                rows[index] = viewer!;
                if (!viewer!.IsLocal)
                {
                    if (!SupportsEffects(viewer.Id))
                    {
                        var unavailable = UiPresentationTheme.UnsupportedVersion(UiWireCodec.PolishContractVersion);
                        return OperationResult<IViewLease>.Failure(unavailable.ErrorCode, unavailable.ErrorMessage);
                    }
                    remote = true;
                    links[index] = channel?.GetGeneration(viewer.Id) ?? 0;
                    if (links[index] == 0) return NametagsUnavailable;
                }
                if (state.AtLimit(viewer, links[index], decoration != null))
                    return OperationResult<IViewLease>.Failure(ModErrorCode.RateLimited, "A viewer supports at most 256 live name-tag leases of each kind.");
            }

            var decorated = default(WorldNametagParticipant);
            if (decoration != null)
            {
                if (!TryFindNametagPlayer(roster, target, out var decoratedPlayer)) return NametagsGone;
                if (remote && !TryMeasureNametagPlayer(target, out _)) return NametagsUnavailable;
                decorated = new WorldNametagParticipant(decoratedPlayer!);
            }
            List<WorldNametagParticipant>? captured = null;
            if (targets != null)
            {
                captured = new List<WorldNametagParticipant>(targets.Count);
                var bytes = WorldViewWire.MaximumEnvelopeBytes + 15;
                var unique = new HashSet<ParticipantId>();
                foreach (var id in targets)
                {
                    if (!TryFindNametagPlayer(roster, id, out var listed)) return NametagsGone;
                    if (!unique.Add(id)) continue;
                    if (remote)
                    {
                        if (!TryMeasureNametagPlayer(id, out var length)) return NametagsUnavailable;
                        bytes += 2 + length;
                    }
                    captured.Add(new WorldNametagParticipant(listed!));
                }
                if (bytes > WorldViewWire.MaximumMessageBytes)
                    return OperationResult<IViewLease>.Failure(ModErrorCode.InvalidArgument, "The name-tag target list exceeds the existing view message limit.");
            }

            UiThemeDescriptor? theme = null;
            if (decoration != null && owner.UiService is IUiPresentationThemeSource { PresentationThemeScope: { } scope } &&
                !scope.TryDescribe((UiThemeRef?)null, out theme))
                return OperationResult<IViewLease>.Failure(UiPresentationTheme.UnknownTheme.ErrorCode, UiPresentationTheme.UnknownTheme.ErrorMessage);

            UiWireEnvelope? envelope = null;
            if (remote)
            {
                if (!owner.Networked || !owner.Runtime.TryOutgoingUiDigest(owner.Mod, requireSignedRoster: true, out var digest))
                    return OperationResult<IViewLease>.Failure(UiPresentationTheme.UnadmittedPackage.ErrorCode,
                        UiPresentationTheme.UnadmittedPackage.ErrorMessage);
                envelope = UiPresentationTheme.Envelope(owner.Mod, digest!, state.Generation, theme);
            }
            var identity = UiIdentityPresentation.Resolve(decoration?.Identity, theme ?? UiThemePackParser.Default);
            return state.Add(owner.Lifetime, rows, links, captured, decorated, decoration, identity, envelope);
        }

        // Render-time lookup for the current viewer only. The presence layer applies the avatar hold,
        // nameplate visibility, own-tag exclusion and line of sight before painting the decoration.
        internal WorldNametagState ReadNametag(ParticipantId target)
        {
            if (binding is not { } active || !active.Renderer.IsAlive ||
                services.Runtime.Control?.SessionSnapshot is not { LocalParticipantId: { } local } roster ||
                target.Equals(local) || !TryFindNametagPlayer(roster, local, out var viewer) ||
                !TryFindNametagPlayer(roster, target, out var subject)) return default;
            return Client ? nametagsReceived.Read(roster.Id, active.WorldId, viewer!, subject!) :
                worlds.TryGetValue(active.Renderer, out var world) ? world.Nametags.Read(viewer!, subject!) : default;
        }

        private static bool TryFindNametagPlayer(MultiplayerSessionSnapshot roster, ParticipantId id, out MultiplayerParticipant? player) =>
            roster.TryGetParticipant(id, out player) && (player!.IsConnected || player.IsLocal);

        private static bool TryMeasureNametagPlayer(ParticipantId participant, out int length)
        {
            try { length = NametagText.GetByteCount(participant.Value); }
            catch (EncoderFallbackException) { length = 0; return false; }
            return length <= UiWireValidation.MaximumParticipantIdBytes;
        }

        private bool AcceptWorldProjection(ViewSnapshot next)
        {
            if (!nametagsReceived.TryStage(next, services.Runtime.Control?.SessionSnapshot, services.Players,
                services.Runtime.Host.UiContractVersion >= UiWireCodec.PolishContractVersion, out var staged) ||
                !AcceptEffectProjection(next)) return false;
            nametagsReceived = staged;
            return true;
        }

        private static bool SupersedeNametagDelivery(Delivery delivery, ulong revision)
        {
            if (delivery.Pending == null || delivery.NametagRevision == revision) return false;
            var inFlight = delivery.Step != 0;
            delivery.Pending = null;
            delivery.PendingState = null;
            delivery.Bytes = null;
            delivery.Step = 0;
            delivery.Version = long.MinValue;
            return inFlight;
        }

        private static WorldNametagRecord[] WithNametagRemovals(ViewSnapshot current, ViewSnapshot? former)
        {
            if (former == null || former.World != current.World || former.Nametags.Length == 0 ||
                current.Nametags.Length != 0 && current.Nametags[0].Envelope.Generation != former.Nametags[0].Envelope.Generation)
                return current.Nametags;
            var hides = 0;
            foreach (var record in current.Nametags) if (record.Decoration == null) hides++;
            var decorations = current.Nametags.Length - hides;
            List<WorldNametagRecord>? combined = null;
            var index = 0;
            foreach (var prior in former.Nametags)
            {
                while (index < current.Nametags.Length && current.Nametags[index].Id < prior.Id) index++;
                if (index < current.Nametags.Length && current.Nametags[index].Id == prior.Id) continue;
                if (prior.Decoration == null)
                {
                    if (hides >= NametagLimits.MaximumLeasesPerViewer) continue;
                    hides++;
                }
                else
                {
                    if (decorations >= NametagLimits.MaximumLeasesPerViewer) continue;
                    decorations++;
                }
                (combined ??= new List<WorldNametagRecord>(current.Nametags)).Add(prior.Removal());
            }
            if (combined == null) return current.Nametags;
            combined.Sort(static (left, right) => left.Id.CompareTo(right.Id));
            return combined.ToArray();
        }
    }
}
