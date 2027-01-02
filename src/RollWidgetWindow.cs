using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;

namespace A_Roleplay_Reborn;

public sealed class RollWidgetWindow : Window
{
    private readonly MainWindow mainWindow;
    private readonly PluginConfiguration configuration;
    private readonly ISharedImmediateTexture diceIcon;
    private readonly Action<PluginConfiguration> saveConfiguration;
    private bool wasHovered;
    private bool expandedSizeApplied;
    private int category = -1;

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

    private static readonly (string Name, string Id)[] Attributes =
    [
        ("Fuerza", "FUE"), ("Destreza", "DES"), ("Constitución", "CON"),
        ("Inteligencia", "INT"), ("Sabiduría", "SAB"), ("Carisma", "CAR"),
    ];

    public RollWidgetWindow(MainWindow mainWindow, PluginConfiguration configuration, ISharedImmediateTexture diceIcon, Action<PluginConfiguration> saveConfiguration)
        : base("###ARRRollWidget", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.mainWindow = mainWindow;
        this.configuration = configuration;
        this.diceIcon = diceIcon;
        this.saveConfiguration = saveConfiguration;
        Size = new Vector2(64, 64);
        SizeCondition = ImGuiCond.Always;
        Position = new Vector2(70, 260);
        PositionCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = false;
        AllowPinning = false;
    }

    public override void PreDraw()
    {
        if (wasHovered && !expandedSizeApplied)
        {
            expandedSizeApplied = true;
            category = 0;
        }
        else if (!wasHovered && expandedSizeApplied)
        {
            expandedSizeApplied = false;
            category = -1;
        }
        const ImGuiWindowFlags compactFlags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        Flags = wasHovered ? Flags & ~compactFlags : Flags | compactFlags;
        Flags |= ImGuiWindowFlags.NoResize;
        SizeCondition = ImGuiCond.Always;
        if (!expandedSizeApplied)
        {
            Size = new Vector2(64, 64);
            return;
        }

        string[] names = ["Características", "Salvaciones", "Habilidades"];
        var headingWidth = names.Max(name => ImGui.CalcTextSize(Localization.Get(configuration.Language, name)).X);
        var width = Math.Max(category == 2 ? 420f : 240f, headingWidth + 100f);
        var count = configuration.HasActiveProfile ? (category == 2 ? Skills.Length : Attributes.Length) : 0;
        if (category == 2) count = (count + 1) / 2;
        var rowHeight = 23f + ImGui.GetStyle().ItemSpacing.Y;
        var height = 145f + count * rowHeight;
        var screenHeight = Math.Max(150f, ImGui.GetIO().DisplaySize.Y - 40f);
        Size = new Vector2(width, Math.Min(height, screenHeight));
    }

    public override void Draw()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 24f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 24f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(7, 7));
        if (expandedSizeApplied)
        {
            var min = ImGui.GetWindowPos();
            ImGui.GetWindowDrawList().AddRectFilled(min, min + ImGui.GetWindowSize(), ImGui.GetColorU32(new Vector4(0.12f, 0.12f, 0.15f, 0.92f)), 18f);
        }
        if (!expandedSizeApplied)
            ImGui.SetCursorPos(new Vector2(10, 10));
        var clicked = ImGui.InvisibleButton("##arr-widget-trigger", new Vector2(44, 44));
        var buttonMin = ImGui.GetItemRectMin();
        var buttonMax = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        var accent = new Vector4(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue, 1f);
        ImGui.GetWindowDrawList().AddCircleFilled((buttonMin + buttonMax) * 0.5f, 22f, ImGui.GetColorU32(accent), 48);
        var icon = diceIcon.GetWrapOrEmpty();
        if (icon.Handle != nint.Zero)
            ImGui.GetWindowDrawList().AddImage(icon.Handle, buttonMin + new Vector2(6), buttonMax - new Vector2(6), Vector2.Zero, Vector2.One);
        if (clicked)
            mainWindow.OpenRolls();
        if (hovered)
            ImGui.SetTooltip(Localization.Get(configuration.Language, "Tiradas rápidas · pasa el cursor para desplegar"));

        if (expandedSizeApplied)
        {
            if (category >= 0)
            {
                string[] sectionNames = ["Características", "Salvaciones", "Habilidades"];
                var heading = Localization.Get(configuration.Language, sectionNames[category]);
                var textSize = ImGui.CalcTextSize(heading);
                var rightEdge = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
                var textPos = new Vector2((buttonMax.X + rightEdge - textSize.X) * 0.5f, (buttonMin.Y + buttonMax.Y - textSize.Y) * 0.5f);
                ImGui.GetWindowDrawList().AddText(textPos, ImGui.GetColorU32(ImGuiCol.Text), heading);
            }
            ImGui.Separator();
            string[] names = ["Características", "Salvaciones", "Habilidades"];
            string[] symbols = ["C", "S", "H"];
            for (var index = 0; index < names.Length; index++)
            {
                if (index > 0) ImGui.SameLine();
                var selected = category == index;
                if (selected) ImGui.PushStyleColor(ImGuiCol.Button, accent);
                ImGui.Button(symbols[index] + "##category", new Vector2(44, 44));
                if (ImGui.IsItemHovered())
                {
                    category = index;
                    ImGui.SetTooltip(Localization.Get(configuration.Language, names[index]));
                }
                if (selected) ImGui.PopStyleColor();
            }
            if (category >= 0 && configuration.HasActiveProfile)
            {
                ImGui.Separator();
                if (category == 2)
                {
                    if (ImGui.BeginTable("arr-widget-skills", 2, ImGuiTableFlags.SizingStretchSame))
                    {
                        var rows = (Skills.Length + 1) / 2;
                        for (var row = 0; row < rows; row++)
                        {
                            ImGui.TableNextRow();
                            for (var column = 0; column < 2; column++)
                            {
                                ImGui.TableNextColumn();
                                var index = column * rows + row;
                                if (index >= Skills.Length) continue;
                                var (name, id) = Skills[index];
                                DrawChoice(Localization.Get(configuration.Language, name), id, () => mainWindow.RollSkillById(id));
                            }
                        }
                        ImGui.EndTable();
                    }
                }
                else
                    foreach (var (name, id) in Attributes)
                        DrawChoice(Localization.Get(configuration.Language, name), id, () =>
                        {
                            if (category == 0) mainWindow.RollAttribute(id);
                            else mainWindow.RollSavingThrow(id);
                        });
            }
        }
        wasHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        ImGui.PopStyleVar(3);
    }

    private static void DrawChoice(string label, string id, Action roll)
    {
        var mode = Plugin.KeyState[VirtualKey.CONTROL] ? 2 : Plugin.KeyState[VirtualKey.SHIFT] ? 1 : 0;
        var color = mode == 1 ? new Vector4(0.18f, 0.48f, 0.26f, 1) : new Vector4(0.58f, 0.16f, 0.20f, 1);
        if (mode != 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, color * new Vector4(1.2f, 1.2f, 1.2f, 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color);
        }
        if (ImGui.Button($"{label}##{id}", new Vector2(-1, 23))) roll();
        if (mode != 0) ImGui.PopStyleColor(3);
    }
}
