namespace PixelArt.Core;

// Один объект на штрих: кисть несет подхваченные пиксели до отпускания мыши.
public sealed class SmudgeBrush
{
    private readonly PixelDocument document;
    private readonly int size;
    private readonly double strength;
    private readonly int offset;
    private readonly int[] paint;
    private readonly bool[] sampled;
    private readonly double[] coverage;
    private int lastX;
    private int lastY;

    public SmudgeBrush(PixelDocument document, int x, int y, int size, int strength)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (size < 1 || size > RasterDrawing.MaxBrushSize) throw new ArgumentOutOfRangeException(nameof(size));
        if (strength is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(strength));
        if (!document.Contains(x, y)) throw new ArgumentOutOfRangeException(nameof(x));
        this.document = document;
        this.size = size;
        this.strength = strength / 100.0;
        offset = (size - 1) / 2;
        paint = new int[size * size];
        sampled = new bool[paint.Length];
        coverage = new double[paint.Length];
        lastX = x;
        lastY = y;
        double center = (size - 1) / 2.0;
        for (int row = 0; row < size; row++)
        for (int col = 0; col < size; col++)
        {
            int index = row * size + col;
            double distance = Math.Sqrt(Math.Pow(col - center, 2) + Math.Pow(row - center, 2));
            coverage[index] = Math.Clamp(size / 2.0 + 0.5 - distance, 0, 1);
            int px = x + col - offset, py = y + row - offset;
            if (coverage[index] == 0 || !document.Contains(px, py)) continue;
            paint[index] = document.GetPixel(px, py);
            sampled[index] = true;
        }
    }

    public void MoveTo(int x, int y)
    {
        if (!document.Contains(x, y)) throw new ArgumentOutOfRangeException(nameof(x));
        int currentX = lastX, currentY = lastY;
        int dx = Math.Abs(x - currentX), dy = -Math.Abs(y - currentY);
        int sx = currentX < x ? 1 : -1, sy = currentY < y ? 1 : -1;
        int error = dx + dy;
        // Каждый промежуточный пиксель, независимо от частоты событий мыши.
        // Начальная точка пропускается: щелчок и повтор MouseUp не размазывают повторно.
        while (currentX != x || currentY != y)
        {
            int twice = 2 * error;
            if (twice >= dy) { error += dy; currentX += sx; }
            if (twice <= dx) { error += dx; currentY += sy; }
            Stamp(currentX, currentY);
        }
        lastX = x;
        lastY = y;
    }

    private void Stamp(int x, int y)
    {
        if (strength == 0) return;
        for (int row = 0; row < size; row++)
        for (int col = 0; col < size; col++)
        {
            int index = row * size + col;
            if (coverage[index] == 0) continue;
            int px = x + col - offset, py = y + row - offset;
            if (!document.Contains(px, py)) continue;
            int target = document.GetPixel(px, py);
            // Пустая кисть подхватывает цвет, а не работает как ластик.
            if (!sampled[index] || (paint[index] >>> 24) == 0)
            {
                paint[index] = target;
                sampled[index] = true;
                continue;
            }
            int mixed = Mix(target, paint[index], strength * coverage[index]);
            document.SetPixel(px, py, mixed);
            paint[index] = mixed;
        }
    }

    private static int Mix(int target, int carried, double amount)
    {
        int targetAlpha = target >>> 24, carriedAlpha = carried >>> 24;
        double targetWeight = targetAlpha * (1 - amount), carriedWeight = carriedAlpha * amount;
        double alpha = targetWeight + carriedWeight;
        int a = (int)Math.Round(alpha, MidpointRounding.AwayFromZero);
        if (a == 0) return 0;
        // Premultiplied alpha: скрытый RGB прозрачных пикселей не дает черных/цветных ореолов.
        int Channel(int shift) => Math.Clamp((int)Math.Round(
            (((target >>> shift) & 255) * targetWeight + ((carried >>> shift) & 255) * carriedWeight) / alpha,
            MidpointRounding.AwayFromZero), 0, 255);
        return (a << 24) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
