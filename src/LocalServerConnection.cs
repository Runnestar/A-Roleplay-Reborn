using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;

namespace A_Roleplay_Reborn;

internal sealed class LocalServerConnection : IAsyncDisposable
{
    private static readonly Uri Endpoint = new UriBuilder("http", IPAddress.Loopback.ToString(), 5080).Uri;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = Endpoint };
    private readonly CancellationTokenSource lifetime = new();
    private readonly string credentialFile;
    private readonly SemaphoreSlim tokenLock = new(1);
    private readonly HubConnection hub;
    private Session? session;
    private Task? connecting;
    internal string Status => connecting is { IsFaulted: true } ? "Connection failed" : hub.State.ToString();

    internal LocalServerConnection(string directory)
    {
        Directory.CreateDirectory(directory);
        credentialFile = Path.Combine(directory, "develop-local.session");
        hub = new HubConnectionBuilder().WithUrl(new Uri(Endpoint, "v1/events"), options =>
        {
            options.AccessTokenProvider = GetTokenAsync;
            options.SkipNegotiation = true;
            options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;
        }).WithAutomaticReconnect().Build();
    }

    internal void Connect()
    {
        if (hub.State == HubConnectionState.Disconnected && connecting is not { IsCompleted: false })
            connecting = hub.StartAsync(lifetime.Token);
    }

    internal bool Connected => hub.State == HubConnectionState.Connected;

    internal async Task<string> UploadStartingProfile(CharacterProfile profile)
    {
        var scores = new Dictionary<string,int>
        {
            ["FUE"]=profile.Strength, ["DES"]=profile.Dexterity, ["CON"]=profile.Constitution,
            ["INT"]=profile.Intelligence, ["SAB"]=profile.Wisdom, ["CAR"]=profile.Charisma
        };
        var trained = profile.ProficiencyRanks.Where(pair => pair.Value == 1).Select(pair => pair.Key).ToArray();
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/profiles");
        request.Content = JsonContent.Create(new {
            clientId = profile.Id, profile.Name, profile.ClassName, profile.ApparentAge,
            build = new { scores, skills = trained.Where(k => k.StartsWith("skill:")).ToArray(),
                saves = trained.Where(k => k.StartsWith("save:")).ToArray() }
        });
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        return (int)response.StatusCode switch
        {
            201 => "Ficha inicial guardada.",
            409 => "Esta ficha ya existe.",
            400 => "Revisa los puntos, habilidades y salvaciones iniciales.",
            _ => $"HTTP {(int)response.StatusCode}"
        };
    }

    internal async Task<string> StrengthCheck(Guid id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1/profiles/{id}/rolls");
        request.Content = JsonContent.Create(new { check = "FUE", mode = 0, extra = 0 });
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return $"HTTP {(int)response.StatusCode}";
        var result = await response.Content.ReadFromJsonAsync<RollResult>(lifetime.Token).ConfigureAwait(false);
        return result == null ? "Respuesta vacía" : $"FUE · D20 ({result.Kept}) {result.Modifier:+0;-0;+0} = {result.Total}";
    }

    private async Task<HttpResponseMessage> SendAuthorized(HttpRequestMessage request)
    {
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await GetTokenAsync().ConfigureAwait(false));
        return await http.SendAsync(request, lifetime.Token).ConfigureAwait(false);
    }

    private sealed record RollResult(int Kept, int Modifier, int Total);
    private async Task<string?> GetTokenAsync()
    {
        var ct = lifetime.Token;
        await tokenLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (session is not null && session.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return session.AccessToken;

            HttpResponseMessage response;
            if (File.Exists(credentialFile))
            {
                var bytes = await File.ReadAllBytesAsync(credentialFile, ct).ConfigureAwait(false);
                var refreshToken = Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser));
                response = await http.PostAsJsonAsync("v1/accounts/refresh", new { refreshToken }, ct).ConfigureAwait(false);
            }
            else
                response = await http.PostAsync("v1/accounts/", null, ct).ConfigureAwait(false);

            using (response)
            {
                response.EnsureSuccessStatusCode();
                var next = await response.Content.ReadFromJsonAsync<Session>(ct).ConfigureAwait(false)
                    ?? throw new InvalidDataException("Missing session");
                var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(next.RefreshToken), null, DataProtectionScope.CurrentUser);
                await File.WriteAllBytesAsync(credentialFile + ".tmp", protectedBytes, ct).ConfigureAwait(false);
                File.Move(credentialFile + ".tmp", credentialFile, true);
                session = next;
                return next.AccessToken;
            }
        }
        finally { tokenLock.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        if (connecting is not null)
        {
            try { await connecting.ConfigureAwait(false); } catch { /* Start failed or was cancelled. */ }
        }
        await hub.DisposeAsync().ConfigureAwait(false);
        http.Dispose();
        lifetime.Dispose();
        tokenLock.Dispose();
    }

    private sealed record Session(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
}
