using Microsoft.AspNetCore.SignalR.Client;
namespace A_Roleplay_Reborn;

internal sealed partial class LocalServerConnection
{
    internal sealed record PresentPeer(Guid Account, Guid Profile, string Name, bool Party);
    private Task<PresentPeer[]>? presenceRequest;
    private long nextPresence;
    internal PresentPeer[] PresentPeers { get; private set; } = [];

    internal bool PresenceDue => presenceRequest?.IsCompleted == true || (presenceRequest == null && Connected && Environment.TickCount64 >= nextPresence);

    internal void UpdatePresence(uint actor, uint territory, uint world, uint[] visible, bool autoParty, uint[] party)
    {
        if (presenceRequest is { IsCompleted: true })
        {
            var next = presenceRequest.IsCompletedSuccessfully ? presenceRequest.Result : [];
            if (next.Any(p => p.Party && !PresentPeers.Any(old => old.Account == p.Account && old.Party)))
                InvalidatePairs();
            PresentPeers = next;
            _ = presenceRequest.Exception;
            presenceRequest = null;
        }
        if (!Connected) { PresentPeers = []; return; }
        if (presenceRequest != null || Environment.TickCount64 < nextPresence) return;
        nextPresence = Environment.TickCount64 + 3000;
        presenceRequest = hub.InvokeAsync<PresentPeer[]>("UpdatePresence", new { actor, territory, world, visible, autoParty, party }, lifetime.Token);
    }
}
