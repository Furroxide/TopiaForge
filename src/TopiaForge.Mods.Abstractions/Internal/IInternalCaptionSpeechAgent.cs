using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace TopiaForge.Mods.Internal
{
    internal interface IInternalCaptionSpeechAgent
    {
        OperationResult<bool> SetCaptionSpeaker(UiSpeaker? speaker);
        IDisposable? BeginThinkingCaption() => null;
        Task<OperationResult<bool>> SayWithCaptionTagsAsync(string text, IReadOnlyList<string> tags, CancellationToken token) =>
            Task.FromResult(OperationResult<bool>.Failure(ModErrorCode.Unavailable, "Robot caption metadata is unavailable."));
    }

    internal interface IInternalEntityCaptionSpeech
    {
        OperationResult<bool> SetCaptionSpeaker(IEntity entity, string kind, UiSpeaker? speaker);
        IDisposable? BeginThinkingCaption(IEntity entity, string kind);
        Task<OperationResult<bool>> SayWithCaptionTagsAsync(IEntity entity, string kind, string text,
            IReadOnlyList<string> tags, CancellationToken token);
    }
}
