using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.UI;

namespace TopiaForge.ModManager.Tests;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        (string Name, Action Run)[] tests =
        [
            (nameof(BandIsBelowWholeKit), BandIsBelowWholeKit),
            (nameof(PaintsViewportAndOrder), PaintsViewportAndOrder),
            (nameof(PaintsCallerSelectedFlash), PaintsCallerSelectedFlash),
            (nameof(ViewerStageChoosesStrongestLiveFlash), ViewerStageChoosesStrongestLiveFlash),
            (nameof(VignetteIsSymmetricAndRetained), VignetteIsSymmetricAndRetained),
            (nameof(OwnsHdrpSaturationOnly), OwnsHdrpSaturationOnly),
            (nameof(OptionalHdrpDoesNotSuppressOverlays), OptionalHdrpDoesNotSuppressOverlays),
            (nameof(VolumeCreationFailureCleansUp), VolumeCreationFailureCleansUp),
            (nameof(IdleHasNoNativeChangesOrAllocations), IdleHasNoNativeChangesOrAllocations),
            (nameof(ViewerStageUpdatesCameraAndPrivateSettings), ViewerStageUpdatesCameraAndPrivateSettings),
            (nameof(PlayerSettingsPersistLocallyAndPreserveFutureVersion), PlayerSettingsPersistLocallyAndPreserveFutureVersion),
        ];
        var ran = 0;
        var failed = 0;
        foreach (var (name, run) in tests)
        {
            if (arguments.Length != 0 && !arguments.Contains(name, StringComparer.Ordinal)) continue;
            ran++;
            try
            {
                run();
                Console.WriteLine("PASS " + name);
            }
            catch (Exception error)
            {
                failed++;
                Console.Error.WriteLine("FAIL " + name + ": " + error.Message);
            }
        }
        Console.WriteLine($"{ran - failed}/{ran} passed");
        return ran == 0 || failed != 0 ? 1 : 0;
    }

    private static void BandIsBelowWholeKit()
    {
        var bands = TopiaForgeLayerBands.ForRuntime();
        var effectBand = TopiaForgeLayerPriority.ScreenEffects;
        Check(bands.TryAllocateBand(effectBand, out var effect));
        Check(bands.HoldsAllocatedBand(effectBand, effect));
        Check(bands.ReserveRemaining(effectBand) == 0);
        Check(bands.TryRelease(effect));
        Check(bands.TryAllocateBand(effectBand, out var reused) && reused == effect);
        Check(!bands.Holds(effectBand, effect));
        var refused = false;
        try
        {
            bands.TryAllocate(effectBand, out _);
        }
        catch (ArgumentOutOfRangeException)
        {
            refused = true;
        }
        Check(refused);

        TopiaForgeLayerBand[] above =
        [
            TopiaForgeLayerPriority.WorldMarkers, TopiaForgeLayerBand.Hud, TopiaForgeLayerBand.Window,
            TopiaForgeLayerPriority.Overlay, TopiaForgeLayerPriority.Stinger, TopiaForgeLayerPriority.Captions,
            TopiaForgeLayerPriority.Manager, TopiaForgeLayerBand.Modal, TopiaForgeLayerBand.Toast,
            TopiaForgeLayerBand.Debug, TopiaForgeLayerPriority.TrustOverlay, TopiaForgeLayerBands.TrustBand,
        ];
        foreach (var band in above)
        {
            Check(bands.TryAllocateBand(band, out var order));
            Check(effect < order);
            Check(TopiaForgeLayerPriority.Rank(effectBand) < TopiaForgeLayerPriority.Rank(band));
            if (band == TopiaForgeLayerPriority.WorldMarkers) Check(effect + 1 == order);
        }
    }

    private static void PaintsViewportAndOrder()
    {
        var camera = new GameObject("Camera").AddComponent<Camera>();
        camera.rect = new Rect(0.25f, 0.125f, 0.5f, 0.75f);
        camera.targetDisplay = 1;
        var start = NativeEffectProbe.Objects.Count;
        var vignetteColor = UiScreenEffectPalette.For(UiTone.Danger, flash: false);
        var tintColor = UiScreenEffectPalette.For(UiTone.Accent, flash: false);
        var flashColor = UiScreenEffectPalette.For(UiTone.Neutral, flash: true);
        var frame = new UiScreenEffectsFrame(new UiScreenEffectLayer(UiTone.Danger, vignetteColor, 0.375f, true),
            new UiScreenEffectLayer(UiTone.Accent, tintColor, 0.25f, false), 0f, 1f, 1, 0);
        var flash = new UiScreenFlashSample(9, UiTone.Neutral, flashColor, 0.125f);
        using var view = new UnityUiScreenEffectView(UnexpectedDiagnostic);
        var held = TopiaForgeLayers.Held;
        view.Apply(camera, frame, flash);
        var root = SingleObject(start, "TopiaForge screen effects");
        var canvas = root.GetComponent<Canvas>()!;
        var viewport = (RectTransform)root.transform.Children.Single();
        Check(root.activeSelf && root.Persistent);
        Check(canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.targetDisplay == 1);
        Check(TopiaForgeLayers.LastBand == TopiaForgeLayerPriority.ScreenEffects);
        Check(!TopiaForgeLayers.LastInteractive);
        Check(viewport.anchorMin == new Vector2(0.25f, 0.125f) && viewport.anchorMax == new Vector2(0.75f, 0.875f));
        Check(viewport.offsetMin == Vector2.zero && viewport.offsetMax == Vector2.zero);
        Check(viewport.Children.Select(child => child.gameObject.name).SequenceEqual(["Vignette", "Tint", "Flash", "Fade"]));
        foreach (RectTransform rect in viewport.Children)
        {
            var image = rect.GetComponent<Image>()!;
            Check(image.enabled && !image.raycastTarget && !image.maskable && !image.preserveAspect);
            Check(rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one);
            Check(rect.offsetMin == Vector2.zero && rect.offsetMax == Vector2.zero);
        }
        Check(Paint(root, "Vignette").color == ColorOf(vignetteColor, 0.375f));
        Check(Paint(root, "Tint").color == ColorOf(tintColor, 0.25f));
        Check(Paint(root, "Flash").color == new Color(1f, 1f, 1f, 0.125f));
        Check(Paint(root, "Fade").color == new Color(16f / 255f, 20f / 255f, 27f / 255f, 1f));

        view.Apply(null, frame, flash);
        Check(ReferenceEquals(root, SingleObject(start, "TopiaForge screen effects")));
        Check(canvas.targetDisplay == 0 && viewport.anchorMin == Vector2.zero && viewport.anchorMax == Vector2.one);
        Check(TopiaForgeLayers.Held == held + 1);
        view.Dispose();
        Check(root.Destroyed && !root.activeSelf && TopiaForgeLayers.Held == held);
    }

    private static void PaintsCallerSelectedFlash()
    {
        var policy = new UiScreenEffects();
        Check(policy.TryAdd(3, UiScreenEffect.Flash(UiTone.Danger, 0.5f), 0));
        policy.Advance(0);
        policy.Advance(30_000);
        Span<UiScreenFlashSample> samples = stackalloc UiScreenFlashSample[UiScreenEffects.MaximumFlashes];
        Check(policy.ReadFlashes(samples) == 1 && samples[0].LeaseId == 3 && samples[0].Strength == 0.125f);
        using var view = new UnityUiScreenEffectView(UnexpectedDiagnostic);
        var start = NativeEffectProbe.Objects.Count;
        view.Apply(null, policy.Current, samples[0]);
        var root = SingleObject(start, "TopiaForge screen effects");
        Check(root.activeSelf && Paint(root, "Flash").enabled);
        Check(Paint(root, "Flash").color == ColorOf(samples[0].Color, 0.125f));
        Check(!Paint(root, "Vignette").enabled && !Paint(root, "Tint").enabled && !Paint(root, "Fade").enabled);

        policy.Advance(300_000);
        Check(policy.ReadFlashes(samples) == 0);
        view.Apply(null, policy.Current, default);
        Check(!root.activeSelf);
    }

    private static void VignetteIsSymmetricAndRetained()
    {
        var start = NativeEffectProbe.Objects.Count;
        using var view = new UnityUiScreenEffectView(UnexpectedDiagnostic);
        var frame = new UiScreenEffectsFrame(new UiScreenEffectLayer(UiTone.Danger,
            UiScreenEffectPalette.For(UiTone.Danger, flash: false), 0.5f, false), default, 0f, 0f, 0, 0);
        var priorTextures = NativeEffectProbe.Textures.Count;
        view.Apply(null, frame, default);
        var root = SingleObject(start, "TopiaForge screen effects");
        var sprite = Paint(root, "Vignette").sprite!;
        var texture = sprite.Texture;
        Check(texture.Width == 128 && texture.Height == 128 && texture.Linear && !texture.MipChain && !texture.Readable);
        Check(texture.filterMode == FilterMode.Bilinear && texture.wrapMode == TextureWrapMode.Clamp);
        Check(texture.Pixels.Length == 128 * 128);
        Check(texture.Pixels[64 * 128 + 64].a == 0 && texture.Pixels[64 * 128 + 127].a == 255);
        Check(texture.Pixels[64 * 128 + 108].a is > 0 and < 255 && texture.Pixels[64 * 128 + 115].a > texture.Pixels[64 * 128 + 108].a);
        for (var y = 0; y < texture.Height; y++)
        {
            for (var x = 0; x < texture.Width; x++)
            {
                var pixel = texture.Pixels[y * texture.Width + x];
                Check(pixel.r == 255 && pixel.g == 255 && pixel.b == 255);
                Check(pixel.a == texture.Pixels[y * texture.Width + (texture.Width - 1 - x)].a);
                Check(pixel.a == texture.Pixels[(texture.Height - 1 - y) * texture.Width + x].a);
            }
        }
        view.Clear();
        Check(!root.activeSelf);
        view.Apply(null, frame, default);
        Check(ReferenceEquals(sprite, Paint(root, "Vignette").sprite) && NativeEffectProbe.Textures.Count == priorTextures + 1);
        view.Dispose();
        Check(sprite.Destroyed && texture.Destroyed);
    }

    private static void OwnsHdrpSaturationOnly()
    {
        GraphicsSettings.currentRenderPipeline = new HDRenderPipelineAsset();
        var camera = MakeHdrpCamera((1 << 2) | (1 << 5), out var data);
        using var view = new UnityUiScreenEffectView(UnexpectedDiagnostic);
        var start = NativeEffectProbe.Objects.Count;
        var frame = new UiScreenEffectsFrame(default, default, 0.375f, 0f, 0, 0);
        view.Apply(camera, frame, default);
        var host = SingleObject(start, "TopiaForge screen-effect desaturation");
        var volume = host.GetComponent<Volume>()!;
        var profile = volume.sharedProfile!;
        var adjustments = (ColorAdjustments)profile.components.Single();
        Check(host.activeSelf && host.Persistent && host.layer == 2);
        Check(volume.isGlobal && volume.priority > 1000f && volume.weight == 1f);
        Check(adjustments.saturation.overrideState && adjustments.saturation.value == -37.5f);
        Check(!adjustments.postExposure.overrideState && !adjustments.contrast.overrideState);
        Check(!adjustments.colorFilter.overrideState && !adjustments.hueShift.overrideState);
        Check(NativeEffectProbe.Objects.Count == start + 1);

        data.volumeLayerMask = new LayerMask { value = 1 << 31 };
        frame = new UiScreenEffectsFrame(default, default, 1f, 0f, 0, 0);
        view.Apply(camera, frame, default);
        Check(host.activeSelf && host.layer == 31 && adjustments.saturation.value == -100f);
        Check(ReferenceEquals(host, SingleObject(start, "TopiaForge screen-effect desaturation")));
        view.Clear();
        Check(!host.activeSelf);
        view.Dispose();
        Check(host.Destroyed && profile.Destroyed && adjustments.Destroyed);
        GraphicsSettings.currentRenderPipeline = null;
    }

    private static void OptionalHdrpDoesNotSuppressOverlays()
    {
        GraphicsSettings.currentRenderPipeline = null;
        var camera = MakeHdrpCamera(0, out var data);
        var diagnostics = new List<string>();
        using var view = new UnityUiScreenEffectView(diagnostics.Add);
        var start = NativeEffectProbe.Objects.Count;
        var frame = new UiScreenEffectsFrame(default, default, 0.25f, 0.75f, 0, 0);
        view.Apply(camera, frame, default);
        GraphicsSettings.currentRenderPipeline = new HDRenderPipelineAsset();
        view.Apply(camera, frame, default);
        Check(diagnostics.Single().Contains("HDRP desaturation is unavailable", StringComparison.Ordinal));
        Check(!NativeEffectProbe.Objects.Skip(start).Any(item => item.GetComponent<Volume>() != null));
        var root = SingleObject(start, "TopiaForge screen effects");
        Check(root.activeSelf && Paint(root, "Fade").color == ColorOf(UiScreenEffectPalette.FadeColor, 0.75f));

        data.volumeLayerMask = new LayerMask { value = 1 << 4 };
        view.Apply(camera, frame, default);
        var host = SingleObject(start, "TopiaForge screen-effect desaturation");
        Check(host.activeSelf && host.layer == 4 && diagnostics.Count == 1);
        GraphicsSettings.currentRenderPipeline = null;
    }

    private static void VolumeCreationFailureCleansUp()
    {
        GraphicsSettings.currentRenderPipeline = new HDRenderPipelineAsset();
        var camera = MakeHdrpCamera(1, out _);
        var diagnostics = new List<string>();
        using var view = new UnityUiScreenEffectView(diagnostics.Add);
        var start = NativeEffectProbe.Objects.Count;
        NativeEffectProbe.FailNextProfile = true;
        var frame = new UiScreenEffectsFrame(default, default, 0.25f, 0.25f, 0, 0);
        view.Apply(camera, frame, default);
        view.Apply(camera, frame, default);
        var host = SingleObject(start, "TopiaForge screen-effect desaturation");
        Check(host.Destroyed && !host.activeSelf && diagnostics.Count == 1);
        Check(SingleObject(start, "TopiaForge screen effects").activeSelf);
        GraphicsSettings.currentRenderPipeline = null;
    }

    private static void IdleHasNoNativeChangesOrAllocations()
    {
        GraphicsSettings.currentRenderPipeline = new HDRenderPipelineAsset();
        var camera = MakeHdrpCamera(1, out _);
        var start = NativeEffectProbe.Objects.Count;
        using var view = new UnityUiScreenEffectView(UnexpectedDiagnostic);
        view.Apply(camera, default, default);
        Check(NativeEffectProbe.Objects.Count == start);
        var frame = new UiScreenEffectsFrame(default, default, 0.25f, 0.25f, 0, 0);
        view.Apply(camera, frame, default);
        view.Apply(camera, default, default);
        Check(!SingleObject(start, "TopiaForge screen effects").activeSelf);
        Check(!SingleObject(start, "TopiaForge screen-effect desaturation").activeSelf);

        for (var iteration = 0; iteration < 512; iteration++) view.Apply(camera, default, default);
        var allocationsBefore = GC.GetAllocatedBytesForCurrentThread();
        var readsBefore = NativeEffectProbe.Reads;
        var writesBefore = NativeEffectProbe.Writes;
        for (var iteration = 0; iteration < 4_096; iteration++) view.Apply(camera, default, default);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocationsBefore;
        Check(NativeEffectProbe.Reads == readsBefore && NativeEffectProbe.Writes == writesBefore);
        Check(bytes == 0);
        Console.WriteLine($"Idle 4096 calls, {bytes} B, 0 native reads or writes");
        GraphicsSettings.currentRenderPipeline = null;
    }

    private static void ViewerStageUpdatesCameraAndPrivateSettings()
    {
        var firstCamera = new GameObject("First viewer camera").AddComponent<Camera>();
        firstCamera.rect = new Rect(0f, 0f, 1f, 1f);
        var secondCamera = new GameObject("Second viewer camera").AddComponent<Camera>();
        secondCamera.rect = new Rect(.2f, .3f, .7f, .6f);
        var currentCamera = firstCamera;
        var cameraReads = 0;
        long now = 0;
        Camera Find()
        {
            cameraReads++;
            return currentCamera;
        }

        var policy = new UiScreenEffects();
        var preferences = new UiScreenEffectPlayerSettings();
        var start = NativeEffectProbe.Objects.Count;
        using var stage = new UnityUiScreenEffectStage(policy, preferences, () => now, Find, UnexpectedDiagnostic);
        for (var count = 0; count < 512; count++) stage.Draw();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var count = 0; count < 4_096; count++) stage.Draw();
        Check(GC.GetAllocatedBytesForCurrentThread() == before);
        Check(cameraReads == 0 && NativeEffectProbe.Objects.Count == start);

        Check(policy.TryAdd(1, UiScreenEffect.Vignette(UiTone.Warning, .4f, pulse: true), now));
        Check(policy.TryAdd(2, UiScreenEffect.Fade(.7f, 0), now));
        now = 160_000;
        policy.Advance(now);
        stage.Draw();
        var root = SingleObject(start, "TopiaForge screen effects");
        Check(Paint(root, "Vignette").enabled && Paint(root, "Fade").color.a == .7f && cameraReads == 1);
        currentCamera = secondCamera;
        stage.Draw();
        var viewport = (RectTransform)root.transform.Children.Single();
        Check(ReferenceEquals(root, SingleObject(start, "TopiaForge screen effects")) &&
            viewport.anchorMin == secondCamera.rect.min && viewport.anchorMax == secondCamera.rect.max && cameraReads == 2);

        preferences.Update(mode: UiScreenEffectsMode.Off, flashing: false, strength: 0f);
        stage.Draw();
        Check(!Paint(root, "Vignette").enabled && Paint(root, "Fade").enabled && Paint(root, "Fade").color.a == .7f);
        TopiaForgeTheme.ReducedMotion = true;
        preferences.Update(mode: UiScreenEffectsMode.Full, strength: .5f);
        stage.Draw();
        Check(Paint(root, "Vignette").color.a == .2f && policy.Current.Vignette.Pulse == false);
        policy.Reset(now);
        stage.Draw();
        Check(!root.activeSelf);
        var afterClear = cameraReads;
        for (var count = 0; count < 4_096; count++) stage.Draw();
        Check(cameraReads == afterClear);
        TopiaForgeTheme.ReducedMotion = false;
    }

    private static void ViewerStageChoosesStrongestLiveFlash()
    {
        var camera = new GameObject("Flash camera").AddComponent<Camera>();
        long now = 0;
        var current = new UiScreenEffects();
        var preferences = new UiScreenEffectPlayerSettings();
        var start = NativeEffectProbe.Objects.Count;
        using var stage = new UnityUiScreenEffectStage(current, preferences, () => now, () => camera, UnexpectedDiagnostic);
        Check(current.TryAdd(30, UiScreenEffect.Flash(UiTone.Warning, .25f), now));
        current.Advance(now);
        now = 30_000;
        Check(current.TryAdd(1, UiScreenEffect.Flash(UiTone.Danger, .5f), now));
        current.Advance(now);
        now = 60_000;
        current.Advance(now);
        stage.Draw();
        var effectsRoot = SingleObject(start, "TopiaForge screen effects");
        var flash = Paint(effectsRoot, "Flash");
        Check(current.StrongestFlash().LeaseId == 30 && MathF.Abs(flash.color.a - .25f) < .0001f,
            "The older, stronger sample is painted alone while Danger is still rising.");
        now = 90_000;
        current.Advance(now);
        stage.Draw();
        Check(current.StrongestFlash().LeaseId == 1 && MathF.Abs(flash.color.a - .25f) < .0001f &&
            flash.color.r == current.StrongestFlash().Color.Red,
            "The later Danger sample takes over at its own bounded peak.");
        preferences.Update(mode: UiScreenEffectsMode.Reduced);
        stage.Draw();
        Check(current.StrongestFlash().LeaseId == 1 && MathF.Abs(flash.color.a - .125f) < .0001f,
            "Equal reduced washes pick the later accepted start even when it has the lower lease id.");
        preferences.Update(flashing: false);
        stage.Draw();
        Check(!effectsRoot.activeSelf && current.StrongestFlash().Strength == 0f && current.IsActive(30) && current.IsActive(1),
            "Disabling flashing removes paint without changing either lease.");
        now = 330_000;
        current.Advance(now);
        Check(!current.IsActive(30) && !current.IsActive(1), "Both leases expire on their original clocks.");
    }

    private static void PlayerSettingsPersistLocallyAndPreserveFutureVersion()
    {
        var directory = Directory.CreateTempSubdirectory("topiaforge-effect-settings-");
        var filename = Path.Combine(directory.FullName, UiScreenEffectPlayerSettings.FileName);
        try
        {
            var settings = new UiScreenEffectPlayerSettings(directory.FullName);
            Check(settings.Current.Mode == UiScreenEffectsMode.Full && settings.Current.Strength == 1f && settings.Current.Flashing);
            var changes = 0;
            settings.Changed += () => changes++;
            settings.Update(mode: UiScreenEffectsMode.Reduced, flashing: false, strength: .3f);
            settings.Update(strength: .3f);
            var loaded = new UiScreenEffectPlayerSettings(directory.FullName);
            Check(changes == 1 && loaded.Current.Mode == UiScreenEffectsMode.Reduced &&
                loaded.Current.Strength == .3f && !loaded.Current.Flashing);
            const string future = """{"schemaVersion":100,"mode":2,"flashing":false,"strength":0.2}""";
            File.WriteAllText(filename, future);
            var warnings = 0;
            var newer = new UiScreenEffectPlayerSettings(directory.FullName, _ => warnings++);
            newer.Update(mode: UiScreenEffectsMode.Off);
            Check(warnings == 1 && newer.Current.Mode == UiScreenEffectsMode.Off && File.ReadAllText(filename) == future);
        }
        finally
        {
            File.Delete(filename);
            File.Delete(filename + ".bak");
            directory.Delete();
        }
    }

    private static Camera MakeHdrpCamera(int layers, out HDAdditionalCameraData data)
    {
        var host = new GameObject("HDRP camera");
        var camera = host.AddComponent<Camera>();
        camera.rect = new Rect(0f, 0f, 1f, 1f);
        data = host.AddComponent<HDAdditionalCameraData>();
        data.volumeLayerMask = new LayerMask { value = layers };
        return camera;
    }

    private static GameObject SingleObject(int since, string name) =>
        NativeEffectProbe.Objects.Skip(since).Single(item => item.name == name);

    private static Image Paint(GameObject root, string name) =>
        root.transform.Children.Single().Children.Single(item => item.gameObject.name == name).GetComponent<Image>()!;

    private static Color ColorOf(UiScreenEffectColor color, float strength) =>
        new(color.Red, color.Green, color.Blue, strength);

    private static void UnexpectedDiagnostic(string text) => throw new InvalidOperationException(text);

    private static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition) throw new InvalidOperationException("Expected " + expression);
    }
}
