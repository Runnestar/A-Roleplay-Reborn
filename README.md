# A Roleplay Reborn

Roleplaying tools for Final Fantasy XIV, built for Dalamud.

## Local prototype

The prototype has a character sheet, roll panel, and character/sync manager in a lavender-tinted, translucent window.

The character manager supports multiple local profiles, creation, portrait selection, character assignment, and protected deletion (hold Ctrl+Shift while clicking the trash button). Use **Activa esta ficha automáticamente al iniciar sesión con este personaje** to associate the active profile with the logged-in FFXIV character; later logins select the assigned profile. The assignment is local and uses a local FFXIV Content ID that is never included in sync messages. When the active profile changes, the connected local proof-of-concept room announces the RP name.

The current interface has six icon tabs for the character sheet, rolls, roll history, characters, synchronization, and settings. The sheet includes attributes, level, proficiency bonus, current/maximum HP, armor class, skill proficiency/expertise, saving throw proficiency, and local public-profile fields. Roll buttons support normal rolls, Shift-click advantage, and Ctrl-click disadvantage. Each local or received roll is printed to the local chat window through Dalamud's chat display API; this does not send a chat message to FFXIV or other players.

New character creation requires an adventurer name and class, exactly 15 point-buy points across six abilities, three skill proficiencies, two saving throw proficiencies, and an apparent age of at least 18. Ability scores start at 10; increases through 13 cost one point per score, while 14 and 15 cost two. Level-ups are dialog based: each adds one ability point and a new proficiency; levels 5, 10, 15, and 20 also grant a skill expertise choice. Level-down undoes the last saved level-up.

Until character-specific systems are designed, derived values use the current prototype baseline: armor class is based on Dexterity with a capped Dexterity bonus; maximum hit points use Constitution and level. The color picker in **Configuración** changes the app accent immediately.

The roll page also includes a custom die from d2 to d10000 with a required title/question. Advantage, disadvantage, and manual adjustments apply to that roll too. Public-profile fields are stored on the profile, but are not sent to other players until the public-sheet milestone adds consent and viewing controls.

## Milestone 8: quick access

- The main window opens on **Tiradas**. `Ctrl+Shift+R` also opens the window directly on that page.
- On a fresh install, the character creation dialog opens on first use.
- The optional hover miniwidget launches attribute, saving throw, and skill rolls through the same roll flow as the main page.
- Slash commands: `/arr open`, `/arr close`, `/arr widget` or `/arr mini` (both toggle the widget), `/arr roll Atletismo`, `/arr roll Fuerza`, `/arr roll salvacion Fuerza`, and `/arr switch <nombre exacto de ficha>`. Switching opens the character sheet and sends the configured profile change notice. The commands provide a stable user-facing integration point; an external IPC API is not included in this milestone.
- The language setting provides English, Japanese, German, French, and Spanish. English is the default, including a one-time migration for existing version 4 settings. Interface labels, character attributes and skills, roll results, sync statuses, tooltips, and command feedback use the central catalog in `src/Localization.cs`.

## Sync proof of concept

The **Personajes y sincronización** tab can open a temporary TCP room hosted by one player's client, or connect to a room by IP and port. The host relays roll events to connected clients. The room has no persistent ARR backend and never contacts FFXIV/Square Enix services.

To try it with two plugin instances on the same PC:

1. Load the plugin in both game instances.
2. In the first instance, open **Personajes y sincronización** and choose **Alojar sala** (default port `47821`).
3. In the second instance, keep host `127.0.0.1` and port `47821`, then choose **Conectar**.
4. Roll an attribute, skill, or saving throw in either instance. The other should receive the roll and show its animated result and local chat entry.

The host announces its current RP profile to a client when the client joins. Profile changes are announced automatically to the connected room. Use **Activa esta ficha automáticamente al iniciar sesión con este personaje** to map the active sheet to the currently logged-in FFXIV character.

Both clients need the same current plugin build for synchronized rolls and profile notices.

For two PCs on the same LAN, connect to the host PC's LAN IP and allow the chosen port through the host firewall. This prototype has no encryption or participant authentication. Use it only with trusted players on a network you control; a result is client generated and is not cheat-proof. It sends only the RP display name, roll label, dice, modifiers, reason, and timestamp. It does not read or send account credentials, Content IDs, chat, or FFXIV server data.

## Server roadmap

The local prototypes for milestones 1–4 and the usability work in milestone 8 are implemented. The client has local public-profile fields and a local roll history, but cross-player profile viewing and real pairing are still pending. The TCP room above is only a development proof of concept and is not the planned public transport. The next phase is an ARR-managed backend: ASP.NET Core/.NET 10, REST/JSON for account/profile operations, PostgreSQL for canonical records, and authenticated SignalR over TLS for real-time relay. Profiles will be server-authoritative; shared rolls will be generated and calculated by the server.

The design will use a random ARR identity and will not upload FFXIV Content IDs, Account IDs, game credentials, or game chat. The administration panel is planned as a web app gated by the operator's client TLS certificate (mTLS). Its request monitor will keep only sanitized summaries in server memory for 60 seconds; the browser view will not persist them. The API/relay is planned to restart daily at a quiet time, then the cadence will be reviewed against startup time and memory measurements. Pairing, context-menu requests, party presence, and uploading full character sheets all require a policy review with Dalamud before implementation; acceptance into the official repository is not guaranteed. See [ANALISIS_Y_ROADMAP.md](ANALISIS_Y_ROADMAP.md) for the architecture, privacy trade-offs, provider estimates, and milestones 9–18.

Provider list prices checked for planning: DigitalOcean 2 GiB Basic is $12/month and Lightsail Linux 2 GiB with IPv4 is $12/month; add domain, backups, tax, and any optional services. Recheck the provider calculator before purchasing.

### Build

Requirements: .NET 10 SDK and Dalamud installed through XIVLauncher.

Build the plugin from the repository root:

```powershell
dotnet build .\src\A_Roleplay_Reborn.csproj
```

The build output and plugin manifest are written to:

```text
src\bin\Debug\
```

### Load in Dalamud

1. In FFXIV, open `/xlsettings` and go to **Experimental**.
2. Under **Dev Plugin Locations**, add the `src\bin\Debug` folder (or the `A_Roleplay_Reborn.dll` file).
3. Save settings, then open `/xlplugins` → **Dev Tools** → **Installed Dev Plugins** and enable **A Roleplay Reborn**.
4. Open the prototype with **Ctrl+Shift+R** or `/arr open` (both open the Rolls view). `/arr` without an argument toggles the main window.

The source is an unofficial plugin project and is not affiliated with Square Enix.

## D&D SRD attribution

This work includes material taken from the System Reference Document 5.1 (“SRD 5.1”) by Wizards of the Coast LLC and available at https://dnd.wizards.com/resources/systems-reference-document. The SRD 5.1 is licensed under the Creative Commons Attribution 4.0 International License available at https://creativecommons.org/licenses/by/4.0/legalcode.

On develop-local, open Synchronization and click ARR local · SignalR. Connected confirms an authenticated connection to the local Compose service on port 5080. A Windows-protected refresh token in develop-local.session preserves the local account between sessions.
