using Microsoft.AspNetCore.Components;

namespace BeatLED_Remastered.Components.Elements.Devices.BaseClasses
{
    /// <summary>
    /// Checks a host again and again for as long as the component is shown, and starts over when the address changes.
    /// </summary>
    public abstract class HostMonitorBase : ComponentBase, IDisposable
    {
        [Parameter, EditorRequired]
        public string? Host { get; set; }

        private string? checkedHost;
        private CancellationTokenSource? cancellation;

        /// <summary>Time between the end of a check and the next one.</summary>
        protected abstract TimeSpan Interval { get; }

        /// <summary>Forgets everything known about the previous address.</summary>
        protected abstract void Reset();

        /// <summary>One check. The result must not be stored once the token is cancelled.</summary>
        protected abstract Task Check(string? host, CancellationToken token);

        protected override void OnParametersSet()
        {
            if (cancellation is null || checkedHost == Host)
                return;

            // OnAfterRender starts checking the new address.
            StopChecking();
            Reset();
        }

        // Not called while prerendering, so only a page that is really open contacts the devices.
        protected override void OnAfterRender(bool firstRender)
        {
            if (cancellation is not null)
                return;

            cancellation = new CancellationTokenSource();
            checkedHost = Host;
            _ = CheckLoop(Host, cancellation.Token);
        }

        private async Task CheckLoop(string? host, CancellationToken token)
        {
            try
            {
                while (true)
                {
                    await Check(host, token);
                    token.ThrowIfCancellationRequested();
                    StateHasChanged();
                    await Task.Delay(Interval, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The page was left or the address changed.
            }
        }

        private void StopChecking()
        {
            cancellation?.Cancel();
            cancellation?.Dispose();
            cancellation = null;
        }

        public void Dispose()
        {
            StopChecking();
        }
    }
}
