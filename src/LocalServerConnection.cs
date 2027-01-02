using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;

namespace A_Roleplay_Reborn;

internal sealed partial class LocalServerConnection : IAsyncDisposable
{
    internal sealed record BetaTarget(Uri Endpoint, string Pin)
    {
        internal static BetaTarget? Read()
        {
            using var stream = typeof(LocalServerConnection).Assembly.GetManifestResourceStream("arr.beta.json");
            return stream == null ? null : System.Text.Json.JsonSerializer.Deserialize<BetaTarget>(stream)
                ?? throw new InvalidDataException("Missing beta configuration");
        }

        internal bool Matches(X509Certificate? certificate, SslPolicyErrors errors) =>
            certificate is X509Certificate2 leaf &&
            (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
            DateTime.Now >= leaf.NotBefore && DateTime.Now < leaf.NotAfter &&
            leaf.GetCertHashString(HashAlgorithmName.SHA256) == Pin;
    }

    private readonly HttpClient http;
    private readonly CancellationTokenSource lifetime = new();
    private readonly string credentialFile;
    private readonly SemaphoreSlim tokenLock = new(1);
    private readonly HubConnection hub;
    private volatile Session? session;
    private volatile bool restarting;
    private volatile bool expired;
    internal bool Expired => expired;
    internal DateTimeOffset? ExpiresAt => session?.ExpiresAt;
    internal Guid? Account => session?.AccountId;
    private int generation;
    internal int Generation => Volatile.Read(ref generation);

    private Task Reconnected()
    {
        Interlocked.Increment(ref generation);
        InvalidatePairs();
        return Task.CompletedTask;
    }

    internal async Task Renew()
    {
        restarting = true;
        try
        {
            await hub.StopAsync(lifetime.Token).ConfigureAwait(false);
            await AcquireToken(true).ConfigureAwait(false);
        }
        finally
        {
            nextConnectAttempt = 0;
            restarting = false;
        }
    }

    internal void Retry()
    {
        expired = false;
        nextConnectAttempt = 0;
    }
    private Task? connecting;
    private long nextConnectAttempt;
    internal string Status => connecting is { IsFaulted: true } ? "Connection failed" : hub.State.ToString();

    internal LocalServerConnection(string directory) : this(directory, BetaTarget.Read()) { }

    internal LocalServerConnection(string directory, BetaTarget? target)
    {
        Directory.CreateDirectory(directory);
        var endpoint = target?.Endpoint ?? new UriBuilder("http", IPAddress.Loopback.ToString(), 5080).Uri;
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
        if (target != null)
        {
            if (endpoint.Scheme != Uri.UriSchemeHttps || target.Pin.Length != 64)
                throw new InvalidDataException("Invalid ARR beta endpoint");
            handler.ServerCertificateCustomValidationCallback = (_, cert, _, errors) => target.Matches(cert, errors);
        }
        http = new(handler) { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(15) };
        credentialFile = Path.Combine(directory, target == null ? "develop-local.session" : "beta.session");
        hub = new HubConnectionBuilder().WithUrl(new Uri(endpoint, "v1/events"), options =>
        {
            if (target != null)
                options.WebSocketConfiguration = socket =>
                    socket.RemoteCertificateValidationCallback = (_, cert, _, errors) => target.Matches(cert, errors);
            options.AccessTokenProvider = GetTokenAsync;
            options.SkipNegotiation = true;
            options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.WebSockets;
        }).WithAutomaticReconnect().Build();
        hub.On<RollResponse>("Roll", roll => Received.Enqueue(roll));
        hub.On<string>("ProfileChanged", name => Changes.Enqueue(name));
        hub.On<Invitation>("PairRequested", peer => Invitations.Enqueue(peer));
        hub.On("PairsChanged", InvalidatePairs);
        hub.Reconnected += _ => Reconnected();
    }

    internal void Connect()
    {
        if (restarting || expired) return;
        if (hub.State == HubConnectionState.Disconnected && connecting is not { IsCompleted: false } && Environment.TickCount64 >= nextConnectAttempt)
        {
            _ = connecting?.Exception;
            nextConnectAttempt = Environment.TickCount64 + 15000;
            connecting = StartHub();
        }
    }

    private async Task StartHub()
    {
        await hub.StartAsync(lifetime.Token).ConfigureAwait(false);
        await Reconnected().ConfigureAwait(false);
    }

    internal bool Connected => !restarting && !expired && hub.State == HubConnectionState.Connected;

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

    internal sealed record Step(string Attribute, string NewSkillId, string? MasterySkillId);
    internal sealed record Build(Dictionary<string,int> Scores, string[] Skills, string[] Saves, Step[]? Steps);
    internal sealed record RollResponse(string Actor, string Check, string? Title, int Faces, int First, int Second,
        int Kept, int Mode, int Modifier, int Rank, int Bonus, int Proficiency, int Extra, string? Reason);
    internal readonly System.Collections.Concurrent.ConcurrentQueue<RollResponse> Received = new();
    internal readonly System.Collections.Concurrent.ConcurrentQueue<string> Changes = new();

    internal async Task<RollResponse> RollAsync(Stored profile, string check, int mode, int extra, string reason, int faces, string? title)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1/profiles/{profile.Id}/rolls")
        {
            Content = JsonContent.Create(new { check, mode, extra, reason, faces, title, profile.Revision })
        };
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RollResponse>(lifetime.Token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Missing roll");
    }

