namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiSurfaceReapplyTests
    {
        private const string DecorationLeaseScenarios = """"
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text;
            using System.Threading.Tasks;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    private static void ProbeDecorationLease()
                    {
                        using var dispatcher = new HostDispatcher();
                        using var package = new OwnerModLifetime();
                        var first = Descriptor("harbour");
                        var next = Descriptor("anchor");
                        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor>
                        {
                            [first.Id] = first, [next.Id] = next,
                        });
                        var loader = new DecorationProbeLoader();
                        var assets = new UiThemeAcquisitions(dispatcher, package, loader);
                        using var scope = new UiThemeScope(package, catalogue, acquisitions: assets);
                        var styled = new UiCard(new UiText("Cargo ready"), style: new UiStyleRef("panel"));
                        var style = first.Styles["panel"].Decoration!;
                        using var previous = UiSurfaceArtwork.Stage(styled, remote: false, scope, catalogue, null,
                            _ => { }, first)!;
                        dispatcher.Drain();
                        Require(loader.Loads == 1 && previous.ResolveDecoration(first, style) != null &&
                            previous.ResolveDecoration(next, style) == null, "A style alone demands its exact package artwork.");

                        var release = previous.HoldForOutgoingPaint();
                        previous.Dispose();
                        Require(previous.ResolveDecoration(first, style) != null && assets.Registration(first) != null,
                            "Retiring the composition leaves the sprite available for outgoing paint.");
                        release();
                        Require(assets.Registration(first) == null, "The outgoing painter releases the only remaining sprite demand.");

                        using var current = UiSurfaceArtwork.Stage(styled, remote: false, scope, catalogue, null, _ => { }, next)!;
                        PumpArtwork(dispatcher, () => assets.Registration(next) != null);
                        Require(current.ResolveDecoration(next, next.Styles["panel"].Decoration!) != null,
                            "A second descriptor has its own typed registration.");
                        var (surface, parent) = OpenArtworkProbe(package);
                        using (surface)
                        {
                            surface.ConfigureArtwork(scope, catalogue, assets, remote: false);
                            surface.SetFixtureDecorationTheme(next, highContrast: false);
                            var admitted = surface.SetContent(styled);
                            Require(admitted.Succeeded, admitted.ErrorMessage);
                            var graphics = parent.Go.GetComponentsInChildren<TopiaForgeDecorationGraphic>(includeInactive: true);
                            Require(graphics.Length == 1, "Decoration admission produces one native style graphic.");
                            var graphic = graphics.Single();
                            Require(graphic.enabled && graphic.Sprite != null, "The retained surface paints its admitted style on the real layout path.");
                            var bytes = AllocationProbe.Measure("settled decorated surface",
                                () => Require(surface.SetContent(styled).Succeeded, "The styled tree remains admitted."),
                                frames: 4096, warmups: 64);
                            Require(bytes == 0, "A settled decorated surface does not allocate on unchanged reapplication.");
                            surface.SetFixtureDecorationTheme(next, highContrast: true);
                            Require(surface.SetContent(styled).Succeeded && !graphic.enabled && graphic.Sprite == null,
                                "A retained accessibility refresh clears an existing frame.");

                            surface.SetFixtureDecorationTheme(next, highContrast: false);
                            var box = new UiBox(100, 42, style: new UiStyleRef("box.pattern"));
                            Require(surface.SetContent(box).Succeeded, "A Box whose only art is its named background is admitted.");
                            var boxGraphic = parent.Go.GetComponentsInChildren<TopiaForgeDecorationGraphic>(includeInactive: true).SingleOrDefault();
                            Require(boxGraphic is { enabled: true, Sprite: not null },
                                "A standalone Box demands and paints its own background through the registered surface path.");
                            surface.SetFixtureDecorationTheme(next, highContrast: true);
                            Require(surface.SetContent(box).Succeeded && boxGraphic is { enabled: false, Sprite: null },
                                "A retained Box clears its background in high contrast.");
                        }

                        current.SelectDecorations(styled, null);
                        Require(assets.Registration(next) == null &&
                            current.ResolveDecoration(next, next.Styles["panel"].Decoration!) == null,
                            "Changing the inherited theme to the built-in fallback retires the previous decoration demand.");
                        Console.WriteLine("Native decoration lifetime passed for exact theme selection, outgoing paint, standalone Box art, and 4,096 unchanged reapplications at 0 B.");

                        static UiThemeDescriptor Descriptor(string id)
                        {
                            var json = $$$"""
                                {"schema":1,"id":"{{{id}}}","images":[{"id":"frame.image","bundlePath":"ui/stock.bundle",
                                    "assetName":"Frame","licensePath":"LICENSE","pixelWidth":24,"pixelHeight":24,
                                    "isMask":true,"slice":{"left":2,"top":5,"right":4,"bottom":3}}],
                                  "styles":[{"id":"panel","target":"card","radius":"medium","decoration":{"mode":"frame","image":"frame.image"}},
                                    {"id":"box.pattern","target":"box","radius":"small",
                                     "decoration":{"mode":"background","image":"frame.image"}}]}
                                """;
                            return UiThemePackParser.Parse(Encoding.UTF8.GetBytes(json)).Value ??
                                throw new InvalidOperationException("Decoration catalogue did not parse.");
                        }
                    }

                    private sealed partial class UnityUiSurface
                    {
                        internal void SetFixtureDecorationTheme(UiThemeDescriptor descriptor, bool highContrast)
                        {
                            declaredTheme = descriptor;
                            widget!.Host.ResolvedTheme = new TopiaForgeResolvedTheme { Descriptor = descriptor, HighContrast = highContrast };
                            layoutRenderer?.Rearrange(UiLayoutConstraints.Loose(840, 460), descriptor);
                        }
                    }

                    private sealed class DecorationProbeLoader : IUiThemeNativeLoader
                    {
                        internal int Loads { get; private set; }

                        public Task<OperationResult<UiThemeRegistration>> LoadAsync(UiThemeDescriptor descriptor, OwnerModLifetime owner)
                        {
                            Loads++;
                            return Task.FromResult(OperationResult<UiThemeRegistration>.Success(new UiThemeRegistration(
                                new Dictionary<string, object> { ["frame.image"] = new Sprite() },
                                new Dictionary<UiTextStyle, object>(), new Dictionary<int, long>())));
                        }
                    }
                }
            }
            """";
    }
}
