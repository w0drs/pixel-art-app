namespace PixelArt.Core;

public sealed record GenerationProgress(int CompletedSteps, int TotalSteps, string Message);

public abstract class ProjectGeneratorPlugin
{
    public abstract string Name { get; }

    public Task<PixelDocument> GenerateAsync(IProgress<GenerationProgress>? progress, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var document = GenerateDocument(progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return document;
        }, cancellationToken);

    protected abstract PixelDocument GenerateDocument(IProgress<GenerationProgress>? progress, CancellationToken cancellationToken);
}
