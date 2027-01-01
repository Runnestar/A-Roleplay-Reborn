using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;

namespace A_Roleplay_Reborn;

/// <summary>Compact hover-to-expand launcher for the most common roll actions.</summary>
public sealed class RollWidgetWindow : Window
{
    private readonly MainWindow mainWindow;
    private readonly PluginConfiguration configuration;
    private readonly ISharedImmediateTexture diceIcon;
    private readonly Action<PluginConfiguration> saveConfiguration;
    private bool expanded;
    private bool wasHovered;
    private bool expandedSizeApplied;

    private static readonly (string Name, string Id)[] Skills =
    [
        ("Acrobacias", "skill:acrobatics"), ("Trato con animales", "skill:animal-handling"),
        ("Arcanos", "skill:arcana"), ("Atletismo", "skill:athletics"),
        ("Engaño", "skill:deception"), ("Historia", "skill:history"),
        ("Perspicacia", "skill:insight"), ("Intimidación", "skill:intimidation"),
        ("Investigación", "skill:investigation"), ("Medicina", "skill:medicine"),
        ("Naturaleza", "skill:nature"), ("Percepción", "skill:perception"),
        ("Interpretación", "skill:performance"), ("Persuasión", "skill:persuasion"),
        ("Religión", "skill:religion"), ("Juego de manos", "skill:sleight-of-hand"),
        ("Sigilo", "skill:stealth"), ("Supervivencia", "skill:survival"),
    ];

    public RollWidgetWindow(MainWindow mainWindow, PluginConfiguration configuration, ISharedImmediateTexture diceIcon, Action<PluginConfiguration> saveConfiguration) : base("###ARRRollWidget", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)
    {
        this.mainWindow = mainWindow;
        this.configuration = configuration;
        this.diceIcon = diceIcon;
        this.saveConfiguration = saveConfiguration;
        Size = new Vector2(58, 58);
        SizeCondition = ImGuiCond.FirstUseEver;
        Position = new Vector2(70, 260);
        PositionCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = false;
        AllowPinning = false;
    }

    public override void Draw()
    {
        if (wasHovered && !expandedSizeApplied)
        {
            Size = new Vector2(configuration.RollWidgetExpandedWidth, configuration.RollWidgetExpandedHeight);
            SizeCondition = ImGuiCond.Always;
            expandedSizeApplied = true;
        }
        else if (!wasHovered && expandedSizeApplied)
        {
            Size = new Vector2(58, 58);
            SizeCondition = ImGuiCond.Always;
            expandedSizeApplied = false;
        }
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 24f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 20f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(7, 7));
        if (wasHovered)
        {
            var windowMin = ImGui.GetWindowPos();
            ImGui.GetWindowDrawList().AddRectFilled(windowMin, windowMin + ImGui.GetWindowSize(), ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.15f, 0.92f)), 18f);
        }

        var clicked = ImGui.InvisibleButton("##arr-widget-trigger", new Vector2(44, 44));
        var buttonMin = ImGui.GetItemRectMin();
        var buttonMax = ImGui.GetItemRectMax();
        var center = (buttonMin + buttonMax) * 0.5f;
        var accent = new Vector4(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue, 1f);
        var hovered = ImGui.IsItemHovered();
        ImGui.GetWindowDrawList().AddCircleFilled(center, hovered ? 23f : 22f, ImGui.GetColorU32(accent), 48);
        var icon = diceIcon.GetWrapOrEmpty();
        if (icon.Handle != nint.Zero)
        {
            var iconPadding = hovered ? 5f : 6f;
            ImGui.GetWindowDrawList().AddImage(icon.Handle, buttonMin + new Vector2(iconPadding), buttonMax - new Vector2(iconPadding), Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(0.96f, 0.94f, 1f, 1f)));
        }
        if (clicked)
            mainWindow.OpenRolls();
        if (hovered)
            ImGui.SetTooltip(Localization.Get(configuration.Language, "Tiradas rápidas · pasa el cursor para desplegar"));

        expanded = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) || wasHovered;
        if (expanded)
        {
            var actualSize = ImGui.GetWindowSize();
            var width = Math.Clamp(actualSize.X, 220f, 600f);
            var height = Math.Clamp(actualSize.Y, 300f, 1000f);
            if (actualSize.X > 100f && actualSize.Y > 100f
                && (Math.Abs(width - configuration.RollWidgetExpandedWidth) > 1f || Math.Abs(height - configuration.RollWidgetExpandedHeight) > 1f))
            {
                configuration.RollWidgetExpandedWidth = width;
                configuration.RollWidgetExpandedHeight = height;
                // SizeCondition remains Always for this hidden window. Keep its requested size
                // in sync with ImGui's live size so the next frame doesn't snap back.
                Size = new Vector2(width, height);
                saveConfiguration(configuration);
            }
            ImGui.Separator();
            ImGui.TextDisabled(Localization.Get(configuration.Language, "Características"));
            DrawChoice(Localization.Get(configuration.Language, "Fuerza"), "FUE", () => mainWindow.RollAttribute("FUE"));
            DrawChoice(Localization.Get(configuration.Language, "Destreza"), "DES", () => mainWindow.RollAttribute("DES"));
            DrawChoice(Localization.Get(configuration.Language, "Constitución"), "CON", () => mainWindow.RollAttribute("CON"));
            DrawChoice(Localization.Get(configuration.Language, "Inteligencia"), "INT", () => mainWindow.RollAttribute("INT"));
            DrawChoice(Localization.Get(configuration.Language, "Sabiduría"), "SAB", () => mainWindow.RollAttribute("SAB"));
            DrawChoice(Localization.Get(configuration.Language, "Carisma"), "CAR", () => mainWindow.RollAttribute("CAR"));
            ImGui.TextDisabled(Localization.Get(configuration.Language, "Salvaciones"));
            DrawChoice(Localization.Get(configuration.Language, "Fuerza"), "save-FUE", () => mainWindow.RollSavingThrow("FUE"));
            DrawChoice(Localization.Get(configuration.Language, "Destreza"), "save-DES", () => mainWindow.RollSavingThrow("DES"));
            DrawChoice(Localization.Get(configuration.Language, "Constitución"), "save-CON", () => mainWindow.RollSavingThrow("CON"));
            DrawChoice(Localization.Get(configuration.Language, "Inteligencia"), "save-INT", () => mainWindow.RollSavingThrow("INT"));
            DrawChoice(Localization.Get(configuration.Language, "Sabiduría"), "save-SAB", () => mainWindow.RollSavingThrow("SAB"));
            DrawChoice(Localization.Get(configuration.Language, "Carisma"), "save-CAR", () => mainWindow.RollSavingThrow("CAR"));
            if (ImGui.CollapsingHeader(Localization.Get(configuration.Language, "Habilidades")))
            {
                foreach (var (name, id) in Skills)
                    DrawChoice(Localization.Get(configuration.Language, name), id, () => mainWindow.RollSkillById(id));
            }
        }
        wasHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        ImGui.PopStyleVar(3);
    }

    private static void DrawChoice(string label, string id, Action roll)
    {
        if (ImGui.Button($"{label}##{id}", new Vector2(-1, 23)))
            roll();
    }
}
