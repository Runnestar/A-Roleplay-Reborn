using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using NAudio.Wave;

namespace A_Roleplay_Reborn;

public sealed partial class MainWindow : Window
{
    private enum Section { CharacterSheet, Rolls, RollHistory, Characters, Synchronization, Settings }

    private sealed record SkillDefinition(string Name, string Attribute, string Id);

    private sealed record AttributeDefinition(string Name, string Abbreviation, Func<CharacterProfile, int> GetValue, Action<CharacterProfile, int> SetValue);

    private static readonly AttributeDefinition[] Attributes =
    [
        new("Fuerza", "FUE", profile => profile.Strength, (profile, value) => profile.Strength = value),
        new("Destreza", "DES", profile => profile.Dexterity, (profile, value) => profile.Dexterity = value),
        new("Constitución", "CON", profile => profile.Constitution, (profile, value) => profile.Constitution = value),
        new("Inteligencia", "INT", profile => profile.Intelligence, (profile, value) => profile.Intelligence = value),
        new("Sabiduría", "SAB", profile => profile.Wisdom, (profile, value) => profile.Wisdom = value),
        new("Carisma", "CAR", profile => profile.Charisma, (profile, value) => profile.Charisma = value),
    ];

    private static readonly SkillDefinition[] Skills =
    [
        new("Acrobacias", "DES", "skill:acrobatics"),
        new("Trato con animales", "SAB", "skill:animal-handling"),
        new("Arcanos", "INT", "skill:arcana"),
        new("Atletismo", "FUE", "skill:athletics"),
        new("Engaño", "CAR", "skill:deception"),
        new("Historia", "INT", "skill:history"),
        new("Perspicacia", "SAB", "skill:insight"),
        new("Intimidación", "CAR", "skill:intimidation"),
        new("Investigación", "INT", "skill:investigation"),
        new("Medicina", "SAB", "skill:medicine"),
        new("Naturaleza", "INT", "skill:nature"),
        new("Percepción", "SAB", "skill:perception"),
        new("Interpretación", "CAR", "skill:performance"),
        new("Persuasión", "CAR", "skill:persuasion"),
        new("Religión", "INT", "skill:religion"),
        new("Juego de manos", "DES", "skill:sleight-of-hand"),
        new("Sigilo", "DES", "skill:stealth"),
        new("Supervivencia", "SAB", "skill:survival"),
    ];

    private readonly PluginConfiguration configuration;
    private readonly Action<PluginConfiguration> saveConfiguration;
    private readonly IObjectTable objectTable;
    private readonly IChatGui chatGui;
    private readonly FileDialogManager fileDialogManager;
    private readonly ITextureProvider textureProvider;
    private readonly ISharedImmediateTexture[] menuIcons;
    private readonly ISharedImmediateTexture trashIcon;
    private readonly Dictionary<Guid, float> cardHoverProgress = [];
    private AudioFileReader? rollSoundReader;
    private WaveOutEvent? rollSoundOutput;
    private readonly double[] menuHoverStarted = new double[6];
    private readonly List<(SharedRoll Roll, bool IsMine)> rollHistory = [];
    private readonly ConcurrentQueue<(SharedRoll Roll, bool Mine)> pendingRollPresentations = new();
    private Section activeSection = Section.Rolls;
    private string characterName;
    private string currentGameCharacterKey = string.Empty;
    private string currentGameCharacterName = "No detectado";
    private string manualReason = string.Empty;
    private string manualModifierText = "0";
    private int manualModifier;
    private int customDiceFaces = 4;
    private string customDiceTitle = string.Empty;
    private SharedRoll? currentRoll;
    private bool currentRollIsMine;
    private double rollAnimationStart;
    private string? profileNotice;
    private double profileNoticeUntil;
    private CharacterProfile creationDraft = new();
    private readonly HashSet<string> creationSkills = new(StringComparer.Ordinal);
    private readonly HashSet<string> creationSaves = new(StringComparer.Ordinal);
    private string creationName = string.Empty;
    private string creationClass = string.Empty;
    private string levelUpAttribute = "FUE";
    private string levelUpSkillId = string.Empty;
    private string levelUpMasterySkillId = string.Empty;
    private bool levelUpDialogOpen;
    private bool creationDialogOpen;

    public Action? OpenWelcome { get; set; }

    private string T(string source) => Localization.Get(configuration.Language, source);

    public ISharedImmediateTexture DiceMenuIcon => menuIcons[1];

    private string L(string source)
    {
        var marker = source.IndexOf("##", StringComparison.Ordinal);
        if (marker < 0)
            return T(source);
        return T(source[..marker]) + source[marker..];
    }

