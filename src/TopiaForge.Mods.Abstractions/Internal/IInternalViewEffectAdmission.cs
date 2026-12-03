namespace TopiaForge.Mods.Internal
{
    /// <summary>Checks a captured audience before its first effect lease is acquired.</summary>
    internal interface IInternalViewEffectAdmission
    {
        OperationResult<bool> CheckEffect(UiScreenEffect effect);
    }

    internal static class ViewEffectAdmission
    {
        internal static readonly OperationResult<bool> Allowed = OperationResult<bool>.Success(true);

        internal static OperationResult<bool> Check(IViewControls view, UiScreenEffect effect) =>
            view is IInternalViewEffectAdmission admission ? admission.CheckEffect(effect) : Allowed;
    }
}
