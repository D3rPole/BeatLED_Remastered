using BeatLED_Remastered.Connectivity;

namespace BeatLED_Remastered.Components.Elements.BeatmapPage
{
    /// <summary>
    /// Base card for editing one fixture mapping: everything a static mapping shows (segment link,
    /// LED range, reverse, mirror). Each mapping type has its own derived component, named by
    /// <see cref="BaseFixtureMapping.PositionComponent"/>, which can add settings via <c>ExtraSettings</c>.
    /// </summary>
    public abstract partial class FixtureMapperPositionBase<TMapping> where TMapping : BaseFixtureMapping
    {
    }
}
