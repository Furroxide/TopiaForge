namespace TopiaForge.Mods
{
    public partial interface IViewControls
    {
        /// <summary>Holds a screen effect on the addressed view until released. A flash ends by itself.</summary>
        /// <param name="effect">The effect to apply to the addressed view.</param>
        /// <remarks>The viewer applies their own accessibility settings to the presentation.</remarks>
        [RequiresTopiaForge(UiKitRelease.K4)]
        OperationResult<IViewLease> Effect(UiScreenEffect effect) => UnavailableViewEffects.Result;
    }

    internal static class UnavailableViewEffects
    {
        internal static readonly OperationResult<IViewLease> Result =
            OperationResult<IViewLease>.Failure(ModErrorCode.Unavailable, "This view does not support screen effects.");
    }
}
