using MudBlazor;
using System.ComponentModel;
using System.Reflection;

namespace BeatLED_Remastered
{
    public static class Global
    {
        private const string IPv4Pattern = @"^((25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)$";
        public static readonly IMask IPv4Address = new RegexMask(IPv4Pattern);

        public static string GetDescription(this Enum value)
        {
            FieldInfo? field = value.GetType().GetField(value.ToString());

            if (field == null) return value.ToString();

            var attribute = field.GetCustomAttribute<DescriptionAttribute>();

            return attribute?.Description ?? value.ToString();
        }
    }
}
