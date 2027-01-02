using Dalamud.Bindings.ImGui;
using static A_Roleplay_Reborn.LocalServerConnection;

namespace A_Roleplay_Reborn;

public sealed partial class MainWindow
{
    internal LocalServerConnection? LocalServer { get; set; }
    private readonly Dictionary<Guid, Stored> confirmed = new();
    private Task? operation;
    private Action? complete;
    private Guid selected;
    private bool loaded;
    private bool refreshRequested;
    private Guid? deferredSelection;
    private Guid failedImport;
    private long retryAt;
    private long editDue;
    private Fields? draft;
    private Guid draftId;

    private void Start<T>(Task<T> task, Action<T> success)
    {
        operation = task;
        complete = () => success(task.GetAwaiter().GetResult());
    }

    private void ReportUnavailable()
        => chatGui.Print(T("Espera a que el servidor confirme la ficha."), "ARR");

    private bool Ready(CharacterProfile profile) =>
        LocalServer is { Connected: true } && operation == null && selected == profile.Id &&
        confirmed.TryGetValue(profile.Id, out var saved) && saved.Values == Fields.From(profile);

    private bool LoadingSheet => !loaded || operation != null && selected != configuration.ActiveProfileId;

    private void Accept(Stored saved)
    {
        confirmed[saved.Id] = saved;
        configuration.ServerProfiles.Add(saved.Id);
        var profile = configuration.Profiles.FirstOrDefault(p => p.Id == saved.Id);
        if (profile == null)
        {
            profile = new CharacterProfile { Id = saved.Id };
            configuration.Profiles.Add(profile);
        }
        saved.Apply(profile);
        if (configuration.ActiveProfileId == saved.Id) characterName = saved.Name;
    }

