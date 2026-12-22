part of 'launcher_bloc.dart';

/// Routes the launch receipt and later game activity to the current join.
extension LauncherJoinActivity on LauncherBloc {
  Future<void> _onJoinLaunched(
    MultiplayerJoinLaunched event,
    Emitter<LauncherState> emit,
  ) async {
    final work = _multiplayerWork.join;
    final flow = _flow;
    final launch = event.launch;
    final gateway = _joinGateway;
    if (flow == null ||
        flow.id != event.flow ||
        event.attempt != work.attempt ||
        flow.join?.stage != JoinStage.launching) {
      return;
    }
    switch (launch) {
      case JoinLaunchRefused(:final failure):
        _reduceJoin(emit, failure);
      case JoinLaunchStopped():
        _reduceJoin(
          emit,
          JoinFailed(
            JoinFailureCode.startFailed,
            detail: 'The launcher closed before Robotopia started.',
          ),
        );
      case JoinLaunchStarted():
        work.launchedTargets[launch.requestId] = flow.target;
        _showFlow(emit, flow.copyWith(launch: launch));
        final activity = launch.activity;
        if (!launch.live &&
            activity != null &&
            activity.requestId == launch.requestId &&
            activity.command == 'join-session') {
          _watchMultiplayerGame(event.install, activity, serverProfile: true);
        }
        if (flow.join!.cancelRequested) {
          await _stopStartedJoin(emit, launch, gateway);
        } else if (activity != null) {
          _followJoinActivity(emit, activity);
        }
        if (activity != null) await _afterGameExit(emit, activity);
    }
  }

  /// A join cancelled while the game took it: a live join the game has not
  /// taken yet is withdrawn, and the launcher stops following the join.
  Future<void> _stopStartedJoin(
    Emitter<LauncherState> emit,
    JoinLaunchStarted launch,
    MultiplayerJoinGateway? gateway,
  ) async {
    final install = state.gameInstall;
    final flow = _flow;
    if (launch.live &&
        gateway != null &&
        install != null &&
        flow != null &&
        await gateway.withdrawJoinLaunch(install, launch)) {
      // The game never saw it, so nothing joins.
      _showFlow(emit, flow.copyWith(clearLaunch: true));
    }
    // The launching step is over once the game has the join; the reducer
    // then ends it as the cancel it held.
    _reduceJoin(emit, const JoinGameStarted());
  }

  /// Whether [activity] is the running join's, as the game reports it.
  bool _followsJoin(LaunchActivity activity) {
    final requestId = _flow?.launch?.requestId;
    return requestId != null && activity.requestId == requestId;
  }

  /// Moves the join on with what the game reported for it.
  void _followJoinActivity(
    Emitter<LauncherState> emit,
    LaunchActivity activity,
  ) {
    final flow = _flow;
    final join = flow?.join;
    if (flow == null || join == null || !_followsJoin(activity)) return;
    final waitingLong =
        activity.unconfirmed && join.stage == JoinStage.launching;
    var next = join;
    for (final event in joinEventsFor(join, activity)) {
      next = JoinSession.reduce(next, event);
    }
    _showFlow(
      emit,
      flow.copyWith(
        join: next,
        waitingLong: waitingLong,
        clearLaunch: _replanned(join, next),
      ),
      activity: activity,
    );
    if (next.stage != join.stage) _advanceJoin(emit);
  }
}
