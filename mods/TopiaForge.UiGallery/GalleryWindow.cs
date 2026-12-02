using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.UiGallery
{
    /// <summary>
    /// The gallery shell: one window per scheme (Paper and HUD render side by side via
    /// a scheme switch), page tabs, and host-scoped accessibility toggles that exercise
    /// the live theme-refresh path without changing another mod's UI.
    /// </summary>
    internal sealed partial class GalleryWindow : IDisposable
    {
        private static readonly string[] PreviewPalettes = { "Kit", "Survival" };
        private readonly UiHost ui;
        private readonly IModContext context;
        private readonly ILocalPlayerService player;
        private readonly IUiService previewUi;
        private readonly IModLogger logger;
        private readonly TopiaForgeWindow paperWindow;
        private readonly TopiaForgeWindow hudWindow;
        private readonly List<TopiaForgeToggle> highContrastControls = new List<TopiaForgeToggle>();
        private readonly List<TopiaForgeToggle> reducedMotionControls = new List<TopiaForgeToggle>();
        private readonly List<TopiaForgeSlider> uiScaleControls = new List<TopiaForgeSlider>();
        private readonly List<TopiaForgeDropdown> paletteControls = new List<TopiaForgeDropdown>();
        private int previewPalette = 1;
        private TopiaForgeWindow active;
        private IUiSurface? preview;
        private (UiAccessibilityPreferences Accessibility, UiThemeRef? ClearedTheme)? priorPreviewSettings;
        private GalleryPresentation? presentation;
        private bool disposed;

        public GalleryWindow(UiHost host, IModContext context)
        {
            ui = host;
            this.context = context;
            player = context.LocalPlayer;
            previewUi = context.Ui;
            logger = context.Logger;
            paperWindow = Build(TopiaForgeScheme.Paper);
            hudWindow = Build(TopiaForgeScheme.Hud);
            active = paperWindow;
            ui.AccessibilityProfileChanged += SyncAccessibilityControls;
            TopiaForgeTheme.Changed += RefreshIdentityReports;
        }

        /// <summary>Drives the animated demos (synthetic voice, auto-walking stepper, orbiting tag).</summary>
        public void Tick(float deltaTime)
        {
            if (!disposed)
            {
                if ((preview != null && !motionHudPreview && !preview.IsVisible) ||
                    (identityReport != null && !identityReport.IsOpen) ||
                    (identityFallback != null && !identityFallback.IsVisible) ||
                    (worldMarkers != null && !worldMarkers.IsShowing) || LobbyPreviewClosed)
                {
                    ReturnToGallery();
                }

                if (presentation != null && !presentation.Tick())
                {
                    ReturnToGallery();
                }

                Pages.MultiplayerPage.Tick(deltaTime);
                Pages.SessionsPage.Tick(deltaTime);
                Pages.FrontDoorPage.Tick(deltaTime);
            }
        }

        public void Toggle()
        {
            if (disposed) return;

            if (identityFallback?.SwitchOnce() == true || worldMarkers?.SwitchOnce() == true) return;

            if (motionHudPreview && preview?.IsVisible == true)
            {
                preview.Hide();
                return;
            }

            if (HasPreview)
            {
                ReturnToGallery();
                return;
            }

            if (active.IsOpen)
            {
                active.Close();
            }
            else
            {
                active.Show();
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            ui.AccessibilityProfileChanged -= SyncAccessibilityControls;
            TopiaForgeTheme.Changed -= RefreshIdentityReports;
            ClosePreview();
            identityReports.Clear();
            Pages.HudPage.Reset();
            Pages.OverlaysPage.Reset();
            Pages.ShopPage.Reset();
            Pages.MultiplayerPage.Reset();
            Pages.SessionsPage.Reset();
            Pages.FrontDoorPage.Reset();
        }

        private void BuildOverlays(TopiaForgeContainer page)
        {
            var demos = page.Row(TopiaForgeGap.Sm);
            demos.Button("Stingers", () => ShowPresentation(PresentationPage.Stingers), TopiaForgeButtonStyle.Outline);
            demos.Button("Overlay examples", () => ShowPresentation(PresentationPage.Overlays), TopiaForgeButtonStyle.Outline);
            demos.Button("Kit toasts", () => ShowPresentation(PresentationPage.Toasts), TopiaForgeButtonStyle.Outline);
            page.Button("Captions", () => ShowPresentation(PresentationPage.Captions), TopiaForgeButtonStyle.Outline);
            Pages.OverlaysPage.Build(page);
        }

        private TopiaForgeWindow Build(TopiaForgeScheme scheme)
        {
            var window = ui.Window(
                "gallery-" + scheme.ToString().ToLowerInvariant(),
                "TOPIAFORGE GALLERY — " + scheme.ToString().ToUpperInvariant(),
                width: 860f,
                height: 640f,
                scheme: scheme,
                persistent: true);

            var column = window.Content;

            // Host controls: scheme swap + accessibility toggles (live theme refresh).
            var controls = column.Row(TopiaForgeGap.Sm);
            controls.Button("SWAP SCHEME", () =>
            {
                var next = active == paperWindow ? hudWindow : paperWindow;
                active.Close();
                active = next;
                active.Show();
            }, TopiaForgeButtonStyle.Outline);
            highContrastControls.Add(controls.Toggle(
                "High contrast", ui.AccessibilityProfile.HighContrast, SetHighContrast));
            reducedMotionControls.Add(controls.Toggle(
                "Reduced motion", ui.AccessibilityProfile.ReducedMotion, SetReducedMotion));
            uiScaleControls.Add(controls.Slider(
                "UI scale", 0.75f, 2f, ui.AccessibilityProfile.UiScale, SetUiScale));

            var foundation = column.Row(TopiaForgeGap.Sm);
            var previewKind = scheme == TopiaForgeScheme.Paper ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
            foundation.Button("Theme packs", () => ShowFoundation(FoundationPage.ThemePacks, previewKind));
            foundation.Button("Typography", () => ShowFoundation(FoundationPage.Typography, previewKind));
            if (previewKind == UiSurfaceKind.Window)
            {
                foundation.Button("Interaction states", () => ShowFoundation(FoundationPage.InteractionStates, previewKind));
            }
            var palettes = column.Row(TopiaForgeGap.Sm);
            palettes.Label("Preview theme", TopiaForgeTextStyle.Caption);
            paletteControls.Add(palettes.Dropdown(PreviewPalettes, previewPalette, SelectPreviewPalette));
            var layoutPages = column.Row(TopiaForgeGap.Sm);
            layoutPages.Button("Flex and padding", () => ShowFoundation(FoundationPage.FlexAndPadding, previewKind));
            layoutPages.Button("Wrap and grid", () => ShowFoundation(FoundationPage.WrapAndGrid, previewKind));
            layoutPages.Button("Stack and bounds", () => ShowFoundation(FoundationPage.StackAndBounds, previewKind));
            layoutPages.Button("Cards and dividers", () => ShowFoundation(FoundationPage.CardsAndDividers, previewKind));
            if (previewKind == UiSurfaceKind.Window)
                layoutPages.Button("Graph connections", () => ShowFoundation(FoundationPage.GraphConnections, previewKind));
            if (previewKind == UiSurfaceKind.Hud)
                layoutPages.Button("Layout fit", () => ShowSafePreview(FoundationLayoutPages.LayoutNotice()));

            var artPages = column.Row(TopiaForgeGap.Sm);
            artPages.Button("Icons", () => ShowFoundation(FoundationPage.Icons, previewKind));
            artPages.Button("Images", () => ShowFoundation(FoundationPage.Images, previewKind));
            artPages.Button("Badges and pips", () => ShowFoundation(FoundationPage.BadgesAndPips, previewKind));
            artPages.Button("Identities", () => ShowIdentityReport(previewKind, scheme));
            artPages.Button("Integration", () => ShowFoundation(FoundationPage.FoundationIntegration, previewKind));
            artPages.Button("Trust and fallback", () => ShowFoundation(FoundationPage.TrustAndFallback, previewKind));

            if (previewKind == UiSurfaceKind.Window)
            {
                var kitControls = column.Row(TopiaForgeGap.Sm);
                kitControls.Button("Buttons", () => ShowControls(ControlGalleryPage.Buttons));
                kitControls.Button("Inputs", () => ShowControls(ControlGalleryPage.Fields));
                kitControls.Button("Selections", () => ShowControls(ControlGalleryPage.Selections));
                kitControls.Button("Bindings", () => ShowControls(ControlGalleryPage.Bindings));
                kitControls.Button("Help and tiles", () => ShowControls(ControlGalleryPage.HelpAndTiles));
            }

            var statusPages = column.Row(TopiaForgeGap.Sm);
            statusPages.Button("Status", () => ShowStatus(StatusGalleryPage.Status, previewKind));
            statusPages.Button("Countdowns", () => ShowStatus(StatusGalleryPage.Countdowns, previewKind));
            statusPages.Button("Key glyphs", () => ShowActions(ActionGalleryPage.KeyGlyphs, previewKind));
            statusPages.Button("Action slots", () => ShowActions(ActionGalleryPage.Slots, previewKind));

            var tabs = column.Tabs("WIDGETS", "STATES", "LISTS", "GRAPH", "SHOP", "OVERLAYS", "HUD", "MOTION", "ONLINE", "SESSIONS", "DOOR");
            var pageHost = column.Scroll(TopiaForgeGap.Md, TopiaForgeGap.Sm);
            pageHost.Flex(1f, 1f);

            var pages = new System.Action<TopiaForgeContainer>[]
            {
                Pages.WidgetsPage.Build,
                BuildStates,
                page => BuildLists(page, previewKind),
                Pages.GraphPage.Build,
                Pages.ShopPage.Build,
                BuildOverlays,
                BuildHud,
                BuildMotion,
                page =>
                {
                    page.Button("Participants", () => ShowSafePreview(
                        IdentityGalleryPages.Participants(previewKind, IsSurvivalPreview, CurrentParticipantIds())));
                    BuildLobbyPreviews(page, scheme);
                    Pages.MultiplayerPage.Build(page, player,
                        () => ShowSafePreview(NametagGalleryPages.Local(previewKind, PreviewTheme)));
                },
                page => Pages.SessionsPage.Build(page, ui),
                page => Pages.FrontDoorPage.Build(page, ui),
            };

            void ShowPage(int index)
            {
                Pages.MultiplayerPage.Detach(pageHost.Content);
                Pages.SessionsPage.Detach(pageHost.Content);
                Pages.FrontDoorPage.Detach(pageHost.Content);
                ui.Clear(pageHost.Content);
                pages[index](pageHost.Content);
                pageHost.ScrollToTop();
            }

            tabs.OnSelected(ShowPage);
            ShowPage(0);
            return window;
        }

        private void SyncAccessibilityControls()
        {
            for (var index = 0; index < highContrastControls.Count; index++)
            {
                highContrastControls[index].SetValue(ui.AccessibilityProfile.HighContrast);
            }

            for (var index = 0; index < reducedMotionControls.Count; index++)
            {
                reducedMotionControls[index].SetValue(ui.AccessibilityProfile.ReducedMotion);
            }

            for (var index = 0; index < uiScaleControls.Count; index++)
            {
                uiScaleControls[index].SetValue(ui.AccessibilityProfile.UiScale);
            }

            RefreshIdentityReports();
        }

        private void SetHighContrast(bool value)
        {
            var current = ui.AccessibilityProfile;
            ui.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(
                value,
                current.UiScale,
                current.ReducedMotion,
                current.MotionIntensity));
        }

        private void SetReducedMotion(bool value)
        {
            var current = ui.AccessibilityProfile;
            ui.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(
                current.HighContrast,
                current.UiScale,
                value,
                current.MotionIntensity));
        }

        private void SetUiScale(float value)
        {
            var current = ui.AccessibilityProfile;
            ui.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(
                current.HighContrast,
                value,
                current.ReducedMotion,
                current.MotionIntensity));
        }
    }
}