    public MainWindow(PluginConfiguration configuration, Action<PluginConfiguration> saveConfiguration, IObjectTable objectTable, IChatGui chatGui, FileDialogManager fileDialogManager, ITextureProvider textureProvider, bool requireFirstProfile = false)
        : base("A Roleplay Reborn###ARRMainWindow", ImGuiWindowFlags.NoTitleBar)
    {
        this.configuration = configuration;
        this.saveConfiguration = saveConfiguration;
        this.objectTable = objectTable;
        this.chatGui = chatGui;
        this.fileDialogManager = fileDialogManager;
        this.textureProvider = textureProvider;

        var iconResources = new[]
        {
            "01_documento_lapiz.png",
            "02_d20.png",
            "03_reloj.png",
            "04_persona.png",
            "05_intercambio.png",
            "06_engranaje.png",
        };
        menuIcons = iconResources
            .Select(name => textureProvider.GetFromManifestResource(typeof(MainWindow).Assembly, $"A_Roleplay_Reborn.Assets.MenuIcons.{name}"))
            .ToArray();
        trashIcon = textureProvider.GetFromManifestResource(typeof(MainWindow).Assembly, "A_Roleplay_Reborn.Assets.MenuIcons.07_papelera.png");
        characterName = configuration.HasActiveProfile ? configuration.ActiveProfile.Name : string.Empty;

        Size = new Vector2(880, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = true;
        BgAlpha = 0.88f;
        AllowBackgroundBlur = true;
        ShowCloseButton = false;
    }

    public override void Draw()
    {
        while (pendingRollPresentations.TryDequeue(out var received))
            ShowRoll(received.Roll, received.Mine);
        DrawTopTabs();
        DrawRecovery();
        if (failedImport != Guid.Empty && failedImport == configuration.ActiveProfileId)
            ImGui.TextWrapped(T("Esta ficha local no cumple las reglas del servidor. Crea otra ficha para tirar."));
        if (profileNotice is not null && ImGui.GetTime() < profileNoticeUntil)
            ImGui.TextColored(AccentColor, profileNotice);
        ImGui.Separator();

        ImGui.BeginChild("arr-main-page", Vector2.Zero, false);
        if (LoadingSheet && activeSection is Section.CharacterSheet or Section.Rolls or Section.Characters)
            ImGui.TextWrapped(T("Espera a que el servidor confirme la ficha."));
        else switch (activeSection)
        {
            case Section.Rolls:
                DrawRolls();
                break;
            case Section.RollHistory:
                DrawRollHistory();
                break;
            case Section.Characters:
                DrawCharacters();
                break;
            case Section.Synchronization:
                DrawSynchronization();
                break;
            case Section.Settings:
                DrawSettings();
                break;
            default:
                if (!configuration.HasActiveProfile) DrawNoCharacter();
                else DrawCharacterSheet();
                break;
        }
        ImGui.EndChild();
        DrawCreationDialog();
        DrawRollPopup();
        DrawLevelUpDialog();
    }

    public void OpenRolls()
    {
        refreshRequested = true;
        activeSection = Section.Rolls;
        IsOpen = true;
    }

    public void OpenCharacterCreation()
    {
        IsOpen = true;
        BeginCharacterCreation();
    }

    public bool SwitchProfile(string name)
    {
        var profile = configuration.Profiles.FirstOrDefault(candidate => !candidate.IsArchived
            && string.Equals(candidate.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (profile is null)
            return false;
        SetActiveProfile(profile.Id);
        activeSection = Section.CharacterSheet;
        IsOpen = true;
        return true;
    }

    public bool TryRollByName(string name)
    {
        if (!configuration.HasActiveProfile) return false;
        var query = name.Trim();
        if (query.Length == 0)
            return false;
        var attribute = Attributes.FirstOrDefault(item => string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase)
            || Localization.Languages.Any(language => string.Equals(Localization.Get(language, item.Name), query, StringComparison.OrdinalIgnoreCase))
            || string.Equals(item.Abbreviation, query, StringComparison.OrdinalIgnoreCase));
        if (attribute is not null)
        {
            Roll(attribute.Abbreviation);
            return true;
        }
        AttributeDefinition? save = null;
        var savePrefixes = Localization.Languages.Select(language => $"{Localization.Get(language, "Salvación")} ").ToArray();
        var savePrefix = savePrefixes.FirstOrDefault(prefix => query.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (savePrefix is not null)
        {
            var saveName = query[savePrefix.Length..];
            save = Attributes.FirstOrDefault(item => string.Equals(item.Name, saveName, StringComparison.OrdinalIgnoreCase)
                || Localization.Languages.Any(language => string.Equals(Localization.Get(language, item.Name), saveName, StringComparison.OrdinalIgnoreCase))
                || string.Equals(item.Abbreviation, saveName, StringComparison.OrdinalIgnoreCase));
            if (save is not null)
            {
                Roll($"save:{save.Abbreviation}");
                return true;
            }
            return false;
        }
        var skill = Skills.FirstOrDefault(item => string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase)
            || Localization.Languages.Any(language => string.Equals(Localization.Get(language, item.Name), query, StringComparison.OrdinalIgnoreCase))
            || string.Equals(item.Id, query, StringComparison.OrdinalIgnoreCase));
        if (skill is null)
            return false;
        Roll(skill.Id);
        return true;
    }

    public void RollAttribute(string abbreviation)
    {
        if (!configuration.HasActiveProfile) return;
        var attribute = Attributes.FirstOrDefault(item => item.Abbreviation == abbreviation);
        if (attribute is not null)
            Roll(attribute.Abbreviation);
    }

    public void RollSavingThrow(string abbreviation)
    {
        if (!configuration.HasActiveProfile) return;
        var attribute = Attributes.FirstOrDefault(item => item.Abbreviation == abbreviation);
        if (attribute is null)
            return;
        Roll($"save:{attribute.Abbreviation}");
    }

    public void RollSkillById(string id)
    {
        if (!configuration.HasActiveProfile) return;
        var skill = Skills.FirstOrDefault(item => item.Id == id);
        if (skill is null)
            return;
        Roll(skill.Id);
    }

    public void UpdateLoginAssignment()
    {
        RefreshGameCharacterAssignment();
    }

    private void DrawTopTabs()
    {
        var availableWidth = ImGui.GetContentRegionAvail().X;
        const float gap = 8;
        var buttonWidth = Math.Clamp((availableWidth - 24 - 6 * gap) / 7, 34, 48);
        var closeWidth = buttonWidth;
        var menuWidth = 6 * buttonWidth + 5 * gap;
        if (ImGui.BeginTable("arr-top-toolbar", 3, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoBordersInBody, new Vector2(availableWidth, buttonWidth + 8)))
        {
            ImGui.TableSetupColumn(L("left"), ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableSetupColumn(L("menus"), ImGuiTableColumnFlags.WidthFixed, menuWidth);
            ImGui.TableSetupColumn(L("right"), ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();

            var menuSections = new[]
            {
                (Section.CharacterSheet, T("Ficha del personaje")),
                (Section.Rolls, T("Menú de tiradas")),
                (Section.RollHistory, T("Historial de tiradas")),
                (Section.Characters, T("Lista de personajes")),
                (Section.Synchronization, T("Sincronización")),
                (Section.Settings, T("Configuración")),
            };
            for (var index = 0; index < menuSections.Length; index++)
            {
                if (index > 0)
                    ImGui.SameLine(0, gap);
                DrawMenuIconTab(index, menuSections[index].Item1, menuSections[index].Item2, buttonWidth);
            }
            ImGui.TableNextColumn();
            var rightStart = ImGui.GetCursorPosX();
            ImGui.SetCursorPosX(rightStart + Math.Max(0, ImGui.GetContentRegionAvail().X - closeWidth));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 9f);
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.72f, 0.10f, 0.16f, 0.98f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.12f, 0.18f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 0.16f, 0.2f, 1f));
            if (ImGui.Button(L("×##arr-close-window"), new Vector2(closeWidth, closeWidth)))
                IsOpen = false;
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(L("Cerrar"));
            ImGui.PopStyleColor(3);
            ImGui.PopStyleVar();
            ImGui.EndTable();
        }
    }

    private Vector4 SelectedMenuColor()
    {
        var rgb = new Vector3(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue);
        var max = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z));
        var min = Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z));
        if ((max - min) / Math.Max(max, 0.0001f) < 0.30f && max > 0.45f)
            rgb *= 0.45f / max;
        return new Vector4(rgb, 0.92f);
    }

    private void DrawMenuIconTab(int index, Section section, string tooltip, float width)
    {
        var selected = activeSection == section;
        var background = selected
            ? SelectedMenuColor()
            : new Vector4(0.20f, 0.19f, 0.24f, 0.9f);
        var icon = menuIcons[index].GetWrapOrEmpty();
        var clicked = ImGui.InvisibleButton($"##arr-menu-tab-{index}", new Vector2(width, width));
        var hovered = ImGui.IsItemHovered();
        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();
        var buttonColor = hovered
            ? new Vector4(Math.Min(1, background.X + 0.10f), Math.Min(1, background.Y + 0.10f), Math.Min(1, background.Z + 0.10f), 1f)
            : background;
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(itemMin, itemMax, ImGui.GetColorU32(buttonColor), 9f);
        if (icon.Handle != nint.Zero)
            drawList.AddImageRounded(icon.Handle, itemMin, itemMax, Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(0.96f, 0.94f, 1f, 1f)), 9f);
        else
        {
            ImGui.SetCursorScreenPos(itemMin + new Vector2(width * 0.35f, width * 0.25f));
            ImGui.Text(L("?"));
            ImGui.SetCursorScreenPos(itemMax);
        }
        if (clicked)
        {
            if (section is Section.CharacterSheet or Section.Rolls or Section.Characters) refreshRequested = true;
            activeSection = section;
        }
        if (hovered)
        {
            if (menuHoverStarted[index] <= 0)
                menuHoverStarted[index] = ImGui.GetTime();
            else if (ImGui.GetTime() - menuHoverStarted[index] >= 2)
                ImGui.SetTooltip(tooltip);
        }
        else
        {
            menuHoverStarted[index] = 0;
        }
    }

    private void DrawCharacterSheet()
    {
        var profile = configuration.ActiveProfile;
        DrawPublicProfileFields(profile);
        ImGui.Spacing();
        ImGui.Separator();
        DrawProfileBasics(profile);
        if (ImGui.CollapsingHeader(L("Características"), ImGuiTreeNodeFlags.DefaultOpen))
            DrawAttributes(profile);
        if (ImGui.CollapsingHeader(L("Habilidades"), ImGuiTreeNodeFlags.DefaultOpen))
            DrawSkillProficiencies(profile);
        if (ImGui.CollapsingHeader(L("Salvaciones"), ImGuiTreeNodeFlags.DefaultOpen))
            DrawSavingThrowProficiencies(profile);
    }

    private void DrawProfileBasics(CharacterProfile profile)
    {
        if (ImGui.BeginTable("arr-profile-derived-stats", 5, ImGuiTableFlags.SizingStretchSame))
        {
            DrawReadOnlyStat("Nivel", profile.Level.ToString());
            DrawReadOnlyStat("Bonificador de competencia", FormatModifier(profile.ProficiencyBonus));
            DrawReadOnlyStat("Clase de armadura", profile.ArmorClass.ToString());
            DrawReadOnlyStat("Vitalidad actual", profile.CurrentHp.ToString());
            DrawReadOnlyStat("Vitalidad máxima", profile.MaximumHp.ToString());
            ImGui.EndTable();
        }
        ImGui.BeginDisabled(profile.Level >= 20 || Attributes.All(attribute => attribute.GetValue(profile) >= 20));
        if (ImGui.Button(L("Subir de nivel"), new Vector2(135, 30)))
        {
            levelUpAttribute = Attributes.First(attribute => attribute.GetValue(profile) < 20).Abbreviation;
            levelUpSkillId = string.Empty;
            levelUpMasterySkillId = string.Empty;
            levelUpDialogOpen = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(profile.Level <= 1 || profile.LevelUps.Count == 0);
        if (ImGui.Button(L("Volver al nivel anterior"), new Vector2(195, 30)))
        {
            ChangeLevel(profile, null);
        }
        ImGui.EndDisabled();

    }

    private void DrawReadOnlyStat(string label, string value)
    {
        ImGui.TableNextColumn();
        var labelStartY = ImGui.GetCursorPosY();
        ImGui.TextWrapped(T(label));
        ImGui.SetCursorPosY(labelStartY + 36f);
        ImGui.BeginDisabled();
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText($"##{label}", ref value, 64);
        ImGui.EndDisabled();
    }

    private void DrawPublicProfileFields(CharacterProfile profile)
    {
        if (!ImGui.BeginTable("arr-character-identity-and-portrait", 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable))
            return;
        ImGui.TableSetupColumn(L("Datos"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(L("Retrato"), ImGuiTableColumnFlags.WidthFixed, profile.PortraitSize + 8);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawProfileTextField("Nombre público", profile.Name, value => { profile.Name = value; characterName = value; }, 80);
        DrawPublicTextField("Raza aparente", profile.RaceApparent, value => profile.RaceApparent = value, 80, profile.RaceIsPublic, value => profile.RaceIsPublic = value);
        DrawPublicTextField("Clase", profile.ClassName, value => profile.ClassName = value, 64, profile.ClassIsPublic, value => profile.ClassIsPublic = value);
        DrawPublicTextField("Género aparente", profile.ApparentGender, value => profile.ApparentGender = value, 80, profile.GenderIsPublic, value => profile.GenderIsPublic = value);
        DrawPublicTextField("Orientación sexual", profile.SexualOrientation, value => profile.SexualOrientation = value, 80, profile.OrientationIsPublic, value => profile.OrientationIsPublic = value);
        var age = profile.ApparentAge;
        ImGui.Text(L("Edad aparente (mínimo 18)"));
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputInt(L("##apparent-age"), ref age))
        {
            profile.ApparentAge = Math.Max(18, age);
            saveConfiguration(configuration);
        }
        ImGui.SameLine();
        var agePublic = profile.AgeIsPublic;
        if (ImGui.Checkbox(L("Público##age-public"), ref agePublic))
        {
            profile.AgeIsPublic = agePublic;
            saveConfiguration(configuration);
        }
        DrawAlignmentChoices(profile);
        ImGui.TableNextColumn();
        DrawPortrait(profile);
        ImGui.EndTable();

        DrawProfileMultiline("Trasfondo", profile.Background, value => profile.Background = value, 2000, 100);
        DrawPublicMultiline("Descripción pública", profile.PublicDescription, value => profile.PublicDescription = value, 10000, 160, profile.DescriptionIsPublic, value => profile.DescriptionIsPublic = value);
    }

    private void DrawPortrait(CharacterProfile profile)
    {
        ImGui.TextWrapped(T("Retrato público"));
        var portraitAvailableWidth = ImGui.GetContentRegionAvail().X;
        var portraitSize = Math.Clamp((int)portraitAvailableWidth + 8, 180, 360);
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && profile.PortraitSize != portraitSize)
        {
            profile.PortraitSize = portraitSize;
            saveConfiguration(configuration);
        }
        var portraitWidth = Math.Min(portraitSize, portraitAvailableWidth);
        var portraitHeight = portraitWidth * 1.3f;
        var imagePath = profile.PortraitPath;
        var clicked = false;
        var hasImage = !string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath);
        if (hasImage && !profile.PortraitPending && confirmed.TryGetValue(profile.Id, out var saved) && !saved.HasPortrait)
            ImGui.TextWrapped(T("Foto anterior privada. Vuelve a elegirla para compartirla."));
        else if (hasImage)
            ImGui.TextWrapped(T("Click en la foto para cambiar"));
        var imageStart = ImGui.GetCursorScreenPos();
        var displayedImageSize = new Vector2(portraitWidth, portraitHeight);
        if (hasImage)
        {
            var texture = textureProvider.GetFromFile(imagePath).GetWrapOrEmpty();
            var size = new Vector2(portraitWidth, portraitHeight);
            var uv0 = Vector2.Zero;
            var uv1 = Vector2.One;
            if (texture.Handle != nint.Zero && texture.Width > 0 && texture.Height > 0)
            {
                (uv0, uv1) = CoverUv(texture.Width, texture.Height, portraitWidth, portraitHeight);
            }
            displayedImageSize = size;
            var start = ImGui.GetCursorScreenPos();
            imageStart = start;
            ImGui.Image(texture.Handle, size, uv0, uv1);
            ImGui.SetCursorScreenPos(start);
            clicked = ImGui.InvisibleButton("arr-character-portrait", size);
        }
        else
        {
            clicked = ImGui.Button(L("Pulsa aquí\npara añadir una foto"), new Vector2(portraitWidth, portraitHeight));
        }

        if (clicked)
        {
            fileDialogManager.OpenFileDialog(T("Selecciona el retrato del personaje"), T("Imágenes{.png,.jpg,.jpeg,.bmp,.gif}"), (success, path) =>
            {
                if (!success || string.IsNullOrWhiteSpace(path))
                    return;
                profile.PortraitPath = path;
                profile.PortraitPending = true;
                saveConfiguration(configuration);
            });
        }

        if (hasImage)
        {
            ImGui.SetCursorScreenPos(new Vector2(imageStart.X + displayedImageSize.X - 34, imageStart.Y + displayedImageSize.Y + 4));
            DrawProtectedDeleteButton($"portrait-{profile.Id}", () =>
            {
                profile.PortraitPath = string.Empty;
                profile.PortraitPending = true;
                saveConfiguration(configuration);
            });
        }
    }

    private void DrawProfileMultiline(string label, string value, Action<string> assign, int maxLength, float height)
    {
        if (!ImGui.CollapsingHeader(T(label) + "##profile-text")) return;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextMultiline($"##{label}", ref value, maxLength, new Vector2(-1, TextFieldHeight(value))))
        {
            assign(value);
            saveConfiguration(configuration);
        }
    }

    private void DrawPublicMultiline(string label, string value, Action<string> assign, int maxLength, float height, bool isPublic, Action<bool> setPublic)
    {
        if (!ImGui.CollapsingHeader(T(label) + "##public-text")) return;
        if (ImGui.Checkbox(L($"Público##{label}"), ref isPublic))
        {
            setPublic(isPublic);
            saveConfiguration(configuration);
        }
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextMultiline($"##{label}-text", ref value, maxLength, new Vector2(-1, TextFieldHeight(value))))
        {
            assign(value);
            saveConfiguration(configuration);
        }
    }

    private static float TextFieldHeight(string value)
    {
        var width = Math.Max(40, ImGui.GetContentRegionAvail().X - 20);
        var textHeight = ImGui.CalcTextSize(value + " ", false, width).Y;
        return Math.Max(42, textHeight + 16);
    }

    private void DrawPublicTextField(string label, string value, Action<string> assign, int maxLength, bool isPublic, Action<bool> setPublic)
    {
        ImGui.Text(T(label));
        ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X - 90));
        if (ImGui.InputText($"##{label}", ref value, maxLength))
        {
            assign(value);
            saveConfiguration(configuration);
        }
        ImGui.SameLine();
        if (ImGui.Checkbox(L($"Público##{label}"), ref isPublic))
        {
            setPublic(isPublic);
            saveConfiguration(configuration);
        }
    }

    private void DrawProfileTextField(string label, string value, Action<string> assign, int maxLength)
    {
        ImGui.Text(T(label));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText($"##{label}", ref value, maxLength))
        {
            assign(value);
            saveConfiguration(configuration);
        }
    }

    private void DrawAlignmentChoices(CharacterProfile profile)
    {
        var order = new[] { "Legal", "Neutral", "Caótico" };
        var morality = new[] { "Bueno", "Neutral", "Maligno" };
        ImGui.PushID("arr-alignment-order");
        if (ImGui.Button(Localization.Format(configuration.Language, "Eje: {0}", T(profile.AlignmentOrder))))
        {
            profile.AlignmentOrder = order[(Array.IndexOf(order, profile.AlignmentOrder) + 1 + order.Length) % order.Length];
            saveConfiguration(configuration);
        }
        ImGui.PopID();
        ImGui.SameLine();
        ImGui.PushID("arr-alignment-morality");
        if (ImGui.Button(Localization.Format(configuration.Language, "Moralidad: {0}", T(profile.AlignmentMorality))))
        {
            profile.AlignmentMorality = morality[(Array.IndexOf(morality, profile.AlignmentMorality) + 1 + morality.Length) % morality.Length];
            saveConfiguration(configuration);
        }
        ImGui.PopID();
    }

    private void DrawLevelUpDialog()
    {
        if (!configuration.HasActiveProfile)
            levelUpDialogOpen = false;
        if (!levelUpDialogOpen)
            return;
        ImGui.SetNextWindowSize(new Vector2(560, 590), ImGuiCond.Appearing);
        var isOpen = levelUpDialogOpen;
        if (!ImGui.Begin(L("Subir de nivel###arr-level-up-dialog"), ref isOpen, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse))
        {
            levelUpDialogOpen = isOpen;
            ImGui.End();
            return;
        }
        levelUpDialogOpen = isOpen;

        var profile = configuration.ActiveProfile;
        var newLevel = profile.Level + 1;
        if (newLevel > 16) ImGui.TextWrapped(T("Todas las habilidades tienen competencia."));
        else ImGui.TextWrapped(Localization.Format(configuration.Language, "Al llegar al nivel {0}, elige una característica para aumentar en +1 y una habilidad nueva para ganar competencia.", newLevel));
        ImGui.Text(L("Característica +1"));
        foreach (var attribute in Attributes.Where(attribute => attribute.GetValue(profile) < 20))
        {
            if (ImGui.RadioButton(Localization.Format(configuration.Language, "{0} ({1} → {2})", T(attribute.Name), attribute.GetValue(profile), attribute.GetValue(profile) + 1) + $"##level-{attribute.Abbreviation}", levelUpAttribute == attribute.Abbreviation))
                levelUpAttribute = attribute.Abbreviation;
        }

        ImGui.Separator();
        if (newLevel <= 16)
        {
            ImGui.Text(L("Nueva competencia (habilidad)"));
            ImGui.BeginChild("arr-levelup-skills", new Vector2(510, 155), true);
            foreach (var choice in GetAvailableProficiencyChoices(profile))
            {
                if (ImGui.Selectable(choice.Label, levelUpSkillId == choice.Id))
                    levelUpSkillId = choice.Id;
            }
            ImGui.EndChild();
        }

        var canChooseMastery = newLevel is 5 or 10 or 15 or 20;
        if (canChooseMastery)
        {
            ImGui.Separator();
            ImGui.Text(L("Maestría adicional (opcional)"));
            ImGui.BeginChild("arr-levelup-mastery", new Vector2(510, 120), true);
            if (ImGui.Selectable(L("Sin maestría adicional"), string.IsNullOrEmpty(levelUpMasterySkillId)))
                levelUpMasterySkillId = string.Empty;
            foreach (var skill in GetMasteryChoices(profile, levelUpSkillId))
            {
                var newlyChosen = GetRank(profile, skill.Id) == 0;
                var label = newlyChosen ? Localization.Format(configuration.Language, "{0} (nueva competencia)", T(skill.Name)) : T(skill.Name);
                if (ImGui.Selectable(label, levelUpMasterySkillId == skill.Id))
                    levelUpMasterySkillId = skill.Id;
            }
            ImGui.EndChild();
            ImGui.TextDisabled(L("La maestría suma dos veces el bonificador de competencia."));
        }

        var validAttribute = Attributes.Any(attribute => attribute.Abbreviation == levelUpAttribute && attribute.GetValue(profile) < 20);
        var validSkill = profile.Level >= 16 || GetAvailableProficiencyChoices(profile).Any(choice => choice.Id == levelUpSkillId);
        var validMastery = !canChooseMastery || string.IsNullOrEmpty(levelUpMasterySkillId) || GetMasteryChoices(profile, levelUpSkillId).Any(skill => skill.Id == levelUpMasterySkillId);
        ImGui.BeginDisabled(!validAttribute || !validSkill || !validMastery);
        if (ImGui.Button(L("Confirmar subida"), new Vector2(175, 34)))
        {
            ChangeLevel(profile, new(levelUpAttribute, levelUpSkillId, canChooseMastery ? levelUpMasterySkillId : null));
            levelUpDialogOpen = false;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button(L("Cancelar"), new Vector2(110, 34)))
            levelUpDialogOpen = false;
        ImGui.End();
    }

    private void BeginCharacterCreation()
    {
        creationDraft = new CharacterProfile();
        creationSkills.Clear();
        creationSaves.Clear();
        creationName = string.Empty;
        creationClass = string.Empty;
        creationDialogOpen = true;
    }

    private void DrawCreationDialog()
    {
        if (!creationDialogOpen)
            return;
        ImGui.SetNextWindowSize(new Vector2(760, 650), ImGuiCond.Appearing);
        var isOpen = creationDialogOpen;
        if (!ImGui.Begin(L("Crear ficha###arr-create-character-dialog"), ref isOpen, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse))
        {
            creationDialogOpen = isOpen;
            ImGui.End();
            return;
        }
        creationDialogOpen = isOpen;

        ImGui.BeginChild("arr-create-scroll", new Vector2(720, 535), true);
        ImGui.TextDisabled(T("* Obligatorio"));
        ImGui.TextUnformatted($"{T("Nombre de aventurero")} * · {T("Público")}");
        DrawDraftText("##create-name", creationName, value => creationName = value, 80);
        DrawDraftPublicText("Raza aparente", creationDraft.RaceApparent, value => creationDraft.RaceApparent = value, 80, creationDraft.RaceIsPublic, value => creationDraft.RaceIsPublic = value);
        DrawDraftPublicText("Clase", creationClass, value => creationClass = value, 64, creationDraft.ClassIsPublic, value => creationDraft.ClassIsPublic = value, required: true);
        DrawDraftMultiline("Trasfondo", creationDraft.Background, value => creationDraft.Background = value, 2000, 100);
        DrawDraftPublicText("Género aparente", creationDraft.ApparentGender, value => creationDraft.ApparentGender = value, 80, creationDraft.GenderIsPublic, value => creationDraft.GenderIsPublic = value);
        DrawDraftPublicText("Orientación sexual", creationDraft.SexualOrientation, value => creationDraft.SexualOrientation = value, 80, creationDraft.OrientationIsPublic, value => creationDraft.OrientationIsPublic = value);
        DrawDraftAgeAndAlignment();
        DrawDraftPublicMultiline("Descripción pública", creationDraft.PublicDescription, value => creationDraft.PublicDescription = value, 10000, 160, creationDraft.DescriptionIsPublic, value => creationDraft.DescriptionIsPublic = value);
        ImGui.Separator();
        DrawCreationAttributes();
        ImGui.Separator();
        ImGui.Text(Localization.Format(configuration.Language, "Habilidades competentes: {0}/3", creationSkills.Count) + " *");
        DrawCreationSkillChoices();
        ImGui.Separator();
        ImGui.Text(Localization.Format(configuration.Language, "Salvaciones competentes: {0}/2", creationSaves.Count) + " *");
        DrawCreationSaveChoices();
        ImGui.EndChild();

        var pointsRemaining = CreationPointsRemaining();
        var valid = !string.IsNullOrWhiteSpace(creationName)
            && !string.IsNullOrWhiteSpace(creationClass)
            && pointsRemaining == 0
            && creationSkills.Count == 3
            && creationSaves.Count == 2
            && creationDraft.ApparentAge >= 18;
        ImGui.BeginDisabled(!valid);
        if (ImGui.Button(L("Crear personaje"), new Vector2(160, 34)))
        {
            creationDraft.Name = creationName.Trim();
            creationDraft.ClassName = creationClass.Trim();
            creationDraft.CurrentHp = creationDraft.MaximumHp;
            creationDraft.ProficiencyRanks.Clear();
            foreach (var skillId in creationSkills)
                creationDraft.ProficiencyRanks[skillId] = 1;
            foreach (var saveId in creationSaves)
                creationDraft.ProficiencyRanks[saveId] = 1;
            if (StartCreation(creationDraft)) creationDialogOpen = false;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button(L("Cancelar"), new Vector2(110, 34)))
            creationDialogOpen = false;
        ImGui.End();
    }

    private void DrawDraftAgeAndAlignment()
    {
        var age = creationDraft.ApparentAge;
        ImGui.Text(L("Edad aparente (mínimo 18)") + " *");
        ImGui.SetNextItemWidth(140);
        if (ImGui.InputInt(L("##create-apparent-age"), ref age))
            creationDraft.ApparentAge = Math.Max(18, age);
        ImGui.SameLine();
        var agePublic = creationDraft.AgeIsPublic;
        if (ImGui.Checkbox(L("Público##create-age"), ref agePublic))
            creationDraft.AgeIsPublic = agePublic;
        DrawAlignmentChoices(creationDraft);
    }

    private void DrawDraftPublicText(string label, string value, Action<string> assign, int maxLength, bool isPublic, Action<bool> setPublic, bool required = false)
    {
        ImGui.TextUnformatted(T(label) + (required ? " *" : ""));
        ImGui.SetNextItemWidth(Math.Max(100, ImGui.GetContentRegionAvail().X - 90));
        if (ImGui.InputText($"##create-{label}", ref value, maxLength))
            assign(value);
        ImGui.SameLine();
        if (ImGui.Checkbox(L($"Público##create-{label}"), ref isPublic))
            setPublic(isPublic);
    }

    private void DrawDraftMultiline(string label, string value, Action<string> assign, int maxLength, float height)
    {
        ImGui.Text(T(label));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextMultiline($"##create-{label}", ref value, maxLength, new Vector2(-1, height)))
            assign(value);
    }

    private void DrawDraftPublicMultiline(string label, string value, Action<string> assign, int maxLength, float height, bool isPublic, Action<bool> setPublic)
    {
        ImGui.Text(T(label));
        ImGui.SameLine();
        if (ImGui.Checkbox(L($"Público##create-{label}"), ref isPublic))
            setPublic(isPublic);
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextMultiline($"##create-{label}-text", ref value, maxLength, new Vector2(-1, height)))
            assign(value);
    }

    private static void DrawDraftText(string label, string value, Action<string> assign, int maxLength)
    {
        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputText(label, ref value, maxLength))
            assign(value);
    }

    private void DrawCreationAttributes()
    {
        ImGui.TextColored(CreationPointsRemaining() == 0 ? new Vector4(0.35f, 0.9f, 0.58f, 1f) : AccentColor, Localization.Format(configuration.Language, "Puntos restantes: {0}/15", CreationPointsRemaining()));
        ImGui.TextUnformatted(T("Características") + " * · 8–15");
        ImGui.TextWrapped(T("Bajar de 10 devuelve 1 punto por nivel. Subir hasta 13 cuesta 1 por nivel y subir a 14 o 15 cuesta 2."));
        if (!ImGui.BeginTable("arr-create-attributes", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchProp))
            return;
        ImGui.TableSetupColumn(L("Característica"), ImGuiTableColumnFlags.WidthFixed, 125);
        ImGui.TableSetupColumn(L("Modificador"), ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize(L("Modificador")).X + 8);
        ImGui.TableSetupColumn(L("-"), ImGuiTableColumnFlags.WidthFixed, 42);
        ImGui.TableSetupColumn(L("Valor"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(L("+"), ImGuiTableColumnFlags.WidthFixed, 42);
        ImGui.TableHeadersRow();
        foreach (var attribute in Attributes)
        {
            var value = attribute.GetValue(creationDraft);
            var cost = AbilityPointCost(value);
            var remaining = CreationPointsRemaining();
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Text(T(attribute.Name));
            ImGui.PushID($"create-{attribute.Abbreviation}");
            ImGui.TableNextColumn();
            var modifier = GetAttributeModifier(value);
            ImGui.TextColored(modifier < 0 ? new Vector4(.98f, .43f, .48f, 1) :
                modifier > 0 ? new Vector4(.35f, .9f, .58f, 1) : ImGui.GetStyle().Colors[(int)ImGuiCol.Text], FormatModifier(modifier));
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(value <= 8);
            if (ImGui.Button(L("-"), new Vector2(-1, 0)))
                attribute.SetValue(creationDraft, value - 1);
            ImGui.EndDisabled();
            ImGui.TableNextColumn();
            var adjusted = value;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.SliderInt("##score", ref adjusted, 8, 15, "%d", ImGuiSliderFlags.NoInput) && remaining + cost - AbilityPointCost(adjusted) >= 0)
                attribute.SetValue(creationDraft, adjusted);
            ImGui.TableNextColumn();
            var nextCost = value < 15 ? AbilityPointCost(value + 1) - cost : int.MaxValue;
            ImGui.BeginDisabled(value >= 15 || nextCost > remaining);
            if (ImGui.Button(L("+"), new Vector2(-1, 0)))
                attribute.SetValue(creationDraft, value + 1);
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawCreationSkillChoices()
    {
        if (!ImGui.BeginTable("arr-create-skills", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;
        for (var index = 0; index < Skills.Length; index++)
        {
            if (index % 2 == 0)
                ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var skill = Skills[index];
            var selected = creationSkills.Contains(skill.Id);
            ImGui.PushID(skill.Id);
            if (ImGui.Checkbox($"{T(skill.Name)} ({T(Attributes.First(item => item.Abbreviation == skill.Attribute).Name)})", ref selected))
            {
                if (selected && creationSkills.Count < 3)
                    creationSkills.Add(skill.Id);
                else if (!selected)
                    creationSkills.Remove(skill.Id);
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawCreationSaveChoices()
    {
        if (!ImGui.BeginTable("arr-create-saves", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;
        for (var index = 0; index < Attributes.Length; index++)
        {
            if (index % 3 == 0)
                ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var attribute = Attributes[index];
            var key = $"save:{attribute.Abbreviation}";
            var selected = creationSaves.Contains(key);
            ImGui.PushID(key);
            if (ImGui.Checkbox(T(attribute.Name), ref selected))
            {
                if (selected && creationSaves.Count < 2)
                    creationSaves.Add(key);
                else if (!selected)
                    creationSaves.Remove(key);
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private int CreationPointsRemaining() => 15 - Attributes.Sum(attribute => AbilityPointCost(attribute.GetValue(creationDraft)));

    private static int AbilityPointCost(int value) => value switch
    {
        <= 13 => value - 10,
        14 => 5,
        _ => 7,
    };

    private IEnumerable<(string Id, string Label)> GetAvailableProficiencyChoices(CharacterProfile profile)
    {
        foreach (var skill in Skills.Where(skill => GetRank(profile, skill.Id) == 0))
            yield return (skill.Id, Localization.Format(configuration.Language, "Habilidad: {0} ({1})", T(skill.Name), T(Attributes.First(item => item.Abbreviation == skill.Attribute).Name)));
    }

    private static IEnumerable<SkillDefinition> GetMasteryChoices(CharacterProfile profile, string newProficiencyId)
        => Skills.Where(skill => GetRank(profile, skill.Id) == 1 || (skill.Id == newProficiencyId && GetRank(profile, skill.Id) == 0));

    private void DrawAttributes(CharacterProfile profile)
    {
        if (!ImGui.BeginTable("arr-attribute-table", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchProp))
            return;
        ImGui.TableSetupColumn(L("Característica"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(L("Valor"), ImGuiTableColumnFlags.WidthFixed, 75);
        ImGui.TableSetupColumn(L("Modificador"), ImGuiTableColumnFlags.WidthFixed, 112);
        ImGui.TableHeadersRow();

        foreach (var attribute in Attributes)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Text(T(attribute.Name));
            ImGui.TableNextColumn();
            ImGui.Text(attribute.GetValue(profile).ToString());
            ImGui.TableNextColumn();
            var modifier = GetAttributeModifier(attribute.GetValue(profile));
            var color = modifier >= 0 ? new Vector4(0.35f, 0.9f, 0.58f, 1f) : new Vector4(0.98f, 0.43f, 0.48f, 1f);
            ImGui.TextColored(color, FormatModifier(modifier));
        }
        ImGui.EndTable();
    }

    private void DrawSkillProficiencies(CharacterProfile profile)
    {
        ImGui.TextDisabled(L("Estados: No competente → Competente (+2 al nivel 1) → Maestro (doble bonificador)."));
        if (ImGui.BeginTable("arr-skills", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn(L("Habilidad"));
            ImGui.TableSetupColumn(L("Característica"), ImGuiTableColumnFlags.WidthFixed, 125);
            ImGui.TableSetupColumn(L("Dominio"), ImGuiTableColumnFlags.WidthFixed, 170);
            ImGui.TableHeadersRow();
            foreach (var skill in Skills)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(T(skill.Name));
                ImGui.TableNextColumn();
                ImGui.Text(T(Attributes.First(item => item.Abbreviation == skill.Attribute).Name));
                ImGui.TableNextColumn();
                DrawRankButton(profile, skill.Id);
            }
            ImGui.EndTable();
        }

    }

    private void DrawSavingThrowProficiencies(CharacterProfile profile)
    {
        if (ImGui.BeginTable("arr-saves", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn(L("Salvación"));
            ImGui.TableSetupColumn(L("Característica"), ImGuiTableColumnFlags.WidthFixed, 125);
            ImGui.TableSetupColumn(L("Dominio"), ImGuiTableColumnFlags.WidthFixed, 170);
            ImGui.TableHeadersRow();
            foreach (var attribute in Attributes)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(Localization.Format(configuration.Language, "Salvación de {0}", T(attribute.Name)));
                ImGui.TableNextColumn();
                ImGui.Text(attribute.Abbreviation);
                ImGui.TableNextColumn();
                DrawRankButton(profile, $"save:{attribute.Abbreviation}");
            }
            ImGui.EndTable();
        }
    }

    private void DrawRolls()
    {
        if (!configuration.HasActiveProfile) { DrawNoCharacter(); return; }
        var profile = configuration.ActiveProfile;
        ImGui.Text(T("Tiradas"));
        ImGui.TextWrapped(T("Click normal: tirada normal. Shift+click: ventaja. Ctrl+click: desventaja."));
        ApplyRollButtonTint();
        if (ImGui.CollapsingHeader(L("Características y salvaciones"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (ImGui.BeginTable("arr-attribute-save-columns", 2, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableSetupColumn(L("Características"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(L("Salvaciones"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                foreach (var attribute in Attributes)
                {
                    ImGui.PushID($"roll-attribute-{attribute.Abbreviation}");
                    ImGui.Text($"{T(attribute.Name)} · {attribute.GetValue(profile)} ({FormatModifier(GetAttributeModifier(attribute.GetValue(profile)))})");
                    if (ImGui.Button(RollButtonLabel(), new Vector2(-1, 30)))
                        Roll(attribute.Abbreviation);
                    ImGui.PopID();
                }
                ImGui.TableNextColumn();
                foreach (var attribute in Attributes)
                {
                    var rank = GetRank(profile, $"save:{attribute.Abbreviation}");
                    ImGui.PushID($"roll-save-{attribute.Abbreviation}");
                    var totalModifier = GetAttributeModifier(attribute.GetValue(profile)) + rank * profile.ProficiencyBonus;
                    ImGui.Text($"{T(attribute.Name)} · {RankLabel(rank)} · {FormatModifier(totalModifier)}");
                    if (ImGui.Button(RollButtonLabel(), new Vector2(-1, 30)))
                        Roll($"save:{attribute.Abbreviation}");
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
            ImGui.Spacing();
        }
        if (ImGui.CollapsingHeader(L("Habilidades"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (ImGui.BeginTable("arr-skill-rolls", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn(L("Habilidad"), ImGuiTableColumnFlags.WidthStretch, 1f);
                ImGui.TableSetupColumn(L("Competencia"), ImGuiTableColumnFlags.WidthFixed, 112);
                ImGui.TableSetupColumn(L("Suma"), ImGuiTableColumnFlags.WidthFixed, 54);
                ImGui.TableSetupColumn(L(""), ImGuiTableColumnFlags.WidthFixed, 180);
                ImGui.TableHeadersRow();
                foreach (var skill in Skills)
                {
                    var rank = GetRank(profile, skill.Id);
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.Text(T(skill.Name));
                    ImGui.TableNextColumn();
                    ImGui.Text(RankLabel(rank));
                    ImGui.TableNextColumn();
                    var totalModifier = GetAttributeModifier(GetAttributeValue(profile, skill.Attribute)) + rank * profile.ProficiencyBonus;
                    ImGui.Text(FormatModifier(totalModifier));
                    ImGui.TableNextColumn();
                    ImGui.PushID(skill.Id);
                    if (ImGui.Button(RollButtonLabel(), new Vector2(-1, 30)))
                        Roll(skill.Id);
                    ImGui.PopID();
                }
                ImGui.EndTable();
            }
        }

        ImGui.PopStyleColor(3);
        ImGui.Spacing();
        ImGui.Separator();
        if (ImGui.BeginTable("arr-manual-adjustment", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn(L("Modificador Extra"), ImGuiTableColumnFlags.WidthFixed, 150);
            ImGui.TableSetupColumn(L("Motivo"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.Text(L("Modificador Extra"));
            ImGui.TableNextColumn(); ImGui.Text(L("Motivo"));
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputText(L("##arr-manual-modifier"), ref manualModifierText, 6))
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(manualModifierText, @"^[+-]?[0-9]*$"))
                    manualModifierText = manualModifier.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (int.TryParse(manualModifierText, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsedModifier))
                {
                    manualModifier = Math.Clamp(parsedModifier, -1000, 1000);
                    if (manualModifier != parsedModifier)
                        manualModifierText = manualModifier.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                else if (string.IsNullOrWhiteSpace(manualModifierText))
                {
                    manualModifier = 0;
                }
                else
                {
                    manualModifier = 0;
                }
            }
            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputText(L("##arr-manual-reason"), ref manualReason, 240);
            ImGui.EndTable();
        }

        ImGui.Spacing();
        if (ImGui.CollapsingHeader(L("Dado personalizado"), ImGuiTreeNodeFlags.None))
        {
            if (ImGui.BeginTable("arr-custom-dice-layout", 2, ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn(L("Caras"), ImGuiTableColumnFlags.WidthFixed, 58);
                ImGui.TableSetupColumn(L("Motivo"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.Text(L("Caras"));
                ImGui.TableNextColumn(); ImGui.Text(L("Motivo del dado"));
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                if (ImGui.InputInt(L("##arr-custom-dice-faces"), ref customDiceFaces))
                    customDiceFaces = Math.Clamp(customDiceFaces, 2, 10000);
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1);
                ImGui.InputText(L("##arr-custom-dice-title"), ref customDiceTitle, 120);
                ImGui.EndTable();
            }
            ImGui.BeginDisabled(string.IsNullOrWhiteSpace(customDiceTitle));
            if (ImGui.Button(CustomRollButtonLabel(), new Vector2(220, 30)))
                Roll("custom", customDiceFaces, customDiceTitle.Trim());
            ImGui.EndDisabled();
        }

        ImGui.Spacing();
    }

    private void DrawRollHistory()
    {
        ImGui.Text(L("Historial de tiradas"));
        ImGui.TextDisabled(L("Incluye las tiradas propias y las recibidas mientras el plugin está abierto."));
        if (rollHistory.Count == 0)
        {
            ImGui.TextDisabled(L("Todavía no hay tiradas en esta sesión."));
            return;
        }

        if (ImGui.Button(L("Limpiar historial")))
            rollHistory.Clear();
        if (ImGui.BeginTable("arr-roll-history", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp, new Vector2(0, -1)))
        {
            ImGui.TableSetupColumn(L("Hora"), ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("00:00:00").X + 6);
            ImGui.TableSetupColumn(L("Personaje"), ImGuiTableColumnFlags.WidthStretch, 0.44f);
            ImGui.TableSetupColumn(L("Tirada"), ImGuiTableColumnFlags.WidthStretch, 0.56f);
            ImGui.TableSetupColumn(L("Dado"), ImGuiTableColumnFlags.WidthFixed, Math.Max(53, ImGui.CalcTextSize(L("Dado")).X));
            ImGui.TableSetupColumn(L("Total"), ImGuiTableColumnFlags.WidthFixed, Math.Max(37, ImGui.CalcTextSize(L("Total")).X));
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();
            foreach (var entry in rollHistory.AsEnumerable().Reverse())
            {
                ImGui.TableNextRow();
                Cell(entry.Roll.CreatedAt.ToLocalTime().ToString("HH:mm:ss"));
                Cell(entry.IsMine ? $"{entry.Roll.Actor} ({T("tú")})" : entry.Roll.Actor);
                Cell(GetChatRollName(entry.Roll));
                Cell(FormatDice(entry.Roll));
                Cell(Total(entry.Roll).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            ImGui.EndTable();
        }
    }

    private static void Cell(string text)
    {
        ImGui.TableNextColumn();
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private void DrawNoCharacter()
    {
        if (ImGui.Button(L("Crear ficha"), new Vector2(150, 32))) BeginCharacterCreation();
    }

    private void DrawCharacters()
    {
        ImGui.Text(L("Personajes"));
        if (ImGui.CollapsingHeader(L("Gestor de personajes"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            ImGui.TextWrapped(L("Las fichas y las asignaciones de personaje de FFXIV se guardan localmente."));
            if (ImGui.Button(L("Crear ficha"), new Vector2(130, 32)))
                BeginCharacterCreation();
            ImGui.SameLine();
            ImGui.Text(L("Tarjetas por fila"));
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110);
            var cardsPerRow = configuration.ProfileCardsPerRow;
            if (ImGui.SliderInt("##arr-profile-cards-per-row", ref cardsPerRow, 1, 5))
            {
                configuration.ProfileCardsPerRow = cardsPerRow;
                saveConfiguration(configuration);
            }

            var profiles = configuration.Profiles.ToArray();
            if (ImGui.BeginTable("arr-character-card-grid", configuration.ProfileCardsPerRow, ImGuiTableFlags.SizingStretchSame))
            {
                for (var index = 0; index < profiles.Length; index++)
                {
                    if (index % configuration.ProfileCardsPerRow == 0)
                        ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    DrawProfileCard(profiles[index]);
                }
                ImGui.EndTable();
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Text(Localization.Format(configuration.Language, "Personaje actual con la sesión iniciada: {0}", currentGameCharacterName));
            var assignedProfileName = "Ninguna";
            if (!string.IsNullOrEmpty(currentGameCharacterKey) && configuration.HasActiveProfile)
            {
                var assignmentAreaWidth = ImGui.GetContentRegionAvail().X;
                if (ImGui.Button(L("Activa esta ficha automáticamente al iniciar sesión con este personaje"), new Vector2(Math.Min(440, assignmentAreaWidth), 34)))
                {
                    configuration.CharacterAssignments[currentGameCharacterKey] = configuration.ActiveProfileId;
                    configuration.CharacterAssignmentDetails[currentGameCharacterKey] = new CharacterAssignment
                    {
                        ProfileId = configuration.ActiveProfileId,
                        DisplayName = currentGameCharacterName,
                    };
                    saveConfiguration(configuration);
                }
                var assignedId = configuration.CharacterAssignmentDetails.TryGetValue(currentGameCharacterKey, out var assignment)
                    ? assignment.ProfileId
                    : configuration.CharacterAssignments.GetValueOrDefault(currentGameCharacterKey);
                assignedProfileName = configuration.Profiles.FirstOrDefault(profile => profile.Id == assignedId)?.Name ?? "Ninguna";
                var assignmentLabel = Localization.Format(configuration.Language, "Ficha asignada a este personaje al iniciar sesión: {0}", T(assignedProfileName));
                ImGui.SetCursorPosX(0);
                ImGui.TextWrapped(assignmentLabel);
            }
            else
            {
                ImGui.TextDisabled(L("Inicia sesión con un personaje para poder asignarle una ficha."));
            }
        }
    }

    private void DrawProfileCard(CharacterProfile profile)
    {
        const float cardHeight = 270;
        var cardWidth = Math.Max(120, ImGui.GetContentRegionAvail().X);
        var active = profile.Id == configuration.ActiveProfileId;
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 14f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, active
            ? new Vector4(configuration.AccentRed * 0.30f, configuration.AccentGreen * 0.28f, configuration.AccentBlue * 0.34f, 0.95f)
            : new Vector4(0.28f, 0.28f, 0.31f, 0.95f));
        ImGui.BeginChild($"arr-character-card-{profile.Id}", new Vector2(cardWidth, cardHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        var cardStart = ImGui.GetCursorScreenPos();
        var cardBoundsMin = ImGui.GetWindowPos();
        var cardBoundsMax = cardBoundsMin + ImGui.GetWindowSize();
        var cardHovered = ImGui.IsMouseHoveringRect(cardBoundsMin, cardBoundsMax);
        var hoverProgress = cardHoverProgress.GetValueOrDefault(profile.Id);
        var animationStep = Math.Clamp(ImGui.GetIO().DeltaTime * 10f, 0f, 1f);
        hoverProgress += ((cardHovered ? 1f : 0f) - hoverProgress) * animationStep;
        cardHoverProgress[profile.Id] = hoverProgress;
        var hoverScale = 1f + hoverProgress * 0.035f;
        if (!string.IsNullOrWhiteSpace(profile.PortraitPath) && File.Exists(profile.PortraitPath))
        {
            var texture = textureProvider.GetFromFile(profile.PortraitPath).GetWrapOrEmpty();
            if (texture.Handle != nint.Zero && texture.Width > 0 && texture.Height > 0)
            {
                var (uv0, uv1) = CoverUv(texture.Width, texture.Height, cardWidth, cardHeight);
                (uv0, uv1) = ZoomUv(uv0, uv1, hoverScale);
                ImGui.GetWindowDrawList().AddImageRounded(texture.Handle, cardBoundsMin, cardBoundsMax, uv0, uv1, uint.MaxValue, 14f);
            }
        }
        ImGui.Dummy(new Vector2(cardWidth - 16, cardHeight - 16));

        var infoPanelHeight = 60f + hoverProgress * 3f;
        var infoPanelWidth = cardWidth - 16 + hoverProgress * 6f;
        ImGui.SetCursorScreenPos(new Vector2(cardBoundsMin.X + (cardWidth - infoPanelWidth) / 2, cardBoundsMin.Y + cardHeight - infoPanelHeight - 8));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.10f, 0.11f, 0.14f, 0.68f));
        ImGui.BeginChild($"arr-character-card-info-{profile.Id}", new Vector2(infoPanelWidth, infoPanelHeight), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        var contentStartX = ImGui.GetCursorPosX();
        var contentStartY = ImGui.GetCursorPosY();
        var contentWidth = ImGui.GetContentRegionAvail().X;
        var nameWidth = ImGui.CalcTextSize(profile.Name).X;
        var nameFontSize = ImGui.GetFontSize() + 2.5f;
        var nameScaledWidth = nameWidth * nameFontSize / ImGui.GetFontSize();
        var nameScreenPosition = new Vector2(ImGui.GetWindowPos().X + contentStartX + Math.Max(0, (contentWidth - nameScaledWidth) / 2), ImGui.GetWindowPos().Y + contentStartY);
        var nameColor = ImGui.GetColorU32(ImGuiCol.Text);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddText(ImGui.GetFont(), nameFontSize, nameScreenPosition, nameColor, profile.Name, contentWidth);
        drawList.AddText(ImGui.GetFont(), nameFontSize, nameScreenPosition + new Vector2(0.45f, 0), nameColor, profile.Name, contentWidth);
        ImGui.Dummy(new Vector2(contentWidth, nameFontSize + 2));
        var levelLabel = Localization.Format(configuration.Language, "Nivel {0}", profile.Level);
        var levelWidth = ImGui.CalcTextSize(levelLabel).X;
        ImGui.SetCursorPosX(contentStartX + Math.Max(0, (contentWidth - levelWidth) / 2));
        ImGui.Text(levelLabel);
        ImGui.SetCursorPos(new Vector2(contentStartX + Math.Max(0, contentWidth - 46), contentStartY + 10));
        var trashHovered = DrawProtectedDeleteButton($"profile-{profile.Id}", () => DeleteProfile(profile));
        ImGui.EndChild();
        ImGui.PopStyleColor();
        if (active)
        {
            var borderInset = new Vector2(1.5f, 1.5f);
            ImGui.GetWindowDrawList().AddRect(cardBoundsMin + borderInset, cardBoundsMax - borderInset, ImGui.GetColorU32(AccentColor), 14f, ImDrawFlags.RoundCornersAll, 3.5f);
        }
        var cardClicked = ImGui.IsMouseHoveringRect(cardBoundsMin, cardBoundsMax) && ImGui.IsMouseClicked(ImGuiMouseButton.Left);
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(2);
        if (cardClicked && !trashHovered)
        {
            if (profile.IsArchived)
                profile.IsArchived = false;
            SetActiveProfile(profile.Id);
            activeSection = Section.CharacterSheet;
        }
    }

    private static (Vector2 Uv0, Vector2 Uv1) CoverUv(int textureWidth, int textureHeight, float targetWidth, float targetHeight)
    {
        var targetAspect = targetWidth / targetHeight;
        var imageAspect = (float)textureWidth / textureHeight;
        var uv0 = Vector2.Zero;
        var uv1 = Vector2.One;
        if (imageAspect > targetAspect)
        {
            var visible = targetAspect / imageAspect;
            uv0.X = (1 - visible) * 0.5f;
            uv1.X = uv0.X + visible;
        }
        else
        {
            var visible = imageAspect / targetAspect;
            uv0.Y = (1 - visible) * 0.5f;
            uv1.Y = uv0.Y + visible;
        }
        return (uv0, uv1);
    }

    private static (Vector2 Uv0, Vector2 Uv1) ZoomUv(Vector2 uv0, Vector2 uv1, float scale)
    {
        var center = new Vector2(0.5f, 0.5f);
        return (center + (uv0 - center) / scale, center + (uv1 - center) / scale);
    }

    private bool DrawProtectedDeleteButton(string id, Action delete)
    {
        var deleteChord = Plugin.KeyState[VirtualKey.CONTROL] && Plugin.KeyState[VirtualKey.SHIFT];
        ImGui.PushID(id);
        if (deleteChord)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.12f, 0.18f, 0.95f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.9f, 0.16f, 0.2f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1f, 0.2f, 0.24f, 1f));
        }
        var clicked = ImGui.Button($"##{id}-delete", new Vector2(34, 34));
        var hovered = ImGui.IsItemHovered();
        var buttonStart = ImGui.GetItemRectMin();
        var cursor = ImGui.GetCursorScreenPos();
        var icon = trashIcon.GetWrapOrEmpty();
        if (icon.Handle != nint.Zero)
        {
            var iconSize = new Vector2(22, 22);
            ImGui.SetCursorScreenPos(buttonStart + new Vector2(6, 6));
            ImGui.Image(icon.Handle, iconSize, Vector2.Zero, Vector2.One, Vector4.One);
            ImGui.SetCursorScreenPos(cursor);
        }
        if (clicked && deleteChord)
            delete();
        if (deleteChord)
            ImGui.PopStyleColor(3);
        if (hovered)
            ImGui.SetTooltip(L("Mantén Ctrl+Shift y haz clic para eliminar."));
        ImGui.PopID();
        return hovered;
    }

    private void RemoveLocalProfile(CharacterProfile profile)
    {
        configuration.Profiles.Remove(profile);
        foreach (var key in configuration.CharacterAssignments.Where(pair => pair.Value == profile.Id).Select(pair => pair.Key).ToArray())
            configuration.CharacterAssignments.Remove(key);
        foreach (var key in configuration.CharacterAssignmentDetails.Where(pair => pair.Value.ProfileId == profile.Id).Select(pair => pair.Key).ToArray())
            configuration.CharacterAssignmentDetails.Remove(key);

        if (configuration.ActiveProfileId == profile.Id)
        {
            var replacement = configuration.Profiles.FirstOrDefault(candidate => !candidate.IsArchived)
                ?? configuration.Profiles.FirstOrDefault();
            if (replacement is null)
            {
                configuration.ActiveProfileId = Guid.Empty;
                characterName = string.Empty;
                saveConfiguration(configuration);
            }
            else
            {
                replacement.IsArchived = false;
                SetActiveProfile(replacement.Id);
            }
        }
        else
        {
            saveConfiguration(configuration);
        }
    }

    private void DrawSettings()
    {
        ImGui.Text(T("Configuración"));
        if (ImGui.Button(L("Guía rápida"))) OpenWelcome?.Invoke();
        ImGui.Text(T("Idioma"));
        var languageIndex = Array.IndexOf(Localization.Languages, configuration.Language);
        var languageOptions = Localization.LanguageNames;
        if (ImGui.Combo("##arr-language", ref languageIndex, languageOptions, languageOptions.Length))
        {
            configuration.Language = Localization.Languages[Math.Clamp(languageIndex, 0, Localization.Languages.Length - 1)];
            saveConfiguration(configuration);
        }
        var widgetEnabled = configuration.RollWidgetEnabled;
        if (ImGui.Checkbox(T("Mostrar miniwidget de tiradas"), ref widgetEnabled))
        {
            configuration.RollWidgetEnabled = widgetEnabled;
            saveConfiguration(configuration);
        }
        if (ImGui.CollapsingHeader(L("Preferencias"), ImGuiTreeNodeFlags.DefaultOpen))
        {
            ImGui.Text(L("Color de acento"));
            var accent = new Vector3(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue);
            if (ImGui.ColorPicker3("##arr-accent-color", ref accent, ImGuiColorEditFlags.PickerHueWheel))
            {
                configuration.AccentRed = Math.Clamp(accent.X, 0, 1);
                configuration.AccentGreen = Math.Clamp(accent.Y, 0, 1);
                configuration.AccentBlue = Math.Clamp(accent.Z, 0, 1);
                saveConfiguration(configuration);
            }
            ImGui.Text(L("Selección de color"));
            DrawAccentPresets();
        }
    }

    private void DrawAccentPresets()
    {
        var presets = new[]
        {
            ("#5568AA", new Vector4(0x55 / 255f, 0x68 / 255f, 0xAA / 255f, 1)),
            ("#559AAA", new Vector4(0x55 / 255f, 0x9A / 255f, 0xAA / 255f, 1)),
            ("#55AA94", new Vector4(0x55 / 255f, 0xAA / 255f, 0x94 / 255f, 1)),
            ("#55AA58", new Vector4(0x55 / 255f, 0xAA / 255f, 0x58 / 255f, 1)),
            ("#A5AA55", new Vector4(0xA5 / 255f, 0xAA / 255f, 0x55 / 255f, 1)),
            ("#AA8855", new Vector4(0xAA / 255f, 0x88 / 255f, 0x55 / 255f, 1)),
            ("#AA5855", new Vector4(0xAA / 255f, 0x58 / 255f, 0x55 / 255f, 1)),
            ("#AA5584", new Vector4(0xAA / 255f, 0x55 / 255f, 0x84 / 255f, 1)),
            ("#7B55AA", new Vector4(0x7B / 255f, 0x55 / 255f, 0xAA / 255f, 1)),
            ("#9355AA", new Vector4(0x93 / 255f, 0x55 / 255f, 0xAA / 255f, 1)),
        };
        for (var index = 0; index < presets.Length; index++)
        {
            var (hex, color) = presets[index];
            ImGui.PushID($"accent-preset-{index}");
            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(Math.Min(1, color.X + 0.12f), Math.Min(1, color.Y + 0.12f), Math.Min(1, color.Z + 0.12f), 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color);
            if (ImGui.Button(L("##color"), new Vector2(26, 26)))
            {
                configuration.AccentRed = color.X;
                configuration.AccentGreen = color.Y;
                configuration.AccentBlue = color.Z;
                saveConfiguration(configuration);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(hex);
            ImGui.PopStyleColor(3);
            ImGui.PopID();
            if (index < presets.Length - 1)
                ImGui.SameLine(0, 5);
        }
    }

    private readonly PairingPanel pairingPanel = new();

    private void DrawSynchronization()
    {
        ImGui.Text(L("Sincronización"));
        var autoParty = configuration.AutoPairParty;
        if (ImGui.Checkbox(T("Emparejar automáticamente con mi grupo"), ref autoParty))
        {
            configuration.AutoPairParty = autoParty;
            saveConfiguration(configuration);
        }
        ImGui.TextWrapped(T("Requiere que ambas personas lo activen. Solo funciona mientras estéis en el mismo grupo y presentes en la misma instancia. Respeta bloqueos y pausas."));

        if (LocalServer is { } server)
        {
            ImGui.TextUnformatted($"ARR · SignalR · {server.Status}");
            pairingPanel.Draw(server, L);

        }
    }

    private void DrawRankButton(CharacterProfile profile, string key)
    {
        var rank = GetRank(profile, key);
        var label = T(RankSourceLabel(rank));
        var color = rank == 2 ? AccentColor : rank == 1 ? new Vector4(0.35f, 0.9f, 0.58f, 1f) : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        ImGui.TextColored(color, label);
    }

    private void ShowRoll(SharedRoll roll, bool isMine)
    {
        currentRoll = roll;
        currentRollIsMine = isMine;
        rollAnimationStart = ImGui.GetTime();
        ImGui.OpenPopup("arr-roll-result");
    }

    private void DrawRollPopup()
    {
        const float duration = 0.5f;
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new Vector4(.21f, .22f, .25f, .86f));
        ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(1, 1, 1, .24f));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 16f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(16, 14));
        var visible = ImGui.BeginPopup("arr-roll-result");
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
        if (!visible)
            return;
        var elapsed = ImGui.GetTime() - rollAnimationStart;
        if (currentRoll is { } roll)
        {
            if (elapsed >= duration + 1)
            {
                ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
                return;
            }
            const float width = 300;
            ImGui.Dummy(new Vector2(width, 0));
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            if (!currentRollIsMine) ImGui.TextDisabled(T("Ficha de otro jugador"));
            ImGui.TextUnformatted($"{roll.Actor} · {TranslateRollLabel(roll.Label)}");
            ImGui.Spacing();
            var center = ImGui.GetCursorScreenPos() + new Vector2(width / 2, 33);
            var draw = ImGui.GetWindowDrawList();
            draw.AddCircle(center, 28, ImGui.GetColorU32(new Vector4(1, 1, 1, .16f)), 64, 4);
            var progress = Math.Clamp((float)elapsed / duration, 0, 1);
            if (progress > 0)
            {
                const float start = -MathF.PI / 2;
                draw.PathArcTo(center, 28, start, start + MathF.Tau * progress, 64);
                draw.PathStroke(ImGui.GetColorU32(AccentColor), ImDrawFlags.None, 4);
            }
            var number = (elapsed < duration ? Random.Shared.Next(1, roll.DiceFaces + 1) : Total(roll)).ToString();
            draw.AddText(center - ImGui.CalcTextSize(number) / 2, ImGui.GetColorU32(ImGuiCol.Text), number);
            ImGui.Dummy(new Vector2(width, 66));
            if (elapsed < duration)
            {
                ImGui.TextUnformatted(T("Lanzando..."));
            }
            else
            {
                ImGui.TextColored(AccentColor, FormatDice(roll));
                ImGui.Separator();
                ImGui.Text(Localization.Format(configuration.Language, "Modificador de característica: {0}", FormatModifier(roll.AttributeModifier)));
                if (HasProficiencyRoll(roll))
                    ImGui.Text($"{RankLabel(roll.ProficiencyRank)}: {FormatModifier(roll.ProficiencyModifier)}");
                if (roll.ManualModifier != 0 || !string.IsNullOrWhiteSpace(roll.Reason))
                    ImGui.TextWrapped(Localization.Format(configuration.Language, "Modificador extra: {0} · motivo: {1}", FormatModifier(roll.ManualModifier), string.IsNullOrWhiteSpace(roll.Reason) ? T("sin motivo") : roll.Reason));
                ImGui.Separator();
                ImGui.TextColored(new Vector4(0.42f, 0.88f, 0.62f, 1f), Localization.Format(configuration.Language, "Total: {0}", Total(roll)));
            }
            ImGui.PopTextWrapPos();
        }
        ImGui.EndPopup();
    }

    private void PrintRollToChat(SharedRoll roll, bool isMine)
    {
        PlayRollSound();
        rollHistory.Add((roll, isMine));
        if (rollHistory.Count > 200)
            rollHistory.RemoveAt(0);
        var ownership = T(isMine ? "tú" : "otro jugador");
        var custom = TryGetLocalizedSuffix(roll.Label, "Dado personalizado", out _);
        var baseModifier = custom ? 0 : roll.AttributeModifier + roll.ProficiencyModifier;
        var manualWasUsed = roll.ManualModifier != 0 || !string.IsNullOrWhiteSpace(roll.Reason);
        var diceExpression = roll.Mode == 0
            ? roll.DieOne.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : $"{roll.DieOne}/{roll.DieTwo} (elegido {roll.Result})";
        var expression = diceExpression;
        if (baseModifier != 0)
            expression += FormatSignedTerm(baseModifier);
        if (manualWasUsed && roll.ManualModifier != 0)
            expression += FormatSignedTerm(roll.ManualModifier);

        var modeLabel = roll.Mode switch { 1 => T(" con ventaja"), 2 => T(" con desventaja"), _ => string.Empty };
        var manualLabel = manualWasUsed ? T(" con modificador") : string.Empty;
        var message = Localization.Format(configuration.Language, "Tirada de {0} (D{1}){2}{3}: {4} ({5})", GetChatRollName(roll), roll.DiceFaces, modeLabel, manualLabel, Total(roll), expression);
        message = $"{roll.Actor} ({ownership}): {message}";
        if (manualWasUsed)
            message += Localization.Format(configuration.Language, " Motivo del ajuste: {0}", string.IsNullOrWhiteSpace(roll.Reason) ? T("sin motivo") : roll.Reason);
        message += ".";
        chatGui.Print(message, "ARR");
    }

    private static string FormatSignedTerm(int value) => value >= 0 ? $"+{value}" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void DisposeAudio()
    {
        try { rollSoundOutput?.Stop(); } catch { }
        try { rollSoundOutput?.Dispose(); } catch { }
        rollSoundOutput = null;
        try { rollSoundReader?.Dispose(); } catch { }
        rollSoundReader = null;
    }

    private void PlayRollSound()
    {
        try
        {
            if (rollSoundReader is null || rollSoundOutput is null)
            {
                var pluginDirectory = Plugin.PluginInterface.AssemblyLocation.DirectoryName
                    ?? throw new InvalidOperationException("Could not find the plugin directory for the roll sound.");
                var soundPath = Path.Combine(pluginDirectory, "Assets", "Sounds", "notificacion_dados_ascendente_05s.wav");
                if (!File.Exists(soundPath))
                    throw new FileNotFoundException("ARR roll notification WAV is missing.", soundPath);
                rollSoundReader = new AudioFileReader(soundPath);
                rollSoundOutput = new WaveOutEvent();
                rollSoundOutput.Volume = 0.8f;
                rollSoundOutput.Init(rollSoundReader);
            }

            if (rollSoundOutput.PlaybackState == PlaybackState.Playing)
                rollSoundOutput.Stop();
            rollSoundReader.Position = 0;
            rollSoundOutput.Play();
        }
        catch (Exception ex)
        {
            DisposeAudio();
            Plugin.Log.Warning(ex, "Could not play the ARR roll notification.");
        }
    }

    private string GetChatRollName(SharedRoll roll)
    {
        var localizedLabel = TranslateRollLabel(roll.Label);
        if (TryGetLocalizedSuffix(localizedLabel, "Característica", out var attribute))
            return attribute;
        if (TryGetLocalizedSuffix(localizedLabel, "Habilidad", out var skill))
            return skill;
        if (TryGetLocalizedSuffix(localizedLabel, "Salvación", out var save))
            return Localization.Format(configuration.Language, "Salvación de {0}", save);
        if (TryGetLocalizedSuffix(localizedLabel, "Dado personalizado", out var customTitle))
            return customTitle;
        return localizedLabel;
    }

    private static bool TryGetLocalizedSuffix(string label, string categorySource, out string suffix)
    {
        foreach (var language in Localization.Languages)
        {
            var prefix = $"{Localization.Get(language, categorySource)} · ";
            if (!label.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            suffix = label[prefix.Length..];
            return true;
        }
        suffix = string.Empty;
        return false;
    }

    private string TranslateRollLabel(string label)
    {
        foreach (var category in new[] { "Característica", "Habilidad", "Salvación", "Dado personalizado" })
        {
            if (!TryGetLocalizedSuffix(label, category, out var suffix))
                continue;
            var translatedSuffix = Attributes.Select(attribute => attribute.Name)
                .Concat(Skills.Select(skill => skill.Name))
                .FirstOrDefault(name => Localization.Languages.Any(language => Localization.Get(language, name).Equals(suffix, StringComparison.OrdinalIgnoreCase)));
            var displayedName = translatedSuffix is null ? suffix : T(translatedSuffix);
            return $"{T(category)} · {displayedName}";
        }
        return label;
    }

    private static string DescribeDiceForChat(SharedRoll roll) => roll.Mode switch
    {
        1 => $"d{roll.DiceFaces} {roll.Result} (ventaja: {roll.DieOne}, {roll.DieTwo})",
        2 => $"d{roll.DiceFaces} {roll.Result} (desventaja: {roll.DieOne}, {roll.DieTwo})",
        _ => $"d{roll.DiceFaces} {roll.Result}",
    };

    private void ApplyRollButtonTint()
    {
        var mode = CurrentRollMode();
        var color = mode switch
        {
            1 => new Vector4(0.18f, 0.43f, 0.30f, 0.95f),
            2 => new Vector4(0.52f, 0.20f, 0.26f, 0.95f),
            _ => new Vector4(configuration.AccentRed * 0.6f, configuration.AccentGreen * 0.6f, configuration.AccentBlue * 0.6f, 0.9f),
        };
        ImGui.PushStyleColor(ImGuiCol.Button, color);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(color.X + 0.08f, color.Y + 0.08f, color.Z + 0.08f, color.W));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(color.X + 0.12f, color.Y + 0.12f, color.Z + 0.12f, color.W));
    }

    private int CurrentRollMode()
    {
        if (Plugin.KeyState[VirtualKey.CONTROL])
            return 2;
        return Plugin.KeyState[VirtualKey.SHIFT] ? 1 : 0;
    }

    private string RollButtonLabel() => T(CurrentRollMode() switch
    {
        1 => "Tirar con ventaja",
        2 => "Tirar con desventaja",
        _ => "Tirar",
    });

    private string CustomRollButtonLabel() => T(CurrentRollMode() switch
    {
        1 => "Dado personalizado con ventaja",
        2 => "Dado personalizado con desventaja",
        _ => "Lanzar dado personalizado",
    });

    private void RefreshGameCharacterAssignment()
    {
        var player = objectTable.LocalPlayer;
        var contentId = Plugin.PlayerState.IsLoaded ? Plugin.PlayerState.ContentId : 0UL;
        if (player is null || contentId == 0)
        {
            currentGameCharacterKey = string.Empty;
            currentGameCharacterName = T("No detectado");
            return;
        }

        var detectedKey = contentId.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
        if (detectedKey == currentGameCharacterKey)
            return;

        currentGameCharacterKey = detectedKey;
        currentGameCharacterName = FormatGameCharacter(player);

        Guid assignedId;
        if (configuration.CharacterAssignmentDetails.TryGetValue(currentGameCharacterKey, out var detail))
        {
            assignedId = detail.ProfileId;
            if (detail.DisplayName != currentGameCharacterName)
            {
                detail.DisplayName = currentGameCharacterName;
                saveConfiguration(configuration);
            }
        }
        else if (configuration.CharacterAssignments.TryGetValue(currentGameCharacterKey, out assignedId))
        {
            configuration.CharacterAssignmentDetails[currentGameCharacterKey] = new CharacterAssignment
            {
                ProfileId = assignedId,
                DisplayName = currentGameCharacterName,
            };
            saveConfiguration(configuration);
        }
        else
        {
            return;
        }

        if (configuration.Profiles.Any(profile => profile.Id == assignedId && !profile.IsArchived) && configuration.ActiveProfileId != assignedId)
            SetActiveProfile(assignedId);
    }

    private static string FormatGameCharacter(IPlayerCharacter player)
    {
        var name = player.Name.ToString();
        var world = player.HomeWorld.Value.Name.ToString();
        return $"{name}@{world}";
    }

    private void SetActiveProfile(Guid profileId)
    {
        if (configuration.Profiles.All(profile => profile.Id != profileId || profile.IsArchived))
            return;
        if (selected == configuration.ActiveProfileId && confirmed.TryGetValue(selected, out var current) &&
            current.Values != LocalServerConnection.Fields.From(configuration.ActiveProfile))
        {
            deferredSelection = profileId;
            return;
        }
        configuration.ActiveProfileId = profileId;
        characterName = configuration.ActiveProfile.Name;
        saveConfiguration(configuration);
    }

    private static int GetRank(CharacterProfile profile, string key)
        => profile.ProficiencyRanks.TryGetValue(key, out var rank) ? Math.Clamp(rank, 0, 2) : 0;

    private static string RankSourceLabel(int rank) => rank switch
    {
        1 => "Competente",
        2 => "Maestro",
        _ => "No competente",
    };

    private string RankLabel(int rank) => T(RankSourceLabel(rank));

    private static int GetAttributeValue(CharacterProfile profile, string abbreviation) => abbreviation switch
    {
        "FUE" => profile.Strength,
        "DES" => profile.Dexterity,
        "CON" => profile.Constitution,
        "INT" => profile.Intelligence,
        "SAB" => profile.Wisdom,
        "CAR" => profile.Charisma,
        _ => 10,
    };

    private static int GetAttributeModifier(int value) => (int)MathF.Floor((value - 10) / 2f);

    private Vector4 AccentColor => new(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue, 1f);

    private static int Total(SharedRoll roll) => Math.Max(1, roll.Result + roll.AttributeModifier + roll.ProficiencyModifier + roll.ManualModifier);

    private static bool HasProficiencyRoll(SharedRoll roll)
        => TryGetLocalizedSuffix(roll.Label, "Habilidad", out _) || TryGetLocalizedSuffix(roll.Label, "Salvación", out _);

    private static string FormatModifier(int value) => value >= 0 ? $"+{value}" : value.ToString();

    private string FormatDice(SharedRoll roll) => roll.Mode switch
    {
        1 => $"d{roll.DiceFaces} [{roll.DieOne}, {roll.DieTwo}] {T("ventaja")} → {roll.Result}",
        2 => $"d{roll.DiceFaces} [{roll.DieOne}, {roll.DieTwo}] {T("desventaja")} → {roll.Result}",
        _ => $"d{roll.DiceFaces} {roll.DieOne}",
    };
}
