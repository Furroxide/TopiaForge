using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class RuntimeReplication : IInternalEntityCaptionSpeech
    {
        private static readonly UiSpeaker DefaultRobotCaptionSpeaker = new UiSpeaker("Robot");
        private ConditionalWeakTable<IEntity, UiSpeaker>? captionSpeakers;

        public OperationResult<bool> SetCaptionSpeaker(IEntity entity, string kind, UiSpeaker? speaker)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (!IsCurrentSpeechOwner(entity, kind))
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative,
                    "Only the owning host context may set a robot's caption speaker.");

            if (speaker?.Identity is { } identity)
            {
                var scope = (Ui as IUiPresentationThemeSource)?.PresentationThemeScope;
                UiThemeDescriptor? declared = null;
                if (scope != null && !scope.TryDescribe((UiThemeRef?)null, out declared))
                    return UiPresentationTheme.UnknownTheme;
                if (UiIdentityPresentation.Resolve(identity, declared ?? UiThemePackParser.Default) == null)
                    return OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
                        "The selected theme does not declare this caption speaker identity.");
            }

            captionSpeakers?.Remove(entity);
            if (speaker != null)
            {
                captionSpeakers ??= new ConditionalWeakTable<IEntity, UiSpeaker>();
                captionSpeakers.Add(entity, speaker);
            }
            return UiPresentationTheme.Allowed;
        }

        public IDisposable? BeginThinkingCaption(IEntity entity, string kind) =>
            services.Authority is NetworkWorld world ? world.Speech.BeginThinking(this, entity, kind) : null;

        public Task<OperationResult<bool>> SayWithCaptionTagsAsync(IEntity entity, string kind, string text,
            IReadOnlyList<string> tags, CancellationToken token) => SayCore(entity, kind, text, token, tags);

        internal UiCaptionRequest RobotCaption(IEntity entity, string text, IReadOnlyList<string>? tags)
        {
            var speaker = captionSpeakers != null && captionSpeakers.TryGetValue(entity, out var saved)
                ? saved : DefaultRobotCaptionSpeaker;
            var request = new UiCaptionRequest(text, speaker).WithSource(entity);
            return tags is { Count: > 0 } ? request.WithTags(tags) : request;
        }
    }
}
