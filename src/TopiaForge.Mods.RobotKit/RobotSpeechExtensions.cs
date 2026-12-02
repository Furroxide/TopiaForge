using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Mods
{
    /// <summary>Host-owned robot speech with automatic private earshot delivery and local native synthesis.</summary>
    [RequiresTopiaForge("0.2.0")]
    public static class RobotSpeechExtensions
    {
        /// <summary>Sets the speaker used for the current robot's subsequent captions.</summary>
        /// <param name="agent">The robot owned by the calling host context.</param>
        /// <param name="speaker">The caption speaker, or null to restore the ordinary Robot label.</param>
        /// <returns>Success when the speaker changed or was already current, or a refusal when the caller lacks authority.</returns>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static OperationResult<bool> SetCaptionSpeaker(this IRobotAgent agent, UiSpeaker? speaker)
        {
            if (agent == null) throw new ArgumentNullException(nameof(agent));
            return agent is IInternalCaptionSpeechAgent captions ? captions.SetCaptionSpeaker(speaker)
                : OperationResult<bool>.Failure(ModErrorCode.Unavailable,
                    "Robot caption metadata is unavailable; resolve a current RobotKit agent and retry.");
        }

        /// <summary>Speaks the line and includes up to two short plain-text tags in its automatic caption.</summary>
        /// <param name="agent">The robot owned by the calling host context.</param>
        /// <param name="text">The spoken line, up to 512 plain-text characters.</param>
        /// <param name="captionTags">Up to two tags of 1 to 24 UTF-16 units each after sanitization.</param>
        /// <param name="cancellationToken">Cancels the exact line.</param>
        /// <returns>The ordinary speech result, with any invalid caption tags refused before playback.</returns>
        /// <exception cref="ArgumentNullException">The agent or tag sequence is null.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public static Task<OperationResult<bool>> SayAsync(this IRobotAgent agent, string text,
            IEnumerable<string> captionTags, CancellationToken cancellationToken = default)
        {
            if (agent == null) throw new ArgumentNullException(nameof(agent));
            if (captionTags == null) throw new ArgumentNullException(nameof(captionTags));
            if (agent is not IInternalCaptionSpeechAgent speech)
                return Task.FromResult(OperationResult<bool>.Failure(ModErrorCode.Unavailable,
                    "Robot caption metadata is unavailable; resolve a current RobotKit agent and retry."));
            IReadOnlyList<string> tags;
            try { tags = UiCaptionRequest.SnapshotTags(captionTags); }
            catch (ArgumentException)
            {
                return Task.FromResult(OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
                    "Robot captions accept up to two nonempty tags of at most 24 UTF-16 units each."));
            }

            return speech.SayWithCaptionTagsAsync(text, tags, cancellationToken);
        }

        /// <summary>
        /// Speaks up to 512 plain-text characters using the robot's bound native voice. Only the owning host context
        /// may speak. Listeners within 20 metres in the current world receive the line; late joiners do not.
        /// A new line replaces this robot's previous line. Cancellation, disposal and world changes stop playback.
        /// Unavailable native voice bindings return Unavailable before any listener receives the line.
        /// The call waits for every accepting listener's native playback completion, including remote reports, and at
        /// least the one-second speech pace; Success(true) means at least one listener played the line to the end.
        /// A remote refusal before playback, when accepted by the host, excludes only that listener without failing
        /// the call. With no accepting listeners, Success(false)
        /// waits the same pace without synthesis or replay. Sequential awaits therefore do not replace or rate-limit
        /// their predecessor.
        /// A listener lost during playback does not fail the line while another heard it to the end; Unavailable
        /// means nobody did, so check who could have heard it before repeating a line. At the host's 15-second
        /// deadline the remaining copies stop, and the line returns TimedOut unless a listener had already heard it to
        /// the end. Caller cancellation, replacement, or retirement
        /// of the owning scope, provider or world returns Cancelled.
        /// Completion reports native task completion, not proof of audible sound. Concurrent calls still share budgets.
        /// </summary>
        [RequiresTopiaForge("0.2.0")]
        public static Task<OperationResult<bool>> SayAsync(this IRobotAgent agent, string text,
            CancellationToken cancellationToken = default)
        {
            if (agent == null) throw new ArgumentNullException(nameof(agent));
            return agent is IInternalSpeechAgent speech ? speech.SayAsync(text, cancellationToken)
                : Task.FromResult(OperationResult<bool>.Failure(ModErrorCode.Unavailable,
                    "Robot speech is unavailable; resolve a current RobotKit agent and retry."));
        }
    }
}
