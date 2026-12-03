using System.Collections.Concurrent;
using System.Diagnostics;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.ModManager.Tests;

internal sealed class SoundNativeProbe
{
    internal readonly List<Attempt> Attempts = new();

    internal Task<OperationResult<AudioClip>> Load(UiThemeSound sound, OwnerModLifetime owner)
    {
        var attempt = new Attempt(owner);
        lock (Attempts) Attempts.Add(attempt);
        return attempt.Result.Task;
    }

    internal int Count
    {
        get { lock (Attempts) return Attempts.Count; }
    }

    internal Attempt this[int index]
    {
        get { lock (Attempts) return Attempts[index]; }
    }

    internal sealed class Attempt
    {
        internal readonly OwnerModLifetime Owner;
        internal readonly AudioClip Clip = new();
        internal readonly TaskCompletionSource<OperationResult<AudioClip>> Result =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly AssetNativeWorkTicket Native;
        internal int Disposals;

        internal Attempt(OwnerModLifetime owner)
        {
            Owner = owner;
            Native = owner.RegisterNativeWork("Probe clip");
            owner.Defer(() => Disposals++);
        }

        internal void Ready()
        {
            Native.Complete();
            Result.TrySetResult(OperationResult<AudioClip>.Success(Clip));
        }

        internal void FailEarly() =>
            Result.TrySetResult(OperationResult<AudioClip>.Failure(ModErrorCode.External, "The probe load failed."));
    }
}

internal sealed class SoundHostDispatcher : IHostDispatcher
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> queued = new();
    public bool IsCurrent => Environment.CurrentManagedThreadId == thread;
    public void Post(Action action) => queued.Enqueue(action);

    public Task InvokeAsync(Action action) => InvokeAsync(() => { action(); return true; });

    public Task<T> InvokeAsync<T>(Func<T> action)
    {
        if (IsCurrent) return Task.FromResult(action());
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { result.SetResult(action()); }
            catch (Exception error) { result.SetException(error); }
        });
        return result.Task;
    }

    public async Task<T> InvokeCallbackAsync<T>(Func<Task<T>> callback) => await await InvokeAsync(callback);

    internal void Step()
    {
        while (queued.TryDequeue(out var action)) action();
    }

    internal void Until(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(5)) throw new InvalidOperationException("The sound lifecycle did not settle.");
            Step();
            Thread.Sleep(1);
        }
        Step();
    }
}
