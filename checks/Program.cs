using A_Roleplay_Reborn;

static async Task Connect(LocalServerConnection client, int previous = 0)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
    while (!client.Connected || client.Generation <= previous)
    {
        client.Connect();
        await Task.Delay(100, timeout.Token);
    }
}

var target = args.Length == 0 ? null :
    System.Text.Json.JsonSerializer.Deserialize<LocalServerConnection.BetaTarget>(File.ReadAllText(args[0]))
        ?? throw new InvalidDataException();
if (target != null)
{
    using var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
    handler.ServerCertificateCustomValidationCallback = (_, cert, _, errors) =>
        target.Matches(cert, errors) && !(target with { Pin = new string('0',64) }).Matches(cert, errors);
    using var client = new HttpClient(handler) { BaseAddress = target.Endpoint };
    (await client.GetAsync("health/ready")).EnsureSuccessStatusCode();
    if ((int)(await client.GetAsync("admin/")).StatusCode != 404) throw new Exception("Admin exposed");
}
var folder = Directory.CreateTempSubdirectory("arr-session-test-");
try
{
    Guid? account;
    Guid newCode;
    await using (var first = new LocalServerConnection(folder.FullName, target))
    {
        await Connect(first);
        account = first.Account ?? throw new Exception("Missing session");
        var old = await first.ReadPairs();
        await first.ManagePairs(false);
        newCode = (await first.ReadPairs()).Code;
        if (old.Code == newCode) throw new Exception("Code unchanged");
        var generation = first.Generation;
        await first.Renew();
        await Connect(first, generation);
        if (first.Account != account || first.Expired) throw new Exception("Renewal failed");
    }
    await using var reopened = new LocalServerConnection(folder.FullName, target);
    await Connect(reopened);
    if (reopened.Account != account || (await reopened.ReadPairs()).Code != newCode)
        throw new Exception("Account changed after restart");
    Console.WriteLine("Passed: register, rotate, renew, reconnect, reopen encrypted session.");
}
finally
{
    File.Delete(Path.Combine(folder.FullName, target == null ? "develop-local.session" : "beta.session"));
    folder.Delete();
}
