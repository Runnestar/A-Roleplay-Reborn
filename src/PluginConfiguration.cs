using Dalamud.Configuration;

namespace A_Roleplay_Reborn;

[Serializable]
public sealed class PluginConfiguration : IPluginConfiguration
{
    public int Version { get; set; } = 4;

    public string CharacterName { get; set; } = "Ariane Voss";

    public float SidebarWidth { get; set; } = 190f;

    public HashSet<Guid> ServerProfiles { get; set; } = [];

    public int ProfileCardsPerRow { get; set; } = 3;

    public bool AutoPairParty { get; set; }

    public bool RollWidgetEnabled { get; set; } = true;

    public float RollWidgetExpandedWidth { get; set; } = 250f;

    public float RollWidgetExpandedHeight { get; set; } = 660f;

    public string Language { get; set; } = "en";


    public int Strength { get; set; } = 14;

    public int Dexterity { get; set; } = 12;

    public int Constitution { get; set; } = 13;

    public int Intelligence { get; set; } = 10;

    public int Wisdom { get; set; } = 11;

    public int Charisma { get; set; } = 15;

    public List<CharacterProfile> Profiles { get; set; } = [];

    public Guid ActiveProfileId { get; set; }

    /// <summary>Local-only mapping: FFXIV Content ID (hex) to a roleplay profile ID. Never sent over the sync connection.</summary>
    public Dictionary<string, Guid> CharacterAssignments { get; set; } = new(StringComparer.Ordinal);

    public Dictionary<string, CharacterAssignment> CharacterAssignmentDetails { get; set; } = new(StringComparer.Ordinal);

    public float AccentRed { get; set; } = 0.62f;

    public float AccentGreen { get; set; } = 0.52f;

    public float AccentBlue { get; set; } = 0.82f;

    // Persist only local presentation preferences once the server owns the sheet.
    internal PluginConfiguration ForStorage()
    {
        var copy = (PluginConfiguration)MemberwiseClone();
        copy.Profiles = Profiles.Select(p => ServerProfiles.Contains(p.Id)
            ? new CharacterProfile { Id = p.Id, PortraitPath = p.PortraitPath, PortraitSize = p.PortraitSize, IsArchived = p.IsArchived }
            : p).ToList();
        return copy;
    }

    public void InitializeProfiles()
    {
        var previousVersion = Version;
        if (previousVersion < 5)
            Language = "en";
        Version = 5;
        AccentRed = Math.Clamp(AccentRed, 0, 1);
        AccentGreen = Math.Clamp(AccentGreen, 0, 1);
        AccentBlue = Math.Clamp(AccentBlue, 0, 1);
        ProfileCardsPerRow = Math.Clamp(ProfileCardsPerRow, 1, 5);
        RollWidgetExpandedWidth = Math.Clamp(RollWidgetExpandedWidth, 220f, 600f);
        RollWidgetExpandedHeight = Math.Clamp(RollWidgetExpandedHeight, 300f, 1000f);
        Language = Localization.Normalize(Language);
        Profiles ??= [];
        ServerProfiles ??= [];
        CharacterAssignments ??= new Dictionary<string, Guid>(StringComparer.Ordinal);
        CharacterAssignmentDetails ??= new Dictionary<string, CharacterAssignment>(StringComparer.Ordinal);
        Profiles.RemoveAll(profile => profile is null || profile.Id == Guid.Empty);
        foreach (var profile in Profiles)
        {
            profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? "Personaje" : profile.Name;
            profile.PortraitPath ??= string.Empty;
            profile.ClassName ??= "Aventurero";
            profile.RaceApparent ??= string.Empty;
            profile.Background ??= string.Empty;
            profile.AlignmentOrder ??= "Neutral";
            profile.AlignmentMorality ??= "Neutral";
            profile.ApparentGender ??= string.Empty;
            profile.SexualOrientation ??= string.Empty;
            profile.PublicDescription ??= string.Empty;
            profile.OrientationIsPublic |= profile.ShowOrientationPublicly;
            profile.ApparentAge = Math.Max(18, profile.ApparentAge);
            profile.ProficiencyRanks ??= new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var key in profile.ProficiencyRanks.Keys.ToArray())
                profile.ProficiencyRanks[key] = Math.Clamp(profile.ProficiencyRanks[key], 0, 2);
            profile.Level = Math.Clamp(profile.Level, 1, 20);
            profile.LevelUps ??= [];
            profile.CurrentHp = Math.Clamp(profile.CurrentHp, 0, profile.MaximumHp);
        }
        if (Profiles.Count == 0)
        {
            var profile = new CharacterProfile
            {
                Name = string.IsNullOrWhiteSpace(CharacterName) ? "Ariane Voss" : CharacterName,
                Strength = Strength,
                Dexterity = Dexterity,
                Constitution = Constitution,
                Intelligence = Intelligence,
                Wisdom = Wisdom,
                Charisma = Charisma,
            };
            Profiles.Add(profile);
            ActiveProfileId = profile.Id;
            return;
        }

        if (Profiles.All(profile => profile.Id != ActiveProfileId || profile.IsArchived))
            ActiveProfileId = Profiles.FirstOrDefault(profile => !profile.IsArchived)?.Id ?? Profiles[0].Id;
    }

    [Newtonsoft.Json.JsonIgnore]
    public CharacterProfile ActiveProfile => Profiles.First(profile => profile.Id == ActiveProfileId);
}
