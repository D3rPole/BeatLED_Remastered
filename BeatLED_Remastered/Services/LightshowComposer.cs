using System.Numerics;
using System.Runtime.InteropServices;

namespace BeatLED_Remastered.Services
{
    /// <summary>What a group of lights does from one moment on, as <see cref="LightshowComposer"/> decided it.</summary>
    /// <param name="Slots">Which eighths of the group are meant, one bit each. The first bit is the start of the group.</param>
    /// <param name="From">Color of the first of them, see <see cref="ComposerModel.GetColor"/>.</param>
    /// <param name="To">Color of the last of them, the others lie between.</param>
    /// <param name="Brightness">0 dim, 1 usual, 2 bright.</param>
    /// <param name="IsAlone">The other eighths go dark.</param>
    public readonly record struct ComposedEvent(byte Slots, ComposedKind Kind, byte From, byte To, byte Brightness, bool IsAlone)
    {
        public static readonly ComposedEvent AllOff = new(0xFF, ComposedKind.Off, 0, 0, 0, false);
    }

    /// <summary>What a show of the <see cref="LightshowComposer"/> should be like. The network learned these numbers from each beatmap.</summary>
    /// <param name="SingleLights">Share of the events that light only a part of a group.</param>
    /// <param name="OwnColors">Share of the events with a color of their own.</param>
    /// <param name="PerMinute">Moments per minute at which something lights up.</param>
    /// <param name="ColorCount">Different colors within ten seconds.</param>
    /// <param name="White">Share of white.</param>
    /// <param name="Staying">Share of the events after which the light stays on.</param>
    /// <param name="GroupsAtOnce">How many groups light up together.</param>
    /// <param name="Repeating">Share of the events that light the same lights as a bar before.</param>
    public sealed record ComposerStyle(double SingleLights = 0.65, double OwnColors = 1, double PerMinute = 500, double ColorCount = 4,
        double White = 0.08, double Staying = 0.35, double GroupsAtOnce = 2, double Repeating = 0.6);

    public enum ComposedKind : byte { Off, QuickFade, Fade, LongFade, Hold, Flash }

    /// <summary>
    /// The weights of the big network that writes a whole lightshow: every 40 ms and for each group whether something
    /// happens, on which of its lights, how, and in which color. It learned from handmade beatmaps that light single
    /// lights in their own colors.
    /// <para>
    /// Unlike <see cref="LightshowModel"/> it writes like a language model: it hears the music, reads what it has written
    /// so far, above all at the same place of the last bars, and draws the next event from the likely ones. So one song
    /// gets another show each time.
    /// </para>
    /// </summary>
    public sealed class ComposerModel
    {
        public const string FileName = "composer.model";
        private const uint Magic = 0x434C4C42; // "BLLC"
        private const int Version = 1;

        public const int Groups = LightshowDirector.GroupCount, Slots = 8, Kinds = 6, Colors = 33, White = Colors - 1, Levels = 3;
        /// <summary>One event as inputs of the network: slots, kind, both colors, brightness, whether it is alone.</summary>
        internal const int EventInputs = Slots + Kinds + 2 * Colors + Levels + 1;
        internal const int Inputs = 2 * LightshowFeatures.Count, StateInputs = Groups * (Colors + 1), WishInputs = 13;
        /// <summary>Looks at the bar before, two and four bars before, each time also right before and after that place.</summary>
        internal const int Looks = 9;
        private const int Hues = 16;

        /// <summary>A matrix with one row per output, or with <see cref="ByInput"/> one row per input.</summary>
        internal sealed record Matrix(int Rows, int Columns, float[] Values)
        {
            public Matrix ByInput()
            {
                var turned = new float[Values.Length];
                for (int row = 0; row < Rows; row++)
                    for (int column = 0; column < Columns; column++)
                        turned[column * Rows + row] = Values[row * Columns + column];
                return new Matrix(Columns, Rows, turned);
            }
        }
        internal sealed record Linear(Matrix Weights, float[] Offsets);
        internal sealed record Layer(int Gap, int Ahead, Matrix Inputs, float[] Offsets, Linear Mix);
        internal sealed record Network(int Delay, float[] Means, float[] Factors, Linear First, Layer[] Hearing, Linear Heard, Matrix Last, Matrix[] Earlier,
            Linear State, Linear Wish, Layer[] Writing, Linear Written, Matrix GroupNames, Matrix[] OtherGroups, Linear[] Thoughts, Linear[] Answers,
            Matrix KindNames, Matrix SlotNames, Matrix ColorNames, Linear Spin);