    internal void UpdateServer()
    {
        if (LocalServer is not { } server) return;
        server.Connect();
        while (server.Received.TryDequeue(out var received)) Present(received, false);
        while (server.Changes.TryDequeue(out var name))
        {
            profileNotice = Localization.Format(configuration.Language, "Otro jugador ahora interpreta a {0}.", name);
            profileNoticeUntil = ImGui.GetTime() + 8;
            chatGui.Print(profileNotice, "ARR");
        }
        if (operation is { IsCompleted: false }) return;
        if (operation != null)
        {
            var finish = complete!;
            operation = null;
            complete = null;
            try { finish(); }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "ARR server operation failed");
                chatGui.Print(T("El servidor no pudo completar la operación."), "ARR");
                if ((ex is System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.BadRequest } or InvalidDataException) &&
                    configuration.Profiles.Any(p => p.Id == configuration.ActiveProfileId) && !confirmed.ContainsKey(configuration.ActiveProfileId))
                    failedImport = configuration.ActiveProfileId;
                loaded = false;
                selected = Guid.Empty;
                retryAt = Environment.TickCount64 + 5000;
                return;
            }
        }
        if (!server.Connected)
        {
            selected = Guid.Empty;
            loaded = false;
            return;
        }
        var now = Environment.TickCount64;
        if (now < retryAt) return;
        if (!loaded || refreshRequested && (selected == Guid.Empty || configuration.Profiles.All(p => p.Id != configuration.ActiveProfileId) || Ready(configuration.ActiveProfile)))
        {
            refreshRequested = false;
            Start(server.ListProfiles(), list =>
            {
                confirmed.Clear();
                foreach (var item in list) Accept(item);
                foreach (var removed in configuration.Profiles.Where(p => configuration.ServerProfiles.Contains(p.Id) && !confirmed.ContainsKey(p.Id)).ToArray())
                    RemoveLocalProfile(removed);
                configuration.ServerProfiles.IntersectWith(confirmed.Keys);
                if (configuration.Profiles.All(p => p.Id != configuration.ActiveProfileId || p.IsArchived))
                    configuration.ActiveProfileId = configuration.Profiles.FirstOrDefault(p => !p.IsArchived)?.Id ?? Guid.Empty;
                loaded = true;
                saveConfiguration(configuration);
            });
            return;
        }
        var profile = configuration.Profiles.FirstOrDefault(p => p.Id == configuration.ActiveProfileId && !p.IsArchived);
        if (profile == null) return;
        if (failedImport != profile.Id) failedImport = Guid.Empty;
        if (failedImport == profile.Id) return;
        if (deferredSelection is Guid next && Ready(profile))
        {
            deferredSelection = null;
            SetActiveProfile(next);
            return;
        }
        if (selected != profile.Id)
        {
            Start(server.LoadOrCreate(profile, !configuration.ServerProfiles.Contains(profile.Id)), saved =>
            {
                Accept(saved);
                selected = saved.Id;
                saveConfiguration(configuration);
            });
            return;
        }
        var fields = Fields.From(profile);
        if (fields == confirmed[profile.Id].Values) return;
        if (draftId != profile.Id || draft != fields)
        {
            draft = fields;
            draftId = profile.Id;
            editDue = now + 700;
        }
        if (now < editDue) return;
        Start(server.UpdateProfile(profile.Id, confirmed[profile.Id].Revision, fields), saved =>
        {
            if (Fields.From(profile) == fields) Accept(saved);
            else confirmed[profile.Id] = saved;
        });
    }

    private bool StartCreation(CharacterProfile profile)
    {
        if (!loaded || LocalServer is not { Connected: true } server || operation != null)
        {
            ReportUnavailable();
            return false;
        }
        Start(server.LoadOrCreate(profile), saved =>
        {
            Accept(saved);
            selected = saved.Id;
            SetActiveProfile(saved.Id);
        });
        return true;
    }

    private void DeleteProfile(CharacterProfile profile)
    {
        if (operation != null || !loaded || LocalServer is not { Connected: true } server)
        {
            ReportUnavailable();
            return;
        }
        if (!confirmed.TryGetValue(profile.Id, out var saved))
        {
            RemoveLocalProfile(profile);
            return;
        }
        operation = server.DeleteAsync(profile.Id, saved.Revision);
        var deletion = operation;
        complete = () =>
        {
            deletion.GetAwaiter().GetResult();
            if (selected == profile.Id) selected = Guid.Empty;
            confirmed.Remove(profile.Id);
            configuration.ServerProfiles.Remove(profile.Id);
            RemoveLocalProfile(profile);
        };
    }

    private void ChangeLevel(CharacterProfile profile, Step? step)
    {
        if (!Ready(profile)) { ReportUnavailable(); return; }
        var saved = confirmed[profile.Id];
        var steps = (saved.Build?.Steps ?? []).ToList();
        if (step != null) steps.Add(step);
        else if (steps.Count > 0) steps.RemoveAt(steps.Count - 1);
        Start(LocalServer!.UpdateProfile(profile.Id, saved.Revision, saved.Values, steps.ToArray()), Accept);
    }

    private void Roll(string check, int faces = 20, string? title = null)
    {
        if (configuration.Profiles.All(p => p.Id != configuration.ActiveProfileId) || !Ready(configuration.ActiveProfile))
        {
            ReportUnavailable();
            return;
        }
        Start(LocalServer!.RollAsync(confirmed[selected], check, CurrentRollMode(), manualModifier, manualReason.Trim(), faces, title),
            roll => Present(roll, true));
    }

    private void Present(RollResponse response, bool mine)
    {
        var label = response.Check switch
        {
            "custom" => Localization.Format(configuration.Language, "Dado personalizado · {0}", response.Title ?? ""),
            var key when key.StartsWith("skill:") => $"{T("Habilidad")} · {T(Skills.First(s => s.Id == key).Name)}",
            var key when key.StartsWith("save:") => $"{T("Salvación")} · {T(Attributes.First(a => a.Abbreviation == key[5..]).Name)}",
            var key => $"{T("Característica")} · {T(Attributes.First(a => a.Abbreviation == key).Name)}"
        };
        var roll = new SharedRoll(response.Actor, label, response.Faces, response.First, response.Second, response.Kept,
            response.Mode, response.Modifier, response.Rank, response.Bonus, response.Proficiency, response.Extra,
            response.Reason ?? "", DateTimeOffset.UtcNow);
        PrintRollToChat(roll, mine);
        if (IsOpen) pendingRollPresentations.Enqueue((roll, mine));
    }
}
