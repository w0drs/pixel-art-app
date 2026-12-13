using System.Diagnostics;
using PixelArt.Core;
using PixelArt.Generation;

int passed = 0, failed = 0;

Test("Linear alphas match the supplied PyTorch schedule", () =>
{
    var alphas = DdimSampler.CreateAlphasCumprod();
    Equal(1000, alphas.Length);
    Near(0.9998999834060669, alphas[0], 1e-12);
    Near(0.9997800588607788, alphas[1], 1e-12);
    Near(0.07858724892139435, alphas[499], 1e-12);
    Near(4.035829988424666e-05, alphas[999], 1e-12);
    for (int i = 1; i < alphas.Length; i++) Check(alphas[i] > 0 && alphas[i] < alphas[i - 1]);
});
Test("DDIM timesteps match NumPy linspace including the final zero", () =>
{
    var times = DdimSampler.CreateTimesteps();
    Equal(51, times.Length); Equal(999, times[0]); Equal(979, times[1]);
    Equal(499, times[25]); Equal(19, times[49]); Equal(0, times[50]);
    for (int i = 1; i < times.Length; i++) Check(times[i] < times[i - 1]);
});
Test("DDIM step matches Python including x0 clipping", () =>
{
    double[] sample = [-2, -0.25, 0, 0.75, 2];
    float[] noise = [0.1f, -0.2f, 0.3f, -0.4f, 0.5f];
    var alphas = DdimSampler.CreateAlphasCumprod();
    DdimSampler.Step(sample, noise, alphas[999], alphas[979]);
    double[] expected = [0.09223689341064147, -0.20775407805757964, 0.2922308818398118,
        -0.3922278648788626, 0.5077450420754445];
    for (int i = 0; i < sample.Length; i++) Near(expected[i], sample[i], 1e-12);
});
Test("RGB conversion uses CHW layout, clamping and save_image rounding", () =>
{
    var sample = new double[DdimSampler.SampleLength];
    sample[0] = -2; sample[10000] = 0; sample[20000] = 2;
    sample[99] = 1; sample[10099] = -1; sample[20099] = -1;
    var document = DdimSampler.ToDocument(sample);
    Equal(100, document.Width); Equal(100, document.Height);
    Equal(unchecked((int)0xFF0080FF), document.GetPixel(0, 0));
    Equal(unchecked((int)0xFFFF0000), document.GetPixel(99, 0));
    Equal(unchecked((int)0xFF808080), document.GetPixel(0, 1));
});
Test("Invalid tensors and non-finite pixels are rejected", () =>
{
    Throws<ArgumentException>(() => DdimSampler.ToDocument(new double[3]));
    Throws<ArgumentException>(() => DdimSampler.Step(new double[2], new float[1], 0.5, 0.6));
    var sample = new double[DdimSampler.SampleLength]; sample[0] = double.NaN;
    Throws<InvalidDataException>(() => DdimSampler.ToDocument(sample));
});
Test("Noise is reproducible and approximately standard normal", () =>
{
    var noise = DdimSampler.CreateNoise(42);
    Check(noise.SequenceEqual(DdimSampler.CreateNoise(42)));
    Check(!noise.SequenceEqual(DdimSampler.CreateNoise(43)));
    Near(0, noise.Average(), 0.03);
    Near(1, noise.Average(value => (double)value * value), 0.04);
});
Test("Sampler uses class 0, null class 1, CFG 2 and reports all 50 steps", () =>
{
    var noise = DdimSampler.CreateNoise(42);
    var original = (float[])noise.Clone();
    var times = DdimSampler.CreateTimesteps();
    var progress = new List<GenerationProgress>();
    int calls = 0;
    float[] Predict(float[] input, int timestep, int label)
    {
        Equal(DdimSampler.SampleLength, input.Length);
        Equal(times[calls / 2], timestep); Equal(calls % 2, label);
        calls++;
        return Enumerable.Repeat(label == 0 ? 0.2f : 0.1f, input.Length).ToArray();
    }
    var sample = DdimSampler.Sample(noise, Predict, new Reporter(progress.Add), CancellationToken.None);
    Equal(100, calls); Equal(50, progress.Count);
    Check(noise.SequenceEqual(original));
    for (int i = 0; i < progress.Count; i++) Equal(i + 1, progress[i].CompletedSteps);
    var expected = Array.ConvertAll(original, value => (double)value);
    var alphas = DdimSampler.CreateAlphasCumprod();
    float guided = 0.1f + 2f * (0.2f - 0.1f);
    var predicted = Enumerable.Repeat(guided, noise.Length).ToArray();
    for (int i = 0; i < 50; i++) DdimSampler.Step(expected, predicted, alphas[times[i]], alphas[times[i + 1]]);
    Check(sample.SequenceEqual(expected));
});
Test("Cancellation before inference and between CFG calls stops sampling", () =>
{
    using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
    int calls = 0;
    Throws<OperationCanceledException>(() => DdimSampler.Sample(DdimSampler.CreateNoise(1),
        (_, _, _) => { calls++; return []; }, null, cancelled.Token));
    Equal(0, calls);
    using var cancellation = new CancellationTokenSource();
    Throws<OperationCanceledException>(() => DdimSampler.Sample(DdimSampler.CreateNoise(1),
        (sample, _, _) => { calls++; cancellation.Cancel(); return new float[sample.Length]; }, null, cancellation.Token));
    Equal(1, calls);
});
Test("Cancellation on the final step discards the result", () =>
{
    using var cancellation = new CancellationTokenSource();
    Throws<OperationCanceledException>(() => DdimSampler.Sample(DdimSampler.CreateNoise(1),
        (sample, _, _) => new float[sample.Length],
        new Reporter(value => { if (value.CompletedSteps == 50) cancellation.Cancel(); }), cancellation.Token));
});
Test("Missing model files fail with a clear error", () =>
{
    var plugin = new AnimeFacePlugin(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "dit_model_b1.onnx"));
    Throws<FileNotFoundException>(() => plugin.GenerateAsync(null, CancellationToken.None).GetAwaiter().GetResult());
});
Test("Generator runs on a worker thread and honors cancellation after completion", () =>
{
    int caller = Environment.CurrentManagedThreadId;
    using var cancellation = new CancellationTokenSource();
    var plugin = new TestGenerator(token =>
    {
        Check(caller != Environment.CurrentManagedThreadId);
        cancellation.Cancel();
        return new PixelDocument(100, 100);
    });
    Throws<OperationCanceledException>(() => plugin.GenerateAsync(null, cancellation.Token).GetAwaiter().GetResult());
});

