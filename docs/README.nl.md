# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Talen:** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · **🇳🇱 Nederlands** · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Talen](https://img.shields.io/badge/Talen-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Tip:** Deze plugin kan ook met 1 klik worden geïnstalleerd en bijgewerkt via het **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Universele **tekst opschoon- en vervangingshelper** voor **Streamer.bot v1.0.7+** met native **meertalige Dark-Mode WPF Settings-GUI**, **live regel-editor & test-sandbox**, **gecachete `replacements.txt`**, **8-talensysteem (`+ custom`)** en **Dual-Channel GitHub Auto-Updater (`Stable` / `Dev` + Rollback)**.

---

## ✨ Hoogtepunten

- **🖥️ Native meertalige Dark-Mode WPF Settings-GUI (5 tabbladen):** Start automatisch in je Windows-weergavetaal (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; fallback `en`), onthoudt je opgeslagen voorkeur en toont Engels als GUI-basis in `custom`-modus terwijl chatberichten je eigen teksten gebruiken.
- **⚡ 3 flexibele vervangingsmodi:** Enkele vervanging (`%findText%` / `%replaceText%`), inline-regels (`%filterRules%`) en gecachete `replacements.txt` met uitvoer in `%cleanedText%`.
- **🧹 Regelafbrekingen & spaties opschonen:** Vervangt letterlijke `\n` en echte nieuwe regels, verwerkt `$` letterlijk en voegt optioneel meerdere spaties samen.
- **💾 Centrale JSON-opslag & automatische back-ups:** Atomisch opslaan in `plugins\sbot_stringreplace\data\settings.json` met back-uprotatie (laatste 10).
- **🔄 Dual-Channel GitHub Auto-Updater (alleen Broadcaster):** `!strReplaceUpdate [stable|dev]` & `!strReplaceGetUpdate [force] [full] [stable|dev]` incl. `SHA256SUMS`-verificatie & rollback.

---

## 🚀 Snelstart & installatie (1-klik import)

1. Kopieer de volledige importstring uit [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Open **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → tabblad **References** → **Find Refs** → **Save and Compile**.
3. Open **`[String Replace] - Settings GUI - Open GUI`** → rechtermuisklik → **Test Trigger** → pas instellingen aan → **💾 Opslaan**.
4. Schakel onder **Commands** `!strReplaceUpdate` en `!strReplaceGetUpdate` in.

*(Gebruik voor updates bij voorkeur [`update.sb`](../update.sb) met **Overwrite Existing** om alle instellingen en regels te behouden.)*

---

## 🎮 Gebruik & argumenten

Stel argumenten in via **Core → Arguments → Set Argument** en roep **`Execute`** aan op **`[String Replace] - Core - Main Engine`**. Resultaat: **`%cleanedText%`**.

| Argument | Type | Beschrijving |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Primaire invoertekst (fallback: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Optionele enkele vervanging (hoofdletterongevoelig). |
| `%filterRules%` | `string` | Meerdere inline-regels gescheiden door `;` of nieuwe regels. |
| `%filePath%` | `string` | Optioneel pad naar een eigen regelbestand. |
| `%reloadCache%` | `bool` | Forceert direct opnieuw laden vanaf schijf. |
| **`%cleanedText%`** *(Uitvoer)* | `string` | Opgeschoonde uitvoertekst. |

---

## 🌍 Meertaligheid (8 talen + `custom`)

- **OS-taaldetectie:** Start bij eerste gebruik automatisch in de Windows-taal (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; fallback `en`).
- **Opgeslagen voorkeur:** Wijzigen in tab **2. Taal & Teksten** past de GUI direct live aan en wordt opgeslagen.
- **`custom`-modus:** De GUI gebruikt Engels (`en`) als basis terwijl de chat je eigen berichten verzendt.

---

## 📄 Licentie

Gelicenseerd onder **Apache-2.0** – zie [LICENSE](../LICENSE).
