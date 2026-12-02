namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiActionNativeRenderingTests
    {
        private const string DecorationBundleBoundary = """
            using TopiaForge.Mods;
            using UnityEngine;

            namespace TopiaForge.ModManager
            {
                // The actual Unity-bound check runs before the ordinary managed dimensions audit.
                internal sealed class UnityUiBundleMetadata
                {
                    private readonly NativeTextureAudit audit = new NativeTextureAudit();
                    private static Texture Observe(Texture texture) => texture;

                    /* sprite admission */

                    private sealed class NativeTextureAudit
                    {
                        internal OperationResult<bool> CheckSprite(UiThemeImage declared, float width, float height, Texture texture) =>
                            declared.PixelWidth == width && declared.PixelHeight == height
                                ? OperationResult<bool>.Success(true)
                                : OperationResult<bool>.Failure(ModErrorCode.InvalidArgument, "The sprite dimensions differ.");
                    }
                }
            }
            """;
    }
}
