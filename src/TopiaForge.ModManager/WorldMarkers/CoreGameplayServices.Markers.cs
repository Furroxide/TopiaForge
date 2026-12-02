namespace TopiaForge.ModManager
{
    internal sealed partial class CoreGameplayServices
    {
        private UnityWorldMarkerHub? worldMarkers;

        internal UnityWorldMarkerHub WorldMarkers => worldMarkers ??= new UnityWorldMarkerHub(uiGameplay, hudPlacement, entities);
    }
}
