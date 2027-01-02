using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Command;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace A_Roleplay_Reborn;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider Readback { get; private set; } = null!;

    private const string ToggleCommand = "/arr";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IKeyState KeyState { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    [PluginService]
    internal static IObjectTable ObjectTable { get; private set; } = null!;

    [PluginService]
    internal static IChatGui ChatGui { get; private set; } = null!;

    [PluginService]
    internal static ITextureProvider TextureProvider { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("A_Roleplay_Reborn");
    private readonly FileDialogManager fileDialogManager = new();
    private readonly PluginConfiguration configuration;
    private readonly MainWindow mainWindow;
    private readonly RollWidgetWindow rollWidget;
    private readonly WelcomeWindow welcomeWindow;
    [PluginService]
    internal static IPartyList PartyList { get; private set; } = null!;
    private bool hotkeyWasDown;
    [PluginService]
    internal static IClientState ClientState { get; private set; } = null!;
    [PluginService]
    internal static IPlayerState PlayerState { get; private set; } = null!;
    private bool assignmentUnavailable;

    public Plugin()
    {
        var storedConfiguration = PluginInterface.GetPluginConfig() as PluginConfiguration;
        var requireFirstProfile = storedConfiguration is null;
        configuration = storedConfiguration ?? new PluginConfiguration();
        configuration.InitializeProfiles();
        mainWindow = new MainWindow(configuration, SaveConfiguration, ObjectTable, ChatGui, fileDialogManager, TextureProvider, requireFirstProfile);
        mainWindow.LocalServer = new LocalServerConnection(PluginInterface.GetPluginConfigDirectory());
        rollWidget = new RollWidgetWindow(mainWindow, configuration, mainWindow.DiceMenuIcon, SaveConfiguration);
        welcomeWindow = new WelcomeWindow(configuration, () =>
        {
            mainWindow.OpenCharacterCreation();
        });
        mainWindow.OpenWelcome = () => welcomeWindow.IsOpen = true;
        welcomeWindow.IsOpen = requireFirstProfile;
        if (requireFirstProfile)
            mainWindow.IsOpen = false;
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(rollWidget);
        windowSystem.AddWindow(welcomeWindow);

        ContextMenu.OnMenuOpened += mainWindow.OnContextMenu;
        PluginInterface.UiBuilder.Draw += OnDraw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainWindow;

        CommandManager.AddHandler(
            ToggleCommand,
            new CommandInfo((_, args) => HandleCommand(args))
            {
                HelpMessage = Localization.Get(configuration.Language, "Uso: /arr [open|close|widget|mini|roll <característica|salvación|habilidad>|switch <nombre de ficha>]. Ej.: /arr roll Atletismo") + " /arr welcome",
                ShowInHelp = true,
            });
    }

    public void Dispose()
    {
        CommandManager.RemoveHandler(ToggleCommand);
        PluginInterface.UiBuilder.Draw -= OnDraw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainWindow;
        ContextMenu.OnMenuOpened -= mainWindow.OnContextMenu;
        mainWindow.ClosePublicSheet();
        windowSystem.RemoveAllWindows();
        mainWindow.DisposeAudio();
        mainWindow.LocalServer?.DisposeAsync().AsTask().GetAwaiter().GetResult();

    }

    private void HandleCommand(string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "close":
                mainWindow.IsOpen = false;
                break;
            case "open":
                mainWindow.OpenRolls();
                break;
            case "welcome":
                welcomeWindow.IsOpen = !welcomeWindow.IsOpen;
                break;
            case "widget":
            case "mini":
                configuration.RollWidgetEnabled = !configuration.RollWidgetEnabled;
                SaveConfiguration(configuration);
                ChatGui.Print(Localization.Get(configuration.Language, configuration.RollWidgetEnabled
                    ? "[ARR] Roll miniwidget enabled."
                    : "[ARR] Roll miniwidget disabled."));
                break;
            default:
                HandleExtendedCommand(args.Trim());
                break;
        }
    }

    private void HandleExtendedCommand(string args)
    {
        var separator = args.IndexOf(' ');
        if (separator > 0)
        {
            var verb = args[..separator].Trim();
            var value = args[(separator + 1)..].Trim();
            if (verb.Equals("roll", StringComparison.OrdinalIgnoreCase))
            {
                if (!mainWindow.TryRollByName(value))
                    ChatGui.Print(Localization.Get(configuration.Language, "[ARR] Tirada no reconocida. Usa una característica, 'salvación Fuerza' o el nombre de una habilidad."));
                return;
            }
            if (verb.Equals("switch", StringComparison.OrdinalIgnoreCase))
            {
                if (!mainWindow.SwitchProfile(value))
                    ChatGui.Print(Localization.Format(configuration.Language, "[ARR] No se encontró una ficha activa llamada '{0}'.", value));
                return;
            }
        }
        ToggleMainWindow();
    }

    private void ToggleMainWindow()
    {
        if (mainWindow.IsOpen)
            mainWindow.IsOpen = false;
        else
            mainWindow.OpenRolls();
    }

    private void OnDraw()
    {
        try
        {
            var hotkeyDown = KeyState[VirtualKey.CONTROL]
                && KeyState[VirtualKey.SHIFT]
                && KeyState[VirtualKey.R];

            if (hotkeyDown && !hotkeyWasDown)
            {
                if (mainWindow.IsOpen)
                    mainWindow.IsOpen = false;
                else
                    mainWindow.OpenRolls();
            }

            hotkeyWasDown = hotkeyDown;
            if (!assignmentUnavailable)
            {
                try { mainWindow.UpdateLoginAssignment(); }
                catch (MissingMemberException ex)
                {
                    assignmentUnavailable = true;
                    Log.Warning(ex, "ARR automatic character assignment unavailable in this Dalamud version.");
                }
            }
            mainWindow.UpdateServer();
            if (mainWindow.LocalServer is { PresenceDue: true })
            {
                var player = ObjectTable.LocalPlayer;
                mainWindow.LocalServer.UpdatePresence(player?.EntityId ?? 0, ClientState.TerritoryType,
                player?.CurrentWorld.RowId ?? 0, ObjectTable.OfType<Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter>().Select(p => p.EntityId).Take(512).ToArray(),
                configuration.AutoPairParty, configuration.AutoPairParty ? PartyList.Select(p => p.EntityId).ToArray() : []);
            }
            ApplyLavenderTheme(configuration);
            try
            {
                rollWidget.IsOpen = configuration.RollWidgetEnabled;
                windowSystem.Draw();
                mainWindow.DrawSocial();
                fileDialogManager.Draw();
            }
            finally
            {
                ImGui.PopStyleVar(2);
                ImGui.PopStyleColor(11);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "A Roleplay Reborn UI draw failed.");
        }
    }

    private void SaveConfiguration(PluginConfiguration configuration)
        => PluginInterface.SavePluginConfig(configuration.ForStorage());

    private static void ApplyLavenderTheme(PluginConfiguration configuration)
    {
        var r = configuration.AccentRed;
        var g = configuration.AccentGreen;
        var b = configuration.AccentBlue;
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new Vector4(0.12f + r * 0.035f, 0.12f + g * 0.035f, 0.15f + b * 0.035f, 0.88f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.13f, 0.13f, 0.16f, 0.48f));
        ImGui.PushStyleColor(ImGuiCol.TitleBg, new Vector4(0.13f + r * 0.30f, 0.13f + g * 0.27f, 0.17f + b * 0.30f, 0.98f));
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive, new Vector4(0.18f + r * 0.38f, 0.16f + g * 0.34f, 0.21f + b * 0.38f, 1f));
        ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, new Vector4(0.13f + r * 0.30f, 0.13f + g * 0.27f, 0.17f + b * 0.30f, 0.8f));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(0.23f, 0.22f, 0.27f, 0.88f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, new Vector4(0.18f + r * 0.28f, 0.18f + g * 0.23f, 0.21f + b * 0.28f, 0.92f));
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, new Vector4(0.20f + r * 0.32f, 0.19f + g * 0.27f, 0.23f + b * 0.31f, 0.96f));
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.15f + r * 0.28f, 0.14f + g * 0.25f, 0.18f + b * 0.30f, 0.9f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.19f + r * 0.40f, 0.17f + g * 0.34f, 0.22f + b * 0.42f, 0.95f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.21f + r * 0.44f, 0.19f + g * 0.38f, 0.24f + b * 0.46f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 12f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 7f);
    }
}
