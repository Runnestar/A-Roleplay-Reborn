using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace A_Roleplay_Reborn;

public sealed class WelcomeWindow : Window
{
    private readonly PluginConfiguration configuration;
    private readonly Action createCharacter;

    public WelcomeWindow(PluginConfiguration configuration, Action createCharacter)
        : base("A Roleplay Reborn###ARRWelcome")
    {
        this.configuration = configuration;
        this.createCharacter = createCharacter;
        Size = new Vector2(560, 530);
        SizeCondition = ImGuiCond.FirstUseEver;
        RespectCloseHotkey = true;
    }

    private string Translate(string es, string en, string ja, string de, string fr)
        => configuration.Language switch
        {
            "en" => en,
            "ja" => ja,
            "de" => de,
            "fr" => fr,
            _ => es,
        };

    public override void Draw()
    {
        ImGui.TextColored(new Vector4(configuration.AccentRed, configuration.AccentGreen, configuration.AccentBlue, 1),
            Translate("Bienvenido a A Roleplay Reborn", "Welcome to A Roleplay Reborn", "A Roleplay Reborn へようこそ", "Willkommen bei A Roleplay Reborn", "Bienvenue dans A Roleplay Reborn"));
        ImGui.TextWrapped(Translate(
            "Crea fichas de rol para FFXIV y utiliza sus características en tiradas con un sistema de d20.",
            "Create roleplay sheets for FFXIV and use their attributes for d20 rolls.",
            "FFXIV のロールプレイ用シートを作成し、能力値を使って d20 ロールを行えます。",
            "Erstelle Rollenspielbögen für FFXIV und nutze ihre Attribute für W20-Würfe.",
            "Créez des fiches de jeu de rôle pour FFXIV et utilisez leurs caractéristiques pour les jets de d20."));
        ImGui.Separator();
        Guide("01 · Ficha del personaje", "01 · Character Sheet", "01 · キャラクターシート", "01 · Charakterbogen", "01 · Fiche de personnage",
            "Consulta tus datos, retrato, características y habilidades. Desde aquí puedes subir de nivel.",
            "View your details, portrait, attributes and skills. You can also level up here.",
            "プロフィール、肖像、能力値、技能を確認し、レベルアップできます。",
            "Sieh dir Daten, Porträt, Attribute und Fertigkeiten an. Hier kannst du auch aufsteigen.",
            "Consultez les données, le portrait, les caractéristiques et les compétences. Vous pouvez aussi monter de niveau ici.");
        Guide("02 · Tiradas", "02 · Rolls", "02 · ロール", "02 · Würfe", "02 · Jets",
            "Lanza características, habilidades y dados personalizados. Usa Shift o Ctrl al hacer clic para ventaja o desventaja.",
            "Roll attributes, skills and custom dice. Shift-click or Ctrl-click for advantage or disadvantage.",
            "能力値、技能、カスタムダイスを振ります。Shift または Ctrl を押しながらクリックで有利・不利を選べます。",
            "Wirf Attribute, Fertigkeiten und eigene Würfel. Shift- oder Strg-Klick gibt Vorteil oder Nachteil.",
            "Lancez les caractéristiques, compétences et dés personnalisés. Maj ou Ctrl avec un clic donne avantage ou désavantage.");
        Guide("03 · Historial", "03 · History", "03 · 履歴", "03 · Verlauf", "03 · Historique",
            "Revisa las tiradas de la sesión.", "Review rolls from the session.", "セッション中のロールを確認します。",
            "Sieh dir die Würfe der Sitzung an.", "Consultez les jets de la session.");
        Guide("04 · Personajes", "04 · Characters", "04 · キャラクター", "04 · Charaktere", "04 · Personnages",
            "Gestiona tus fichas y asígnalas a personajes de FFXIV.",
            "Manage sheets and assign them to FFXIV characters.",
            "シートを管理し、FFXIV のキャラクターに割り当てます。",
            "Verwalte Bögen und ordne sie FFXIV-Charakteren zu.",
            "Gérez vos fiches et associez-les aux personnages FFXIV.");
        Guide("05 · Sincronización", "05 · Synchronization", "05 · 同期", "05 · Synchronisierung", "05 · Synchronisation",
            "Comparte tiradas con tus pares presentes mediante ARR.",
            "Share rolls with nearby paired players through ARR.",
            "ARR で近くのペアとロールを共有します。",
            "Teile Würfe über ARR mit anwesenden gekoppelten Personen.",
            "Partagez vos jets avec les joueurs jumelés présents via ARR.");
        Guide("06 · Configuración", "06 · Settings", "06 · 設定", "06 · Einstellungen", "06 · Paramètres",
            "Ajusta el idioma, el color y el miniwidget de tiradas.",
            "Adjust the language, color and roll miniwidget.",
            "言語、色、ロールミニウィジェットを調整します。",
            "Passe Sprache, Farbe und Wurf-Miniwidget an.",
            "Réglez la langue, la couleur et le miniwidget de jets.");
        ImGui.Separator();
        ImGui.TextWrapped(Translate("Ctrl+Shift+R abre o cierra la vista de tiradas.",
            "Ctrl+Shift+R opens or closes the rolls view.", "Ctrl+Shift+R でロール画面を開閉します。",
            "Strg+Shift+R öffnet oder schließt die Würfelansicht.", "Ctrl+Maj+R ouvre ou ferme la vue des jets."));
        ImGui.TextWrapped(Translate("Puedes volver a abrir esta guía desde Configuración.",
            "You can reopen this guide from Settings.", "このガイドは設定から再び開けます。",
            "Du kannst diese Anleitung in den Einstellungen erneut öffnen.", "Vous pouvez rouvrir ce guide depuis les paramètres."));
        var autoParty = configuration.AutoPairParty;
        ImGui.TextWrapped(Localization.Get(configuration.Language, "Requiere que ambas personas lo activen. Solo funciona mientras estéis en el mismo grupo y presentes en la misma instancia. Respeta bloqueos y pausas."));
        if (ImGui.Checkbox(Localization.Get(configuration.Language, "Emparejar automáticamente con mi grupo"), ref autoParty))
        {
            configuration.AutoPairParty = autoParty;
            Plugin.PluginInterface.SavePluginConfig(configuration.ForStorage());
        }
        if (ImGui.Button(Translate("Crear ficha", "Create character sheet", "シートを作成", "Charakterbogen erstellen", "Créer une fiche"), new Vector2(210, 34)))
        {
            IsOpen = false;
            createCharacter();
        }
    }

    private void Guide(string es, string en, string ja, string de, string fr,
        string descriptionEs, string descriptionEn, string descriptionJa, string descriptionDe, string descriptionFr)
    {
        ImGui.Text(Translate(es, en, ja, de, fr));
        ImGui.TextWrapped(Translate(descriptionEs, descriptionEn, descriptionJa, descriptionDe, descriptionFr));
        ImGui.Spacing();
    }
}