        /// <summary>Those that hear more of what comes are last. Each needs its look-ahead, there is none for live music yet.</summary>
        internal Network[] Networks { get; }
        public int NetworkCount => Networks.Length;
        public double GetAheadSeconds(int network) => 2.0 * (Networks[network].Delay + 1) / LightshowFeatures.FramesPerSecond;

        private static readonly string InstalledPath = Path.Combine(AppContext.BaseDirectory, "Models", FileName);
        private static readonly Lazy<ComposerModel?> installed = new(() => Load(InstalledPath));
        /// <summary>Look-ahead in seconds from which on the model of the app can be used, a little more than it needs.</summary>
        public const double MinLookAheadSeconds = 9.5;
        /// <summary>Whether the file is there. Loading it takes a moment.</summary>
        public static bool IsInstalled { get; } = File.Exists(InstalledPath);
        /// <summary>The model that came with the app, null if there is none.</summary>
        public static ComposerModel? Installed => installed.Value;

        private ComposerModel(BinaryReader reader)
        {
            if (reader.ReadUInt32() != Magic || reader.ReadInt32() != Version)
                throw new InvalidDataException("The composer model does not fit this version.");
            int count = reader.ReadInt32();
            if (count is < 1 or > 10)
                throw new InvalidDataException("The composer model is damaged.");
            Networks = new Network[count];
            for (int i = 0; i < count; i++)
                Networks[i] = ReadNetwork(reader);
        }

