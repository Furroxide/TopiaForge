part of 'release_package_builder_test.dart';

void _registerReleaseProcessAndIoTests() {
  test('redacts secret-bearing process arguments in command logs', () {
    final logLine = const ReleaseProcessRunner().formatCommandForLog(
      'security',
      [
        'import',
        'cert.p12',
        '-P',
        'certificate-secret',
        '-p',
        'keychain-secret',
        '-k',
        'partition-secret',
        '--password',
        'notary-secret',
        '--team-id',
        'TEAMID',
      ],
      redactedValueOptions: const {'-P', '-p', '-k', '--password'},
    );

    expect(logLine, contains('-P <redacted>'));
    expect(logLine, contains('-p <redacted>'));
    expect(logLine, contains('-k <redacted>'));
    expect(logLine, contains('--password <redacted>'));
    expect(logLine, contains('--team-id TEAMID'));
    expect(logLine, isNot(contains('certificate-secret')));
    expect(logLine, isNot(contains('keychain-secret')));
    expect(logLine, isNot(contains('partition-secret')));
    expect(logLine, isNot(contains('notary-secret')));
  });

  test('strips release credentials from every child process environment', () {
    final environment = releaseChildEnvironment({
      'SAFE_VALUE': 'visible',
      'GITHUB_TOKEN': 'github-secret',
      'MACOS_CERTIFICATE_PASSWORD': 'certificate-secret',
      'MACOS_NOTARY_PASSWORD': 'notary-secret',
      'ROBOTOPIA_REFS_TOKEN': 'refs-secret',
      'OPENAI_API_KEY': 'api-secret',
      'AWS_SECRET_ACCESS_KEY': 'cloud-secret',
      'DATABASE_URL': 'postgres://user:password@example.test/database',
      'SSH_AUTH_SOCK': '/tmp/agent.sock',
    });

    expect(environment['SAFE_VALUE'], 'visible');
    expect(environment, isNot(contains('GITHUB_TOKEN')));
    expect(environment, isNot(contains('MACOS_CERTIFICATE_PASSWORD')));
    expect(environment, isNot(contains('MACOS_NOTARY_PASSWORD')));
    expect(environment, isNot(contains('ROBOTOPIA_REFS_TOKEN')));
    expect(environment, isNot(contains('OPENAI_API_KEY')));
    expect(environment, isNot(contains('AWS_SECRET_ACCESS_KEY')));
    expect(environment, isNot(contains('DATABASE_URL')));
    expect(environment, isNot(contains('SSH_AUTH_SOCK')));
    expect(environment, isNot(contains('WINDOWS_CERTIFICATE_PFX')));
    expect(environment, isNot(contains('WINDOWS_CERTIFICATE_PASSWORD')));
  });

  test('release smoke process capture is output-bounded', () async {
    final probe = p.join(
      Directory.current.path,
      'test',
      'fixtures',
      'game_compat_probe.dart',
    );

    await expectLater(
      const ReleaseProcessRunner().runBoundedResult(
        Platform.resolvedExecutable,
        [probe],
        environment: const {'TOPIAFORGE_GAME_COMPAT_PROBE_MODE': 'overflow'},
        timeout: const Duration(seconds: 30),
        maxStdoutBytes: 128 * 1024,
        maxStderrBytes: 128 * 1024,
      ),
      throwsA(
        isA<BoundedProcessException>().having(
          (error) => error.failure,
          'failure',
          BoundedProcessFailure.stdoutLimitExceeded,
        ),
      ),
    );
  });

  test(
    'package validator rejects contradictory Windows trust options',
    () async {
      await expectLater(
        () => ReleasePackageValidator(
          platform: ReleasePackagePlatform.windows,
          zipPath: p.join(temp.path, 'unused.zip'),
          requireWindowsSignature: true,
          requireWindowsUnsigned: true,
        ).validate(),
        throwsA(isA<StateError>()),
      );
      await expectLater(
        () => ReleasePackageValidator(
          platform: ReleasePackagePlatform.linux,
          zipPath: p.join(temp.path, 'unused.zip'),
          requireWindowsUnsigned: true,
        ).validate(),
        throwsA(isA<StateError>()),
      );
      await expectLater(
        () => ReleasePackageValidator(
          platform: ReleasePackagePlatform.windows,
          zipPath: p.join(temp.path, 'unused.zip'),
          requireWindowsUnsigned: true,
          expectedWindowsSignerSha256: List.filled(64, 'a').join(),
        ).validate(),
        throwsA(isA<StateError>()),
      );
    },
  );

  test('Dart zip extraction rejects symlinks before writing files', () async {
    final zip = File(p.join(temp.path, 'symlink.zip'));
    final link = ArchiveFile.string('link', '../outside')..mode = 0xa1ff;
    final archive = Archive()
      ..addFile(ArchiveFile.string('safe.txt', 'safe'))
      ..addFile(link);
    zip.writeAsBytesSync(_markZipEntriesAsUnix(ZipEncoder().encode(archive)));

    final extracted = Directory(p.join(temp.path, 'extracted'));
    await expectLater(
      () => const ReleaseFileOps().extractPlatformZip(
        zip,
        extracted,
        ReleasePackagePlatform.windows,
      ),
      throwsA(isA<StateError>()),
    );
    expect(File(p.join(extracted.path, 'safe.txt')).existsSync(), false);
  });

  test('Dart zip extraction rejects traversal before writing files', () async {
    final zip = File(p.join(temp.path, 'traversal.zip'));
    final archive = Archive()
      ..addFile(ArchiveFile.string('safe.txt', 'safe'))
      ..addFile(ArchiveFile.string('../outside.txt', 'outside'));
    zip.writeAsBytesSync(ZipEncoder().encode(archive));

    final extracted = Directory(p.join(temp.path, 'extracted'));
    await expectLater(
      () => const ReleaseFileOps().extractPlatformZip(
        zip,
        extracted,
        ReleasePackagePlatform.windows,
      ),
      throwsA(isA<StateError>()),
    );
    expect(File(p.join(extracted.path, 'safe.txt')).existsSync(), false);
    expect(File(p.join(temp.path, 'outside.txt')).existsSync(), false);
  });

  test('release zip writer is deterministic and atomic', () async {
    final runner = _RecordingProcessRunner(
      availableCommands: {'tar', 'zip', '/usr/bin/ditto'},
    );
    final source = Directory(p.join(temp.path, 'source'))..createSync();
    final payload = File(p.join(source.path, 'nested', 'payload.txt'))
      ..parent.createSync(recursive: true)
      ..writeAsStringSync('payload');
    final first = File(p.join(temp.path, 'out', 'first.zip'));
    final second = File(p.join(temp.path, 'out', 'second.zip'));
    final replacement = File(p.join(temp.path, 'out', 'replace.zip'))
      ..parent.createSync(recursive: true)
      ..writeAsStringSync('old package must survive until replacement');
    final fileOps = ReleaseFileOps(processRunner: runner);

    await fileOps.writePlatformZip(
      source,
      first,
      ReleasePackagePlatform.windows,
    );
    payload.setLastModifiedSync(DateTime.now());
    await fileOps.writePlatformZip(
      source,
      second,
      ReleasePackagePlatform.windows,
    );
    await fileOps.writePlatformZip(
      source,
      replacement,
      ReleasePackagePlatform.windows,
    );

    expect(first.readAsBytesSync(), second.readAsBytesSync());
    expect(first.readAsBytesSync(), replacement.readAsBytesSync());
    final decoded = ZipDecoder().decodeBytes(first.readAsBytesSync());
    expect(decoded.files.where((entry) => entry.isDirectory), isEmpty);
    expect(decoded.files.map((entry) => entry.name), ['nested/payload.txt']);
    expect(decoded.files.single.mode & 0xf000, 0x8000);
    expect(runner.calls, isEmpty);
    expect(
      replacement.parent.listSync().where(
        (entry) => p.basename(entry.path).contains('.tmp-'),
      ),
      isEmpty,
    );
  });
  test('nested CLI builds use the current pinned Dart VM', () async {
    final repo = _writeFixtureRepo(temp);
    final launcher = Directory(p.join(temp.path, 'launcher'))
      ..createSync(recursive: true);
    File(
      p.join(launcher.path, 'topiaforge_launcher.exe'),
    ).writeAsStringSync('launcher');
    _writeFile(launcher, ['topiaforge_bootstrap.exe'], 'bootstrap fixture');
    _writeFile(launcher, [
      'data',
      'flutter_assets',
      'NOTICES.Z',
    ], 'Flutter notices');
    final runner = _RecordingProcessRunner(
      onRun: (call) async {
        if (call.executable == Platform.resolvedExecutable &&
            call.arguments.contains('compile')) {
          final output = _argAfter(call.arguments, '-o');
          File(output)
            ..parent.createSync(recursive: true)
            ..writeAsStringSync('compiled cli');
        }
      },
    );

    await ReleasePackageBuilder(
      repositoryRoot: repo.path,
      platform: ReleasePackagePlatform.windows,
      outputRoot: p.join(temp.path, 'out'),
      prebuiltLauncher: launcher.path,
      rebuildRuntimePayload: false,
      processRunner: runner,
    ).build();

    final dartCalls = runner.calls
        .where((call) => call.executable == Platform.resolvedExecutable)
        .toList();
    expect(dartCalls, hasLength(2));
    expect(dartCalls.first.arguments, ['pub', 'get', '--enforce-lockfile']);
    expect(dartCalls.last.arguments, containsAllInOrder(['compile', 'exe']));
    expect(
      dartCalls.last.arguments,
      contains(
        '-DTOPIAFORGE_CONTROL_PLANE_ORIGIN=https://mp-staging.topiaforge.dev',
      ),
    );
  });
}
