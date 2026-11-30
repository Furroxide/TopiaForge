using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The one-time notice before Robotopia's own modes start with mods that change them: which mods, what each does, whether
    /// the save was copied, and "Don't ask again" for this profile. When no copy protects the save, Cancel comes first.
    /// </summary>
    internal sealed class NativeModesNotice
    {
        private readonly UiHost host;
        private TopiaForgeModalInstance? open;

        internal NativeModesNotice(UiHost host) => this.host = host;

        internal bool IsOpen => open != null;

        internal void Show(
            NativeModeEntry entry,
            NativeModesDecision decision,
            IReadOnlyDictionary<string, string> descriptions,
            string saveLine,
            bool saveAtRisk,
            bool canRestartWithoutMods,
            Action<bool> confirm,
            Action restartWithoutMods)
        {
            Close();
            var modal = host.Modal.Custom(FrontDoorText.NoticeTitle(entry), TopiaForgeScheme.Paper, 680f);
            var content = modal.Content;
            content.Label(FrontDoorText.NoticeIntro(decision), TopiaForgeTextStyle.Body).Tone(TopiaForgeTone.Muted);
            foreach (var package in decision.Reasons)
            {
                var row = content.Panel(TopiaForgePanelStyle.Sunken).Column(TopiaForgeGap.None, TopiaForgeGap.Md);
                row.FillWidth();
                row.Label(package.DisplayName, TopiaForgeTextStyle.Heading).PlainText();
                if (descriptions.TryGetValue(package.PackageId, out var description) && description.Length != 0)
                    row.Label(description, TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted).PlainText();
            }

            if (saveLine.Length != 0)
                content.Label(saveLine, TopiaForgeTextStyle.Body).Tone(saveAtRisk ? TopiaForgeTone.Warning : TopiaForgeTone.Success)
                    .PlainText();

            var remember = false;
            content.Checkbox(FrontDoorText.DontAskAgain, false, value => remember = value);
            var buttons = content.Row(TopiaForgeGap.Sm);
            void Confirm()
            {
                modal.Close();
                confirm(remember);
            }

            if (saveAtRisk)
            {
                buttons.Button(FrontDoorText.Cancel, modal.Close, TopiaForgeButtonStyle.Outline).Focus();
                buttons.Button(FrontDoorText.StartAnyway, Confirm, TopiaForgeButtonStyle.Outline);
            }
            else
            {
                buttons.Button(FrontDoorText.NoticeConfirm(entry), Confirm).Focus();
                buttons.Button(FrontDoorText.Cancel, modal.Close, TopiaForgeButtonStyle.Outline);
            }

            buttons.Spacer();
            if (canRestartWithoutMods)
            {
                buttons.Button(FrontDoorText.RestartWithoutMods, () =>
                {
                    modal.Close();
                    restartWithoutMods();
                }, TopiaForgeButtonStyle.Ghost);
            }
            else
            {
                content.Label(FrontDoorText.RestartElsewhere, TopiaForgeTextStyle.Caption).Tone(TopiaForgeTone.Muted);
            }

            modal.Closed += () =>
            {
                if (ReferenceEquals(open, modal)) open = null;
            };
            open = modal;
            modal.Show();
        }

        internal void Close()
        {
            var modal = open;
            open = null;
            modal?.Close();
        }
    }
}
