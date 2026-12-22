# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Langues :** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · **🇫🇷 Français** · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · [🇵🇱 Polski](README.pl.md)

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Langues](https://img.shields.io/badge/Langues-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Astuce :** Ce plugin peut aussi être installé et mis à jour en 1 clic via le **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Outil universel de **nettoyage et remplacement de texte** pour **Streamer.bot v1.0.7+** avec **interface WPF mode sombre multilingue**, **éditeur de règles en direct & bac à sable**, fichier **`replacements.txt` mis en cache**, **système 8 langues (`+ custom`)** et **mise à jour GitHub double canal (`Stable` / `Dev` + Rollback)**.

---

## ✨ Points forts

- **🖥️ Interface WPF multilingue en mode sombre (5 onglets) :** S'ouvre automatiquement dans la langue de Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl` ; défaut `en`), mémorise votre choix et utilise l'anglais comme base d'interface en mode `custom` tout en envoyant vos messages personnalisés dans le chat.
- **⚡ 3 modes de remplacement combinables :** Remplacement simple (`%findText%` / `%replaceText%`), règles en ligne (`%filterRules%`) et fichier `replacements.txt` mis en cache avec résultat dans `%cleanedText%`.
- **🧹 Nettoyage des sauts de ligne et espaces :** Remplace `\n` littéraux et réels, traite `$` de manière littérale et réduit les espaces multiples.
- **💾 Persistance JSON & sauvegardes automatiques :** Enregistrement atomique dans `plugins\sbot_stringreplace\data\settings.json` avec rotation des 10 dernières sauvegardes.
- **🔄 Mise à jour GitHub double canal (Broadcaster uniquement) :** `!strReplaceUpdate [stable|dev]` & `!strReplaceGetUpdate [force] [full] [stable|dev]` avec vérification `SHA256SUMS` et rollback.

---

## 🚀 Démarrage rapide & installation (1 clic)

1. Copiez la chaîne complète depuis [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Ouvrez **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → onglet **References** → **Find Refs** → **Save and Compile**.
3. Ouvrez **`[String Replace] - Settings GUI - Open GUI`** → clic droit → **Test Trigger** → configurez vos règles → **💾 Enregistrer**.
4. Dans **Commands**, activez `!strReplaceUpdate` et `!strReplaceGetUpdate`.

*(Pour les mises à jour, privilégiez [`update.sb`](../update.sb) avec **Overwrite Existing** afin de conserver tous vos paramètres et règles.)*

---

## 🎮 Utilisation & arguments

Définissez vos arguments via **Core → Arguments → Set Argument** puis appelez **`Execute`** sur **`[String Replace] - Core - Main Engine`**. Résultat : **`%cleanedText%`**.

| Argument | Type | Description |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Texte principal (repli : `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Remplacement unique optionnel (insensible à la casse). |
| `%filterRules%` | `string` | Règles en ligne séparées par `;` ou sauts de ligne. |
| `%filePath%` | `string` | Chemin optionnel vers un fichier de règles personnalisé. |
| `%reloadCache%` | `bool` | Force le rechargement immédiat depuis le disque. |
| **`%cleanedText%`** *(Sortie)* | `string` | Texte nettoyé. |

---

## 🌍 Multilingue (8 langues + `custom`)

- **Détection automatique de l'OS :** Utilise automatiquement la langue d'affichage de Windows au premier lancement (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl` ; défaut `en`).
- **Choix enregistré :** Changer de langue dans l'onglet **2. Langue & Textes** met à jour l'interface en direct et s'enregistre au clic sur Enregistrer.
- **Mode `custom` :** L'interface reste en anglais (`en`) tandis que les messages du chat utilisent vos textes personnalisés.

---

## 📄 Licence

Sous licence **Apache-2.0** – voir [LICENSE](../LICENSE).
