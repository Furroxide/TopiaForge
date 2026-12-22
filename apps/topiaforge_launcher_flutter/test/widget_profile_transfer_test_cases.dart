part of 'widget_test.dart';

class _TransferFailure extends _FakeLauncherRepository {
  @override
  Future<void> exportProfile(LauncherProfile profile, String path) async {
    throw StateError('Destination is read-only.');
  }

  @override
  Future<LauncherProfile> importProfile(String path) async {
    if (path == 'valid.json') return super.importProfile(path);
    throw const FormatException('Malformed private profile contents');
  }
}

void _registerProfileTransferTests() {
  for (final event in const <LauncherEvent>[
    SelectedProfileExported('read-only'),
    ProfileImported('malformed.json'),
  ]) {
    test(
      'a failed ${event.runtimeType} preserves profiles and reports the error',
      () async {
        final repository = _TransferFailure();
        final bloc = LauncherBloc(repository);
        addTearDown(bloc.close);
        bloc.add(const LauncherStarted());
        final before = await bloc.stream.firstWhere((s) => s.snapshotLoaded);
        bloc.add(event);
        final failed = await bloc.stream.firstWhere(
          (s) => s.errorMessage != null,
        );
        expect(failed.isBusy, isFalse);
        expect(failed.statusSeverity, IssueSeverity.error);
        expect(
          failed.errorMessage,
          contains(event is ProfileImported ? 'supported format' : 'read-only'),
        );
        expect(
          failed.errorMessage,
          isNot(contains('private profile contents')),
        );
        expect(failed.profiles, before.profiles);
        expect(failed.selectedProfileId, before.selectedProfileId);
        expect(repository.savedProfiles, isEmpty);
        bloc.add(const ProfileImported('valid.json'));
        final recovered = await bloc.stream.firstWhere(
          (s) => s.statusMessage.startsWith('Imported profile'),
        );
        expect(recovered.errorMessage, isNull);
        expect(recovered.profiles, hasLength(before.profiles.length + 1));
      },
    );
  }
}
