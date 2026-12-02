using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiSoundScheduler
    {
        internal const int MaximumCaptions = 3;
        internal const long CaptionDurationMicros = 2_000_000;
        private readonly CaptionSlot[] captions = new CaptionSlot[MaximumCaptions];
        private int overflowSlots;

        internal ulong CaptionRevision { get; private set; }
        internal long DroppedCaptions { get; private set; }
        internal int CaptionOverflow { get; private set; }

        internal bool TryGetCaption(int slot, out UiSoundCaption caption)
        {
            caption = default;
            if ((uint)slot >= (uint)captions.Length || captions[slot].Owner == null) return false;
            caption = captions[slot].Caption;
            return true;
        }

        private void ShowCaption(in PendingCue cue)
        {
            var available = -1;
            for (var slot = 0; slot < captions.Length; slot++)
            {
                ref var current = ref captions[slot];
                if (current.Owner == null)
                {
                    if (available < 0) available = slot;
                    continue;
                }
                if (!ReferenceEquals(current.Owner, cue.Owner) || !cue.Sound.Equals(current.Sound)) continue;
                var repeats = current.Caption.Repetitions;
                UpdateCaption(slot, cue, repeats < int.MaxValue ? repeats + 1 : repeats);
                return;
            }

            if (available >= 0)
            {
                UpdateCaption(available, cue, 1);
                return;
            }

            // The overflow counts sound without retaining its label or replacing a visible chip.
            overflowSlots = (1 << MaximumCaptions) - 1;
            if (DroppedCaptions < long.MaxValue) DroppedCaptions++;
            if (CaptionOverflow < int.MaxValue)
            {
                CaptionOverflow++;
                CaptionRevision++;
            }
        }

        private void UpdateCaption(int slot, in PendingCue cue, int repetitions)
        {
            var expiry = now > long.MaxValue - CaptionDurationMicros ? long.MaxValue : now + CaptionDurationMicros;
            captions[slot] = new CaptionSlot
            {
                Owner = cue.Owner,
                Scope = cue.Scope,
                Sound = cue.Sound,
                Caption = new UiSoundCaption(cue.Label, repetitions, expiry),
            };
            CaptionRevision++;
        }

        private void ExpireCaptions(long at)
        {
            for (var slot = 0; slot < captions.Length; slot++)
                if (captions[slot].Owner != null && at >= captions[slot].Caption.ExpiresAtMicros) RemoveCaption(slot);
        }

        private void RemoveCaptions(PackageAudio? owner)
        {
            for (var slot = 0; slot < captions.Length; slot++)
                if (captions[slot].Owner != null && (owner == null || ReferenceEquals(captions[slot].Owner, owner)))
                    RemoveCaption(slot);
        }

        private void RemoveCaption(int slot)
        {
            captions[slot] = default;
            overflowSlots &= ~(1 << slot);
            if (overflowSlots == 0) CaptionOverflow = 0;
            CaptionRevision++;
        }

        private struct CaptionSlot
        {
            internal PackageAudio? Owner;
            internal IModLifetime? Scope;
            internal UiSoundRef? Sound;
            internal UiSoundCaption Caption;
        }
    }
}
