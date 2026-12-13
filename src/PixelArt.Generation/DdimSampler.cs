using PixelArt.Core;

namespace PixelArt.Generation;

public static class DdimSampler
{
    public const int ImageSize = 100;
    public const int SampleLength = 3 * ImageSize * ImageSize;
    public const int TrainingSteps = 1000;
    public const int SamplingSteps = 50;
    public const float GuidanceScale = 2f;

    public static float[] CreateAlphasCumprod()
    {
        var result = new float[TrainingSteps];
        double product = 1;
        for (int i = 0; i < TrainingSteps; i++)
        {
            // Python creates float64 betas, casts to float32, then computes 1 - beta.
            float beta = (float)(0.0001 + (0.02 - 0.0001) * i / (TrainingSteps - 1));
            product *= 1f - beta;
            result[i] = (float)product;
        }
        return result;
    }

    public static int[] CreateTimesteps()
    {
        var result = new int[SamplingSteps + 1];
        for (int i = 0; i <= SamplingSteps; i++)
            result[i] = (int)((TrainingSteps - 1) * (1.0 - (double)i / SamplingSteps));
        return result;
    }

    public static float[] CreateNoise(int seed)
    {
        var random = new Random(seed);
        var noise = new float[SampleLength];
        for (int i = 0; i < noise.Length; i += 2)
        {
            double radius = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble()));
            double angle = 2 * Math.PI * random.NextDouble();
            noise[i] = (float)(radius * Math.Cos(angle));
            noise[i + 1] = (float)(radius * Math.Sin(angle));
        }
        return noise;
    }

    public static double[] Sample(float[] initialNoise, Func<float[], int, int, float[]> predictNoise,
        IProgress<GenerationProgress>? progress, CancellationToken cancellationToken)
    {
        if (initialNoise.Length != SampleLength) throw new ArgumentException("Expected a [1, 3, 100, 100] tensor.");
        // NumPy promotes the DDIM arithmetic to float64; ONNX inputs stay float32.
        var sample = Array.ConvertAll(initialNoise, value => (double)value);
        var modelInput = new float[sample.Length];
        var alphas = CreateAlphasCumprod();
        var timesteps = CreateTimesteps();
        for (int step = 0; step < SamplingSteps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int current = timesteps[step], next = timesteps[step + 1];
            for (int i = 0; i < sample.Length; i++) modelInput[i] = (float)sample[i];
            var conditional = predictNoise(modelInput, current, 0);
            cancellationToken.ThrowIfCancellationRequested();
            var unconditional = predictNoise(modelInput, current, 1);
            cancellationToken.ThrowIfCancellationRequested();
            if (conditional.Length != sample.Length || unconditional.Length != sample.Length)
                throw new InvalidDataException("The model returned a noise tensor with an unexpected size.");

            for (int i = 0; i < conditional.Length; i++)
                conditional[i] = unconditional[i] + GuidanceScale * (conditional[i] - unconditional[i]);
            Step(sample, conditional, alphas[current], alphas[next]);
            progress?.Report(new GenerationProgress(step + 1, SamplingSteps, "Генерация лица"));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return sample;
    }

    // DDIM with eta = 0. Like the supplied Python code, the last timestep is 0, not -1.
    public static void Step(Span<double> sample, ReadOnlySpan<float> noise, double currentAlpha, double nextAlpha)
    {
        if (sample.Length != noise.Length) throw new ArgumentException("Sample and noise sizes must match.");
        double currentSignal = Math.Sqrt(currentAlpha);
        double currentNoise = Math.Sqrt(1.0 - currentAlpha);
        double nextSignal = Math.Sqrt(nextAlpha);
        double nextNoise = Math.Sqrt(1.0 - nextAlpha);
        for (int i = 0; i < sample.Length; i++)
        {
            double clean = Math.Clamp((sample[i] - currentNoise * noise[i]) / currentSignal, -1.0, 1.0);
            sample[i] = nextSignal * clean + nextNoise * noise[i];
        }
    }

    public static PixelDocument ToDocument(ReadOnlySpan<double> sample)
    {
        if (sample.Length != SampleLength) throw new ArgumentException("Expected a [1, 3, 100, 100] tensor.");
        var document = new PixelDocument(ImageSize, ImageSize);
        int channelSize = ImageSize * ImageSize;
        for (int y = 0; y < ImageSize; y++)
        for (int x = 0; x < ImageSize; x++)
        {
            int index = y * ImageSize + x;
            int red = ToByte(sample[index]);
            int green = ToByte(sample[channelSize + index]);
            int blue = ToByte(sample[2 * channelSize + index]);
            document.SetPixel(x, y, unchecked((int)0xFF000000) | (red << 16) | (green << 8) | blue);
        }
        return document;
    }

    private static int ToByte(double value)
    {
        if (!double.IsFinite(value)) throw new InvalidDataException("The model produced a non-finite pixel value.");
        // torchvision.save_image: clamp to [-1, 1], normalize, multiply by 255, add 0.5, truncate.
        return (int)((Math.Clamp(value, -1.0, 1.0) + 1.0) / 2 * 255 + 0.5);
    }
}