if (args.Contains("--model"))
{
    string root = FindRoot();
    string model = Path.Combine(root, "nn_files", "dit_model_b1.onnx");
    Test("Real ONNX model generates a complete 100x100 face on CPU", () =>
    {
        var watch = Stopwatch.StartNew();
        var document = new AnimeFacePlugin(model, 42).GenerateAsync(null, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine($"CPU generation including model loading: {watch.Elapsed.TotalSeconds:F2} s");
        Equal(100, document.Width); Equal(100, document.Height);
        Check(document.CopyPixels().All(color => (color >>> 24) == 255));
        Check(document.CopyPixels().Distinct().Count() > 100);
        string output = Path.Combine(root, "artifacts", "generation-check");
        Directory.CreateDirectory(output);
        using (var writer = new BinaryWriter(File.Create(Path.Combine(output, "noise.bin"))))
            foreach (float value in DdimSampler.CreateNoise(42)) writer.Write(value);
        new JsonDocumentStore().Save(document, Path.Combine(output, "csharp.pixelart"));
    });
    Test("Real ONNX inference can be cancelled while sampling", () =>
    {
        using var cancellation = new CancellationTokenSource();
        var watch = new Stopwatch();
        var progress = new Reporter(value =>
        {
            if (value.CompletedSteps == 1) { watch.Start(); cancellation.CancelAfter(20); }
        });
        Throws<OperationCanceledException>(() => new AnimeFacePlugin(model).GenerateAsync(progress, cancellation.Token).GetAwaiter().GetResult());
        Check(watch.IsRunning);
        Console.WriteLine($"Cancellation including native cleanup: {watch.Elapsed.TotalMilliseconds:F0} ms");
        Check(watch.Elapsed < TimeSpan.FromSeconds(5));
    });
}

Console.WriteLine($"Passed: {passed}; failed: {failed}");
return failed == 0 ? 0 : 1;

void Test(string name, Action action)
{
    try { action(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failed++; Console.Error.WriteLine("FAIL " + name + ": " + ex); }
}
void Check(bool condition) { if (!condition) throw new Exception("Condition failed."); }
void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}.");
}
void Near(double expected, double actual, double tolerance)
{
    if (Math.Abs(expected - actual) > tolerance) throw new Exception($"Expected {expected}, got {actual}.");
}
void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}
string FindRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory != null && !File.Exists(Path.Combine(directory.FullName, "PixelArt.sln"))) directory = directory.Parent;
    return directory?.FullName ?? throw new DirectoryNotFoundException("Project root not found.");
}

sealed class Reporter(Action<GenerationProgress> report) : IProgress<GenerationProgress>
{
    public void Report(GenerationProgress value) => report(value);
}
sealed class TestGenerator(Func<CancellationToken, PixelDocument> generate) : ProjectGeneratorPlugin
{
    public override string Name => "test_generator";
    protected override PixelDocument GenerateDocument(IProgress<GenerationProgress>? progress, CancellationToken cancellationToken) => generate(cancellationToken);
}
