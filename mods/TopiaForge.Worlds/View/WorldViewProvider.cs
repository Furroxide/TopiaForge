using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.Worlds
{
    internal sealed class WorldViewProvider : IWorldView, IOwnerContextBoundExtensionFactory
    {
        private readonly ConditionalWeakTable<WorldReadiness, Binding> worlds = new ConditionalWeakTable<WorldReadiness, Binding>();
        private readonly IModContext provider;
        private readonly Func<WorldReadiness, IModContext, IInternalWorldViewRenderer> createRenderer;
        internal WorldViewProvider(IModContext provider, Func<WorldReadiness, IModContext, IInternalWorldViewRenderer> createRenderer)
        { this.provider = provider; this.createRenderer = createRenderer; }
        public object CreateOwnerFacade(Type contractType, IModContext context) => new Facade(this, context);
        public bool IsAvailable => false;
        public IReadOnlyList<string> EnvironmentPresets => Array.Empty<string>();
        public OperationResult<IViewLease> Environment(string preset) => Unavailable<IViewLease>();
        public OperationResult<IViewLease> Fog(VisionFog fog) => Unavailable<IViewLease>();
        public OperationResult<IViewLease> Hide(IEntity entity) => Unavailable<IViewLease>();
        public OperationResult<IViewLease> Effect(UiScreenEffect effect) => Unavailable<IViewLease>();
        private static OperationResult<T> Unavailable<T>() where T : notnull =>
            OperationResult<T>.Failure(ModErrorCode.Unavailable, "No active world view is available.");
        private sealed class Binding : IInternalWorldViewBinding
        {
            private readonly IAuthoredMap? map;
            internal Binding(WorldReadiness world, IInternalWorldViewRenderer renderer) { map = world.Map; Renderer = renderer; }
            public string WorldId { get; set; } = "";
            public IInternalWorldViewRenderer Renderer { get; }
            public bool TryNameAuthored(IEntity entity, out string scene, out string id)
            {
                scene = ""; id = "";
                if (map == null || !map.TryGetAuthored(entity, out var authored) || authored == null) return false;
                scene = map.SceneId; id = authored.Id; return true;
            }
            public IEntity? ResolveAuthored(string scene, string id) => map != null && map.SceneId == scene
                && map.TryGetEntity(id, out var target) && target?.Entity.IsAlive == true ? target.Entity : null;
        }
        private sealed class Facade : IWorldView, IInternalWorldViewFacade, IInternalViewEffectAdmission
        {
            private readonly WorldViewProvider owner;
            private readonly IModContext context;
            internal Facade(WorldViewProvider owner, IModContext context) { this.owner = owner; this.context = context; }
            private IInternalWorldViewRenderer? Renderer()
            {
                if (context.Lifetime.IsStopping || owner.provider.Lifetime.IsStopping || !(context is IInternalWorldViewContext current)
                    || !current.TryGetViewWorld(out var world, out var lifetime) || world == null || lifetime == null) return null;
                if (owner.worlds.TryGetValue(world, out var found)) return found.Renderer;
                IInternalWorldViewRenderer renderer;
                try { renderer = owner.createRenderer(world, owner.provider); }
                catch { return null; }
                IDisposable? worldTracking = null, providerTracking = null;
                void End()
                {
                    renderer.Stopped -= End;
                    var worldHold = worldTracking; worldTracking = null;
                    var providerHold = providerTracking; providerTracking = null;
                    try { worldHold?.Dispose(); } finally { providerHold?.Dispose(); }
                }
                renderer.Stopped += End;
                try { worldTracking = lifetime.Track(renderer); providerTracking = owner.provider.Lifetime.Track(renderer); }
                catch { try { renderer.Dispose(); } catch { } return null; }
                owner.worlds.Add(world, new Binding(world, renderer));
                return renderer;
            }
            public void Activate(string worldId)
            {
                if (Renderer() == null || !(context is IInternalWorldViewContext current)
                    || !current.TryGetViewWorld(out var world, out _) || world == null
                    || !(context is IInternalReplicationContext runtime)) return;
                var binding = owner.worlds.GetValue(world, _ => throw new InvalidOperationException());
                binding.WorldId = worldId;
                runtime.Replication.ActivateWorldView(binding);
            }
            public IViewControls ForPlayer(string player) => new Target(this, player);
            private sealed class Target : IViewControls, IInternalViewEffectAdmission
            {
                private readonly Facade owner;
                private readonly string player;
                internal Target(Facade owner, string player) { this.owner = owner; this.player = player; }
                public OperationResult<IViewLease> Environment(string preset) => owner.Change(v => v.Environment(preset), player);
                public OperationResult<IViewLease> Fog(VisionFog fog) => owner.Change(v => v.Fog(fog), player);
                public OperationResult<IViewLease> Hide(IEntity entity) => owner.Change(v => v.Hide(entity), player);
                public OperationResult<IViewLease> Effect(UiScreenEffect effect) => owner.Change(v => v.Effect(effect), player);
                public OperationResult<bool> CheckEffect(UiScreenEffect effect) =>
                    owner.Change(v => ViewEffectAdmission.Check(v, effect), player);
            }
            public bool IsAvailable => context is IInternalReplicationContext runtime
                && runtime.Replication.ExecutionContext != InternalExecutionContext.Participant
                && Renderer()?.IsAlive == true;
            public IReadOnlyList<string> EnvironmentPresets => Renderer()?.Presets ?? Array.Empty<string>();
            private OperationResult<T> Change<T>(Func<IViewControls, OperationResult<T>> change, string? player = null) where T : notnull
            {
                if (!(context is IInternalReplicationContext runtime)) return Unavailable<T>();
                if (runtime.Replication.ExecutionContext == InternalExecutionContext.Participant)
                    return OperationResult<T>.Failure(ModErrorCode.NotAuthoritative, "Move world view changes to the gamemode's server controller.");
                if (context.Lifetime.IsStopping || owner.provider.Lifetime.IsStopping)
                    return OperationResult<T>.Failure(ModErrorCode.Cancelled, "The view's scope or provider is stopping.");
                var renderer = Renderer();
                return renderer == null ? Unavailable<T>() : change(player == null ? runtime.Replication.WorldView(renderer) : runtime.Replication.PlayerWorldView(renderer, player));
            }
            public OperationResult<IViewLease> Environment(string preset) => Change(view => view.Environment(preset));
            public OperationResult<IViewLease> Fog(VisionFog fog) => Change(view => view.Fog(fog));
            public OperationResult<IViewLease> Hide(IEntity entity) => Change(view => view.Hide(entity));
            public OperationResult<IViewLease> Effect(UiScreenEffect effect) => Change(view => view.Effect(effect));
            public OperationResult<bool> CheckEffect(UiScreenEffect effect) => Change(view => ViewEffectAdmission.Check(view, effect));
        }
    }
}
