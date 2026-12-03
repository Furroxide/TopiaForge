using System;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private UiCaptureMotion? currentMotion;
        private readonly UiCaptureMotion? shellMotion;
        private UiCaptureRect shellAperture;

        private UiCaptureMotion? ApplyShellMotion(string path, ref UiCaptureRect bounds, ref UiCaptureRect clip)
        {
            if (shellMotion is not { } shell) return currentMotion;
            var sample = shell.Sample;
            if (path != "/scrim")
            {
                var aperture = surface.Request.Kind == UiSurfaceKind.Hud ? shellAperture
                    : new UiCaptureRect(0f, 0f, viewport.Width, viewport.Height);
                bounds = Transform(bounds, sample);
                clip = Transform(clip, sample).Intersect(aperture);
            }

            if (currentMotion is not { } child) return shell;
            var node = child.Sample;
            return new UiCaptureMotion(new UiTransitionSample(node.Progress, node.Opacity * sample.Opacity,
                node.Scale * sample.Scale, node.OffsetX * sample.Scale + sample.OffsetX,
                node.OffsetY * sample.Scale + sample.OffsetY, node.VisibleCharacters, node.Waiting),
                inert: shell.Inert || child.Inert);
        }

        private UiCaptureRect Transform(UiCaptureRect rect, in UiTransitionSample sample)
        {
            var x = shellAperture.X + shellAperture.Width * .5f;
            var y = shellAperture.Y + shellAperture.Height * .5f;
            return new UiCaptureRect(x + (rect.X - x) * sample.Scale + sample.OffsetX * layoutScale,
                y + (rect.Y - y) * sample.Scale + sample.OffsetY * layoutScale,
                rect.Width * sample.Scale, rect.Height * sample.Scale);
        }

        private UiCaptureMotion? ObserveMotion(UiLayoutPlacement placement)
        {
            var owner = surface.NodeMotion;
            if (owner == null || !surface.IsVisible) return null;
            var time = service.MotionTime;
            var intensity = preferences.MotionIntensity;
            UiTransitionSample? closest = null;
            var opacity = 1f;
            var scale = 1f;
            var offsetX = 0f;
            var offsetY = 0f;
            var waiting = false;

            for (var child = placement; child.Parent is { } parent; child = parent)
            {
                UiTransitionSample? next = parent.Node is UiAnimatedSwitcher wrapper
                    ? owner.Entering(wrapper.Id!)?.Sample(time, intensity)
                    : parent.Parent?.Node is UiStaggered stagger
                        ? owner.SampleStagger(stagger.Id!, child.ChildIndex, time, intensity)
                        : null;
                if (next is not { } sample) continue;
                closest ??= sample;
                offsetX += sample.OffsetX;
                offsetY += sample.OffsetY;
                opacity *= sample.Opacity;
                scale *= sample.Scale;
                waiting |= sample.Waiting;
            }

            return closest is { } motion
                ? new UiCaptureMotion(new UiTransitionSample(motion.Progress, opacity, scale, offsetX, offsetY,
                    motion.VisibleCharacters, waiting), inert: false)
                : null;
        }

        private void PaintOutgoing(UiAnimatedSwitcher switcher, string path, UiCaptureRect aperture,
            UiCaptureRect parentClip, float sourceWidth, UiDecorationRotation inheritedRotation)
        {
            if (!surface.IsVisible || aperture.Width <= 0f || aperture.Height <= 0f ||
                surface.NodeMotion?.Exiting(switcher.Id!) is not { Outgoing: { } outgoing, PreviousImages: { } oldImages } track)
                return;
            var crop = RotatedCaptureBounds(aperture, inheritedRotation).Intersect(parentClip);
            if (crop.Width <= 0f || crop.Height <= 0f) return;
            if (track.Sample(service.MotionTime, preferences.MotionIntensity) is not { } sample) return;
            var previous = new FakeUiTreeCapture(service, surface, viewport, UiCaptureControlState.Rest, useHudScheme, oldImages);
            previous.shellAperture = shellAperture;
            var width = Math.Max(aperture.Width, sourceWidth) / (double)layoutScale;
            UiLayoutResult layout;
            try
            {
                layout = UiLayoutEngine.Arrange(outgoing, UiLayoutConstraints.Loose(width, double.PositiveInfinity),
                    previous.MeasurePlacement, layoutScale, preferences.HighContrast, decorations: previous.DecorationContext);
            }
            catch (UiLayoutException)
            {
                // The current composition still has its settled, validated layout.
                // An old subtree that cannot be measured for this viewport has no captured outgoing paint.
                return;
            }

            previous.PaintPlacedComposition(layout, aperture, crop, aperture.Y, backdrop, path + "/outgoing",
                new UiCaptureMotion(sample, inert: true), inheritedRotation);
            nodes.AddRange(previous.nodes);
        }
    }
}
