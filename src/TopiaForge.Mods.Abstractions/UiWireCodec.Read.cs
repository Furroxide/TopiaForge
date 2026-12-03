using System;
using TopiaForge.Mods;

namespace TopiaForge.Mods
{
    internal static partial class UiWireCodec
    {
        internal static UiNode? Read(IUiWireReader reader, Action<string, string> reply, string clockEpoch = "")
            => ReadRoot(reader, reply, clockEpoch, allowEnvelope: false, out _);

        // The caller authenticates a returned envelope before committing any decoded content.
        internal static UiNode? ReadWithEnvelope(IUiWireReader reader, Action<string, string> reply, string clockEpoch, out UiWireEnvelope? envelope)
            => ReadRoot(reader, reply, clockEpoch, allowEnvelope: true, out envelope);

        private static UiNode? ReadRoot(IUiWireReader reader, Action<string, string> reply, string clockEpoch,
            bool allowEnvelope, out UiWireEnvelope? envelope)
        {
            var type = Byte(reader);
            envelope = null;
            if (allowEnvelope && type == EnvelopeTag)
            {
                envelope = ReadEnvelope(reader);
                type = Byte(reader);
            }

            var decoder = new Decoder(reader, reply, clockEpoch, envelope != null);
            var root = decoder.Node(1, type);
            UiWireValidation.Validate(root);
            UiClockBinding.Bind(root, clockEpoch);
            return root;
        }
        internal static string Text(IUiWireReader r, int limit = 4096)
        {
            if (!r.TryReadString(limit * 4, out var text) || text.Length > limit) throw Bad();
            return text;
        }
        internal static byte Byte(IUiWireReader r, byte max = byte.MaxValue)
        {
            if (!r.TryReadByte(out var value) || value > max) throw Bad();
            return value;
        }
        internal static float Number(IUiWireReader r)
        {
            if (!r.TryReadSingle(out var value) || !Finite(value)) throw Bad();
            return value;
        }
        internal static ulong Id(IUiWireReader r)
        {
            if (!r.TryReadVarUInt(ulong.MaxValue, out var value)) throw Bad();
            return value;
        }
        internal static void End(IUiWireReader r) { if (!r.AtEnd) throw Bad(); }
        private static ArgumentException Bad() => new ArgumentException("The remote UI message is invalid.");

        private sealed partial class Decoder
        {
            private readonly IUiWireReader r;
            private readonly Action<string, string> reply;
            private int count;
            private readonly string clockEpoch;
            private readonly bool enhanced;

            internal Decoder(IUiWireReader reader, Action<string, string> reply, string clockEpoch, bool enhanced)
            {
                r = reader;
                this.reply = reply;
                this.clockEpoch = clockEpoch;
                this.enhanced = enhanced;
            }
            private int Count(int max)
            {
                if (!r.TryReadInt32(max, out var value)) throw Bad();
                return value;
            }
            internal UiNode? Node(int depth, byte? rootType = null)
            {
                CountNode(depth);
                var type = rootType ?? Byte(r);
                if (type > LegacyCountdownTag) return EnhancedNode(type, depth);
                if (type == 0) return null;
                if (type == 1) return new UiText(Text(r), (UiTextStyle)Byte(r, 2), (UiTone)Byte(r, 3));
                if (type == 2 || type == 3)
                {
                    var children = LayoutChildren(depth);
                    return type == 2 ? (UiNode)new UiColumn(children) : new UiRow(children);
                }
                if (type == 4) { var height = Number(r); return new UiScroll(Node(depth + 1) ?? throw Bad(), height); }
                if (type == 5)
                {
                    var orientation = (UiSplitOrientation)Byte(r, 1); var fraction = Number(r);
                    return new UiSplitPane(Node(depth + 1) ?? throw Bad(), Node(depth + 1) ?? throw Bad(), orientation, fraction);
                }
                if (type == LegacyCountdownTag) return ReadCountdown(type);
                if (type == 12)
                {
                    if (Byte(r) != 1) throw Bad();
                    var widgetId = LayoutId();
                    return new UiProgress(Number(r), Text(r, 256), (UiTone)Byte(r, 3), widgetId);
                }
                var id = Text(r, 128);
                if (string.IsNullOrWhiteSpace(id)) throw Bad();
                if (type == 11)
                {
                    var selected = Text(r); var rows = Byte(r, 20); var enabled = Byte(r, 1) != 0;
                    var items = new UiListItem[Count(4096)];
                    for (var i = 0; i < items.Length; i++) items[i] = new UiListItem(Text(r), Text(r), Text(r), Text(r));
                    return new UiVirtualList(id, items, value => reply(id, value), selected.Length == 0 ? null : selected, rows, enabled);
                }
                var label = Text(r);
                if (type == 6) return new UiButton(id, label, () => reply(id, ""), (UiButtonStyle)Byte(r, 3), Byte(r, 1) != 0);
                if (type == 7) return new UiToggle(id, label, Byte(r, 1) != 0, value => reply(id, value ? "1" : "0"), Byte(r, 1) != 0);
                if (type == 8) return Slider(id, label, stepped: false);
                if (type == 9) return TextInput(id, label, decorated: false);
                var selectedValue = Text(r); var active = Byte(r, 1) != 0;
                var choices = new UiChoice[Count(256)];
                for (var i = 0; i < choices.Length; i++) choices[i] = new UiChoice(Text(r), Text(r));
                return new UiDropdown(id, label, choices, selectedValue, value => reply(id, value), active);
            }

            private void CountNode(int depth)
            {
                if (depth > UiLayoutTree.MaximumDepth || ++count > UiLayoutTree.MaximumNodes) throw Bad();
            }

            private UiNode EnhancedNode(byte type, int depth)
            {
                if (!enhanced) throw Bad();
                if (type == AnimatedSwitcherTag) return ReadSwitcher(depth);
                if (type == StaggeredTag) return ReadStaggered(depth);
                if (type is EnhancedCountdownTag or FormattedCountdownTag) return ReadCountdown(type);
                if (type is ThresholdProgressTag or StatBarTag) return StatusNode(type);
                if (type >= KeyGlyphTag && type <= RefillingPipsTag) return ActionNode(type);
                if (type >= CheckboxTag && type <= KeyBindingFieldTag) return ControlNode(type, depth);
                if (type == ParticipantTag) return ReadParticipant();
                if (type == IdentitySwatchTag) return ReadIdentitySwatch();
                if (type == StepsTag) return ReadSteps(depth);
                if (type == LogTag) return ReadLog();
                if ((type >= IconTag && type <= PipsTag) || type == IdentityImageTag) return ArtNode(type);
                if (type == EnhancedTextTag)
                {
                    var id = LayoutId();
                    return new UiText(Text(r), (UiTextStyle)Byte(r, (byte)UiTextStyle.Mono), Tone(), id);
                }
                if (type == EnhancedProgressTag)
                {
                    var id = LayoutId();
                    return new UiProgress(Number(r), Text(r, 256), Tone(), id);
                }
                return LayoutNode(type, depth);
            }
        }
    }
}
