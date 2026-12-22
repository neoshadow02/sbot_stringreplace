# ✂️ Streamer.bot String Replace Helper (`sbot_stringreplace`)

🌐 **Języki:** [🇩🇪 Deutsch](README.de.md) · [🇺🇸 English](README.en.md) · [🇪🇸 Español](README.es.md) · [🇫🇷 Français](README.fr.md) · [🇧🇷 Português (BR)](README.pt-br.md) · [🇹🇷 Türkçe](README.tr.md) · [🇳🇱 Nederlands](README.nl.md) · **🇵🇱 Polski**

![Streamer.bot](https://img.shields.io/badge/Streamer.bot-v1.0.7%2B-blueviolet)
![C#](https://img.shields.io/badge/C%23-7.3%20%2F%20.NET%204.8-blue)
![Języki](https://img.shields.io/badge/J%C4%99zyki-8%20%2B%20custom-brightgreen)
![Version](https://img.shields.io/badge/Version-v2.1.0-0284c7)
![License](https://img.shields.io/badge/License-Apache--2.0-lightgrey)

> 🧩 **Wskazówka:** Tę wtyczkę można także zainstalować i aktualizować jednym kliknięciem przez **[Streamer.bot Plugin Center](https://github.com/neoshadow02/sbot_plugin_center)**.

Uniwersalne narzędzie do **czyszczenia i zamiany tekstu** dla **Streamer.bot v1.0.7+** z natywnym **wielojęzycznym interfejsem WPF w trybie ciemnym**, **edytorem reguł na żywo i piaskownicą testową**, **buforowanym plikiem `replacements.txt`**, **systemem 8 języków (`+ custom`)** oraz **dwukanałowym aktualizatorem GitHub (`Stable` / `Dev` + Rollback)**.

---

## ✨ Najważniejsze funkcje

- **🖥️ Wielojęzyczne GUI WPF w trybie ciemnym (5 zakładek):** Automatycznie uruchamia się w języku systemu Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; domyślnie `en`), zapisuje wybrany język i w trybie `custom` wyświetla interfejs po angielsku, wysyłając na czat Twoje własne wiadomości.
- **⚡ 3 elastyczne tryby zamiany:** Pojedyncza zamiana (`%findText%` / `%replaceText%`), reguły inline (`%filterRules%`) oraz buforowany plik `replacements.txt` z wynikiem w `%cleanedText%`.
- **🧹 Czyszczenie nowych linii i spacji:** Zamienia dosłowne `\n` i rzeczywiste znaki nowej linii, bezpiecznie traktuje `$` i opcjonalnie redukuje wielokrotne spacje.
- **💾 Centralny zapis JSON i automatyczne kopie zapasowe:** Atomowy zapis w `plugins\sbot_stringreplace\data\settings.json` z rotacją 10 ostatnich kopii.
- **🔄 Dwukanałowy aktualizator GitHub (tylko Streamer):** `!strReplaceUpdate [stable|dev]` oraz `!strReplaceGetUpdate [force] [full] [stable|dev]` z weryfikacją `SHA256SUMS` i cofaniem wersji.

---

## 🚀 Szybki start i instalacja (1 kliknięcie)

1. Skopiuj pełny ciąg z [`import.sb`](../import.sb) → **Streamer.bot** → **Import** → **Ctrl+V** → **Import**.
2. Otwórz **`[String Replace] - Core - Main Engine`** → **Execute C# Code** → zakładka **References** → **Find Refs** → **Save and Compile**.
3. Otwórz **`[String Replace] - Settings GUI - Open GUI`** → prawy klik → **Test Trigger** → dostosuj reguły → **💾 Zapisz**.
4. W zakładce **Commands** włącz `!strReplaceUpdate` oraz `!strReplaceGetUpdate`.

*(Do aktualizacji używaj [`update.sb`](../update.sb) z opcją **Overwrite Existing**, aby zachować wszystkie ustawienia i reguły.)*

---

## 🎮 Użycie i argumenty

Ustaw argumenty przez **Core → Arguments → Set Argument** i wywołaj **`Execute`** w **`[String Replace] - Core - Main Engine`**. Wynik: **`%cleanedText%`**.

| Argument | Typ | Opis |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Główny tekst wejściowy (zapasowo: `%rawInput%` → `%message%`). |
| `%findText%` / `%replaceText%` | `string` | Opcjonalna pojedyncza zamiana (bez rozróżniania wielkości liter). |
| `%filterRules%` | `string` | Wiele reguł inline oddzielonych `;` lub nowymi liniami. |
| `%filePath%` | `string` | Opcjonalna ścieżka do własnego pliku reguł. |
| `%reloadCache%` | `bool` | Wymusza natychmiastowe przeładowanie pliku z dysku. |
| **`%cleanedText%`** *(Wyjście)* | `string` | Oczyszczony tekst wyjściowy. |

---

## 🌍 Wielojęzyczność (8 języków + `custom`)

- **Wykrywanie języka systemu:** Przy pierwszym uruchomieniu automatycznie używa języka Windows (`de`, `en`, `es`, `fr`, `pt-br`, `tr`, `nl`, `pl`; domyślnie `en`).
- **Zapisywanie wyboru:** Zmiana języka w zakładce **2. Język i Teksty** odświeża GUI na żywo i zapisuje wybór po kliknięciu Zapisz.
- **Tryb `custom`:** GUI wyświetla się po angielsku (`en`), a wiadomości czatu korzystają z Twoich własnych tekstów.

---

## 📄 Licencja

Na licencji **Apache-2.0** – szczegóły w [LICENSE](../LICENSE).
