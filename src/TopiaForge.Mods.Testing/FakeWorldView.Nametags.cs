namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeWorldView
    {
        internal long NametagHideVersion => leases.Version;
    }
}
