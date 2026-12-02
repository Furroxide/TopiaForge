using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        internal const int PolishContractVersion = 5;
        private const byte AnimatedSwitcherTag = 80;
        private const byte StaggeredTag = 81;
        private const int MaximumMotionKeyBytes = 64 * 3;

        private static void WriteSwitcher(IUiWireWriter writer, UiAnimatedSwitcher node, string clockEpoch, bool retained,
            ref bool hasCountdown)
        {
            LayoutHeader(writer, AnimatedSwitcherTag, node);
            writer.WriteString(node.Key);
            writer.WriteByte((byte)node.Enter);
            writer.WriteByte((byte)node.Exit);
            Flag(writer, node.Cue != null);
            if (node.Cue is { } cue) WriteSoundReference(writer, cue);
            Flag(writer, node.Child != null);
            if (node.Child != null) WriteNode(writer, node.Child, clockEpoch, retained, ref hasCountdown);
        }

        private static void WriteStaggered(IUiWireWriter writer, UiStaggered node, string clockEpoch, bool retained,
            ref bool hasCountdown)
        {
            LayoutHeader(writer, StaggeredTag, node);
            writer.WriteString(node.Key);
            writer.WriteByte((byte)node.Transition);
            writer.WriteByte((byte)node.IntervalMs);
            WriteNode(writer, node.Child, clockEpoch, retained, ref hasCountdown);
        }

        private sealed partial class Decoder
        {
            private UiAnimatedSwitcher ReadSwitcher(int depth)
            {
                var id = LayoutId() ?? throw Bad();
                var key = Text(r, MaximumMotionKeyBytes);
                var enter = (UiTransition)Byte(r, (byte)UiTransition.Typewriter);
                var exit = (UiTransition)Byte(r, (byte)UiTransition.Typewriter);
                var cue = Present() ? ReadSoundReference(r) : null;
                var child = Present() ? (Node(depth + 1) ?? throw Bad()) : null;
                return new UiAnimatedSwitcher(id, child, key, enter, exit, cue);
            }

            private UiStaggered ReadStaggered(int depth)
            {
                var id = LayoutId() ?? throw Bad();
                var key = Text(r, MaximumMotionKeyBytes);
                var transition = (UiTransition)Byte(r, (byte)UiTransition.Pop);
                var intervalMs = Byte(r, 120);
                if (intervalMs < 20) throw Bad();
                var childTag = Byte(r);
                if (childTag is not (2 or 3 or 16 or 17 or 20 or 21)) throw Bad();
                if (Node(depth + 1, childTag) is not UiLayoutNode child) throw Bad();
                return new UiStaggered(id, child, key, transition, intervalMs);
            }

        }
    }
}
