namespace TopiaForge.ModManager.Tests
{
    internal static partial class FrontDoorViewKitTests
    {
        // Observation only: production label construction, typography, plain-text and theme methods execute unchanged.
        private const string LabelProbe = """
            using System.Collections.Generic;
            using UnityEngine;
            namespace TopiaForge.Mods.UnityUi
            {
                public sealed partial class TopiaForgeLabel
                {
                    internal static readonly List<TopiaForgeLabel> Made = new();
                    internal TextLayout Layout => Go.GetComponent<TextLayout>();
                    internal string Text => text.text;
                    internal bool Centred => text.alignment == TMPro.TextAlignmentOptions.Center;
                    internal Color Color => text.color;
                }
            }
            """;
    }
}
