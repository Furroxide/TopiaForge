using System;

namespace TopiaForge.Mods.Internal
{
    // Only the local voice input service may create this transient viewer presentation.
    internal interface IInternalLocalCaptionInput
    {
        IInternalListeningCaption? BeginListeningCaption();
    }

    internal interface IInternalListeningCaption : IDisposable
    {
        void Complete(string? transcript);
    }
}
