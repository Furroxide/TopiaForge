using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Retains audited clips while their theme is resident, claimed by a live scope, or pinned by a voice.</summary>
    internal sealed partial class UnityUiSoundAcquisitions
    {
        private static readonly OperationResult<bool> MissingBundle =
            OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "$.sounds: The resource has no admitted bundle receipt.");
        private static readonly OperationResult<bool> RetirementFailed =
            OperationResult<bool>.Failure(ModErrorCode.Unavailable, "$.sounds: Sound resource retirement failed.");
        private static readonly Task<OperationResult<bool>> ReadyTask = Task.FromResult(UiThemeAcquisitions.Ready);
        private static readonly Task<OperationResult<bool>> CancelledTask = Task.FromResult(UiThemeAcquisitions.Cancelled);
        private readonly IHostDispatcher dispatcher;
        private IModLifetime package;
        private readonly AdmittedUiCatalogue catalogue;
        private readonly Func<UiThemeSound, OwnerModLifetime, Task<OperationResult<AudioClip>>> load;
        private readonly Task preceding;
        private readonly Func<UiThemeSound, bool>? retainedByPack;
        private readonly Dictionary<(UiAdmittedBundle, string), Entry> entries = new Dictionary<(UiAdmittedBundle, string), Entry>();
        private readonly TaskCompletionSource<bool> retired =
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private CancellationTokenRegistration packageStopping;
        private Exception? retirementError;
        private int activeAttempts;
        private bool stopped;

        internal UnityUiSoundAcquisitions(IHostDispatcher dispatcher, IModLifetime package, AdmittedUiCatalogue catalogue,
            Func<UiThemeSound, OwnerModLifetime, Task<OperationResult<AudioClip>>> load, Task preceding,
            Func<UiThemeSound, bool>? retainedByPack = null)
        {
            this.dispatcher = dispatcher;
            this.package = package;
            this.catalogue = catalogue;
            this.load = load;
            this.preceding = preceding;
            this.retainedByPack = retainedByPack;
            ObservePackageStop(package);
        }

        internal bool IsActive => !stopped && !package.IsStopping;

        internal OperationResult<IUnityUiSoundClipSource> Play(IModLifetime scope, UiThemeSound sound)
        {
            UnityMainThreadGuard.AssertCurrent();
            var error = Resolve(scope, sound, out var demand);
            if (error != null) return Failure<IUnityUiSoundClipSource>(error);
            if (!demand!.IsLive) return Failure<IUnityUiSoundClipSource>(UiThemeAcquisitions.Cancelled);

            demand.Retained = true;
            var generation = NextGeneration(demand.Entry);
            if (demand.Source == null || !ReferenceEquals(demand.Source.Generation, generation))
                demand.Source = new ClipSource(demand, generation);
            Start(demand.Entry);
            return demand.IsLive ? OperationResult<IUnityUiSoundClipSource>.Success(demand.Source)
                : Failure<IUnityUiSoundClipSource>(UiThemeAcquisitions.Cancelled);
        }

        internal Task<OperationResult<bool>> PreloadAsync(IModLifetime scope, UiThemeSound sound, CancellationToken cancellationToken)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (cancellationToken.IsCancellationRequested) return CancelledTask;
            var error = Resolve(scope, sound, out var demand);
            if (error != null) return Task.FromResult(error);
            if (!demand!.IsLive || cancellationToken.IsCancellationRequested)
            {
                ReleaseIfUnclaimed(demand);
                return CancelledTask;
            }

            var generation = NextGeneration(demand.Entry);
            if (generation.State == UiSoundClipState.Ready)
            {
                if (!demand.IsLive || cancellationToken.IsCancellationRequested)
                {
                    ReleaseIfUnclaimed(demand);
                    return CancelledTask;
                }
                demand.Retained = true;
                return ReadyTask;
            }

            var waiter = new Waiter(generation, cancellationToken);
            demand.Waiters.Add(waiter);
            if (cancellationToken.CanBeCanceled)
            {
                waiter.Cancellation = cancellationToken.Register(() => OnMain(() => Cancel(demand, waiter)));
                if (waiter.Task.IsCompleted) waiter.Cancellation.Dispose();
            }
            Start(demand.Entry);
            return waiter.Task;
        }

        internal Task RetireAsync()
        {
            UnityMainThreadGuard.AssertCurrent();
            Stop();
            return Task.WhenAll(preceding, retired.Task);
        }

        private OperationResult<bool>? Resolve(IModLifetime scope, UiThemeSound sound, out Demand? demand)
        {
            demand = null;
            if (stopped || scope.IsStopping || package.IsStopping) return UiThemeAcquisitions.Cancelled;
            if (preceding.IsFaulted || preceding.IsCanceled) return RetirementFailed;
            if (!catalogue.TryGetBundle(sound, out var bundle) || !bundle.Receipt.TryGetSound(sound.AssetName, out _))
                return MissingBundle;

            var key = (bundle, sound.AssetName);
            if (!entries.TryGetValue(key, out var entry)) entries.Add(key, entry = new Entry(sound));
            if (entry.Broken) return RetirementFailed;
            if (entry.Demands.TryGetValue(scope, out demand)) return null;

            var created = new Demand(this, scope, entry);
            entry.Demands.Add(scope, created);
            created.ScopeStopping = scope.StoppingToken.Register(() => OnMain(() => Detach(created)));
            if (!created.IsLive)
            {
                created.ScopeStopping.Dispose();
                Detach(created);
                return UiThemeAcquisitions.Cancelled;
            }
            demand = created;
            return null;
        }

        private static Generation NextGeneration(Entry entry)
        {
            if (entry.Current is { Retiring: false } current) return current;
            return entry.Queued ??= new Generation();
        }

        private void OnMain(Action action)
        {
            if (dispatcher.IsCurrent) action();
            else dispatcher.Post(action);
        }

        private void Cancel(Demand demand, Waiter waiter)
        {
            if (!demand.Waiters.Remove(waiter)) return;
            waiter.Complete(UiThemeAcquisitions.Cancelled);
            ReleaseIfUnclaimed(demand);
        }

        private void ReleaseIfUnclaimed(Demand demand)
        {
            if (!demand.Retained && demand.Waiters.Count == 0) Detach(demand);
        }

        private void Detach(Demand demand)
        {
            if (!demand.Attached) return;
            demand.Attached = false;
            var entry = demand.Entry;
            entry.Demands.Remove(demand.Scope);
            demand.ScopeStopping.Dispose();
            foreach (var waiter in demand.Waiters) waiter.Complete(UiThemeAcquisitions.Cancelled);
            demand.Waiters.Clear();
            RetireIfUnclaimed(entry);
        }

        internal void RetireUnclaimed()
        {
            foreach (var entry in entries.Values) RetireIfUnclaimed(entry);
        }

        private bool HasDemand(Entry entry) => entry.Demands.Count != 0 ||
            (!stopped && retainedByPack?.Invoke(entry.Sound) == true);

        private void RetireIfUnclaimed(Entry entry)
        {
            if (HasDemand(entry)) return;
            if (entry.Queued != null) entry.Queued.State = UiSoundClipState.Failed;
            entry.Queued = null;
            if (entry.Current != null) BeginRetirement(entry, entry.Current);
        }

        private void Settle(Entry entry, Generation generation, OperationResult<bool> result)
        {
            var snapshot = new List<Demand>(entry.Demands.Values);
            foreach (var demand in snapshot)
            {
                if (!demand.Attached) continue;
                for (var index = demand.Waiters.Count - 1; index >= 0; index--)
                {
                    var waiter = demand.Waiters[index];
                    if (!ReferenceEquals(waiter.Generation, generation)) continue;
                    demand.Waiters.RemoveAt(index);
                    var outcome = demand.IsLive && !waiter.Token.IsCancellationRequested ? result : UiThemeAcquisitions.Cancelled;
                    demand.Retained |= outcome.Succeeded;
                    waiter.Complete(outcome);
                }
                ReleaseIfUnclaimed(demand);
            }
        }

        private static OperationResult<T> Failure<T>(OperationResult<bool> error) where T : notnull =>
            OperationResult<T>.Failure(error.ErrorCode, error.ErrorMessage);
    }
}
