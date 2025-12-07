namespace BeatLED_Remastered.Connectivity.WLED
{
    /* Structure of WLED configuration file
     * https://wledhost/cfg.json
     */
    public class CFG
    {
        public ID id { get; set; }
        public HW hw { get; set; }
        public IF @if { get; set; }
    }

    public class ID
    {
        public string mdns { get; set; }
        public string name { get; set; }
        public string inv { get; set; }
    }

    public class HW
    {
        public LED led { get; set; }
    }

    public class LED
    {
        public uint total { get; set; }
        public int maxpwr { get; set; }
    }

    public class IF
    {
        public SYNC sync { get; set; }
    }

    public class SYNC
    {
        public ushort port0 { get; set; }
        public ushort port1 { get; set; }
    }
}
