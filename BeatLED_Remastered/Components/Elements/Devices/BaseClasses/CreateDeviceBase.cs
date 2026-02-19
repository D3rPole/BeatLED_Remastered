using BeatLED_Remastered.Connectivity;
using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Components.Elements.Devices.BaseClasses
{
    public abstract class CreateDeviceBase : ComponentBase
    {
        [Parameter]
        public IDevice Device { get; set; }
    }
}
