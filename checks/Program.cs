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

var folder = Directory.CreateTempSubdirectory("arr-session-test-");
try
{
    Guid? account;
    Guid newCode;
    await using (var first = new LocalServerConnection(folder.FullName))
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
    await using var reopened = new LocalServerConnection(folder.FullName);
    await Connect(reopened);
    if (reopened.Account != account || (await reopened.ReadPairs()).Code != newCode)
        throw new Exception("Account changed after restart");
    Console.WriteLine("Passed: register, rotate, renew, reconnect, reopen encrypted session.");
}
finally
{
    File.Delete(Path.Combine(folder.FullName, "develop-local.session"));
    folder.Delete();
}
