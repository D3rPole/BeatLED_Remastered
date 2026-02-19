using BeatLED_Remastered.Connectivity;
using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Components.Elements.Devices.BaseClasses
{
    public abstract class DeviceManagerItemBase : ComponentBase
    {
        [Parameter]
        public virtual IDevice Device { get; set; }
        [Parameter]
        public EventCallback<IDevice> DeviceChanged { get; set; }
        [Parameter]
        public EventCallback<IDevice> DeleteClicked { get; set; }
    }
}
