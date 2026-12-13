using Microsoft.ML.OnnxRuntime;
using PixelArt.Core;

namespace PixelArt.Generation;

public sealed class AnimeFacePlugin : ProjectGeneratorPlugin
{
    private readonly string modelPath;
    private readonly int? seed;

    public override string Name => "anime_face";

    public AnimeFacePlugin(string modelPath, int? seed = null)
    {
        this.modelPath = Path.GetFullPath(modelPath);
        this.seed = seed;
    }

    protected override PixelDocument GenerateDocument(IProgress<GenerationProgress>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(modelPath) || !File.Exists(modelPath + ".data"))
            throw new FileNotFoundException("Для генерации нужны dit_model_b1.onnx и dit_model_b1.onnx.data в папке nn_files рядом с приложением.", modelPath);

        progress?.Report(new GenerationProgress(0, DdimSampler.SamplingSteps, "Загрузка модели на CPU"));
        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount - 1, 1, 8),
            InterOpNumThreads = 1
        };
        using var session = new InferenceSession(modelPath, options);
        ValidateModel(session);
        cancellationToken.ThrowIfCancellationRequested();
        using var runOptions = new RunOptions();
        // Stop the active native inference too, not just the loop between DDIM steps.
        using var registration = cancellationToken.Register(() => runOptions.Terminate = true);
        long[] time = [0], label = [0];
        using var timeTensor = OrtValue.CreateTensorValueFromMemory(time, [1]);
        using var labelTensor = OrtValue.CreateTensorValueFromMemory(label, [1]);

        float[] PredictNoise(float[] sample, int timestep, int classLabel)
        {
            cancellationToken.ThrowIfCancellationRequested();
            time[0] = timestep;
            label[0] = classLabel;
            using var imageTensor = OrtValue.CreateTensorValueFromMemory(sample, [1, 3, 100, 100]);
            using var outputs = session.Run(runOptions, ["x", "t", "y"],
                [imageTensor, timeTensor, labelTensor], ["noise_pred"]);
            return outputs[0].GetTensorDataAsSpan<float>().ToArray();
        }

        try
        {
            var noise = DdimSampler.CreateNoise(seed ?? Random.Shared.Next());
            var sample = DdimSampler.Sample(noise, PredictNoise, progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return DdimSampler.ToDocument(sample);
        }
        catch (OnnxRuntimeException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private static void ValidateModel(InferenceSession session)
    {
        bool Matches(IReadOnlyDictionary<string, NodeMetadata> nodes, string name, Type type, int[] dimensions) =>
            nodes.TryGetValue(name, out var node) && node.IsTensor && node.ElementType == type &&
            node.Dimensions.SequenceEqual(dimensions);

        if (session.InputMetadata.Count != 3 ||
            !Matches(session.InputMetadata, "x", typeof(float), [1, 3, 100, 100]) ||
            !Matches(session.InputMetadata, "t", typeof(long), [1]) ||
            !Matches(session.InputMetadata, "y", typeof(long), [1]) ||
            !Matches(session.OutputMetadata, "noise_pred", typeof(float), [1, 3, 100, 100]))
            throw new InvalidDataException("Модель не соответствует ожидаемым входам x, t, y и выходу noise_pred размером [1, 3, 100, 100].");
    }
}
