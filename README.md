# A Roleplay Reborn

Roleplaying tools for Final Fantasy XIV, built for Dalamud.

## Multiplayer beta

Add the following custom repository to Dalamud after the beta has been published.

```
https://raw.githubusercontent.com/Runnestar/A-Roleplay-Reborn/dalamud/repo.json
```

This is a public test build with a temporary server. It registers an ARR account automatically, uploads character sheets, and reports presence including game object IDs, world, territory and visible players. Use fictional test data. Keep the Windows-protected beta.session file private. The developer build uses a different session and connects to loopback. Do not load both copies at once.

For packaging, restore the project and check out the dedicated feed with `git worktree add artifacts/feed dalamud`. Run `./Build-Beta.ps1 -Config <path-to-generated-client.json> -Version 0.2.0.1` in PowerShell 7.4+. Increment the version whenever the endpoint or pinned certificate changes. Publish the generated ZIP and repo.json together on the dalamud branch. Only public connection settings are embedded.

## Features

The prototype has a character sheet, roll panel, and character/sync manager in a lavender-tinted, translucent window.

The character manager supports multiple profiles, creation, portrait selection, character assignment, and protected deletion (hold Ctrl+Shift while clicking the trash button). Use **Activa esta ficha automáticamente al iniciar sesión con este personaje** to associate the active profile with the logged-in FFXIV character; later logins select the assigned profile. The assignment is local and uses a local FFXIV Content ID that is never included in sync messages. When the active profile changes, the server announces the RP name to eligible players.

The current interface has six icon tabs for the character sheet, rolls, roll history, characters, synchronization, and settings. The sheet includes attributes, level, proficiency bonus, current/maximum HP, armor class, skill proficiency/expertise, saving throw proficiency, and local public-profile fields. Roll buttons support normal rolls, Shift-click advantage, and Ctrl-click disadvantage. Each local or received roll is printed to the local chat window through Dalamud's chat display API; this does not send a chat message to FFXIV or other players.

New character creation requires an adventurer name and class, exactly 15 point-buy points across six abilities, three skill proficiencies, two saving throw proficiencies, and an apparent age of at least 18. Ability scores start at 10; increases through 13 cost one point per score, while 14 and 15 cost two. Level-ups are dialog based: each adds one ability point and a new proficiency until all skills are learned at level 16; levels 5, 10, 15, and 20 also grant a skill expertise choice. Level-down undoes the last saved level-up.

Until character-specific systems are designed, derived values use the current prototype baseline: armor class is based on Dexterity with a capped Dexterity bonus; maximum hit points use Constitution and level. The color picker in **Configuración** changes the app accent immediately.

The roll page also includes a custom die from d2 to d10000 with a required title/question. Advantage, disadvantage, and manual adjustments apply to that roll too. Public-profile fields are stored on the profile, but are not sent to other players until the public-sheet milestone adds consent and viewing controls.

## Milestone 8: quick access

- The main window opens on **Tiradas**. `Ctrl+Shift+R` also opens the window directly on that page.
- On a fresh install, the character creation dialog opens on first use.
- The optional hover miniwidget launches attribute, saving throw, and skill rolls through the same roll flow as the main page.
- Slash commands: `/arr open`, `/arr close`, `/arr widget` or `/arr mini` (both toggle the widget), `/arr roll Atletismo`, `/arr roll Fuerza`, `/arr roll salvacion Fuerza`, and `/arr switch <nombre exacto de ficha>`. Switching opens the character sheet and sends the configured profile change notice. The commands provide a stable user-facing integration point; an external IPC API is not included in this milestone.
- The language setting provides English, Japanese, German, French, and Spanish. English is the default, including a one-time migration for existing version 4 settings. Interface labels, character attributes and skills, roll results, sync statuses, tooltips, and command feedback use the central catalog in `src/Localization.cs`.

## Development server

Start the local ARR Docker service before opening the plugin. The client connects automatically. Use Synchronization to exchange pairing codes or opt in to temporary party pairing. Both players must be visible to one another in the same world and territory. A pause or block overrides party pairing.

The server resolves rolls and validates character progression. A local sheet is imported on selection if its original scores, proficiencies and progression are valid. Portrait files and login assignments stay on the device. Confirmed sheets require the server and the original session credentials to reload.
The server uses a random ARR identity. The private administration panel requires an operator certificate. This beta is distributed independently of the official Dalamud repository.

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

On develop-local, open Synchronization. Connected confirms an authenticated connection to the local Compose service on port 5080. A Windows-protected refresh token in develop-local.session preserves the local account between sessions.
