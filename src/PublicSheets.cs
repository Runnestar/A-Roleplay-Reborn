using System.Collections.Concurrent;
using System.Net.Http;
using System.Net.Http.Json;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;

namespace A_Roleplay_Reborn;

internal sealed partial class LocalServerConnection
{
    internal sealed record PublicSheet(string? Name, string? ClassName, int? Age, string? Race,
        string? Gender, string? Orientation, string? Description, byte[]? Portrait);

    internal async Task Invite(uint actor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1/pairs/nearby/{actor}");
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    internal async Task<PublicSheet?> View(uint actor)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"v1/nearby/{actor}/sheet");
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PublicSheet>(lifetime.Token).ConfigureAwait(false);
    }

    internal async Task SetPortrait(Guid id, IDalamudTextureWrap? texture, Vector2 uv0, Vector2 uv1)
    {
        using var request = new HttpRequestMessage(texture == null ? HttpMethod.Delete : HttpMethod.Put,
            $"v1/profiles/{id}/portrait");
        if (texture != null)
        {
            var args = new TextureModificationArgs { NewWidth=192, NewHeight=240, Uv0=uv0, Uv1=uv1, DxgiFormat=28 };
            var (spec, data) = await Plugin.Readback.GetRawImageAsync(texture.CreateWrapSharingLowLevelResource(), args, false, lifetime.Token).ConfigureAwait(false);
            var pixels = new byte[192*240*4];
            for (var y=0; y<240; y++)
                Array.Copy(data,y*spec.Pitch,pixels,y*768,768);
            request.Content = new ByteArrayContent(pixels);
        }
        using var response = await SendAuthorized(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }
}

public sealed partial class MainWindow
{
    private Task<LocalServerConnection.PublicSheet?>? readingSheet;
    private Task? socialAction;
    private string? actionMessage;
    private LocalServerConnection.PublicSheet? publicSheet;
    private IDalamudTextureWrap? publicPortrait;
    private LocalServerConnection.Invitation? invitation;

    internal void OnContextMenu(IMenuOpenedArgs args)
    {
        if (args.Target is not MenuTargetDefault target || LocalServer is not { Connected:true } server) return;
        var player = target.TargetObject as IPlayerCharacter;
        if (player == null && !string.IsNullOrEmpty(target.TargetName))
            player = objectTable.OfType<IPlayerCharacter>().FirstOrDefault(p =>
                p.Name.TextValue == target.TargetName && p.HomeWorld.RowId == target.TargetHomeWorld.RowId);
        if (player == null || player.EntityId == objectTable.LocalPlayer?.EntityId) return;
        var actor = player.EntityId;
        args.AddMenuItem(new MenuItem { Name=T("Emparejar ARR"), OnClicked = _ =>
        {
            if (socialAction != null) return;
            actionMessage = "Solicitud procesada";
            socialAction = server.Invite(actor);
        }});
        args.AddMenuItem(new MenuItem { Name=T("Consultar ficha ARR"), OnClicked = _ =>
        {
            ClosePublicSheet();
            readingSheet = server.View(actor);
        }});
    }

    internal void ClosePublicSheet()
    {
        publicPortrait?.Dispose();
        publicPortrait = null;
        publicSheet = null;
    }

    private Task? portraitWrite;
    private CharacterProfile? writingProfile;
    private string writingPath = "";
    private readonly Dictionary<Guid, long> retryPortrait = new();

    private void SyncPortrait(LocalServerConnection server)
    {
        if (portraitWrite is { IsCompleted: false }) return;
        if (portraitWrite is { } finished)
        {
            var profile = writingProfile!;
            portraitWrite = null;
            writingProfile = null;
            if (finished.IsCompletedSuccessfully)
            {
                if (confirmed.TryGetValue(profile.Id, out var saved))
                    confirmed[profile.Id] = saved with { HasPortrait = writingPath.Length != 0 };
                if (profile.PortraitPath == writingPath)
                {
                    profile.PortraitPending = false;
                    saveConfiguration(configuration);
                }
                retryPortrait.Remove(profile.Id);
            }
            else
            {
                _ = finished.Exception;
                DelayPortrait(profile.Id);
            }
        }
        if (!server.Connected || !loaded) return;
        var now = Environment.TickCount64;
        foreach (var profile in configuration.Profiles)
        {
            if (!profile.PortraitPending || !confirmed.ContainsKey(profile.Id) ||
                now < retryPortrait.GetValueOrDefault(profile.Id)) continue;
            IDalamudTextureWrap? source = null;
            var uv0 = Vector2.Zero;
            var uv1 = Vector2.One;
            if (profile.PortraitPath.Length != 0)
            {
                if (!File.Exists(profile.PortraitPath))
                {
                    DelayPortrait(profile.Id);
                    continue;
                }
                var image = textureProvider.GetFromFile(profile.PortraitPath);
                if (!image.TryGetWrap(out source, out var error))
                {
                    if (error != null) DelayPortrait(profile.Id);
                    continue;
                }
                if (source.Width <= 0 || source.Height <= 0) continue;
                (uv0, uv1) = CoverUv(source.Width, source.Height, 192, 240);
            }
            writingProfile = profile;
            writingPath = profile.PortraitPath;
            portraitWrite = server.SetPortrait(profile.Id, source, uv0, uv1);
            return;
        }
    }

