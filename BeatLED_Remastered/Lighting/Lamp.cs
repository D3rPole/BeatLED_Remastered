using BeatLED_Remastered.Services;
using BeatmapPlayer.Beatsaber;

namespace BeatLED_Remastered.Lighting
{
    public class Lamp
    {
        public const int DefaultFadeDuration = 500;
        public const int DefaultFlashDuration = 250;
        public const float DefaultFlashBrightness = 1.5f;
        public const float DefaultBrightness = 0.7f;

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
            if (lightEvent is null)
                return;
            if (lightEvent.Gradient is not null)
            {
                var gradient = lightEvent.Gradient;
                long elapsedTime = (System.Environment.TickCount64 - lastEventTime);
                float gradientProgress = Math.Max(0, 1 - (float)elapsedTime / gradient.Duration);
                RGB startColor = RGB.FromBeatSaberColor(gradient.StartColor) ?? new();
                RGB endColor = RGB.FromBeatSaberColor(gradient.EndColor) ?? new();
                Color = endColor.Interpolate(startColor, gradientProgress);
                return;
            }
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
                    {
                        long elapsedTime = (System.Environment.TickCount64 - lastEventTime);
                        float flashProgress = Math.Max(0, 1 - (float)elapsedTime / DefaultFlashDuration);
                        float maxFlashBoost = (DefaultFlashBrightness - DefaultBrightness);
                        Color = targetColor * (DefaultBrightness + maxFlashBoost * flashProgress);
                        break;
                    }
                case BeatmapEventAction.FADE:
                    {
                        long elapsedTime = (System.Environment.TickCount64 - lastEventTime);
                        float fadeProgress = Math.Max(0, 1 - (float)elapsedTime / DefaultFlashDuration);
                        Color = targetColor * fadeProgress;
                        break;
                    }
                case BeatmapEventAction.TRANSITION:
                    {
                        if (lastColor is null)
                        {
                            Color = new RGB();
                            break;
                        }
                        long elapsedTime = (System.Environment.TickCount64 - lastEventTime);
                        float transitionProgress = Math.Max(0, 1 - (float)elapsedTime / DefaultFlashDuration);


                        Color = lastColor.Interpolate(targetColor, transitionProgress);
                        break;
                    }
            }
        }
    }
}
