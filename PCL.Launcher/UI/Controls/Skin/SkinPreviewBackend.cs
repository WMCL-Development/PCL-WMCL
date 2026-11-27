namespace PCL.UI.Controls.Skin;

/// <summary>Pluggable skin preview renderer. CPU is the universal fallback; GPU backends can be added later.</summary>
internal interface ISkinPreviewBackend
{
    uint[] Render(SkinModelRasterizer.Texture skin, SkinModelRasterizer.Texture? cape,
        IReadOnlyList<SkinModelGeometry.Face> faces, int width, int height,
        double yaw, double pitch = 1, double zoom = 1, double panX = 0, double panY = 0);
}

internal sealed class CpuSkinPreviewBackend : ISkinPreviewBackend
{
    private readonly SkinModelRasterizer _rasterizer = new();

    public uint[] Render(SkinModelRasterizer.Texture skin, SkinModelRasterizer.Texture? cape,
        IReadOnlyList<SkinModelGeometry.Face> faces, int width, int height,
        double yaw, double pitch = 1, double zoom = 1, double panX = 0, double panY = 0) =>
        _rasterizer.Render(skin, cape, faces, width, height, yaw, pitch, zoom, panX, panY);
}

internal static class SkinPreviewBackendFactory
{
    /// <summary>Returns the cross-platform backend for now. A GPU backend will be selected here after capability probing.</summary>
    public static ISkinPreviewBackend Create() => new CpuSkinPreviewBackend();
}
