using Dalamud.Bindings.ImGui;

namespace A_Roleplay_Reborn;

internal sealed class PairingPanel
{
    private LocalServerConnection.PairList? list;
    private Task<LocalServerConnection.PairList>? reading;
    private Task? changing;
    private string code = "";
    private string notice = "";
    private string? confirm;
    private int version = -1;
    private long nextRead;

    internal void Draw(LocalServerConnection server, Func<string,string> translate)
    {
        if (server.Expired)
        {
            ImGui.TextWrapped(translate("Sesión caducada o revocada."));
            if (ImGui.Button(translate("Reintentar"))) server.Retry();
            return;
        }
        if (!server.Connected)
        {
            if (ImGui.Button(translate("Reintentar"))) server.Retry();
            return;
        }
        var now = Environment.TickCount64;
        if (reading is { IsCompleted: true })
        {
            if (reading.IsCompletedSuccessfully) list = reading.Result;
            else { _ = reading.Exception; notice = "Error al consultar emparejamientos"; }
            reading = null;
        }
        if (changing is { IsCompleted: true })
        {
            notice = changing.IsCompletedSuccessfully ? "Solicitud procesada" : "No se pudo completar la solicitud";
            _ = changing.Exception;
            changing = null;
            nextRead = 0;
        }
        if (reading == null && (version != server.PairVersion || now >= nextRead))
        {
            version = server.PairVersion;
            nextRead = now + 60000;
            reading = server.ReadPairs();
        }
        if (notice.Length > 0) ImGui.TextWrapped(translate(notice));
        if (list == null) return;
        ImGui.TextWrapped($"{translate("Mi código")}: {list.Code}");
        if (ImGui.SmallButton(translate("Copiar código"))) ImGui.SetClipboardText(list.Code.ToString());
        ImGui.SameLine();
        Confirm("Regenerar código", () => server.ManagePairs(false));
        ImGui.TextUnformatted(translate("Código de otra persona"));
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##pair-code", ref code, 40);
        var valid = Guid.TryParse(code.Trim(), out var target) && target != list.Code && target != Guid.Empty;
        ImGui.BeginDisabled(changing != null || !valid);
        if (ImGui.Button(translate("Enviar petición")))
        {
            changing = server.ChangePair(target, "request");
            code = "";
        }
        ImGui.EndDisabled();

        Group("Peticiones pendientes", "pending");
        Group("Personas emparejadas", "active");
        Group("Personas bloqueadas", "blocked");
        if (ImGui.CollapsingHeader(translate("Grupo temporal")))
            foreach (var peer in server.PresentPeers.Where(p => !list.Peers.Any(saved => saved.PeerId == p.Account && saved.State == "active")))
                ImGui.TextWrapped(peer.Name);

        if (ImGui.CollapsingHeader(translate("Historial de emparejamientos")))
        {
            if (list.History.Length == 0) ImGui.TextDisabled(translate("Sin encuentros registrados"));
            else Confirm("Borrar mi historial", () => server.ManagePairs(true));
            foreach (var item in list.History)
            {
                var kind = item.Kind switch { "party" => "Grupo temporal", "day" => "24 h", _ => "Permanente" };
                ImGui.TextUnformatted($"{item.Since.LocalDateTime:g} · {translate(kind)}");
                ImGui.TextUnformatted(item.Name ?? item.Peer.ToString());
                ImGui.Separator();
            }
        }
        if (ImGui.CollapsingHeader(translate("Sesión ARR")))
        {
            ImGui.TextUnformatted($"ARR · {server.Account}");
            ImGui.TextUnformatted($"{translate("Hasta")} {server.ExpiresAt?.LocalDateTime:g}");
            Confirm("Renovar sesión y cerrar las demás", server.Renew);
        }

        void Confirm(string label, Func<Task> run)
        {
            ImGui.PushID(label);
            ImGui.BeginDisabled(changing != null);
            if (confirm == label)
            {
                ImGui.TextWrapped(translate(label));
                if (ImGui.SmallButton(translate("Aceptar")))
                {
                    changing = run();
                    confirm = null;
                }
                ImGui.SameLine();
                if (ImGui.SmallButton(translate("Cancelar"))) confirm = null;
            }
            else if (ImGui.SmallButton(translate(label))) confirm = label;
            ImGui.EndDisabled();
            ImGui.PopID();
        }

        void Group(string title, string state)
        {
            if (!ImGui.CollapsingHeader(translate(title))) return;
            foreach (var peer in list.Peers.Where(p => p.State == state))
            {
                ImGui.PushID(peer.PeerId.ToString());
                var present = server.PresentPeers.FirstOrDefault(p => p.Account == peer.PeerId);
                ImGui.TextWrapped(present?.Name ?? peer.PeerId.ToString());
                if (peer.Expires is { } expiry) ImGui.TextWrapped($"{translate("Hasta")} {expiry.LocalDateTime:g}");
                ImGui.BeginDisabled(changing != null);
                if (state == "pending" && !peer.InitiatedByMe)
                {
                    Action("Aceptar", "accept");
                    ImGui.SameLine();
                    Action("Aceptar 24 h", "day");
                    Action("Rechazar", "remove");
                    ImGui.SameLine();
                    Action("Bloquear", "block");
                }
                else if (state == "active")
                {
                    Action(peer.Paused ? "Reanudar" : "Pausar", peer.Paused ? "resume" : "pause");
                    ImGui.SameLine();
                    Action("Desemparejar", "remove");
                    ImGui.SameLine();
                    Action("Bloquear", "block");
                }
                else Action(state == "blocked" ? "Desbloquear" : "Cancelar petición", "remove");
                ImGui.EndDisabled();
                ImGui.PopID();
                void Action(string label, string action)
                {
                    if (ImGui.SmallButton(translate(label))) changing = server.ChangePair(peer.PeerId, action);
                }
            }
        }
    }
}
