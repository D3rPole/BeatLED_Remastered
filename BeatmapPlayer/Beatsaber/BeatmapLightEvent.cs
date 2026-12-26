using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BeatmapPlayer.Beatsaber
{
    // for reference
    // heck (or chroma) wiki https://github.com/Aeroluna/Heck/wiki/Events
    // bsmg mapping guide https://bsmg.wiki/mapping/map-format/lightshow.html#color-boost-events
    public class BeatmapLightEvent
    {
        public long Time;
        public BeatmapEventAction Action; // what Action is being done on the affected object
        public BeatmapEventType Type; // what is affected
        public float? FloatValue = null;
        public Color? Color; // when null default values will be used
        public int[]? LightIds; // if not null only Lights with those ids are affected
        public Gradient? Gradient;
        public EventColor EventColor;

        public int Value
        {
            get
            {
                return _value;
            }
            set
            {
                setAction(value);
                _value = value;
            }
        }

        private int _value;

        /// <summary>Makes a light shine, unlike events that turn one off or move lasers and rings.</summary>
        public bool SwitchesLightOn => (Action != BeatmapEventAction.OFF || Gradient is not null) && Type is
            BeatmapEventType.Light or BeatmapEventType.Light1 or BeatmapEventType.Light2 or BeatmapEventType.Light3 or
            BeatmapEventType.Light4 or BeatmapEventType.Light6 or BeatmapEventType.Light7 or
            BeatmapEventType.LightBpmChange or BeatmapEventType.Light11;

        // laser specific
        public bool? LockRotation;
        public float? LaserSpeed;
        public bool? LaserDirection;

        // ring specific
        public float? Rotation;
        public float? RingSpeed;
        public int? RingDirection;

        private void setAction(int action)
        {
            if (action == 0)
            {
                EventColor = EventColor.None;
                Action = BeatmapEventAction.OFF;
                return;
            }

            if (action >= 1 && action <= 4)
            {
                EventColor = EventColor.SECONDARY;
                Action = DecodeAction(action);
                return;
            }
            if (action >= 5 && action <= 8)
            {
                EventColor = EventColor.PRIMARY;
                Action = DecodeAction(action - 4);
                return;
            }
            if (action > 12)
            {
                return;
            }

            EventColor = EventColor.WHITE;
            Action = DecodeAction(action - 8);
        }

        private static BeatmapEventAction DecodeAction(int action) => action switch
        {
            1 => BeatmapEventAction.ON,
            2 => BeatmapEventAction.FLASH,
            3 => BeatmapEventAction.FADE,
            4 => BeatmapEventAction.TRANSITION,
            _ => BeatmapEventAction.OFF
        };

        public override string ToString()
        {
            string result = "BeatmapLightEvent@" + Time + "ms | Action: " + Action + " | Type: " + Type;
            if (Color != null)
            {
                result += " | Color override: " + Color;
            }
            return result;
        }

        public void WriteToConsole()
        {
            Console.Write($"BeatmapLightEvent@{Time}ms |");
            Color color = null;
            if(Color is null)
            {
                switch (EventColor)
                {
                    case EventColor.SECONDARY:
                        color = new Color(1, 0, 0);
                        break;
                    case EventColor.PRIMARY:
                        color = new Color(0, 0, 1);
                        break;
                    case EventColor.WHITE:
                        color = new Color(1, 1, 1);
                        break;
                    default:
                        break;
                }
            }
            else
            {
                color = Color;
            }
            if(color is not null)
            {
                Console.Write($"\u001b[38;2;{(byte)(color.R * 255)};{(byte)(color.G * 255)};{(byte)(color.B * 255)}m");
            }
            Console.Write($" ███ \x1b[0m");
            Console.Write($"| Action: {Action} | Type: {Type}\n");
        }
    }

    public class Gradient
    {
        public long Duration;
        public Color StartColor = new();
        public Color EndColor = new();
        public string Easing = "easeLinear"; // Type of easing in colors https://easings.net/ for reference
        public string LerpType = "RGB"; // Type of color interpolation, alternative to RGB is HSV for example
    }
    public enum BeatmapEventAction
    {
        OFF,
        ON,
        FADE,
        FLASH,
        TRANSITION
    }

    public enum EventColor
    {
        None,
        PRIMARY,
        SECONDARY,
        WHITE
    }
    public enum BeatmapEventType
    {
        Light = 0,
        Light1 = 1,
        Light2 = 2,
        Light3 = 3,
        Light4 = 4,
        ColorBoost = 5,
        Light6 = 6,
        Light7 = 7, 
        RingRotation = 8,
        RingZoom = 9,
        LightBpmChange = 10,
        Light11 = 11,
        LightRotationLeft = 12,
        LightRotationRight = 13,
        EarlyLaneRotation= 14,
        LateLaneRotation = 15,
        Value1 = 16,
        Value2 = 17,
        Value3 = 18,
        Value4 = 19,
        Special1 = 40,
        Special2 = 41,
        Special3 = 42,
        Special4 = 43,
        BPMChange = 100
    }

}