    private void DelayPortrait(Guid id)
    {
        if (!retryPortrait.ContainsKey(id)) chatGui.Print(T("No se pudo sincronizar el retrato. Se reintentará."), "ARR");
        retryPortrait[id] = Environment.TickCount64 + 15000;
    }

    internal void DrawSocial()
    {
        if (LocalServer is not { } server) return;
        SyncPortrait(server);
        if (socialAction is { IsCompleted:true })
        {
            if (!socialAction.IsCompletedSuccessfully)
            {
                _ = socialAction.Exception;
                chatGui.Print(T("No se pudo completar la solicitud"),"ARR");
            }
            else
            {
                if (actionMessage != null) chatGui.Print(T(actionMessage),"ARR");
            }
            socialAction = null;
            actionMessage = null;
        }
        if (readingSheet is { IsCompleted:true } read)
        {
            readingSheet = null;
            _ = read.Exception;
            publicSheet = read.IsCompletedSuccessfully ? read.Result : null;
            if (publicSheet == null) chatGui.Print(T("Ficha pública no disponible."),"ARR");
            if (publicSheet?.Portrait is { Length:192*240*4 } pixels)
                publicPortrait = textureProvider.CreateFromRaw(RawImageSpecification.Rgba32(192,240),pixels);
        }
        if (publicSheet is { } sheet)
        {
            bool open = true;
            ImGui.SetNextWindowSize(new Vector2(430,520),ImGuiCond.FirstUseEver);
            if (ImGui.Begin(T("Ficha pública")+"###arr-public-sheet",ref open))
            {
                if (publicPortrait != null) ImGui.Image(publicPortrait.Handle,new Vector2(192,240));
                void Field(string key,string? value)
                {
                    if (string.IsNullOrWhiteSpace(value)) return;
                    ImGui.TextDisabled(T(key));
                    ImGui.PushTextWrapPos(0);
                    ImGui.TextUnformatted(value);
                    ImGui.PopTextWrapPos();
                }
                Field("Nombre",sheet.Name);
                Field("Clase",sheet.ClassName);
                Field("Raza aparente",sheet.Race);
                Field("Edad aparente",sheet.Age?.ToString());
                Field("Género aparente",sheet.Gender);
                Field("Orientación sexual",sheet.Orientation);
                Field("Descripción pública",sheet.Description);
            }
            ImGui.End();
            if (!open) ClosePublicSheet();
        }
        if (invitation == null && server.Invitations.TryDequeue(out var next)) invitation = next;
        if (invitation is not { } invite) return;
        var peer = invite.Peer;
        bool show = true;
        if (ImGui.Begin(T("Petición de sincronización")+"###arr-invite",ref show,ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (invite.Name != null) ImGui.TextUnformatted(invite.Name);
            ImGui.TextUnformatted(peer.ToString());
            ImGui.BeginDisabled(socialAction != null || !server.Connected);
            void Respond(string label,string action)
            {
                if (!ImGui.Button(T(label))) return;
                socialAction = server.ChangePair(peer,action);
                show = false;
            }
            Respond("Aceptar","accept");
            ImGui.SameLine();
            Respond("Aceptar 24 h","day");
            ImGui.SameLine();
            Respond("Rechazar","remove");
            ImGui.SameLine();
            Respond("Bloquear","block");
            ImGui.EndDisabled();
        }
        ImGui.End();
        if (!show) invitation = null;
    }
}
