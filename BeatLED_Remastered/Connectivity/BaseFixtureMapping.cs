using BeatmapPlayer.Beatsaber;
using BeatLED_Remastered.Lighting;
using BeatLED_Remastered.Services;
using System.Diagnostics;
using MudBlazor.Extensions.Helper;
using Nextended.Core.Contracts;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public abstract class BaseFixtureMapping
    {
        /// <summary>Identity of the stored mapping (database key).</summary>
        public Guid Id { get; set; } = Guid.NewGuid();
        public BeatmapEventType beatmapEventType { get; set; }
        public int StartIndex { get; set; }
        public int EndIndex { get; set; }
        public int Length => EndIndex - StartIndex;
        public bool Reverse { get; set; }
        public bool Mirror { get; set; }

        /// <summary>
        /// When set, the mapping follows this device segment: range, reverse and mirror are taken from it
        /// (see <see cref="SyncWithSegment"/>), so edits on the Devices page carry over to the mapping.
        /// </summary>
        public Guid? SegmentId { get; set; }

        [JsonIgnore]
        public virtual string Name { get; }

        /// <summary>
        /// The card component editing this mapping in the Configurator, derived from
        /// FixtureMapperPositionBase&lt;TMapping&gt; for the concrete mapping type.
        /// </summary>
        [JsonIgnore]
        [Newtonsoft.Json.JsonIgnore]
        public abstract Type PositionComponent { get; }

        /// <summary>
        /// Called once per rendered frame before <see cref="GetColor"/>, for mappings that animate
        /// (laser rotation, ring motion). It can be called from several device loops in the same frame,
        /// so animations should advance by elapsed time (<see cref="ConsumeElapsedSeconds"/>), not per call.
        /// </summary>
        public virtual void PrepareFrame(BaseFixture fixture, BeatmapService beatmapService) { }

        /// <summary>
        /// Color of the fixture at <paramref name="position"/> along this mapping, from 0 (start) to 1 (end).
        /// Reverse and mirror are already applied by the renderer, so implementations only describe the look
        /// along a plain strip. Return null to leave the LED untouched.
        /// </summary>
        public abstract RGB? GetColor(BaseFixture fixture, double position);

        private readonly object clockLock = new();
        private long lastClockTimestamp;

        /// <summary>Seconds since the previous call (0 on the first), capped so a long pause does not jump.</summary>
        protected double ConsumeElapsedSeconds()
        {
            lock (clockLock)
            {
                long now = Stopwatch.GetTimestamp();
                double elapsed = lastClockTimestamp == 0 ? 0 : (now - lastClockTimestamp) / (double)Stopwatch.Frequency;
                lastClockTimestamp = now;
                return Math.Min(elapsed, 0.25);
            }
        }

        public void LinkToSegment(Segment segment)
        {
            SegmentId = segment.Id;
            CopyFromSegment(segment);
        }

        public void Unlink()
        {
            SegmentId = null;
        }

        /// <summary>The linked segment, or null when not linked or when the segment no longer exists.</summary>
        public Segment? FindLinkedSegment(IEnumerable<Segment>? segments)
        {
            if (SegmentId is not { } id || segments is null)
                return null;
            return segments.FirstOrDefault(segment => segment.Id == id);
        }

        /// <summary>
        /// Updates range, reverse and mirror from the linked segment. When the segment was removed,
        /// the last known values are kept. Returns false in that case.
        /// </summary>
        public bool SyncWithSegment(IEnumerable<Segment>? segments)
        {
            if (SegmentId is null)
                return true;
            var segment = FindLinkedSegment(segments);
            if (segment is null)
                return false;
            CopyFromSegment(segment);
            return true;
        }

        private void CopyFromSegment(Segment segment)
        {
            StartIndex = segment.Start;
            EndIndex = segment.Stop;
            Reverse = segment.Reverse;
            Mirror = segment.Mirror;
        }

        [JsonIgnore]
        public IRange<int> Range
        {
            get
            {
                return new MudExRange<int>(StartIndex, EndIndex);
            }
            set
            {
                StartIndex = value.Start;
                EndIndex = value.End;
            }
        } 
    }
}
