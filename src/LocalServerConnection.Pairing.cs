using System.Net.Http;
using System.Net.Http.Json;

namespace A_Roleplay_Reborn;

internal sealed partial class LocalServerConnection
{
    internal sealed record Peer(Guid PeerId, string State, bool InitiatedByMe, bool Paused, DateTimeOffset? Expires);
    private sealed record PairRow(Guid Peer, string State, bool InitiatedByMe, bool Paused, DateTimeOffset? Expires);
    private sealed record ListResponse(Guid Code, PairRow[] Peers);
    internal sealed record PairList(Guid Code, Peer[] Peers);

    private int pairVersion;
    internal int PairVersion => Volatile.Read(ref pairVersion);
    private void InvalidatePairs() => Interlocked.Increment(ref pairVersion);

    internal async Task<PairList> ReadPairs()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "v1/pairs");
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var list = await response.Content.ReadFromJsonAsync<ListResponse>(lifetime.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Missing pair list");
        return new(list.Code, list.Peers.Select(p => new Peer(p.Peer, p.State, p.InitiatedByMe, p.Paused, p.Expires)).ToArray());
    }

    internal async Task ChangePair(Guid id, string action)
    {
        var path = action == "request" ? $"requests/{id}" : $"{id}/{action}";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1/pairs/{path}");
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        InvalidatePairs();
    }
}
