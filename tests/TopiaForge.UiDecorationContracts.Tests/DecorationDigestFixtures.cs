namespace TopiaForge.ModManager.Tests;

internal static class DecorationDigestFixtures
{
    internal const string Legacy = """
        {"schema":1,"id":"legacy","styles":[{"id":"old.card","target":"card","radius":"small","fill":"surface"}]}
        """;
    internal const string OldImage = """
        {"schema":1,"id":"unframed","images":[{"id":"panel","bundlePath":"ui/art/preview.bundle","assetName":"panel","licensePath":"LICENSES/example.txt","pixelWidth":24,"pixelHeight":24,"isMask":false}]}
        """;
    internal const string Identities = """
        {"schema":1,"id":"identity","identities":[{"id":"crew","name":"Crew","number":1,"color":"#20F6FE","pattern":"dots"}]}
        """;
    internal const string Sound = """
        {"schema":1,"id":"audio","sounds":[{"id":"wave.start","bundlePath":"ui/audio/wave-start.bundle","assetName":"horn","licensePath":"LICENSES/ui-cues-cc0.txt","category":"notification","label":"Horn","volume":0.8}],"styles":[{"id":"stinger.wave","target":"stinger","radius":"card","enter":"pop","exit":"fade","cue":"wave.start"}]}
        """;
}
