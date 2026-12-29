using MudBlazor;

namespace BeatLED_Remastered.Components.Layout
{
    /// <summary>The colors of BeatLED.</summary>
    public static class BeatLedTheme
    {
        public static MudTheme Create() => new()
        {
            PaletteLight = Light,
            PaletteDark = Dark,
            LayoutProperties = new LayoutProperties()
        };

        private static PaletteLight Light => new()
        {
            Primary = "#2563eb",
            Secondary = "#64748b",
            Tertiary = "#0ea5e9",
            Black = "#101828",
            Background = "#f3f6fb",
            BackgroundGray = "#e9eef6",
            Surface = "#ffffff",
            AppbarText = "#13213a",
            AppbarBackground = "#ffffff",
            DrawerBackground = "#ffffff",
            TextPrimary = "#18243a",
            TextSecondary = "#56657d",
            GrayLight = "#d8e0ec",
            GrayLighter = "#edf1f7",
            Divider = "#d8e0ec",
            LinesDefault = "#d8e0ec",
            Error = "#e53950",
        };

        private static PaletteDark Dark => new()
        {
            Primary = "#4b8cff",
            Secondary = "#a9b9d1",
            Tertiary = "#38bdf8",
            Surface = "#17243a",
            Background = "#0d1728",
            BackgroundGray = "#091221",
            AppbarText = "#eaf1ff",
            AppbarBackground = "#101d31",
            DrawerBackground = "#101d31",
            ActionDefault = "#a9b9d1",
            ActionDisabled = "#8492a64d",
            ActionDisabledBackground = "#8492a64d",
            TextPrimary = "#e5edfb",
            TextSecondary = "#a9b9d1",
            TextDisabled = "#ffffff33",
            DrawerIcon = "#b2c2dc",
            DrawerText = "#d4def0",
            GrayLight = "#26364f",
            GrayLighter = "#1b2a42",
            Info = "#55a3ff",
            Success = "#31c48d",
            Warning = "#ffb545",
            Error = "#ff5368",
            LinesDefault = "#2b3b55",
            TableLines = "#2b3b55",
            Divider = "#26364f",
            OverlayLight = "#17243a80",
        };
    }
}
