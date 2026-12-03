using TopiaForge.Mods;

namespace TopiaForge.Multiplayer.TeamNameTagsSample
{
    /// <summary>Shows how a host decorates teammates and temporarily hides opponents for each addressed team.</summary>
    public sealed class TeamNameTagsSampleMod : TopiaForgeMod
    {
        /// <inheritdoc/>
        protected override void OnLoad()
        {
            var mode = new TeamNameTagsMode(Context, Context.RequireMultiplayer());
            Context.Lifetime.Track(mode);
            var registration = Context.Input.RegisterAction(new InputActionDefinition(
                "team-tags-hiding", "Toggle team hiding", new[] { InputBinding.Key("F2") }));
            if (!registration.TryGetValue(out var hidingAction))
                Context.Logger.Warn("Team Name Tags could not register the hiding action. " + registration.ErrorMessage);
            Context.Events.SubscribeUpdate(deltaTime => mode.Update(deltaTime, hidingAction?.WasPressed == true));
        }
    }
}
