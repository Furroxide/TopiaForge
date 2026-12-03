namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiParticipantNativeTests
    {
        private const string ConsumerScenarios = """
            using System;
            using System.Collections.Generic;
            using TMPro;
            using TopiaForge.ModManager.Sessions;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using UnityEngine;

            namespace TopiaForge.ModManager
            {
                internal static class ParticipantConsumerProbe
                {
                    private static readonly ParticipantId First = new ParticipantId("relay-one");
                    private static readonly ParticipantId Second = new ParticipantId("relay-two");
                    private const string AuthoredName = "<b>Sam</b> 127.0.0.1";

                    internal static void Run()
                    {
                        CheckLive(1f, highContrast: false);
                        CheckLive(2f, highContrast: true);
                        CheckSyntheticScreens();
                        Console.WriteLine("K3 live participant consumers passed viewer state, redaction, pooled rebinding, keyed moderation, voice actions and 4,096 settled calls per profile at 0 B.");
                    }

                    private static void CheckLive(float scale, bool highContrast)
                    {
                        var viewer = new Viewer();
                        viewer.AddPlayers(AuthoredName);
                        var host = Host(scale, highContrast);
                        var sessionRoot = Root(host, "Session");
                        var voiceRoot = Root(host, "Voice");
                        var session = new SessionScreen();
                        var voice = new VoiceScreen();
                        IMultiplayerParticipantRow Make(TopiaForgeContainer parent, bool pooled) =>
                            new MultiplayerParticipantRow(parent, viewer.Read, pooled);
                        var sessionView = new MultiplayerSessionView(host, sessionRoot, session, Make);
                        var voiceView = new MultiplayerVoicePlayersView(voiceRoot, voice, Make);
                        var table = TopiaForgeTableView<PlayerRow>.Latest!;
                        var row = Widget(table.NameCell.Go);
                        var firstVoice = voiceRoot.Go.Find("Column").transform.Children[0];
                        var secondVoice = voiceRoot.Go.Find("Column").transform.Children[1];
                        var voiceRow = Widget(firstVoice);
                        var mute = (TopiaForgeButton)firstVoice.Find("MUTE").Widget;
                        var unavailableMute = (TopiaForgeButton)secondVoice.Find("MUTE").Widget;
                        Check(row.SemanticName == "<b>Sam</b> [address]" && voiceRow.SemanticName == row.SemanticName &&
                            row.TalkState == UiParticipantTalkState.Talking && voiceRow.TalkState == UiParticipantTalkState.Talking &&
                            !row.Go.Find("Participant name").GetComponent<TMP_Text>().richText,
                            "Both live entry points read the viewer and keep literal markup and address redaction.");
                        Check(row.Visible && voiceRow.Visible && table.RowHeight >= TopiaForgeParticipantView.MinimumHeight + 16f &&
                            row.VisibleStateLabel == "Talking" && voiceRow.StateGlyph == UiGlyph.Volume &&
                            viewer.Last?.Style == UiParticipantStyle.Row,
                            "The participant view fits both consumers and carries its state word and glyph.");
                        Check(firstVoice.Find("HOST").activeSelf && mute.Enabled && !unavailableMute.Enabled,
                            "Voice keeps its host badge and both mute eligibility states.");
                        unavailableMute.Press();
                        Check(voice.LastMuted == null, "The disabled voice action cannot submit a mute.");
                        mute.Press();
                        Check(voice.LastMuted == First.Value, "The live voice button keeps the original opaque action key.");

                        var nameColumn = table.Columns[0];
                        Check(nameColumn.Header == "NAME" && nameColumn.FlexWeight == 2f && nameColumn.IsSortable &&
                            nameColumn.Comparer!.Compare(session.Players[0], session.Players[1]) > 0 &&
                            table.Columns[1].Header == "ROLE" && table.Columns[2].Header == "PING" &&
                            table.Columns[3].Header == "MUTED", "The roster keeps its name ordering and moderation columns.");
                        Check(table.Cell<TopiaForgeSignalBars>(2).Ping == 40, "The selected slot carries its existing ping binding.");
                        table.Select(0);
                        sessionView.Tick();
                        var selectedBoundary = row.Go.Find("Participant boundary").GetComponent<TopiaForgeRoundedImage>().color;
                        var ban = Button(sessionRoot, "BAN");
                        var kick = Button(sessionRoot, "KICK");
                        var serverMute = Button(sessionRoot, "MUTE");
                        kick.Press();
                        ban.Press();
                        serverMute.Press();
                        Check(selectedBoundary == host.Theme.BoundaryOn(UiPaintRole.Selected) &&
                            session.LastModerated == First.Value && session.ModerationActions == 3,
                            "The selected participant retains the row boundary and the original host actions.");

                        viewer.Muted = true;
                        var replacements = table.Replacements;
                        sessionView.Tick();
                        voiceView.Tick();
                        Check(row.TalkState == UiParticipantTalkState.MutedByYou && voiceRow.ShowsCrossedSpeaker &&
                            voiceRow.VisibleStateLabel == "Muted" && mute.Text == "UNMUTE" && voice.SpeakingReads == 0 &&
                            table.Replacements == replacements && ReferenceEquals(voiceRow, Widget(firstVoice)),
                            "An idle roster refresh takes talk and mute words from the viewer, with its original button and row.");

                        table.Show(1);
                        Check(ReferenceEquals(row, Widget(table.NameCell.Go)) && row.SemanticName == "Ada" &&
                            row.TalkState == UiParticipantTalkState.Idle && table.Cell<TopiaForgeSignalBars>(2).Ping == null &&
                            table.SelectedItem!.Key == First.Value, "Recycling a pooled cell follows the new participant and retains selection.");
                        table.Hide();
                        var priorReads = viewer.Reads;
                        sessionView.Tick();
                        Check(viewer.Reads == priorReads, "A hidden pooled row does no participant work.");
                        table.Show(0);
                        session.Players = new[] { session.Players[0], session.Players[1] };
                        sessionView.Tick();
                        Check(table.SelectedItem!.Key == First.Value && table.Replacements == replacements + 1,
                            "Replacing the roster preserves selection by its existing key.");
                        var settled = AllocationProbe.Measure("live SESSION and VOICE participant bindings", () =>
                        {
                            sessionView.Tick();
                            voiceView.Tick();
                        }, frames: 4096, warmups: 128);
                        Check(settled == 0 && table.Replacements == replacements + 1 && voice.SpeakingReads == 0,
                            "The retained real participant widgets and both consumers allocate zero bytes at rest.");

                        viewer.AddPlayers("Sam renamed");
                        voice.Players = new[] { new VoicePlayerRow(First.Value, "Sam renamed", true, true), voice.Players[1] };
                        sessionView.Tick();
                        voiceView.Tick();
                        Check(row.SemanticName == "Sam renamed" && voiceRow.SemanticName == row.SemanticName &&
                            table.Replacements == replacements + 1 && ReferenceEquals(voiceRow, Widget(firstVoice)),
                            "A new viewer name updates only the retained participant paint.");
                        viewer.Reset();
                        sessionView.Tick();
                        voiceView.Tick();
                        Check(row.SemanticName == "Unknown player" && voiceRow.VisibleStateLabel == "Unknown player" &&
                            row.StateGlyph == UiGlyph.Info,
                            "Clearing viewer state removes previously painted names and leaves the Unknown cue.");
                        voice.Players = new[] { voice.Players[1], voice.Players[0] };
                        voiceView.Tick();
                        var reordered = voiceRoot.Go.Find("Column").transform.Children;
                        Check(viewer.Last?.Participant == First.Value && !ReferenceEquals(firstVoice, reordered[0]) &&
                            !((TopiaForgeButton)reordered[0].Find("MUTE").Widget).Enabled && reordered[1].Find("HOST").activeSelf,
                            "Changing the voice roster order rebuilds its host badge and eligibility in the correct order.");
                    }

                    private static void CheckSyntheticScreens()
                    {
                        var host = Host(1f, false);
                        var session = new SessionScreen();
                        _ = new MultiplayerSessionView(host, Root(host, "Synthetic session"), session);
                        var table = TopiaForgeTableView<PlayerRow>.Latest!;
                        var label = table.Cell<TopiaForgeLabel>(0);
                        var voiceRoot = Root(host, "Synthetic voice");
                        var voice = new VoiceScreen();
                        _ = new MultiplayerVoicePlayersView(voiceRoot, voice);
                        var firstVoice = voiceRoot.Go.Find("Column").transform.Children[0];
                        Check(label.IsPlain && label.Text == session.Players[0].Name && table.RowHeight == TopiaForgeTokens.ListRowHeight &&
                            firstVoice.Find("Talk indicator").activeSelf && voice.SpeakingReads > 0,
                            "Synthetic screens retain their plain names and demo voice state without a live provider.");
                    }

                    private static TopiaForgeParticipantView Widget(GameObject parent) =>
                        (TopiaForgeParticipantView)parent.Find("Participant").Widget;

                    private static TopiaForgeButton Button(TopiaForgeContainer root, string name)
                    {
                        foreach (var child in root.Rect.Children)
                            foreach (var item in child.transform.Children)
                                if (item.Name == name && item.Widget is TopiaForgeButton button) return button;
                        throw new InvalidOperationException("Missing participant action.");
                    }

                    private static UiHost Host(float scale, bool highContrast) =>
                        new UiHost(new TopiaForgeResolvedTheme(UiThemePackParser.Default, TopiaForgeScheme.Paper, highContrast), scale);

                    private static TopiaForgeContainer Root(UiHost host, string name)
                    {
                        var root = new TopiaForgeContainer(host, TopiaForgeScheme.Paper, new GameObject(name));
                        root.Rect.sizeDelta = new Vector2(550f, 500f);
                        return root;
                    }

                    private static void Check(bool condition, string message)
                    {
                        if (!condition) throw new InvalidOperationException(message);
                    }

                    private sealed class Viewer : IUiParticipantVoice
                    {
                        private readonly UiParticipantReadouts readouts = new UiParticipantReadouts();
                        internal bool Muted;
                        internal int Reads;
                        internal UiParticipant? Last;

                        internal void AddPlayers(string first)
                        {
                            var snapshot = new MultiplayerSessionSnapshot(new MultiplayerSessionId("participant-consumers"),
                                MultiplayerSessionState.Ready, MultiplayerProcessKind.Interactive, MultiplayerExecutionSide.Client, null,
                                new[] { new MultiplayerParticipant(First, first, false, true), new MultiplayerParticipant(Second, "Ada", false, true) },
                                new NetworkTick(0), new SessionSeed(1));
                            readouts.Observe(snapshot, false);
                        }

                        internal UiParticipantReadout Read(UiParticipant node)
                        {
                            Last = node;
                            Reads++;
                            return readouts.Read(node, this);
                        }

                        internal void Reset() => readouts.Observe(null, false);
                        public bool VoiceOff => false;
                        public bool IsTransmitting => false;
                        public bool IsHostMuted(ParticipantId participant) => false;
                        public bool IsMutedByYou(ParticipantId participant) => Muted && participant.Equals(First);
                        public bool IsHeard(ParticipantId participant) => participant.Equals(First);
                    }

                    private sealed class SessionScreen : ISessionScreen
                    {
                        public string Title => "Hosted session";
                        public string Subtitle => "Ready";
                        public string InviteText => "";
                        public bool CanCopyInvite => true;
                        public void CopyInvite() { }
                        public bool PlayersVisible => true;
                        public string PlayersNote => "";
                        public IReadOnlyList<PlayerRow> Players { get; set; } = new[]
                        {
                            new PlayerRow(First.Value, "Zulu", false, false, 40, false, true),
                            new PlayerRow(Second.Value, "alpha", true, true, null, false, false)
                        };
                        public string? SelectedKey { get; private set; }
                        public void Select(string? key) => SelectedKey = key;
                        public bool CanKick => SelectedKey == First.Value;
                        public bool CanBan => CanKick;
                        public bool CanMute => CanKick;
                        public bool IsSelectedMuted => false;
                        public bool CanEnd => true;
                        public bool CanLeave => false;
                        internal string? LastModerated { get; private set; }
                        internal int ModerationActions { get; private set; }
                        public void Kick() => Moderate();
                        public void Ban() => Moderate();
                        public void ToggleMute() => Moderate();
                        public void EndForEveryone() { }
                        public void Leave() { }
                        private void Moderate() { LastModerated = SelectedKey; ModerationActions++; }
                    }

                    private sealed class VoiceScreen : IVoiceScreen
                    {
                        public bool PlayersVisible => true;
                        public string PlayersNote => "";
                        public IReadOnlyList<VoicePlayerRow> Players { get; set; } = new[]
                        {
                            new VoicePlayerRow(First.Value, "Voice legacy Sam", true, true),
                            new VoicePlayerRow(Second.Value, "Voice legacy Ada", false, false),
                        };
                        internal string? LastMuted { get; private set; }
                        internal int SpeakingReads { get; private set; }
                        public bool IsMuted(string key) => key == LastMuted;
                        public bool IsSpeaking(string key) { SpeakingReads++; return false; }
                        public void ToggleMute(string key) => LastMuted = key;
                        public bool IsLoaded => true;
                        public string SettingsNote => "";
                        public bool VoiceOn => true;
                        public bool CanSwitch => false;
                        public void SetVoiceOn(bool on) { }
                        public VoiceConsentQuestion? ConsentQuestion => null;
                        public string ConsentText => "";
                        public bool CanWithdrawConsent => false;
                        public void WithdrawConsent() { }
                        public string StatusText => "";
                        public ScreenTone StatusTone => default;
                        public VoiceIndicator Indicator => default;
                        public IReadOnlyList<string> ModeOptions => Array.Empty<string>();
                        public int Mode => 0;
                        public void SetMode(int index) { }
                        public string BindingText(int slot) => "";
                        public int CapturingSlot => -1;
                        public void CaptureBinding(int slot) { }
                        public void ResetBindings() { }
                        public string BindingNote => "";
                        public ScreenTone BindingNoteTone => default;
                        public bool ShowsThreshold => false;
                        public float ThresholdDb => 0;
                        public float QuietestThresholdDb => 0;
                        public void SetThresholdDb(float value) { }
                        public float LevelDb => 0;
                        public IReadOnlyList<string> DeviceOptions => Array.Empty<string>();
                        public int Device => 0;
                        public void SetDevice(int index) { }
                        public void RefreshDevices() { }
                        public string DeviceNote => "";
                        public float MicVolumePercent => 0;
                        public void SetMicVolumePercent(float value) { }
                        public float VoiceVolumePercent => 0;
                        public void SetVoiceVolumePercent(float value) { }
                        public bool Testing => false;
                        public bool CanTest => false;
                        public void ToggleTest() { }
                        public string TestNote => "";
                        public string ProximityNote => "";
                        public bool HearNobody => false;
                        public void SetHearNobody(bool value) { }
                        public bool TryTakeNotice(out ScreenNotice notice) { notice = default; return false; }
                        public void OnShown() { }
                        public void OnHidden() { }
                    }
                }
            }
            """;
    }
}
