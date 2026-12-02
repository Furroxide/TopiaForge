using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UnityUiSoundAcquisitions
    {
        private static readonly OperationResult<bool> LoadFailed =
            OperationResult<bool>.Failure(ModErrorCode.External, "$.sounds: The native sound load failed.");

        // A remote presentation can arrive before the local mod creates its root scope.
        // Transfer the parent work tickets without rebuilding the clip or its scoped demands.
        internal bool TryPromote(IModLifetime next)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (!IsActive || next.IsStopping || next is not IInternalNativeWorkLifetime native) return false;
            var replacements = new List<(Generation Generation, AssetNativeWorkTicket Ticket)>();
            try
            {
                foreach (var entry in entries.Values)
                    if (entry.Current is { } generation)
                        replacements.Add((generation, native.RegisterNativeWork("UI sound acquisition")));
            }
            catch (ObjectDisposedException) when (next.IsStopping)
            {
                foreach (var replacement in replacements) replacement.Ticket.Complete();
                return false;
            }
            var previous = packageStopping;
            package = next;
            foreach (var replacement in replacements)
            {
                var old = replacement.Generation.Ticket!;
                replacement.Generation.Ticket = replacement.Ticket;
                old.Complete();
            }
            previous.Dispose();
            ObservePackageStop(next);
            return true;
        }

        private void ObservePackageStop(IModLifetime owner)
        {
            packageStopping = owner.StoppingToken.Register(() => OnMain(() =>
            {
                if (ReferenceEquals(owner, package)) Stop();
            }));
            if (stopped) packageStopping.Dispose();
        }

        private void Start(Entry entry)
        {
            if (stopped || package.IsStopping || entry.Broken || entry.Current != null ||
                entry.Queued == null || !HasDemand(entry)) return;

            var generation = entry.Queued;
            entry.Queued = null;
            if (package is not IInternalNativeWorkLifetime native)
            {
                generation.State = UiSoundClipState.Failed;
                Settle(entry, generation, UiThemeAcquisitions.Unavailable);
                return;
            }
            try { generation.Ticket = native.RegisterNativeWork("UI sound acquisition"); }
            catch (ObjectDisposedException) when (package.IsStopping)
            {
                generation.State = UiSoundClipState.Failed;
                Settle(entry, generation, UiThemeAcquisitions.Cancelled);
                return;
            }
            generation.Owner = new OwnerModLifetime();
            entry.Current = generation;
            activeAttempts++;
            dispatcher.Post(() => _ = LoadAsync(entry, generation));
        }

        private async Task LoadAsync(Entry entry, Generation generation)
        {
            var owner = generation.Owner!;
            OperationResult<AudioClip> result;
            try
            {
                await preceding.ConfigureAwait(false);
                result = owner.IsStopping
                    ? Failure<AudioClip>(UiThemeAcquisitions.Cancelled)
                    : await load(entry.Sound, owner).ConfigureAwait(false);
            }
            catch (Exception)
            {
                result = Failure<AudioClip>(preceding.IsFaulted || preceding.IsCanceled ? RetirementFailed : LoadFailed);
            }
            await dispatcher.InvokeAsync(() => FinishLoad(entry, generation, result)).ConfigureAwait(false);
        }

        private void FinishLoad(Entry entry, Generation generation, OperationResult<AudioClip> result)
        {
            generation.LoadFinished = true;
            if (generation.Retiring || stopped || package.IsStopping || !HasDemand(entry))
            {
                BeginRetirement(entry, generation);
                return;
            }
            if (result.TryGetValue(out var clip) && clip != null)
            {
                generation.Clip = clip;
                generation.State = UiSoundClipState.Ready;
                Settle(entry, generation, UiThemeAcquisitions.Ready);
                return;
            }
            BeginRetirement(entry, generation);
            Settle(entry, generation, result.Succeeded ? LoadFailed :
                OperationResult<bool>.Failure(result.ErrorCode, result.ErrorMessage));
        }

        private void BeginRetirement(Entry entry, Generation generation)
        {
            if (!generation.Retiring)
            {
                generation.Retiring = true;
                generation.State = UiSoundClipState.Failed;
                try { generation.Owner!.BeginStop(); }
                catch (Exception error) { generation.Error = error; }
            }
            if (!generation.LoadFinished || generation.DrainStarted) return;
            generation.DrainStarted = true;
            _ = DrainAsync(entry, generation);
        }

        private async Task DrainAsync(Entry entry, Generation generation)
        {
            Exception? failure = null;
            try { await generation.Owner!.DrainNativeWorkAsync().ConfigureAwait(false); }
            catch (Exception error) { failure = error; }
            await dispatcher.InvokeAsync(() =>
            {
                if (failure != null) generation.RecordError(failure);
                generation.NativeDrained = true;
                FinishRetirement(entry, generation);
            }).ConfigureAwait(false);
        }

        private void FinishRetirement(Entry entry, Generation generation)
        {
            if (!ReferenceEquals(entry.Current, generation) || !generation.NativeDrained || generation.Pins != 0) return;
            entry.Current = null;
            generation.Clip = null;
            try { generation.Owner!.Dispose(); }
            catch (Exception error) { generation.RecordError(error); }
            generation.Ticket!.Complete(generation.Error);
            activeAttempts--;

            if (generation.Error != null)
            {
                retirementError ??= generation.Error;
                entry.Broken = true;
                if (entry.Queued is { } pending)
                {
                    entry.Queued = null;
                    pending.State = UiSoundClipState.Failed;
                    Settle(entry, pending, RetirementFailed);
                }
            }
            else Start(entry);
            FinishStop();
        }

        private void ReleasePin(Entry entry, Generation generation)
        {
            if (--generation.Pins == 0 && generation.Retiring) FinishRetirement(entry, generation);
        }

        private void Stop()
        {
            if (stopped) return;
            stopped = true;
            packageStopping.Dispose();
            foreach (var entry in entries.Values)
            {
                foreach (var demand in new List<Demand>(entry.Demands.Values)) Detach(demand);
                if (entry.Current is { } generation) BeginRetirement(entry, generation);
            }
            FinishStop();
        }

        private void FinishStop()
        {
            if (!stopped || activeAttempts != 0) return;
            if (retirementError == null) retired.TrySetResult(true);
            else retired.TrySetException(retirementError);
        }

        private sealed class Entry
        {
            internal Entry(UiThemeSound sound) { Sound = sound; }
            internal readonly UiThemeSound Sound;
            internal readonly Dictionary<IModLifetime, Demand> Demands = new Dictionary<IModLifetime, Demand>();
            internal Generation? Current;
            internal Generation? Queued;
            internal bool Broken;
        }

        private sealed class Generation
        {
            internal UiSoundClipState State;
            internal AudioClip? Clip;
            internal OwnerModLifetime? Owner;
            internal AssetNativeWorkTicket? Ticket;
            internal int Pins;
            internal bool Retiring;
            internal bool LoadFinished;
            internal bool DrainStarted;
            internal bool NativeDrained;
            internal Exception? Error;

            internal void RecordError(Exception error) => Error = Error == null ? error : new AggregateException(Error, error);
        }

        private sealed class Demand
        {
            internal Demand(UnityUiSoundAcquisitions owner, IModLifetime scope, Entry entry)
            { Owner = owner; Scope = scope; Entry = entry; }
            internal readonly UnityUiSoundAcquisitions Owner;
            internal readonly IModLifetime Scope;
            internal readonly Entry Entry;
            internal readonly List<Waiter> Waiters = new List<Waiter>();
            internal CancellationTokenRegistration ScopeStopping;
            internal ClipSource? Source;
            internal bool Attached = true;
            internal bool Retained;
            internal bool IsLive => Attached && !Scope.IsStopping && !Owner.stopped && !Owner.package.IsStopping;
        }

        private sealed class Waiter
        {
            private readonly TaskCompletionSource<OperationResult<bool>> completion =
                new TaskCompletionSource<OperationResult<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Waiter(Generation generation, CancellationToken token) { Generation = generation; Token = token; }
            internal readonly Generation Generation;
            internal readonly CancellationToken Token;
            internal CancellationTokenRegistration Cancellation;
            internal Task<OperationResult<bool>> Task => completion.Task;

            internal void Complete(OperationResult<bool> outcome)
            {
                completion.TrySetResult(outcome);
                Cancellation.Dispose();
            }
        }

        private sealed class ClipSource : IUnityUiSoundClipSource
        {
            private readonly Demand demand;
            internal ClipSource(Demand demand, Generation generation) { this.demand = demand; Generation = generation; }
            internal Generation Generation { get; }
            public UiSoundClipState State => demand.IsLive ? Generation.State : UiSoundClipState.Failed;

            public IUnityUiSoundClipLease? Pin()
            {
                UnityMainThreadGuard.AssertCurrent();
                if (State != UiSoundClipState.Ready || Generation.Clip == null) return null;
                Generation.Pins++;
                return new ClipLease(Generation.Clip, demand.Owner, demand.Entry, Generation);
            }
        }

        private sealed class ClipLease : IUnityUiSoundClipLease
        {
            private UnityUiSoundAcquisitions? owner;
            private readonly Entry entry;
            private readonly Generation generation;
            internal ClipLease(AudioClip clip, UnityUiSoundAcquisitions owner, Entry entry, Generation generation)
            { Clip = clip; this.owner = owner; this.entry = entry; this.generation = generation; }
            public AudioClip Clip { get; }

            public void Dispose()
            {
                var current = Interlocked.Exchange(ref owner, null);
                if (current == null) return;
                if (current.dispatcher.IsCurrent) current.ReleasePin(entry, generation);
                else current.dispatcher.Post(() => current.ReleasePin(entry, generation));
            }
        }
    }
}
