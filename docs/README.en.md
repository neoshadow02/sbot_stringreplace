# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Languages:** [🇩🇪 Deutsch](README.de.md) · **🇺🇸 English** · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Languages](https://img.shields.io/badge/Languages-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Tip:** This plugin can also be installed and kept up to date with 1 click via the **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Universal **text cleanup and replacement helper** for **Streamer.bot v1.0.7+** with a native **multilingual Dark-Mode WPF Settings GUI**, **live rules editor & test sandbox**, **cached `replacements.txt`**, **8-language system (`+ custom`)**, and **Dual-Channel GitHub Auto-Updater (`Stable` / `Dev` + Rollback)**.

---

## ✨ Highlights

- **🖥️ Native Dark-Mode Multilingual WPF Settings GUI (5 Tabs):** Automatically starts in your Windows display language (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; fallback `en`), remembers your saved choice, and uses English as GUI base in `custom` mode while chat messages use your custom templates.
- **⚡ 3 Flexible Replacement Modes:** Single replacement (`%findText%` / `%replaceText%`), inline rules (`%filterRules%`), and cached `replacements.txt` with automatic input fallback (`%inputText%` → `%rawInput%` → `%message%`) and output in `%cleanedText%`.
- **🧹 Line Break & Whitespace Cleanup:** Replaces literal `\n` and real line breaks, handles `$` safely, and optionally collapses multiple spaces.
- **💾 Central JSON Persistence & Auto-Backups:** Atomic saves under `plugins\sbot_stringreplace\data\settings.json` with backup rotation (latest 10).
- **🔄 Dual-Channel GitHub Auto-Updater (Broadcaster-only):** `!strReplaceUpdate [stable|dev]` & `!strReplaceGetUpdate [force] [full] [stable|dev]` with `SHA256SUMS` verification & rollback.

---

## 🚀 Quick Start & Installation (1-Click Import)

1. Copy the full import string from [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Open **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → **References** tab → **Find Refs** → **Save and Compile**.
3. Open **`[String Replace] - Settings GUI - Open GUI`** → Right-click → **Test Trigger** → adjust settings → **💾 Save**.
4. Under **Commands**, enable `!strReplaceUpdate` and `!strReplaceGetUpdate`.

*(For updates, prefer [`update.sb`](../update.sb) with **Overwrite Existing** so all settings and rules are preserved.)*

---

## 🎮 Usage & Arguments

Set arguments via **Core → Arguments → Set Argument** and call **`Execute`** on **`[String Replace] - Core - Main Engine`**. Result: **`%cleanedText%`**.

| Argument | Type | Description |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Primary input text (fallback: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Optional single case-insensitive replacement. |
| `%filterRules%` | `string` | Multiple inline rules separated by `;` or newlines. |
| `%filePath%` | `string` | Optional path to a custom rules file. |
| `%reloadCache%` | `bool` | Forces immediate disk reload of the rules file. |
| **`%cleanedText%`** *(Output)* | `string` | Cleaned output text. |

---

## 🌍 Multilingual Support (8 Languages + `custom`)

- **OS Auto-Detection:** Automatically starts in your Windows display language (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; fallback `en`).
- **Persistent Choice:** Changing the language in Tab **2. Language & Texts** updates the GUI live and persists on save.
- **`custom` Mode:** Displays the GUI in English (`en`) as base while chat messages use your custom templates.

---

## 📄 License

Licensed under the **Apache-2.0** License – see [LICENSE](../LICENSE).
