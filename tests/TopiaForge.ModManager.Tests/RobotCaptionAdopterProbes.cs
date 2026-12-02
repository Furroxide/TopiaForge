using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    // Delegates all gameplay behavior to the ordinary RobotKit fake. The added interface observes the SDK call.
    public class RobotCaptionAgentProbe : DispatchProxy, IInternalCaptionSpeechAgent
    {
        private IRobotAgent inner = null!;

        internal static RobotCaptionAgentProbe Observe(IRobotAgent robot)
        {
            var agent = Create<IRobotAgent, RobotCaptionAgentProbe>();
            var probe = (RobotCaptionAgentProbe)agent;
            probe.inner = robot;
            return probe;
        }

        internal IRobotAgent Agent => (IRobotAgent)this;
        internal int CaptionCalls { get; private set; }
        internal UiSpeaker? Speaker { get; private set; }
        internal bool RefuseCaptionMetadata { get; set; }

        OperationResult<bool> IInternalCaptionSpeechAgent.SetCaptionSpeaker(UiSpeaker? speaker)
        {
            CaptionCalls++;
            if (RefuseCaptionMetadata)
                return OperationResult<bool>.Failure(ModErrorCode.NotAuthoritative, "Caption authority is unavailable.");
            Speaker = speaker;
            return OperationResult<bool>.Success(true);
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Invoke(inner, args);
    }

    internal sealed class RobotCaptionAgentService : IRobotAgentService, IRobotPlayerEntitySource
    {
        private readonly FakeRobotAgentService inner;

        internal RobotCaptionAgentService(FakeRobotAgentService inner) => this.inner = inner;

        internal RobotCaptionAgentProbe? LastSpawn { get; private set; }
        public bool IsAvailable => inner.IsAvailable;
        public bool IsNavigationAvailable => inner.IsNavigationAvailable;
        public IReadOnlyList<IRobotAgent> ActiveAgents => inner.ActiveAgents;
        public IReadOnlyList<RobotTypeDescriptor> RobotTypes => inner.RobotTypes;

        public OperationResult<IRobotAgent> Spawn(RobotAgentSpawnRequest request)
        {
            var result = inner.Spawn(request);
            if (!result.TryGetValue(out var spawned)) return result;
            var probe = RobotCaptionAgentProbe.Observe(spawned);
            LastSpawn = probe;
            return OperationResult<IRobotAgent>.Success(probe.Agent);
        }

        public bool TryGetRobot(IEntity entity, out IRobotAgent? agent) => inner.TryGetRobot(entity, out agent);
        public bool TryGetPlayerEntity(out IEntity? entity) => inner.TryGetPlayerEntity(out entity);
        public Task<OperationResult<ReachableSpawnResult>> FindReachableSpawnAsync(ReachableSpawnRequest request,
            CancellationToken cancellationToken = default) => inner.FindReachableSpawnAsync(request, cancellationToken);
    }

    internal sealed class RobotCaptionConversationProbe : IRobotConversationService
    {
        private readonly FakeRobotConversationService inner;

        internal RobotCaptionConversationProbe(FakeRobotConversationService inner) => this.inner = inner;

        internal RobotConversationRequest? Request { get; private set; }
        public bool IsAvailable => inner.IsAvailable;

        public OperationResult<IRobotConversation> BeginConversation(RobotConversationRequest request)
        {
            Request = request;
            return inner.BeginConversation(request);
        }
    }
}
