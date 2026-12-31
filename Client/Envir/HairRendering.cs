using Shared.Rendering;
using System.Drawing;

namespace Client.Envir
{
    internal static class HairRendering
    {
        internal static void DrawHair(this MirLibrary library, int index, float x, float y, Color colour, MirImage image = null)
        {
            image ??= library.GetImage(index);
            if (image == null) return;

            // OverlayValid describes GPU residency, not whether the sprite has a dye layer.
            if (image.OverlayWidth <= 0 || image.OverlayHeight <= 0)
            {
                library.Draw(index, x, y, colour, true, 1F, ImageType.Image);
                return;
            }

            library.Draw(index, x, y, Color.White, true, 1F, ImageType.Image);
            library.Draw(index, x, y, colour, true, 1F, ImageType.Overlay);
        }
    }
}
