namespace Shared.Rendering
{
    // Values are persisted in Zircon.ini and passed to the map shaders.
    public enum TextureUpscaleMode
    {
        Original = 0,
        Smooth = 1,
        Sharp = 2,
        Enhanced = 3
    }

    public enum TextureFilterMode
    {
        Point,
        Linear,
        None
    }
}
