using System;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.RobotKit
{
    // Framework mod that publishes IRobotAgentService so gameplay mods can spawn standard-agent robots — clones
    // that come up native (body, animation, native locomotion) and are driven by the game's own pathing — then
    // override only the behaviour and visuals they need, without re-deriving the GameCode reflection themselves.
    // Mirrors the TopiaForge.Worlds lifecycle discipline.
    public sealed partial class RobotKitMod : TopiaForgeMod
    {
        private IModLogger? logger;
        private RobotAgentService? service;
        private RobotBodyService? bodies;
        private RobotBrainQueryService? brainService;
        private RobotConversationService? conversationService;
        private PlayerDialogueInputService? dialogueInputService;
        private RobotObjectiveService? objectiveService;
        private RobotSceneEditorService? sceneEditorService;
        private bool agentTickFailed;
        private bool objectiveTickFailed;
        private bool brainTickFailed;
        private bool conversationTickFailed;
        private bool dialogueTickFailed;

        protected override void OnLoad()
        {
            logger = Context.Logger;

            NativeRobotSpeech.Install(Context);
            // Resolve the dependency once. Context-bound Current creates ownership wrappers, so cache its
            // committed notifications instead of re-reading it per actor/frame.
            var sessions = Context.TryGetExtension<IWorldSessionService>(out var worlds) ? worlds : null;
            var robotWorld = new RobotWorldObservation(sessions, () => service?.InvalidateComposedDiscovery());
            service = new RobotAgentService(logger, () => robotWorld.Current);
            Context.Lifetime.Track(service);
            Context.Lifetime.Track(robotWorld);
            OfferRobotReplication(service);
            bodies = new RobotBodyService(service.CreatePersistentBody, Context as IInternalNativeEntityReadContext);
            Context.Lifetime.Track(bodies);
            OfferPersistentBodies(bodies);
            RegisterExtension<IRobotBodyService>(bodies);
            brainService = new RobotBrainQueryService(logger, ResolvePromptRegistry);
            Context.Lifetime.Track(brainService);
            // The objective service resolves Reprogram courier recipients back to agent handles via the agent
            // service (live-object reference -> IRobotAgent), staying Unity-free itself.
            objectiveService = new RobotObjectiveService(
                logger,
                null,
                entity => service?.FindAgentByEntity(entity),
                null,
                Context.Identity.Id);
            Context.Lifetime.Track(objectiveService);
            dialogueInputService = new PlayerDialogueInputService(logger, RobotDialogueMicrophone.For(Context),
                Context.Ui as IInternalLocalCaptionInput);
            Context.Lifetime.Track(dialogueInputService);
            conversationService = new RobotConversationService(brainService, logger);
            Context.Lifetime.Track(conversationService);
            sceneEditorService = new RobotSceneEditorService(service, logger);
            Context.Lifetime.Track(sceneEditorService);
            RegisterExtension<IRobotAgentService>(service);
            RegisterExtension<IRobotBrainQueryService>(brainService);
            RegisterExtension<IRobotConversationService>(conversationService);
            RegisterExtension<IPlayerDialogueInputService>(dialogueInputService);
            RegisterExtension<IRobotObjectiveService>(objectiveService);
            RegisterExtension<IRobotSceneEditorService>(sceneEditorService);
            OfferAvatarBodies(service);

            Context.Events.SubscribeUpdate(OnUpdate);
            Context.Events.SubscribeSceneLoaded(OnSceneLoaded);
            logger.Info("TopiaForge RobotKit loaded; safe robot extensions registered.");
        }

        protected override void OnUnload()
        {
            // Runtime lifetime releases subscriptions, registrations, then services in reverse order.
        }

        private void OnUpdate(float deltaTime)
        {
            try
            {
                service?.Tick(deltaTime);
                agentTickFailed = false;
            }
            catch (Exception exception)
            {
                ReportTickFailure(ref agentTickFailed, "agent service", exception);
            }

            // After the agent service, so objectives react to this frame's reached/moving state.
            try
            {
                objectiveService?.Tick(deltaTime);
                objectiveTickFailed = false;
            }
            catch (Exception exception)
            {
                ReportTickFailure(ref objectiveTickFailed, "objective service", exception);
            }

            try
            {
                brainService?.Tick(deltaTime);
                brainTickFailed = false;
            }
            catch (Exception exception)
            {
                ReportTickFailure(ref brainTickFailed, "brain service", exception);
            }

            // After the brain service, so a conversation turn that completed this frame is observed this frame.
            try
            {
                conversationService?.Tick(deltaTime);
                conversationTickFailed = false;
            }
            catch (Exception exception)
            {
                ReportTickFailure(ref conversationTickFailed, "conversation service", exception);
            }

            try
            {
                dialogueInputService?.Tick(deltaTime);
                dialogueTickFailed = false;
            }
            catch (Exception exception)
            {
                ReportTickFailure(ref dialogueTickFailed, "dialogue input service", exception);
            }
        }

        private void OnSceneLoaded(SceneLoadEvent scene)
        {
            if (!scene.IsWorldReplacement)
            {
                return;
            }

            // Consumers release handles before providers clear their underlying agents/queries.
            RunLifecycle(() => bodies?.EndWorld(), "persistent body cleanup");
            RunLifecycle(() => sceneEditorService?.OnSceneChanged(), "scene editor cleanup");
            RunLifecycle(() => conversationService?.OnSceneChanged(), "conversation scene cleanup");
            RunLifecycle(() => dialogueInputService?.OnSceneChanged(), "dialogue scene cleanup");
            RunLifecycle(() => objectiveService?.OnSceneChanged(), "objective scene cleanup");
            RunLifecycle(() => brainService?.OnSceneChanged(), "brain scene cleanup");
            RunLifecycle(() => service?.OnSceneChanged(), "agent scene cleanup");
        }

        private void ReportTickFailure(ref bool alreadyReported, string component, Exception exception)
        {
            if (!alreadyReported)
            {
                logger?.Error("RobotKit " + component
                    + " tick failed; other RobotKit services will continue: " + RobotKitLog.ExceptionType(exception));
            }

            alreadyReported = true;
        }

        private void RunLifecycle(Action action, string operation)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                logger?.Error("RobotKit failed during " + operation + ": " + RobotKitLog.ExceptionType(exception));
            }
        }

        private void RegisterExtension<T>(T provider) where T : class
        {
            var registration = Context.Extensions.Register(provider);
            if (!registration.Succeeded)
            {
                throw new InvalidOperationException(registration.ErrorMessage);
            }
        }

        // In a multiplayer session other players appear as the game's own robots: the runtime asks RobotKit for a dormant
        // body for each avatar. A runtime without the seam, such as a test host, keeps its capsules.
        private void OfferAvatarBodies(RobotAgentService agents)
        {
            var replication = (Context as Mods.Internal.IInternalReplicationContext)?.Replication;
            if (replication == null) return;
            var offered = replication.RegisterAvatarBodyFactory(new RobotCosmeticBodies(agents));
            if (!offered.Succeeded) logger?.Warn("RobotKit could not offer robot bodies for players' avatars: " + offered.ErrorMessage);
        }

        private IPromptOverrideRegistry? ResolvePromptRegistry()
        {
            return Context.TryGetExtension<IPromptOverrideRegistry>(out var registry)
                ? registry
                : null;
        }
    }
}
