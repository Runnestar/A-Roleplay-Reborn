namespace A_Roleplay_Reborn;

[Serializable]
public sealed class CharacterAssignment
{
    public Guid ProfileId { get; set; }

    public string DisplayName { get; set; } = string.Empty;
}

[Serializable]
public sealed class CharacterProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "Nuevo personaje";

    public bool NameIsPublic { get; set; }

    public bool IsArchived { get; set; }

    public string PortraitPath { get; set; } = string.Empty;
    public bool PortraitPending { get; set; }

    public int PortraitSize { get; set; } = 230;

    public string ClassName { get; set; } = "Aventurero";

    public bool ClassIsPublic { get; set; }

    public string RaceApparent { get; set; } = string.Empty;

    public bool RaceIsPublic { get; set; }

    public string Background { get; set; } = string.Empty;

    public string AlignmentOrder { get; set; } = "Neutral";

    public string AlignmentMorality { get; set; } = "Neutral";

    public string ApparentGender { get; set; } = string.Empty;

    public bool GenderIsPublic { get; set; }

    public string SexualOrientation { get; set; } = string.Empty;

    public bool ShowOrientationPublicly { get; set; }

    public bool OrientationIsPublic { get; set; }

    public string PublicDescription { get; set; } = string.Empty;

    public bool DescriptionIsPublic { get; set; }

    public int ApparentAge { get; set; } = 18;

    public bool AgeIsPublic { get; set; }

    public int Level { get; set; } = 1;

    public int ProficiencyBonus => 2 + Math.Clamp((Level - 1) / 4, 0, 4);

    public int CurrentHp { get; set; } = 10;

    public int MaximumHp => Math.Max(1, 10 + GetModifier(Constitution)) + (Level - 1) * Math.Max(1, 6 + GetModifier(Constitution));

    public int ArmorClass => 14 + Math.Min(2, GetModifier(Dexterity));

    /// <summary>0 = none, 1 = proficient, 2 = expertise. Keys are stable skill/save IDs.</summary>
    public Dictionary<string, int> ProficiencyRanks { get; set; } = new(StringComparer.Ordinal);

    public List<LevelUpRecord> LevelUps { get; set; } = [];

    public int Strength { get; set; } = 10;

    public int Dexterity { get; set; } = 10;

    public int Constitution { get; set; } = 10;

    public int Intelligence { get; set; } = 10;

    public int Wisdom { get; set; } = 10;

    public int Charisma { get; set; } = 10;

    public void ApplyLevelUp(string attribute, string newSkillId, string? masterySkillId)
    {
        if (Level >= 20)
            throw new InvalidOperationException("El nivel máximo es 20.");

        var oldLevel = Level;
        var oldMaxHp = MaximumHp;
        var attributeValue = GetAttribute(attribute);
        var newSkillRank = ProficiencyRanks.TryGetValue(newSkillId, out var currentNewRank) ? currentNewRank : 0;
        var masteryRank = masterySkillId is not null && ProficiencyRanks.TryGetValue(masterySkillId, out var currentMasteryRank) ? currentMasteryRank : 0;
        var previousCurrentHp = CurrentHp;

        SetAttribute(attribute, Math.Min(20, attributeValue + 1));
        if (!string.IsNullOrEmpty(newSkillId)) ProficiencyRanks[newSkillId] = 1;
        if (masterySkillId is not null)
            ProficiencyRanks[masterySkillId] = 2;
        Level++;
        CurrentHp = Math.Min(MaximumHp, previousCurrentHp + Math.Max(0, MaximumHp - oldMaxHp));
        LevelUps.Add(new LevelUpRecord
        {
            Level = Level,
            Attribute = attribute,
            PreviousAttributeValue = attributeValue,
            NewSkillId = newSkillId,
            PreviousNewSkillRank = newSkillRank,
            MasterySkillId = masterySkillId ?? string.Empty,
            PreviousMasterySkillRank = masteryRank,
            PreviousCurrentHp = previousCurrentHp,
        });
    }

    public bool UndoLastLevelUp()
    {
        if (Level <= 1 || LevelUps.Count == 0)
            return false;

        var record = LevelUps[^1];
        SetAttribute(record.Attribute, record.PreviousAttributeValue);
        RestoreRank(record.NewSkillId, record.PreviousNewSkillRank);
        if (!string.IsNullOrEmpty(record.MasterySkillId))
            RestoreRank(record.MasterySkillId, record.PreviousMasterySkillRank);
        Level = record.Level - 1;
        CurrentHp = Math.Clamp(record.PreviousCurrentHp, 0, MaximumHp);
        LevelUps.RemoveAt(LevelUps.Count - 1);
        return true;
    }

    private int GetAttribute(string attribute) => attribute switch
    {
        "FUE" => Strength,
        "DES" => Dexterity,
        "CON" => Constitution,
        "INT" => Intelligence,
        "SAB" => Wisdom,
        "CAR" => Charisma,
        _ => throw new ArgumentOutOfRangeException(nameof(attribute)),
    };

    private void SetAttribute(string attribute, int value)
    {
        switch (attribute)
        {
            case "FUE": Strength = value; break;
            case "DES": Dexterity = value; break;
            case "CON": Constitution = value; break;
            case "INT": Intelligence = value; break;
            case "SAB": Wisdom = value; break;
            case "CAR": Charisma = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(attribute));
        }
    }

    private void RestoreRank(string key, int rank)
    {
        if (rank == 0)
            ProficiencyRanks.Remove(key);
        else
            ProficiencyRanks[key] = rank;
    }

    private static int GetModifier(int value) => (int)MathF.Floor((value - 10) / 2f);

    public CharacterProfile Duplicate(string name)
    {
        var copy = new CharacterProfile
        {
            Name = name,
            NameIsPublic = NameIsPublic,
            IsArchived = false,
            PortraitPath = PortraitPath,
            PortraitSize = PortraitSize,
            ClassName = ClassName,
            ClassIsPublic = ClassIsPublic,
            RaceApparent = RaceApparent,
            RaceIsPublic = RaceIsPublic,
            Background = Background,
            AlignmentOrder = AlignmentOrder,
            AlignmentMorality = AlignmentMorality,
            ApparentGender = ApparentGender,
            GenderIsPublic = GenderIsPublic,
            SexualOrientation = SexualOrientation,
            ShowOrientationPublicly = ShowOrientationPublicly,
            OrientationIsPublic = OrientationIsPublic || ShowOrientationPublicly,
            PublicDescription = PublicDescription,
            DescriptionIsPublic = DescriptionIsPublic,
            ApparentAge = ApparentAge,
            AgeIsPublic = AgeIsPublic,
            Level = Level,
            CurrentHp = CurrentHp,
            ProficiencyRanks = new Dictionary<string, int>(ProficiencyRanks, StringComparer.Ordinal),
            LevelUps = LevelUps.Select(record => record with { }).ToList(),
            Strength = Strength,
            Dexterity = Dexterity,
            Constitution = Constitution,
            Intelligence = Intelligence,
            Wisdom = Wisdom,
            Charisma = Charisma,
        };
        return copy;
    }
}

[Serializable]
public sealed record LevelUpRecord
{
    public int Level { get; init; }
    public string Attribute { get; init; } = "FUE";
    public int PreviousAttributeValue { get; init; }
    public string NewSkillId { get; init; } = string.Empty;
    public int PreviousNewSkillRank { get; init; }
    public string MasterySkillId { get; init; } = string.Empty;
    public int PreviousMasterySkillRank { get; init; }
    public int PreviousCurrentHp { get; init; }
}
