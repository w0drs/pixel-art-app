namespace PixelArt.Core;

public sealed class GrayFilterPlugin : ImagePlugin
{
    public override string Name => "gray_filter";

    protected override void Process(PixelDocument document, PixelRegion selection)
    {
        for (int y = selection.Y; y < selection.Bottom; y++)
        for (int x = selection.X; x < selection.Right; x++)
        {
            int color = document.GetPixel(x, y);
            int red = (color >>> 16) & 255;
            int green = (color >>> 8) & 255;
            int blue = color & 255;
            int gray = (red + green + blue) / 3;
            int alpha = color & unchecked((int)0xFF000000);
            document.SetPixel(x, y, alpha | (gray << 16) | (gray << 8) | gray);
        }
    }
}
