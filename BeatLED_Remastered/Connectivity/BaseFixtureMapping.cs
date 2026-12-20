using BeatmapPlayer.Beatsaber;
using MudBlazor.Extensions.Helper;
using Nextended.Core.Contracts;
using System.Text.Json.Serialization;

namespace BeatLED_Remastered.Connectivity
{
    public abstract class BaseFixtureMapping
    {
        public BeatmapEventType beatmapEventType { get; set; }
        public int StartIndex { get; set; }
        public int EndIndex { get; set; }
        public int Length => EndIndex - StartIndex;
        public bool Reverse { get; set; }
        public bool Mirror { get; set; }
        [JsonIgnore]
        public virtual string Name { get; }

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
