namespace PixelArt.Core;

// Coordinates are in image pixels. Right and Bottom are outside the region.
public readonly record struct PixelRegion(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    public static PixelRegion FromCorners(int x0, int y0, int x1, int y1) =>
        new(Math.Min(x0, x1), Math.Min(y0, y1), Math.Abs(x1 - x0) + 1, Math.Abs(y1 - y0) + 1);

    public PixelRegion Offset(int dx, int dy) => new(X + dx, Y + dy, Width, Height);

    public void Validate(PixelDocument document)
    {
        if (Width < 1 || Height < 1 || X < 0 || Y < 0 ||
            Width > document.Width || Height > document.Height ||
            X > document.Width - Width || Y > document.Height - Height)
            throw new ArgumentOutOfRangeException(nameof(PixelRegion), "Region must be inside the canvas.");
    }
}
