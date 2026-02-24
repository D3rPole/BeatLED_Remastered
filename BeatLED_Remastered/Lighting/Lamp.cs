using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public class Lamp
    {
        public const int DefaultFadeDuration = 100;
        public const int DefaultFlashDuration = 100;
        public const float DefaultFlashBrightness = 1.3f;
        public const float DefaultBrightness = 1.0f;

        public RGB Color { get; private set; }
        private RGB targetColor { get; set; }
        private RGB lastColor { get; set; }
        private int id { get; set; }

        private BeatmapService beatmapService { get; }
        private bool customColor = false;
        private BeatmapEventType type { get; }
        private BeatmapLightEvent lightEvent { get; set; }
        private long lastEventTime = 0;
        private int fadeDuration = DefaultFadeDuration;
        public Lamp(BeatmapEventType beatmapEventType, int id)
        {
            Color = new RGB(0, 0, 0);
            type = beatmapEventType;
            beatmapService = Program.Services.GetService<BeatmapService>();
            this.id = id;
        }

        public void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            if (beatmapEvent.Type == type && (beatmapEvent.LightIds is null || beatmapEvent.LightIds.Count() == 0 || beatmapEvent.LightIds.Any(i => i == id)))
            {
                lightEvent = beatmapEvent;
                lastEventTime = System.Environment.TickCount64;
                if (!customColor && (beatmapEvent.Color is not null || beatmapEvent.Gradient is not null))
                    customColor = true;

                if (customColor)
                {
                    if (beatmapEvent.Color is not null)
                    {
                        var c = RGB.FromBeatSaberColor(beatmapEvent.Color);
                        if (c is not null)
                        {
                            if (targetColor != c)
                            {
                                lastColor = targetColor ?? c;
                                targetColor = c;
                                lightEvent.Action = BeatmapEventAction.FADE;
                                fadeDuration = beatmapEvent.Value;
                            }
                        }
                    }
                    if (beatmapEvent.Gradient is not null)
                    {
                        lastColor = RGB.FromBeatSaberColor(beatmapEvent.Gradient.StartColor) ?? targetColor;
                        targetColor = RGB.FromBeatSaberColor(beatmapEvent.Gradient.EndColor) ?? targetColor;
                    }
                }
                else
                {
                    if (beatmapEvent.Value >= 1 && beatmapEvent.Value <= 4)
                    {
                        lastColor = targetColor;
                        targetColor = beatmapService.Color0;
                    }
                    else if (beatmapEvent.Value >= 5 && beatmapEvent.Value <= 8)
                    {
                        lastColor = targetColor;
                        targetColor = beatmapService.Color1;
                    }
                    else if (beatmapEvent.Value >= 9 && beatmapEvent.Value <= 12)
                    {
                        lastColor = targetColor;
                        targetColor = beatmapService.White;
                    }
                }
            }
        }

        public void Update()
        {
            if (targetColor is null)
            {
                Color = new RGB(0, 0, 0);
                return;
            }
            switch (lightEvent.Action)
            {
                case BeatmapEventAction.OFF:
                    Color = new RGB(0, 0, 0);
                    break;
                case BeatmapEventAction.ON:
                    Color = targetColor * DefaultBrightness;
                    break;
                case BeatmapEventAction.FLASH:
                    Color = targetColor * (DefaultBrightness + (DefaultFlashBrightness - DefaultFlashBrightness) * (lastEventTime - System.Environment.TickCount64) / DefaultFlashDuration);
                    break;
                case BeatmapEventAction.FADE:
                    Color = targetColor * DefaultBrightness;
                    break;
            }
        }
    }
}
