using System;
using System.Collections.Generic;
using System.Threading;
using TopiaForge.ModManager.Core.Multiplayer;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class NetworkRobotSpeech
    {
        internal IHostDispatcher? CaptionDispatcher { get; set; }

        internal IDisposable? BeginThinking(RuntimeReplication context, IEntity body, string kind)
        {
            var dispatcher = CaptionDispatcher;
            if (dispatcher == null)
                return UnityMainThreadGuard.IsCurrent ? Open() : null;

            var occurrence = new DispatchedThinking(dispatcher);
            if (dispatcher.IsCurrent) occurrence.Open(Open);
            else dispatcher.Post(() => occurrence.Open(Open));
            return occurrence;

            IDisposable? Open()
            {
                if (resetting || !context.IsCurrentSpeechOwner(body, kind)) return null;
                Tick();
                uint identifier = 0;
                var shared = MultiplayerSpawnLedger.Records(context.Profile) && realm == NetRealm.ListenHost;
                if (shared && (!world.Host.SpeechTarget(body, context.OwnerModId, kind, out identifier) || instance == 0)) return null;
                var local = LocalEligible(body, identifier) && context.Ui is IUiCaptionSink sink
                    ? sink.BeginThinkingCaption(context.RobotCaption(body, "thinking", tags: null), body) : null;
                return shared ? StartSharedThinking(context, body, kind, identifier, local) : local;
            }
        }

        private static void BeginLocalCaption(Playback operation, RuntimeReplication context, string text, IReadOnlyList<string>? tags)
        {
            if (context.Ui is not IUiCaptionSink sink || operation.CancellationRequested || !operation.Current() ||
                (operation.Task?.IsCompleted == true && (!operation.Task.Result.TryGetValue(out var played) || !played))) return;
            operation.Caption = sink.BeginRobotCaption(context.RobotCaption(operation.Entity, text, tags), operation.Entity);
        }

        private sealed class DispatchedThinking : IDisposable
        {
            private readonly IHostDispatcher dispatcher;
            private IDisposable? display;
            private int closed;

            internal DispatchedThinking(IHostDispatcher dispatcher) => this.dispatcher = dispatcher;

            internal void Open(Func<IDisposable?> begin)
            {
                if (Volatile.Read(ref closed) != 0) return;
                display = begin();
                if (Volatile.Read(ref closed) != 0) Close();
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref closed, 1) != 0) return;
                if (dispatcher.IsCurrent) Close();
                else dispatcher.Post(Close);
            }

            private void Close()
            {
                var current = display;
                display = null;
                current?.Dispose();
            }
        }
    }
}
