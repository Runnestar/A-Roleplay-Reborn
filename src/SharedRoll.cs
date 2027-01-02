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
