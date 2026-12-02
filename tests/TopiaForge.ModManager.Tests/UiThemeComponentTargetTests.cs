using System;
using System.Text;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiThemeComponentTargetTests
    {
        private const string Controls = """
            ,"components":{"overlay":{"radius":"medium","border":"strong","shadow":"small"},
            "statBar":{"radius":"pill","border":"strong","shadow":"none"}},
            "styles":[{"id":"emphasis","target":"actionSlot","radius":"control"}]
            """;
        private const string Palette = """
            ,"identities":[{"id":"orange","name":"Orange","number":1,"color":"#E69F00","pattern":"solid"}]
            """;
        private static readonly (string Name, UiThemeTarget Target, string Radius, string Border, string Shadow)[] Targets =
        {
            ("participant", UiThemeTarget.Participant, "pill", "thin", "none"),
            ("steps", UiThemeTarget.Steps, "medium", "standard", "none"),
            ("log", UiThemeTarget.Log, "small", "none", "none"),
        };

        internal static void Run()
        {
            ExistingFingerprintsAreUnchanged();
            AuthoredTargetsRequireV4AndChangeTheDigest();
            NamedStylesKeepTheirExistingScopeAndVersion();
            ComponentsUseTheStrictTripleGrammar();
        }

        private static void ExistingFingerprintsAreUnchanged()
        {
            Fingerprint("", UiWireCodec.FoundationContractVersion, 4,
                "6AAFC7EEA72CE19886B513AF451DA061C665FED7F60DC61DC0818247E72D3A5A");
            Fingerprint(Controls, UiWireCodec.ControlsContractVersion, 12,
                "3A7C901C6C501EAC78474E9AF381DDB8615851DF20BDC20AEB9C6E9B2E9CEAF9");
            Fingerprint(Palette, UiWireCodec.IdentityContractVersion, 4,
                "F71A0EDDD9D269CEB56E1464A428F2E85645688D8882BB512B001F4668D844F9");

            var inherited = Parse("").Components;
            Check(inherited[UiThemeTarget.Participant] is
                { Radius: UiThemeRadius.Pill, Border: UiThemeBorder.Thin, Shadow: UiThemeShadow.None } &&
                inherited[UiThemeTarget.Steps] is
                { Radius: UiThemeRadius.Medium, Border: UiThemeBorder.Standard, Shadow: UiThemeShadow.None } &&
                inherited[UiThemeTarget.Log] is
                { Radius: UiThemeRadius.Small, Border: UiThemeBorder.None, Shadow: UiThemeShadow.None },
                "Themes inherit the kit's participant, steps and log presets.");
        }

        private static void AuthoredTargetsRequireV4AndChangeTheDigest()
        {
            var inherited = Parse("");
            foreach (var (name, target, radius, border, shadow) in Targets)
            {
                var sameAsPreset = Parse(Component(name, radius, border, shadow));
                Check(sameAsPreset.MinimumWireVersion == UiWireCodec.IdentityContractVersion,
                    "Authoring the " + name + " target requires v4 even at its preset values.");
                Check(sameAsPreset.CanonicalComponentCount == (int)target + 1 &&
                    !sameAsPreset.Digest.Span.SequenceEqual(inherited.Digest.Span),
                    "The " + name + " target extends the canonical component prefix.");
                Check(ReferenceEquals(sameAsPreset.Identities, inherited.Identities),
                    "A new component without an authored palette still inherits the kit palette.");

                var authored = Parse(Component(name, "small", "thin", "small"));
                var resolved = authored.Components[target];
                Check(resolved is { Radius: UiThemeRadius.Small, Border: UiThemeBorder.Thin, Shadow: UiThemeShadow.Small },
                    "The " + name + " target resolves all three authored values.");
                Changed(authored, Component(name, "card", "thin", "small"), name, "radius");
                Changed(authored, Component(name, "small", "strong", "small"), name, "border");
                Changed(authored, Component(name, "small", "thin", "card"), name, "shadow");
            }

            var paletteOnly = Parse(Palette);
            var joint = Parse(Palette + Component("participant", "card", "thin", "small"));
            Check(!joint.Digest.Span.SequenceEqual(paletteOnly.Digest.Span) &&
                !joint.Digest.Span.SequenceEqual(Parse(Component("participant", "card", "thin", "small")).Digest.Span),
                "An authored K3 palette and component both enter the canonical digest.");
        }

        private static void NamedStylesKeepTheirExistingScopeAndVersion()
        {
            const string style = ""","styles":[{"id":"emphasis","target":"stinger","radius":"card"}]""";
            var mixed = Parse(Component("participant", "pill", "thin", "none") + style);
            Check(mixed.MinimumWireVersion == UiWireCodec.IdentityContractVersion && mixed.Styles.ContainsKey("emphasis"),
                "A K2 named style must not downgrade an authored K3 component to v3.");
            var equivalent = Parse(style + ""","components":{"participant":{"shadow":"none","border":"thin","radius":"pill"}}""");
            Check(mixed.Digest.Span.SequenceEqual(equivalent.Digest.Span),
                "Theme key order does not affect a mixed-version component and named style digest.");

            foreach (var (name, _, _, _, _) in Targets)
                Invalid($$""","styles":[{"id":"unsupported","target":"{{name}}","radius":"small"}]""", "$.styles[0].target");
        }

        private static void ComponentsUseTheStrictTripleGrammar()
        {
            foreach (var (name, _, _, _, _) in Targets)
            {
                Invalid($$$""","components":{"{{{name}}}":{"radius":"small","border":"thin"}}""", "$.components." + name + ".shadow");
                Invalid(Component(name, "small", "unsupported", "none"), "$.components." + name + ".border");
                Invalid($$$""","components":{"{{{name}}}":{"radius":"small","border":"thin","shadow":"none","fill":"accent"}}""",
                    "$.components." + name);
            }

            foreach (var name in new[] { "caption", "bubble", "marker" })
                Invalid(Component(name, "small", "thin", "none"), "$.components");
        }

        private static void Changed(UiThemeDescriptor original, string fields, string name, string field) =>
            Check(!original.Digest.Span.SequenceEqual(Parse(fields).Digest.Span),
                "Changing the " + name + " " + field + " must change the v4 digest.");

        private static void Fingerprint(string fields, int version, int componentCount, string expected)
        {
            var theme = Parse(fields);
            Check(theme.MinimumWireVersion == version && theme.CanonicalComponentCount == componentCount &&
                Convert.ToHexString(theme.Digest.Span) == expected,
                "Adding inherited components must preserve the established version and fingerprint for v" + version + " themes.");
        }

        private static string Component(string name, string radius, string border, string shadow) =>
            $$$""","components":{"{{{name}}}":{"radius":"{{{radius}}}","border":"{{{border}}}","shadow":"{{{shadow}}}"}}""";

        private static UiThemeDescriptor Parse(string fields)
        {
            var result = Read(fields);
            return result.Value ?? throw new InvalidOperationException(result.ErrorMessage);
        }

        private static OperationResult<UiThemeDescriptor> Read(string fields) =>
            UiThemePackParser.Parse(Encoding.UTF8.GetBytes("{\"schema\":1,\"id\":\"component-targets\"" + fields + "}"));

        private static void Invalid(string fields, string at)
        {
            var result = Read(fields);
            Check(!result.Succeeded && result.ErrorCode == ModErrorCode.InvalidArgument &&
                result.ErrorMessage.StartsWith(at + ":", StringComparison.Ordinal),
                "An invalid K3 component declaration must fail at " + at + ". Got " + result.ErrorMessage);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
