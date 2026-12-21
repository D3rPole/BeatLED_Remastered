namespace BeatLED_Remastered.Connectivity.WLED
{
    public class Preset
    {
        public bool on { get; set; }
        public byte bri { get; set; }
        public List<PrSegment> seg { get; set; }
    }

    public class PrSegment
    {
        public int id { get; set; }
        public int start { get; set; }
        public int stop { get; set; }
        public bool rev { get; set; }
        public bool mi { get; set; }
    }
}
