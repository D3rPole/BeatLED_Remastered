using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace BeatLED_Remastered.Services
{
    /// <summary>
    /// What a mapper would do with the lights at one moment, as the trained model sees it. The arrays have one value per
    /// light group and are only valid until the next frame.
    /// </summary>
    /// <param name="Position">Sample of the moment.</param>
    /// <param name="Any">How likely any light changes, as log odds.</param>
    /// <param name="Spin">The same for the rings starting to turn.</param>
    /// <param name="Changes">The same for each group.</param>
    /// <param name="Levels">How bright each group is, 0..1.</param>
    /// <param name="Stays">Whether a group that changes now stays on instead of fading out, as log odds.</param>
    /// <param name="Colors">Place between the two colors of the song, -1..1.</param>
    public readonly record struct LightshowFrame(long Position, float Any, float Spin, ReadOnlyMemory<float> Changes,
        ReadOnlyMemory<float> Levels, ReadOnlyMemory<float> Stays, ReadOnlyMemory<float> Colors);

    /// <summary>
    /// The weights of a network that learned from handmade beatmaps when their lights change. It is a stack of
    /// convolutions over time (kernel 3, growing gaps) and hears about the last ten seconds. The same sound always gives
    /// the same lights. How mappers do it differs a lot, so the network also knows some styles, of which one is chosen.
    /// <para>
    /// Without the file <see cref="Load"/> gives null, and the lightshow keeps to its rules.
    /// </para>
    /// </summary>
    public sealed class LightshowModel
    {
        public const string FileName = "lightshow.model";
        private const uint Magic = 0x4D4C4C42; // "BLLM"
        private const int Version = 2;

        /// <param name="Gap">Frames between the three inputs.</param>
        /// <param name="Ahead">How many of them lie after the moment of the result.</param>
        internal sealed record Layer(int Gap, int Ahead, float[] Inputs, float[][] Scales, float[][] Offsets, float[] Mix, float[] MixOffsets);

        /// <summary>One network. They differ in how many frames of what comes they hear.</summary>
        /// <param name="Limits">Per style, from which values on any light, a group and the rings change.</param>
        internal sealed record Network(int Width, int Delay, float[] Means, float[] Factors, float[] First, float[] FirstOffsets,
            Layer[] Layers, float[] Last, float[][] LastOffsets, float[][] Limits);

        /// <summary>Of the model that decides about groups. Another one gives colors, see <see cref="LightshowPainter"/>.</summary>
        private const int GroupOutputs = 22;

        internal int OutputCount { get; }
        /// <summary>Those of <see cref="LightshowFeatures"/>, and for some painters what else the director knows.</summary>
        internal int InputCount { get; }

        /// <summary>The first one is for live music, each further one hears more of what comes.</summary>
        internal Network[] Networks { get; }
        public int NetworkCount => Networks.Length;
        public int StyleCount { get; }

        private static readonly Lazy<LightshowModel?> installed = new(() => Load(Path.Combine(AppContext.BaseDirectory, "Models", FileName)));
        /// <summary>The model that came with the app, null if there is none.</summary>
        public static LightshowModel? Installed => installed.Value;

        private LightshowModel(BinaryReader reader, int inputCount, int outputCount)
        {
            OutputCount = outputCount;
            if (reader.ReadUInt32() != Magic || reader.ReadInt32() != Version)
                throw new InvalidDataException("The lightshow model does not fit this version.");
            InputCount = reader.ReadInt32();
            if (InputCount != inputCount)
                throw new InvalidDataException("The lightshow model does not fit this version.");
            StyleCount = reader.ReadInt32();
            if (StyleCount is < 1 or > 1000)
                throw new InvalidDataException("The lightshow model is damaged.");
            int count = reader.ReadInt32();
            if (count is < 1 or > 10)
                throw new InvalidDataException("The lightshow model is damaged.");
            Networks = new Network[count];
            for (int i = 0; i < count; i++)
                Networks[i] = ReadNetwork(reader, inputCount, StyleCount, outputCount);
        }

        /// <summary>Reads a model, null if the file is missing or cannot be used.</summary>
        public static LightshowModel? Load(string path) => Load(path, GroupOutputs);

        internal static LightshowModel? Load(string path, int outputCount, int inputCount = LightshowFeatures.Count)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                return new LightshowModel(reader, inputCount, outputCount);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Console.WriteLine($"Lightshow model not loaded: {exception.Message}");
                return null;
            }
        }

        /// <summary>How much of what comes a network hears.</summary>
        public double GetAheadSeconds(int network) => (double)Networks[network].Delay / LightshowFeatures.FramesPerSecond;

        private static Network ReadNetwork(BinaryReader reader, int inputs, int styles, int outputs)
        {
            int width = reader.ReadInt32(), delay = reader.ReadInt32(), count = reader.ReadInt32();
            if (width is < 1 or > 4096 || count is < 1 or > 100)
                throw new InvalidDataException("The lightshow model is damaged.");
            float[] means = Read(inputs), factors = Read(inputs), first = Read(width * inputs), firstOffsets = Read(width);
            var layers = new Layer[count];
            for (int i = 0; i < count; i++)
            {
                int gap = reader.ReadInt32(), ahead = reader.ReadInt32();
                if (gap is < 1 or > 10000 || ahead < 0 || ahead > 2 * gap)
                    throw new InvalidDataException("The lightshow model is damaged.");
                layers[i] = new Layer(gap, ahead, Read(3 * width * width), ReadStyles(width), ReadStyles(width), Read(width * width), Read(width));
            }
            return new Network(width, delay, means, factors, first, firstOffsets, layers, Read(outputs * width), ReadStyles(outputs), ReadStyles(3));

            float[][] ReadStyles(int length) => [.. Enumerable.Range(0, styles).Select(_ => Read(length))];

            // Half the precision is enough and half the size.
            float[] Read(int length)
            {
                var halves = new Half[length];
                reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(halves.AsSpan()));
                return Array.ConvertAll(halves, value => (float)value);
            }
        }
    }

    /// <summary>
    /// Runs a <see cref="LightshowModel"/> on live music, frame by frame. Takes about ten milliseconds of computing
    /// per second of music. Not thread safe.
    /// </summary>
    public sealed class LightshowModelRunner
    {
        private readonly LightshowModel model;
        private readonly LightshowModel.Network network;
        private readonly int samplesPerFrame;
        /// <summary>Per layer the last inputs, as a ring of frames.</summary>
        private readonly float[][] past;
        private readonly int[] lengths;
        private readonly float[] input, outputs;
        private readonly float[] current, sums;
        private long frame;

        /// <summary>Which of the styles is used.</summary>
        public int Style { get; set { field = Math.Clamp(value, 0, model.StyleCount - 1); } }

        /// <summary>Raised while <see cref="Process"/> runs, in order.</summary>
        public event Action<LightshowFrame>? Frame;
        /// <summary>For models with other outputs: the plain numbers, only valid during the call.</summary>
        internal event Action<long, float[]>? Outputs;

        /// <param name="number">Number of the network, see <see cref="LightshowModel.GetAheadSeconds"/>.</param>
        public LightshowModelRunner(LightshowModel model, int sampleRate, int number)
        {
            this.model = model;
            input = new float[model.InputCount];
            outputs = new float[model.OutputCount];
            network = model.Networks[number];
            samplesPerFrame = sampleRate / (2 * LightshowFeatures.FramesPerSecond) * 2;
            lengths = Array.ConvertAll(network.Layers, layer => 2 * layer.Gap + 1);
            past = Array.ConvertAll(lengths, length => new float[length * network.Width]);
            current = new float[network.Width];
            sums = new float[network.Width];
        }

        /// <summary>From which values on any light, a group and the rings change. Styles are not equally busy.</summary>
        public (double Any, double Group, double Spin) Limits
        {
            get
            {
                float[] limits = network.Limits[Style];
                return (limits[0], limits[1], limits[2]);
            }
        }

        public void Process(long position, ReadOnlySpan<float> features)
        {
            int width = network.Width;
            for (int i = 0; i < input.Length; i++)
                input[i] = Math.Clamp((features[i] - network.Means[i]) * network.Factors[i], -5, 5);
            for (int i = 0; i < width; i++)
                current[i] = network.FirstOffsets[i] + Dot(network.First.AsSpan(i * input.Length, input.Length), input);

            for (int number = 0; number < network.Layers.Length; number++)
            {
                var layer = network.Layers[number];
                var ring = past[number];
                int length = lengths[number];
                current.CopyTo(Get(0));
                Span<float> oldest = Get(2 * layer.Gap), middle = Get(layer.Gap), newest = Get(0);
                var (scales, offsets) = (layer.Scales[Style], layer.Offsets[Style]);
                for (int i = 0; i < width; i++)
                {
                    int start = 3 * i * width;
                    float sum = Dot(layer.Inputs.AsSpan(start, width), oldest) + Dot(layer.Inputs.AsSpan(start + width, width), middle)
                        + Dot(layer.Inputs.AsSpan(start + 2 * width, width), newest);
                    sums[i] = Math.Max(sum * scales[i] + offsets[i], 0);
                }
                var passed = Get(layer.Ahead);
                for (int i = 0; i < width; i++)
                    current[i] = passed[i] + layer.MixOffsets[i] + Dot(layer.Mix.AsSpan(i * width, width), sums);

                Span<float> Get(int framesAgo) => ring.AsSpan((int)((frame + length - framesAgo) % length) * width, width);
            }

            for (int i = 0; i < width; i++)
                current[i] = Math.Max(current[i], 0);
            for (int i = 0; i < outputs.Length; i++)
                outputs[i] = network.LastOffsets[Style][i] + Dot(network.Last.AsSpan(i * width, width), current);
            frame++;
            if (frame > network.Delay)
                Outputs?.Invoke(position - (long)network.Delay * samplesPerFrame, outputs);
            if (Frame is null)
                return;
            for (int i = 17; i < outputs.Length; i++)
                outputs[i] = MathF.Tanh(outputs[i]);
            if (frame > network.Delay)
                Frame?.Invoke(new LightshowFrame(position - (long)network.Delay * samplesPerFrame, outputs[5], outputs[6], outputs.AsMemory(0, 5),
                    outputs.AsMemory(7, 5), outputs.AsMemory(12, 5), outputs.AsMemory(17, 5)));
        }

        /// <summary>From a library, as that is fast in debug builds too. A loop here takes more than ten times as long there.</summary>
        private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b) => TensorPrimitives.Dot(a, b);
    }
}