        /// <summary>Reads a model, null if the file is missing or cannot be used.</summary>
        public static ComposerModel? Load(string path)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                using var reader = new BinaryReader(new BufferedStream(File.OpenRead(path), 1 << 20));
                return new ComposerModel(reader);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Console.WriteLine($"Composer model not loaded: {exception.Message}");
                return null;
            }
        }

        /// <summary>One of the colors of the network: 16 full hues, the same ones pale, and white.</summary>
        public static (double R, double G, double B) GetColor(int number)
        {
            if (number >= 2 * Hues)
                return (1, 1, 1);
            double hue = number % Hues * 6.0 / Hues, saturation = number < Hues ? 1 : 0.55;
            return (Part(5), Part(3), Part(1));

            double Part(int n)
            {
                double k = (n + hue) % 6;
                return 1 - saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1);
            }
        }

        private static Network ReadNetwork(BinaryReader reader)
        {
            int delay = reader.ReadInt32();
            return new Network(delay, ReadFloats(Inputs), ReadFloats(Inputs), ReadLinear(), ReadLayers(), ReadLinear(),
                ReadMatrix().ByInput(), ReadMatrices(Looks, true), ReadLinear(), ReadLinear(), ReadLayers(), ReadLinear(),
                ReadMatrix(), ReadMatrices(Groups, true), ReadLinears(4), ReadLinears(4), ReadMatrix(), ReadMatrix().ByInput(), ReadMatrix(), ReadLinear());

            Matrix[] ReadMatrices(int count, bool byInput) => [.. Enumerable.Range(0, count).Select(_ => byInput ? ReadMatrix().ByInput() : ReadMatrix())];
            Linear[] ReadLinears(int count) => [.. Enumerable.Range(0, count).Select(_ => ReadLinear())];
            Linear ReadLinear()
            {
                var weights = ReadMatrix();
                return new Linear(weights, ReadFloats(weights.Rows));
            }
            Layer[] ReadLayers()
            {
                int count = reader.ReadInt32();
                if (count is < 1 or > 100)
                    throw new InvalidDataException("The composer model is damaged.");
                var layers = new Layer[count];
                for (int i = 0; i < count; i++)
                {
                    int gap = reader.ReadInt32(), ahead = reader.ReadInt32();
                    if (gap is < 1 or > 10000 || ahead < 0 || ahead > 2 * gap)
                        throw new InvalidDataException("The composer model is damaged.");
                    var inputs = ReadMatrix();
                    layers[i] = new Layer(gap, ahead, inputs, ReadFloats(inputs.Rows), ReadLinear());
                }
                return layers;
            }

            // Eight bits per weight, with a scale for each row.
            Matrix ReadMatrix()
            {
                int rows = reader.ReadInt32(), columns = reader.ReadInt32();
                if (rows is < 1 or > 10000 || columns is < 1 or > 10000)
                    throw new InvalidDataException("The composer model is damaged.");
                var scales = ReadFloats(rows);
                var steps = new sbyte[rows * columns];
                reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(steps.AsSpan()));
                var values = new float[steps.Length];
                for (int i = 0; i < values.Length; i++)
                    values[i] = steps[i] * scales[i / columns];
                return new Matrix(rows, columns, values);
            }

            float[] ReadFloats(int length)
            {
                var values = new float[length];
                reader.BaseStream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
                return values;
            }
        }
    }

    /// <summary>Writes a show with a <see cref="ComposerModel"/>, step by step. Not thread safe.</summary>
    public sealed class LightshowComposer
    {
        private const int FeatureFrames = 2;
        private const double StepSeconds = (double)FeatureFrames / LightshowFeatures.FramesPerSecond;
        private const int MinBar = 20, MaxBar = 150, UsualBar = 50; // steps
        private const int Memory = 1024; // steps, a power of two and more than four bars
        /// <summary>Colors used lately are forgotten by half in 200 steps.</summary>
        private static readonly float ColorMemory = MathF.Pow(0.5f, 1 / 200f);

        /// <summary>Shares of the last seconds above which <see cref="Balancing"/> starts.</summary>
        private const float MaxColorShare = 0.3f, MaxWhiteShare = 0.1f, MaxStayingShare = 0.4f, MaxGroupShare = 0.35f;

        private static readonly int[] BarsBack = [1, 2, 4];

        private readonly ComposerModel.Network network;
        private readonly Random random;
        private readonly int samplesPerStep;
        private readonly float[] features = new float[ComposerModel.Inputs];
        private bool isHalf;
        private long firstPosition;
        private long heardSteps, step;
        private readonly Stack hearing, writing;
        private readonly int[] bars = new int[Memory];
        private readonly ComposedEvent[] written = new ComposedEvent[Memory * ComposerModel.Groups];
        private readonly float[] usedColors = new float[ComposerModel.Groups * ComposerModel.Colors], sinceEvent = new float[ComposerModel.Groups];
        private readonly float[] state = new float[ComposerModel.StateInputs], wishes = new float[ComposerModel.WishInputs];
        /// <summary>Same as the used colors but for all groups, and how much of it stayed on.</summary>
        private readonly float[] balance = new float[ComposerModel.Colors];
        /// <summary>Added to the log odds of any event.</summary>
        private double eagerness;
        private float momentCount, darkSeconds;
        private float stayed, balanceSum, wholeGroups, mostWhole;
        private readonly float[] groupCounts = new float[ComposerModel.Groups];
        private double mostTogether;
        private int litNow;
        private readonly bool[] isLit = new bool[ComposerModel.Groups];
        private readonly float[] thought, others, answer = new float[256];

        /// <summary>
        /// How surprising the show may be: 1 draws like the mappers, less keeps to the likeliest. First for whether
        /// something happens, then for what.
        /// </summary>
        public double EventTemperature { get; set; } = 0.8;
        public double ChoiceTemperature { get; set; } = 0.8;
        /// <summary>
        /// Reading only its own show, the network gets stuck: one color, or lights that just stay on. So colors that make
        /// up more than their share of the last seconds become less likely, and so does staying on.
        /// </summary>
        public double Balancing { get; set; } = 10;
        /// <summary>
        /// Moments per minute at which something should light up, 0 to leave it to the network. It is only pushed towards
        /// that: which moments those are stays its choice.
        /// </summary>
        public double Pace { get; set; }

        /// <summary>Events of one moment, one per group. Slots is 0 where nothing happens. Only valid during the call.</summary>
        public delegate void WrittenHandler(long position, ReadOnlySpan<ComposedEvent> events, bool spins);
        public event WrittenHandler? Written;

        /// <summary>For tests: the log odds of an event for each group, called before <see cref="Written"/>.</summary>
        internal Action<float[]>? Odds;
        private readonly float[] odds = new float[ComposerModel.Groups + 1];

        /// <param name="number">Number of the network, see <see cref="ComposerModel.GetAheadSeconds"/>.</param>
        public LightshowComposer(ComposerModel model, int sampleRate, int number, Random random)
        {
            network = model.Networks[number];
            this.random = random;
            samplesPerStep = sampleRate / (2 * LightshowFeatures.FramesPerSecond) * 2 * FeatureFrames;
            hearing = new Stack(network.Hearing);
            writing = new Stack(network.Writing);
            thought = new float[network.Written.Weights.Rows];
            others = new float[thought.Length];
            Array.Fill(sinceEvent, 9);
            SetGroups([0, 1, 2, 3, 4]);
            SetStyle(new ComposerStyle());
        }

        /// <summary>Goes on as if a new song began, though it knows the music so far.</summary>
        /// <param name="forgetsColors">Picks new colors too.</param>
        public void StartPart(ComposerStyle style, bool forgetsColors)
        {
            SetStyle(style);
            Array.Clear(written);
            writing.Clear();
            if (forgetsColors)
            {
                Array.Clear(usedColors);
                // The next ones should not be the last ones.
                for (int i = 0; i < balance.Length; i++)
                    balance[i] *= 2;
            }
        }

        /// <summary>What the show should be like from now on.</summary>
        public void SetStyle(ComposerStyle style)
        {
            mostTogether = style.GroupsAtOnce;
            mostWhole = (float)(1 - style.SingleLights);
            wishes[5] = (float)(2 * style.SingleLights - 1);
            wishes[6] = (float)(2 * style.OwnColors - 1);
            wishes[7] = (float)Math.Clamp(Math.Log2(Math.Max(style.PerMinute, 30) / 250), -2, 2);
            wishes[8] = (float)(Math.Log2(Math.Max(style.ColorCount, 1)) / 1.5 - 1);
            wishes[9] = (float)(2 * style.White - 1);
            wishes[10] = (float)(2 * style.Staying - 1);
            wishes[11] = (float)(style.GroupsAtOnce - 2);
            wishes[12] = (float)(2 * style.Repeating - 1);
        }

        /// <summary>Writes only for these groups.</summary>
        public void SetGroups(ReadOnlySpan<int> groups)
        {
            for (int i = 0; i < ComposerModel.Groups; i++)
                wishes[i] = groups.Contains(i) ? 1 : 0;
        }

        /// <summary>Takes one frame of <see cref="LightshowFeatures"/>.</summary>
        public void Process(long position, ReadOnlySpan<float> values)
        {
            int start = isHalf ? LightshowFeatures.Count : 0;
            for (int i = 0; i < LightshowFeatures.Count; i++)
                features[start + i] = Math.Clamp((values[i] - network.Means[start + i]) * network.Factors[start + i], -5, 5);
            if (heardSteps == 0 && !isHalf)
                firstPosition = position;
            isHalf = !isHalf;
            if (isHalf)
                return;

            double bpm = 140 * Math.Pow(2, values[LightshowFeatures.TempoIndex]);
            bars[heardSteps % Memory] = values[LightshowFeatures.HasTempoIndex] > 0.5
                ? (int)Math.Clamp(Math.Round(240 / Math.Max(bpm, 40) / StepSeconds), MinBar, MaxBar) : UsualBar;

            Multiply(network.First, features, hearing.Values);
            hearing.Process();
            if (++heardSteps <= network.Delay)
                return;
            Write();
            step++;
        }

        private void Write()
        {
            // What is known before this step.
            for (int i = 0; i < hearing.Values.Length; i++)
                hearing.Values[i] = Math.Max(hearing.Values[i], 0);
            var values = writing.Values;
            Multiply(network.Heard, hearing.Values, values);
            AddEvents(network.Last, step - 1, values);
            int bar = bars[step % Memory], look = 0;
            foreach (int count in BarsBack)
            {
                for (int beside = -1; beside <= 1; beside++)
                    AddEvents(network.Earlier[look++], step - count * bar + beside, values);
            }
            FillState();
            AddProduct(network.State, state, values);
            AddProduct(network.Wish, wishes, values);
            writing.Process();
            for (int i = 0; i < values.Length; i++)
                values[i] = Math.Max(values[i], 0);
            Multiply(network.Written, values, thought);

            bool spins = Draw(network.Spin, thought, out odds[ComposerModel.Groups]);
            var now = written.AsSpan((int)(step % Memory) * ComposerModel.Groups, ComposerModel.Groups);
            Array.Clear(others);
            litNow = 0;
            eagerness = 0;
            if (Pace > 0)
            {
                // Forgotten by half in eight seconds, so a steady pace adds up to about eleven and a half seconds of it.
                double usual = Pace / 60 * StepSeconds / (1 - ColorMemory);
                eagerness = Math.Clamp(1.2 * Math.Log((usual + 1) / (momentCount + 1)), -2, 2) + Math.Clamp(3 * (darkSeconds - 60 / Pace * 2), 0, 8);
            }
            for (int group = 0; group < ComposerModel.Groups; group++)
            {
                now[group] = wishes[group] > 0 ? Decide(group) : default;
                if (now[group].Slots != 0 && now[group].Kind != ComposedKind.Off)
                    litNow++;
                if (now[group].Slots != 0)
                    AddEvent(network.OtherGroups[group], 0, now[group], others);
            }
            Remember(now);
            Odds?.Invoke(odds);
            Written?.Invoke(firstPosition + step * samplesPerStep + samplesPerStep / 4, now, spins);
        }

        private ComposedEvent Decide(int group)
        {
            int width = thought.Length;
            Span<float> mind = stackalloc float[width], part = stackalloc float[width];
            for (int i = 0; i < width; i++)
                mind[i] = Math.Max(thought[i] + network.GroupNames.Values[group * width + i] + others[i], 0);

            Think(0, mind, part);
            Multiply(network.Answers[0], mind, answer);
            odds[group] = answer[0];
            if (random.NextDouble() >= 1 / (1 + Math.Exp(-(answer[0] + eagerness + GetImpatience(group) - GetCrowding(group)) / EventTemperature)))
                return default;
            float tooLong = (float)Balancing * Math.Max(stayed / Math.Max(balanceSum, 3) - MaxStayingShare, 0);
            answer[1 + (int)ComposedKind.Hold] -= tooLong;
            answer[1 + (int)ComposedKind.Flash] -= tooLong;
            int kind = Pick(answer.AsSpan(1, ComposerModel.Kinds));

            Add(network.KindNames, kind, mind);
            Think(1, mind, part);
            Multiply(network.Answers[1], mind, answer);
            if (kind != (int)ComposedKind.Off)
                answer[0xFF] -= (float)Balancing * Math.Max(wholeGroups / Math.Max(balanceSum, 3) - mostWhole, 0) * 2.5f;
            answer[0] = float.NegativeInfinity; // an event without lights is none
            int slots = Pick(answer.AsSpan(0, 256));
            if (kind == (int)ComposedKind.Off)
                return new ComposedEvent((byte)slots, ComposedKind.Off, 0, 0, 0, false);

            for (int slot = 0; slot < ComposerModel.Slots; slot++)
            {
                if ((slots >> slot & 1) != 0)
                    Add(network.SlotNames, slot, mind);
            }
            Think(2, mind, part);
            Multiply(network.Answers[2], mind, answer);
            Balance();
            int from = Pick(answer.AsSpan(0, ComposerModel.Colors));

            Add(network.ColorNames, from, mind);
            Think(3, mind, part);
            Multiply(network.Answers[3], mind, answer);
            Balance();
            int to = Pick(answer.AsSpan(0, ComposerModel.Colors));
            int brightness = Pick(answer.AsSpan(ComposerModel.Colors, ComposerModel.Levels));
            bool isAlone = answer[ComposerModel.Colors + ComposerModel.Levels] > 0;
            return new ComposedEvent((byte)slots, (ComposedKind)kind, (byte)from, (byte)to, (byte)brightness, isAlone);
        }

        private void Balance()
        {
            for (int i = 0; i < balance.Length; i++)
            {
                double most = i == ComposerModel.White ? MaxWhiteShare : MaxColorShare;
                answer[i] -= (float)(Balancing * Math.Max(balance[i] / Math.Max(balanceSum, 3) - most, 0));
            }
        }

        /// <summary>Lights that are on for long want to change.</summary>
        private double GetImpatience(int group) => isLit[group] ? Math.Clamp(sinceEvent[group] - 1.5, 0, 6) * 0.5 : 0;

        /// <summary>
        /// All groups at once is the easiest way to be right, so there would be little else. Once the first group of a moment
        /// is found the others join less readily, if there were too many together lately, and groups that are used the most
        /// leave room for the others.
        /// </summary>
        private double GetCrowding(int group)
        {
            double together = litNow == 0 ? 0 : Math.Max(balanceSum / Math.Max(momentCount, 1) - mostTogether, 0);
            double share = groupCounts[group] / Math.Max(balanceSum, 8);
            return Balancing * (0.4 * together + Math.Max(share - MaxGroupShare, 0));
        }

        private void Think(int number, Span<float> mind, Span<float> part)
        {
            Multiply(network.Thoughts[number], mind, part);
            for (int i = 0; i < mind.Length; i++)
                mind[i] += Math.Max(part[i], 0);
        }

        private bool Draw(ComposerModel.Linear question, ReadOnlySpan<float> mind, out float result)
        {
            result = question.Offsets[0] + Dot(question.Weights.Values, mind);
            return random.NextDouble() < 1 / (1 + Math.Exp(-result / EventTemperature));
        }

        /// <summary>Draws one of the choices. Those far less likely than the best one are left out.</summary>
        private int Pick(ReadOnlySpan<float> chances)
        {
            const double leastShare = 0.05;
            float best = float.NegativeInfinity;
            foreach (float chance in chances)
                best = Math.Max(best, chance);
            Span<double> shares = stackalloc double[chances.Length];
            double sum = 0;
            for (int i = 0; i < chances.Length; i++)
            {
                double share = Math.Exp((chances[i] - best) / ChoiceTemperature);
                sum += shares[i] = share < leastShare ? 0 : share;
            }
            double at = random.NextDouble() * sum;
            int last = 0;
            for (int i = 0; i < shares.Length; i++)
            {
                if (shares[i] == 0)
                    continue;
                last = i;
                if ((at -= shares[i]) < 0)
                    break;
            }
            return last;
        }

        private void FillState()
        {
            const int length = ComposerModel.Colors + 1;
            for (int group = 0; group < ComposerModel.Groups; group++)
            {
                var used = usedColors.AsSpan(group * ComposerModel.Colors, ComposerModel.Colors);
                float sum = 0;
                foreach (float value in used)
                    sum += value;
                for (int i = 0; i < used.Length; i++)
                    state[group * length + i] = used[i] / Math.Max(sum, 1);
                state[group * length + ComposerModel.Colors] = Math.Min(sinceEvent[group], 8) / 4 - 1;
            }
        }

        private void Remember(ReadOnlySpan<ComposedEvent> events)
        {
            for (int i = 0; i < usedColors.Length; i++)
                usedColors[i] *= ColorMemory;
            for (int i = 0; i < balance.Length; i++)
                balance[i] *= ColorMemory;
            balanceSum *= ColorMemory;
            stayed *= ColorMemory;
            momentCount *= ColorMemory;
            darkSeconds += (float)StepSeconds;
            wholeGroups *= ColorMemory;
            bool isMoment = false;
            for (int group = 0; group < events.Length; group++)
            {
                sinceEvent[group] += (float)StepSeconds;
                groupCounts[group] *= ColorMemory;
                if (events[group].Slots == 0)
                    continue;
                sinceEvent[group] = 0;
                isLit[group] = events[group].Kind is ComposedKind.Hold or ComposedKind.Flash || isLit[group] && events[group].Slots != 0xFF;
                if (events[group].Kind == ComposedKind.Off)
                    continue;
                usedColors[group * ComposerModel.Colors + events[group].From] += 0.5f;
                usedColors[group * ComposerModel.Colors + events[group].To] += 0.5f;
                balance[events[group].From] += 0.5f;
                balance[events[group].To] += 0.5f;
                balanceSum++;
                groupCounts[group]++;
                isMoment = true;
                if (events[group].Slots == 0xFF)
                    wholeGroups++;
                if (events[group].Kind is ComposedKind.Hold or ComposedKind.Flash)
                    stayed++;
            }
            if (isMoment)
                (momentCount, darkSeconds) = (momentCount + 1, 0);
        }

        private void AddEvents(ComposerModel.Matrix weights, long at, Span<float> sums)
        {
            if (at < 0)
                return;
            for (int group = 0; group < ComposerModel.Groups; group++)
            {
                var past = written[(at % Memory) * ComposerModel.Groups + group];
                if (past.Slots != 0)
                    AddEvent(weights, group * ComposerModel.EventInputs, past, sums);
            }
        }

        private static void AddEvent(ComposerModel.Matrix weights, int first, ComposedEvent value, Span<float> sums)
        {
            for (int slot = 0; slot < ComposerModel.Slots; slot++)
            {
                if ((value.Slots >> slot & 1) != 0)
                    Add(weights, first + slot, sums);
            }
            first += ComposerModel.Slots;
            Add(weights, first + (int)value.Kind, sums);
            if (value.Kind == ComposedKind.Off)
                return;
            first += ComposerModel.Kinds;
            Add(weights, first + value.From, sums);
            Add(weights, first + ComposerModel.Colors + value.To, sums);
            first += 2 * ComposerModel.Colors;
            Add(weights, first + value.Brightness, sums);
            if (value.IsAlone)
                Add(weights, first + ComposerModel.Levels, sums);
        }

        #region Calculating

        /// <summary>Convolutions over time, one after the other, each with the last inputs as a ring of steps.</summary>
        private sealed class Stack
        {
            private readonly ComposerModel.Layer[] layers;
            private readonly float[][] past;
            private readonly float[] sums;
            private long time;

            /// <summary>Input before and output after <see cref="Process"/>.</summary>
            public float[] Values { get; }

            public Stack(ComposerModel.Layer[] layers)
            {
                this.layers = layers;
                int width = layers[0].Inputs.Rows;
                Values = new float[width];
                sums = new float[width];
                past = Array.ConvertAll(layers, layer => new float[(2 * layer.Gap + 1) * width]);
            }

            public void Clear() => Array.ForEach(past, Array.Clear);

            public void Process()
            {
                int width = Values.Length;
                for (int number = 0; number < layers.Length; number++)
                {
                    var layer = layers[number];
                    var ring = past[number];
                    int length = 2 * layer.Gap + 1;
                    Values.CopyTo(Get(0));
                    Span<float> oldest = Get(2 * layer.Gap), middle = Get(layer.Gap), newest = Get(0);
                    var weights = layer.Inputs.Values.AsSpan();
                    for (int i = 0; i < width; i++)
                    {
                        var row = weights.Slice(3 * i * width, 3 * width);
                        sums[i] = Math.Max(layer.Offsets[i] + Dot(row[..width], oldest) + Dot(row.Slice(width, width), middle) + Dot(row[(2 * width)..], newest), 0);
                    }
                    Get(layer.Ahead).CopyTo(Values);
                    AddProduct(layer.Mix, sums, Values);

                    Span<float> Get(int stepsAgo) => ring.AsSpan((int)((time + length - stepsAgo) % length) * width, width);
                }
                time++;
            }
        }

        private static void Multiply(ComposerModel.Linear linear, ReadOnlySpan<float> input, Span<float> output)
        {
            output.Clear();
            AddProduct(linear, input, output);
        }

        private static void AddProduct(ComposerModel.Linear linear, ReadOnlySpan<float> input, Span<float> output)
        {
            int columns = linear.Weights.Columns;
            for (int row = 0; row < linear.Weights.Rows; row++)
                output[row] += linear.Offsets[row] + Dot(linear.Weights.Values.AsSpan(row * columns, columns), input);
        }

        private static void Add(ComposerModel.Matrix matrix, int row, Span<float> sums)
        {
            var values = matrix.Values.AsSpan(row * matrix.Columns, matrix.Columns);
            int i = 0;
            for (; i <= values.Length - Vector<float>.Count; i += Vector<float>.Count)
                (new Vector<float>(values[i..]) + new Vector<float>(sums[i..])).CopyTo(sums[i..]);
            for (; i < values.Length; i++)
                sums[i] += values[i];
        }

        private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
        {
            var sum = Vector<float>.Zero;
            int i = 0;
            for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
                sum += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
            float result = Vector.Sum(sum);
            for (; i < a.Length; i++)
                result += a[i] * b[i];
            return result;
        }

        #endregion
    }
}
