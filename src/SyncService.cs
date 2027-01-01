using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace A_Roleplay_Reborn;

public sealed record SharedRoll(
    string Actor,
    string Label,
    int DiceFaces,
    int DieOne,
    int DieTwo,
    int Result,
    int Mode,
    int AttributeModifier,
    int ProficiencyRank,
    int ProficiencyBonus,
    int ProficiencyModifier,
    int ManualModifier,
    string Reason,
    DateTimeOffset CreatedAt);

internal sealed record SyncPacket(string Type, SharedRoll? Roll = null, string? ProfileName = null);

/// <summary>A temporary, user-hosted TCP relay for the local/LAN proof of concept.</summary>
public sealed class SyncService : IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly ConcurrentDictionary<Guid, StreamWriter> peers = new();
    private TcpListener? listener;
    private TcpClient? upstream;
    private StreamWriter? upstreamWriter;
    private string status = "Desconectado";

    public event Action<SharedRoll>? RollReceived;

    public event Action<string>? ProfileChanged;

    public event Action? PeerConnected;

    public string Status => Volatile.Read(ref status);

    public int PeerCount => peers.Count;

    public bool IsHosting => listener is not null;

    public bool IsConnected => upstream is not null || listener is not null;

    public void StartHost(int port)
    {
        Stop();
        listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Volatile.Write(ref status, $"Sala abierta en el puerto {port}");
        _ = AcceptLoopAsync(listener, lifetime.Token);
    }

    public async Task ConnectAsync(string host, int port)
    {
        Stop();
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(host, port, lifetime.Token).ConfigureAwait(false);
            upstream = client;
            upstreamWriter = new StreamWriter(client.GetStream()) { AutoFlush = true };
            Volatile.Write(ref status, $"Conectado a {host}:{port}");
            _ = ReadLoopAsync(client.GetStream(), null, lifetime.Token);
        }
        catch
        {
            client.Dispose();
            Volatile.Write(ref status, "No se pudo conectar");
            throw;
        }
    }

    public void Send(SharedRoll roll)
    {
        SendPacket(new SyncPacket("roll", roll));
    }

    public void SendProfileChange(string profileName)
    {
        if (!string.IsNullOrWhiteSpace(profileName) && profileName.Length <= 80)
            SendPacket(new SyncPacket("profile-changed", ProfileName: profileName));
    }

    private void SendPacket(SyncPacket packet)
    {
        var json = JsonSerializer.Serialize(packet);
        if (listener is not null)
        {
            _ = BroadcastAsync(json, null);
            return;
        }

        var writer = upstreamWriter;
        if (writer is not null)
            _ = WriteAsync(writer, json);
    }

    public void Disconnect() => Stop();

    public void Dispose()
    {
        Stop();
        lifetime.Dispose();
    }

    private async Task AcceptLoopAsync(TcpListener activeListener, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await activeListener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                var id = Guid.NewGuid();
                var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
                peers[id] = writer;
                PeerConnected?.Invoke();
                _ = ReadLoopAsync(client.GetStream(), id, cancellationToken, client);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (SocketException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task ReadLoopAsync(NetworkStream stream, Guid? peerId, CancellationToken cancellationToken, TcpClient? client = null)
    {
        try
        {
            using var reader = new StreamReader(stream);
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                    break;

                try
                {
                    var packet = JsonSerializer.Deserialize<SyncPacket>(line);
                    if (packet is null)
                        continue;

                    if (packet.Type == "roll" && packet.Roll is { } roll)
                    {
                        if (roll.DiceFaces is < 2 or > 10000 || roll.DieOne < 1 || roll.DieOne > roll.DiceFaces
                            || roll.DieTwo < 0 || roll.DieTwo > roll.DiceFaces || roll.Result < 1 || roll.Result > roll.DiceFaces || roll.Mode is < 0 or > 2
                            || (roll.Mode == 0 && (roll.DieTwo != 0 || roll.Result != roll.DieOne))
                            || (roll.Mode == 1 && (roll.DieTwo == 0 || roll.Result != Math.Max(roll.DieOne, roll.DieTwo)))
                            || (roll.Mode == 2 && (roll.DieTwo == 0 || roll.Result != Math.Min(roll.DieOne, roll.DieTwo)))
                            || string.IsNullOrWhiteSpace(roll.Actor) || roll.Actor.Length > 80
                            || string.IsNullOrWhiteSpace(roll.Label) || roll.Label.Length > 120
                            || roll.Reason is null || roll.Reason.Length > 240
                            || roll.AttributeModifier is < -10 or > 10 || roll.ProficiencyRank is < 0 or > 2
                            || roll.ProficiencyBonus is < 0 or > 10 || roll.ProficiencyModifier is < 0 or > 20
                            || roll.ManualModifier is < -1000 or > 1000)
                            continue;
                        RollReceived?.Invoke(roll);
                    }
                    else if (packet.Type == "profile-changed" && !string.IsNullOrWhiteSpace(packet.ProfileName) && packet.ProfileName.Length <= 80)
                    {
                        ProfileChanged?.Invoke(packet.ProfileName);
                    }
                    else
                    {
                        continue;
                    }

                    if (listener is not null)
                        _ = BroadcastAsync(line, peerId);
                }
                catch (JsonException) { }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (peerId is { } id)
                peers.TryRemove(id, out _);
            if (client is not null)
                client.Dispose();
            if (peerId is null && upstream == client)
            {
                upstream = null;
                upstreamWriter = null;
                Volatile.Write(ref status, "Conexión cerrada");
            }
        }
    }

    private async Task BroadcastAsync(string line, Guid? excludedPeer)
    {
        foreach (var (id, writer) in peers)
        {
            if (id != excludedPeer)
                await WriteAsync(writer, line).ConfigureAwait(false);
        }
    }

    private static async Task WriteAsync(StreamWriter writer, string line)
    {
        try
        {
            lock (writer)
                writer.WriteLine(line);
            await Task.CompletedTask;
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private void Stop()
    {
        listener?.Stop();
        listener = null;
        upstream?.Dispose();
        upstream = null;
        upstreamWriter = null;
        foreach (var writer in peers.Values)
            writer.Dispose();
        peers.Clear();
        Volatile.Write(ref status, "Desconectado");
    }
}
