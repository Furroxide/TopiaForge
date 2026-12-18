import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:launcher_ui/launcher_ui.dart';

void main() {
  for (final highContrast in [false, true]) {
    testWidgets('status labels stay readable (contrast $highContrast)', (
      tester,
    ) async {
      final theme = highContrast
          ? buildTopiaForgeHighContrastTheme()
          : buildTopiaForgeTheme();
      await tester.pumpWidget(
        MaterialApp(
          theme: theme,
          home: Scaffold(
            body: Column(
              children: [
                for (final tone in StatusTone.values)
                  StatusPill(label: tone.name, tone: tone),
              ],
            ),
          ),
        ),
      );
      for (final tone in StatusTone.values) {
        final label = find.text(tone.name);
        final ink = tester.widget<Text>(label).style!.color!;
        final pill = find.ancestor(of: label, matching: find.byType(Container));
        final box =
            tester.widget<Container>(pill.first).decoration! as BoxDecoration;
        final fill = Color.alphaBlend(
          box.color!,
          theme.scaffoldBackgroundColor,
        );
        final a = Color.alphaBlend(ink, fill).computeLuminance() + 0.05;
        final b = fill.computeLuminance() + 0.05;
        expect(
          a > b ? a / b : b / a,
          greaterThanOrEqualTo(highContrast ? 7 : 4.5),
          reason: tone.name,
        );
      }
    });

    test(
      'navigation and actions use readable labels (contrast $highContrast)',
      () {
        final theme = highContrast
            ? buildTopiaForgeHighContrastTheme()
            : buildTopiaForgeTheme();
        const family =
            'packages/${TopiaForgeBrandAssets.package}/${TopiaForgeBrandFonts.body}';
        final rail = theme.navigationRailTheme;
        expect(theme.dialogTheme.contentTextStyle!.fontFamily, family);
        expect(rail.selectedLabelTextStyle!.fontFamily, family);
        expect(rail.unselectedLabelTextStyle!.fontFamily, family);
        for (final style in [
          theme.filledButtonTheme.style!,
          theme.outlinedButtonTheme.style!,
          theme.textButtonTheme.style!,
        ]) {
          expect(style.textStyle!.resolve({})!.fontFamily, family);
          final foreground = style.foregroundColor!.resolve({})!;
          final background =
              style.backgroundColor?.resolve({}) ?? theme.colorScheme.surface;
          final a = foreground.computeLuminance() + 0.05;
          final b = background.computeLuminance() + 0.05;
          expect(
            a > b ? a / b : b / a,
            greaterThanOrEqualTo(highContrast ? 7 : 4.5),
          );
        }
      },
    );
  }

  testWidgets('TopiaForgeLogo renders the pixel wordmark accessibly', (
    tester,
  ) async {
    await tester.pumpWidget(
      MaterialApp(
        theme: buildTopiaForgeTheme(),
        home: const Scaffold(body: TopiaForgeLogo()),
      ),
    );

    final logo = tester.widget<TopiaForgeLogo>(find.byType(TopiaForgeLogo));
    final raster = tester.widget<Image>(
      find.descendant(
        of: find.byType(TopiaForgeLogo),
        matching: find.byType(Image),
      ),
    );
    final asset = raster.image as AssetImage;

    expect(logo.height, 36);
    expect(raster.height, 36);
    expect(raster.filterQuality, FilterQuality.none);
    expect(raster.isAntiAlias, isFalse);
    expect(raster.semanticLabel, 'TopiaForge');
    expect(asset.assetName, TopiaForgeBrandAssets.logo);
    expect(asset.package, TopiaForgeBrandAssets.package);
  });

  test('a switch that cannot be used looks faded', () {
    final theme = buildTopiaForgeTheme().switchTheme;
    for (final selected in [true, false]) {
      final states = {if (selected) WidgetState.selected};
      for (final color in [theme.trackColor!, theme.thumbColor!]) {
        final usable = color.resolve(states)!;
        final locked = color.resolve({...states, WidgetState.disabled})!;
        expect(locked.a, lessThan(usable.a), reason: 'selected: $selected');
        expect(locked.withValues(alpha: usable.a), usable);
      }
    }
  });

  testWidgets('StatusPill renders label', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        theme: buildTopiaForgeTheme(),
        home: const Scaffold(
          body: StatusPill(label: 'Ready', tone: StatusTone.good),
        ),
      ),
    );

    expect(find.text('Ready'), findsOneWidget);
  });

  testWidgets('StatusPill exposes optional tooltip', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        theme: buildTopiaForgeTheme(),
        home: const Scaffold(
          body: StatusPill(
            label: 'Restart',
            tone: StatusTone.warning,
            tooltip: 'Relaunch TopiaForge to apply pending changes.',
          ),
        ),
      ),
    );

    expect(
      find.byTooltip('Relaunch TopiaForge to apply pending changes.'),
      findsOneWidget,
    );
  });
}
