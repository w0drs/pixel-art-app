namespace PixelArt.Core;

public static class SelectionOperations
{
    public static void Delete(PixelDocument document, PixelRegion region)
    {
        region.Validate(document);
        for (int y = region.Y; y < region.Bottom; y++)
        for (int x = region.X; x < region.Right; x++)
            document.SetPixel(x, y, 0);
    }

    // Read from the original and write to a copy, so overlapping moves are safe.
    // Transparent pixels replace the destination too; this is a move, not blending.
    public static PixelDocument Move(PixelDocument document, PixelRegion region, int dx, int dy)
    {
        region.Validate(document);
        region.Offset(dx, dy).Validate(document);
        var result = document.Clone();
        Delete(result, region);
        for (int y = region.Y; y < region.Bottom; y++)
        for (int x = region.X; x < region.Right; x++)
            result.SetPixel(x + dx, y + dy, document.GetPixel(x, y));
        return result;
    }
}
