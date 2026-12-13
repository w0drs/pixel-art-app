namespace PixelArt.Core;

public abstract class ImagePlugin
{
    public abstract string Name { get; }

    public PixelDocument CreatePreview(PixelDocument source, PixelRegion? selection)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (selection is not { } region)
            throw new InvalidOperationException("Select an image region before running a plugin.");
        region.Validate(source);

        // Plugins receive a copy, never the document currently open in the editor.
        var copy = source.Clone();
        Process(copy, region);
        return copy;
    }

    protected abstract void Process(PixelDocument document, PixelRegion selection);
}