    internal async Task<List<Stored>> ListProfiles()
    {
        var profiles = new List<Stored>();
        Guid after = Guid.Empty;
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"v1/profiles?after={after}&limit=100");
            using var response = await SendAuthorized(request).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync<Stored[]>(lifetime.Token).ConfigureAwait(false)
                ?? throw new InvalidDataException("Missing profiles");
            profiles.AddRange(page);
            if (page.Length < 100) return profiles;
            after = page[^1].Id;
        }
    }

    internal async Task DeleteAsync(Guid id, long revision)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"v1/profiles/{id}?revision={revision}");
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.NotFound) response.EnsureSuccessStatusCode();
    }

    internal sealed record Stored(Guid Id, string Name, string ClassName, int ApparentAge, long Revision, Details? Details, Build? Build, bool HasPortrait)
    {
        internal void Apply(CharacterProfile profile)
        {
            profile.Name = Name;
            profile.ClassName = ClassName;
            profile.ApparentAge = ApparentAge;
            Details?.Apply(profile);
            if (Build == null) return;
            profile.Level = 1;
            profile.LevelUps.Clear();
            profile.Strength = Build.Scores["FUE"];
            profile.Dexterity = Build.Scores["DES"];
            profile.Constitution = Build.Scores["CON"];
            profile.Intelligence = Build.Scores["INT"];
            profile.Wisdom = Build.Scores["SAB"];
            profile.Charisma = Build.Scores["CAR"];
            profile.ProficiencyRanks = Build.Skills.Concat(Build.Saves).ToDictionary(key => key, _ => 1);
            profile.CurrentHp = profile.MaximumHp;
            foreach (var step in Build.Steps ?? [])
                profile.ApplyLevelUp(step.Attribute, step.NewSkillId, step.MasterySkillId);
        }

        internal Fields Values => new(Name, ClassName, ApparentAge, Details);
    }

    internal async Task<Stored> LoadOrCreate(CharacterProfile profile, bool allowCreate = true)
    {
        var id = profile.Id;
        var snapshot = profile.Duplicate(profile.Name);
        snapshot.Id = id;
        using var read = new HttpRequestMessage(HttpMethod.Get, $"v1/profiles/{id}");
        using var existing = await SendAuthorized(read).ConfigureAwait(false);
        if (!allowCreate || existing.StatusCode != HttpStatusCode.NotFound) return await ReadProfile(existing).ConfigureAwait(false);

        using var create = new HttpRequestMessage(HttpMethod.Post, "v1/profiles") { Content = JsonContent.Create(StartingPayload(snapshot)) };
        using var created = await SendAuthorized(create).ConfigureAwait(false);
        return await ReadProfile(created).ConfigureAwait(false);
    }

    internal async Task<Stored> UpdateProfile(Guid id, long revision, Fields fields, Step[]? steps = null)
    {
        using var update = new HttpRequestMessage(HttpMethod.Put, $"v1/profiles/{id}?revision={revision}") { Content = JsonContent.Create(new { fields.Name, fields.ClassName, fields.ApparentAge, fields.Details, steps }) };
        using var response = await SendAuthorized(update).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Stored>(lifetime.Token).ConfigureAwait(false) ?? throw new InvalidDataException("Missing profile");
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

        var steps = profile.LevelUps.Select(r => new Step(r.Attribute, r.NewSkillId, r.MasterySkillId)).ToArray();

        while (profile.UndoLastLevelUp()) { }
        if (profile.Level != 1) throw new InvalidDataException("Missing level history");
        var scores = new Dictionary<string,int>
        {
            ["FUE"]=profile.Strength, ["DES"]=profile.Dexterity, ["CON"]=profile.Constitution,
            ["INT"]=profile.Intelligence, ["SAB"]=profile.Wisdom, ["CAR"]=profile.Charisma
        };
        var trained = profile.ProficiencyRanks.Where(pair => pair.Value == 1).Select(pair => pair.Key).ToArray();
        return new {
            clientId = profile.Id, profile.Name, profile.ClassName, profile.ApparentAge, details = Details.From(profile),
            build = new { scores, steps, skills = trained.Where(k => k.StartsWith("skill:")).ToArray(),
                saves = trained.Where(k => k.StartsWith("save:")).ToArray() }
        };
    }

    private async Task<HttpResponseMessage> SendAuthorized(HttpRequestMessage request)
    {
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", await GetTokenAsync().ConfigureAwait(false));
        var response = await http.SendAsync(request, lifetime.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized && session is { } current &&
            request.Headers.Authorization.Parameter == current.AccessToken)
            Interlocked.CompareExchange(ref session, null, current);
        return response;
    }

    private Task<string?> GetTokenAsync() => AcquireToken(false);

    private async Task<string?> AcquireToken(bool disconnectOthers)
    {
        var ct = lifetime.Token;
        await tokenLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!disconnectOthers && session is { } cached && cached.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
                return cached.AccessToken;

            HttpResponseMessage response;
            if (File.Exists(credentialFile))
            {
                var bytes = await File.ReadAllBytesAsync(credentialFile, ct).ConfigureAwait(false);
                var refreshToken = Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser));
                response = await http.PostAsJsonAsync("v1/accounts/refresh", new { refreshToken, disconnectOthers }, ct).ConfigureAwait(false);
            }
            else
                response = await http.PostAsync("v1/accounts/", null, ct).ConfigureAwait(false);

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized) expired = true;
                response.EnsureSuccessStatusCode();
                var next = await response.Content.ReadFromJsonAsync<Session>(ct).ConfigureAwait(false)
                    ?? throw new InvalidDataException("Missing session");
                var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(next.RefreshToken), null, DataProtectionScope.CurrentUser);
                await File.WriteAllBytesAsync(credentialFile + ".tmp", protectedBytes, ct).ConfigureAwait(false);
                File.Move(credentialFile + ".tmp", credentialFile, true);
                session = next;
                expired = false;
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

    private sealed record Session(Guid AccountId, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
}
