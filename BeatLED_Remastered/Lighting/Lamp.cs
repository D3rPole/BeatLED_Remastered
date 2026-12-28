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

        private BeatmapService beatmapService { get; }
        private BeatmapEventType type { get; }
        private BeatmapLightEvent lightEvent { get; set; }
        private long lastEventTime = 0;
        private int fadeDuration = DefaultFadeDuration;
        public Lamp(BeatmapEventType beatmapEventType)
        {
            Color = new RGB(0, 0, 0);
            type = beatmapEventType;
            beatmapService = Program.Services.GetService<BeatmapService>();
        }

        public void ApplyEvent(BeatmapLightEvent beatmapEvent)
        {
            if (beatmapEvent.Type != type)
                return;

            lightEvent = beatmapEvent;
            lastEventTime = System.Environment.TickCount64;
            fadeDuration = DefaultFadeDuration;

            if (beatmapEvent.Gradient is not null)
            {
                lastColor = RGB.FromBeatSaberColor(beatmapEvent.Gradient.StartColor) ?? targetColor;
                targetColor = RGB.FromBeatSaberColor(beatmapEvent.Gradient.EndColor) ?? targetColor;
                return;
            }

            RGB? eventColor = beatmapEvent.Color is not null
                ? RGB.FromBeatSaberColor(beatmapEvent.Color)
                : beatmapEvent.EventColor switch
                {
                    EventColor.PRIMARY => beatmapService.Color1,
                    EventColor.SECONDARY => beatmapService.Color0,
                    EventColor.WHITE => beatmapService.White,
                    _ => null
                };

            if (eventColor is not null)
            {
                lastColor = targetColor ?? eventColor;
                targetColor = eventColor;
            }
        }

        /// <summary>Shows a color until the next event or call.</summary>
        public void SetColor(RGB color)
        {
            lightEvent = null;
            Color = color;
        }

        public void Update()
        {
            if (lightEvent is null)
                return;
            if (lightEvent.Gradient is not null)
            {
                var gradient = lightEvent.Gradient;
                long elapsedTime = System.Environment.TickCount64 - lastEventTime;
                float gradientProgress = gradient.Duration <= 0
                    ? 1
                    : Math.Clamp((float)elapsedTime / gradient.Duration, 0, 1);
                RGB startColor = RGB.FromBeatSaberColor(gradient.StartColor) ?? new();
                RGB endColor = RGB.FromBeatSaberColor(gradient.EndColor) ?? new();
                Color = startColor.Interpolate(endColor, gradientProgress);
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
                        float fadeProgress = Math.Max(0, 1 - (float)elapsedTime / fadeDuration);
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
                        float transitionProgress = Math.Clamp((float)elapsedTime / fadeDuration, 0, 1);
                        Color = lastColor.Interpolate(targetColor, transitionProgress);
                        break;
                    }
            }
        }
    }
}
