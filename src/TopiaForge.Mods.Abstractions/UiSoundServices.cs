using System.Threading;
using System.Threading.Tasks;

namespace TopiaForge.Mods
{
    public partial interface IUiService
    {
        /// <summary>Gets the local viewer's declared UI sound service.</summary>
        [RequiresTopiaForge(UiKitRelease.K4)]
        IUiSoundService Sounds => UnavailableUiSoundService.Instance;
    }

    /// <summary>Plays or prepares short, declared sounds for the local viewer's interface.</summary>
    [RequiresTopiaForge(UiKitRelease.K4)]
    public interface IUiSoundService
    {
        /// <summary>Plays one declared cue for a visible interface event on this process.</summary>
        /// <param name="sound">A sound declared by this package.</param>
        /// <returns>Success when admitted, even when player settings mute the cue.</returns>
        OperationResult<bool> Play(UiSoundRef sound);

        /// <summary>Prepares a declared cue and keeps it available for its owning scope.</summary>
        /// <param name="sound">A sound declared by this package.</param>
        /// <param name="cancellationToken">Cancels this call's demand for the sound.</param>
        /// <returns>Success when the cue's clip is ready.</returns>
        Task<OperationResult<bool>> PreloadAsync(UiSoundRef sound, CancellationToken cancellationToken = default);
    }

    internal sealed class UnavailableUiSoundService : IUiSoundService
    {
        internal static readonly OperationResult<bool> Result = OperationResult<bool>.Failure(
            ModErrorCode.Unavailable, "This UI host does not provide sound cues. Update its implementation.");
        private static readonly Task<OperationResult<bool>> Load = Task.FromResult(Result);
        internal static UnavailableUiSoundService Instance { get; } = new UnavailableUiSoundService();

        private UnavailableUiSoundService() { }

        public OperationResult<bool> Play(UiSoundRef sound) => Result;
        public Task<OperationResult<bool>> PreloadAsync(UiSoundRef sound, CancellationToken cancellationToken) => Load;
    }
}
