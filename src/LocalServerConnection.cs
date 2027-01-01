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
