using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;

namespace A_Roleplay_Reborn;

internal sealed partial class LocalServerConnection : IAsyncDisposable
{
    private static readonly Uri Endpoint = new UriBuilder("http", IPAddress.Loopback.ToString(), 5080).Uri;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { BaseAddress = Endpoint };
    private readonly CancellationTokenSource lifetime = new();
    private readonly string credentialFile;
    private readonly SemaphoreSlim tokenLock = new(1);
    private readonly HubConnection hub;
    private Session? session;
    private Task? connecting;
    private long nextConnectAttempt;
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
        hub.On("PairsChanged", InvalidatePairs);
        hub.Reconnected += _ => { InvalidatePairs(); return Task.CompletedTask; };
    }

    internal void Connect()
    {
        if (hub.State == HubConnectionState.Disconnected && connecting is not { IsCompleted: false } && Environment.TickCount64 >= nextConnectAttempt)
        {
            _ = connecting?.Exception;
            nextConnectAttempt = Environment.TickCount64 + 15000;
            connecting = hub.StartAsync(lifetime.Token);
        }
    }

    internal bool Connected => hub.State == HubConnectionState.Connected;

    internal sealed record Details(string RaceApparent,
        string Background,
        string AlignmentOrder,
        string AlignmentMorality,
        string ApparentGender,
        string SexualOrientation,
        string PublicDescription,
        bool NameIsPublic,
        bool ClassIsPublic,
        bool RaceIsPublic,
        bool GenderIsPublic,
        bool OrientationIsPublic,
        bool DescriptionIsPublic,
        bool AgeIsPublic)
    {
        internal static Details From(CharacterProfile profile) => new(
            profile.RaceApparent,
            profile.Background,
            profile.AlignmentOrder,
            profile.AlignmentMorality,
            profile.ApparentGender,
            profile.SexualOrientation,
            profile.PublicDescription,
            profile.NameIsPublic,
            profile.ClassIsPublic,
            profile.RaceIsPublic,
            profile.GenderIsPublic,
            profile.OrientationIsPublic,
            profile.DescriptionIsPublic,
            profile.AgeIsPublic);

        internal void Apply(CharacterProfile profile)
        {
            profile.RaceApparent = RaceApparent;
            profile.Background = Background;
            profile.AlignmentOrder = AlignmentOrder;
            profile.AlignmentMorality = AlignmentMorality;
            profile.ApparentGender = ApparentGender;
            profile.SexualOrientation = SexualOrientation;
            profile.PublicDescription = PublicDescription;
            profile.NameIsPublic = NameIsPublic;
            profile.ClassIsPublic = ClassIsPublic;
            profile.RaceIsPublic = RaceIsPublic;
            profile.GenderIsPublic = GenderIsPublic;
            profile.OrientationIsPublic = OrientationIsPublic;
            profile.DescriptionIsPublic = DescriptionIsPublic;
            profile.AgeIsPublic = AgeIsPublic;
        }
    }

    internal sealed record Fields(string Name, string ClassName, int ApparentAge, Details? Details)
    {
        internal static Fields From(CharacterProfile profile) => new(profile.Name, profile.ClassName, profile.ApparentAge, LocalServerConnection.Details.From(profile));
    }

    internal sealed record Stored(Guid Id, string Name, string ClassName, int ApparentAge, long Revision, Details? Details)
    {
        internal Fields Values => new(Name, ClassName, ApparentAge, Details);
    }

    internal async Task<Stored> LoadOrCreate(CharacterProfile profile)
    {
        var id = profile.Id;
        var payload = StartingPayload(profile);
        using var read = new HttpRequestMessage(HttpMethod.Get, $"v1/profiles/{id}");
        using var existing = await SendAuthorized(read).ConfigureAwait(false);
        if (existing.StatusCode != HttpStatusCode.NotFound) return await ReadProfile(existing).ConfigureAwait(false);

        using var create = new HttpRequestMessage(HttpMethod.Post, "v1/profiles") { Content = JsonContent.Create(payload) };
        using var created = await SendAuthorized(create).ConfigureAwait(false);
        return await ReadProfile(created).ConfigureAwait(false);
    }

    internal async Task<Stored> UpdateProfile(Guid id, long revision, Fields fields)
    {
        using var update = new HttpRequestMessage(HttpMethod.Put, $"v1/profiles/{id}?revision={revision}") { Content = JsonContent.Create(fields) };
        using var response = await SendAuthorized(update).ConfigureAwait(false);
        return await ReadProfile(response).ConfigureAwait(false);
    }

    private async Task<Stored> ReadProfile(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        var profile = await response.Content.ReadFromJsonAsync<Stored>(lifetime.Token).ConfigureAwait(false) ?? throw new InvalidDataException("Missing profile");
        using var select = new HttpRequestMessage(HttpMethod.Put, $"v1/me/active-profile/{profile.Id}");
        using var selected = await SendAuthorized(select).ConfigureAwait(false);
        selected.EnsureSuccessStatusCode();
        return profile;
    }

    private static object StartingPayload(CharacterProfile profile)
    {
        var scores = new Dictionary<string,int>
        {
            ["FUE"]=profile.Strength, ["DES"]=profile.Dexterity, ["CON"]=profile.Constitution,
            ["INT"]=profile.Intelligence, ["SAB"]=profile.Wisdom, ["CAR"]=profile.Charisma
        };
        var trained = profile.ProficiencyRanks.Where(pair => pair.Value == 1).Select(pair => pair.Key).ToArray();
        return new {
            clientId = profile.Id, profile.Name, profile.ClassName, profile.ApparentAge, details = Details.From(profile),
            build = new { scores, skills = trained.Where(k => k.StartsWith("skill:")).ToArray(),
                saves = trained.Where(k => k.StartsWith("save:")).ToArray() }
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
