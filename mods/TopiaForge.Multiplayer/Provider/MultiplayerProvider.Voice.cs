using TopiaForge.Multiplayer.Engine;
using TopiaForge.Multiplayer.Network;
using TopiaForge.Multiplayer.Voice;

namespace TopiaForge.Multiplayer
{
    /// <summary>
    /// Voice chat on the provider's engine. It exists only beside live sessions whose setup asks for it, as the game's own
    /// does (<see cref="MultiplayerMod.ComposeLive"/>); otherwise there are no voice options, no codec and no worker thread.
    /// The player's own voice setting decides whether anything is captured or heard.
    /// </summary>
    internal sealed partial class MultiplayerProvider
    {
        private readonly VoiceService? voice;
        private OpusVoiceCodec? voiceCodec;

        /// <summary>Gets the voice service, or null while live multiplayer is off.</summary>
        internal VoiceService? Voice => voice;

        private VoiceOptions? CreateVoiceOptions(LiveSessionsSetup? live)
        {
            if (live == null || !live.Voice) return null;
            voiceCodec = new OpusVoiceCodec();
            return new VoiceOptions(voiceCodec);
        }

        private VoiceService? StartVoice(IEngineDiagnostics? diagnostics, bool workerThread) =>
            voiceCodec == null ? null : new VoiceService(engine, voiceCodec, clockMicros, diagnostics, workerThread);
    }
}
