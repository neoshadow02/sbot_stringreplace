# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Sprachen:** **🇩🇪 Deutsch** · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Sprachen](https://img.shields.io/badge/Sprachen-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Tipp:** Dieses Plugin lässt sich auch per 1-Klick über das **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)** installieren und aktuell halten.

Universeller **Text-Bereinigungs- und Ersetzungs-Helper** für **Streamer.bot v1.0.7+** mit nativer **mehrsprachiger Dark-Mode WPF Settings-GUI**, **Live-Regel-Editor & Test-Sandbox**, **gecachter `replacements.txt`**, **8-Sprachen-System (`+ custom`)** und **Dual-Channel GitHub Auto-Updater (`Stable` / `Dev` + Rollback)**.

---

## ✨ Highlights

- **🖥️ Native mehrsprachige Dark-Mode WPF Settings-GUI (5 Tabs):** Startet automatisch in deiner Windows-Anzeigesprache (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; Fallback `en`), speichert deine gewählte Sprache dauerhaft und nutzt im `custom`-Modus Englisch als GUI-Basis bei eigenen Chat-Texten (Rechtsklick → *Test Trigger* auf `[String Replace] - Settings GUI - Open GUI`).
- **⚡ 3 flexible Ersetzungs-Modi:** Einzelersetzung (`%findText%` / `%replaceText%`), Inline-Regeln (`%filterRules%`) und gecachte `replacements.txt` mit automatischem Eingabe-Fallback (`%inputText%` → `%rawInput%` → `%message%`) und Ausgabe in `%cleanedText%`.
- **🧹 Zeilenumbruch- & Leerzeichen-Bereinigung:** Ersetzt `\n` (wörtlich und echte Umbrüche), behandelt `$` sicher wörtlich und bereinigt optional mehrfache Leerzeichen.
- **💾 Zentrale JSON-Persistenz & Auto-Backups:** Atomares Speichern unter `plugins\sbot_stringreplace\data\settings.json` inkl. Backup-Rotation (letzte 10).
- **🔄 Dual-Channel GitHub Auto-Updater (Broadcaster-only):** `!strReplaceUpdate [stable|dev]` & `!strReplaceGetUpdate [force] [full] [stable|dev]` inkl. `SHA256SUMS`-Prüfung & Rollback.

---

## 🚀 Schnellstart & Installation (1-Klick-Import)

1. Kopiere den kompletten Import-String aus [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Strg+V** → **Import**.
2. Öffne **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → Tab **References** → **Find Refs** → **Save and Compile**.
3. Öffne **`[String Replace] - Settings GUI - Open GUI`** → Rechtsklick → **Test Trigger** → Einstellungen anpassen → **💾 Speichern**.
4. Aktiviere unter **Commands** die Befehle `!strReplaceUpdate` und `!strReplaceGetUpdate`.

*(Für Updates bevorzugt [`update.sb`](../update.sb) mit **Overwrite Existing** verwenden — alle Einstellungen und Regeln bleiben erhalten.)*

---

## 🎮 Verwendung & Argumente

Setze die Argumente per **Core → Arguments → Set Argument** und rufe **`Execute`** auf **`[String Replace] - Core - Main Engine`** auf. Ergebnis: **`%cleanedText%`**.

| Argument | Typ | Beschreibung |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Primärer Eingabetext (Fallback: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Optionale einzelne Ersetzung (case-insensitive). |
| `%filterRules%` | `string` | Mehrere Inline-Regeln getrennt durch `;` oder Zeilenumbrüche. |
| `%filePath%` | `string` | Optionaler Pfad zu einer eigenen Regeldatei. |
| `%reloadCache%` | `bool` | Erzwingt sofortiges Neuladen der Regeldatei. |
| **`%cleanedText%`** *(Ausgabe)* | `string` | Bereinigter Ausgabetext. |

---

## 🌍 Mehrsprachigkeit (8 Sprachen + `custom`)

- **OS-Spracherkennung:** Startet beim ersten Öffnen automatisch in der Betriebssystem-Sprache (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; Fallback `en`).
- **Dauerhafte Speicherung:** Umstellen in Tab **2. Sprache & Texte** aktualisiert die GUI sofort live und wird beim Speichern gesichert.
- **`custom`-Modus:** Zeigt die GUI auf Englisch (`en`) als Basis, während Chat-Nachrichten deine benutzerdefinierten Texte verwenden.

---

## 📄 Lizenz

Dieses Projekt steht unter der **Apache-2.0**-Lizenz – Details siehe [LICENSE](../LICENSE).
