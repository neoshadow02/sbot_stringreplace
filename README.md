# sbot_stringreplace

Ein C#-Helper-Skript für **Streamer.bot**, mit dem Texte flexibel bereinigt und ersetzt werden können – über einzelne Argumente, mehrere Inline-Regeln sowie eine automatisch erstellte, gecachte `replacements.txt`-Datei.

## Features

- **Automatischer Eingabe-Fallback:** Liest den Text nacheinander aus `%inputText%`, `%rawInput%` oder `%message%`.
- **Einzelne Ersetzung:** Direkt über `%findText%` und `%replaceText%` (case-insensitive, wörtliche Ersetzung inkl. `$`-Zeichen).
- **Mehrere Inline-Regeln:** Über `%filterRules%` (getrennt durch `;` oder Zeilenumbrüche).
- **Datei-basierte Ersetzungsliste mit Caching:** Lädt Regeln aus `C:\StreamerBot\replacements.txt` (oder benutzerdefiniertem `%filePath%`), erstellt beim ersten Start automatisch eine Beispieldatei und lädt bei Dateiänderungen oder `%reloadCache%` automatisch neu.
- **Zeilenumbruch- & Leerzeichen-Bereinigung:** Unterstützt das Ersetzen von wörtlichem `\n` sowie echten Zeilenumbrüchen (`\r\n`, `\n`, `\r`) und reduziert mehrfache Leerzeichen auf ein einzelnes Leerzeichen.
- **Ausgabe:** Speichert das bereinigte Ergebnis in `%cleanedText%`.

---

## Installation in Streamer.bot

### 1. Action-Export importieren

Kopiere den folgenden Import-String und füge ihn in Streamer.bot über **Import** ein:

```text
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
```

### 2. Referenzen suchen & Code kompilieren (wichtig!)

> [!IMPORTANT]
> Das Skript funktioniert erst, nachdem es einmalig im Streamer.bot-Editor referenziert und kompiliert wurde.

1. Öffne in Streamer.bot: **Actions → `[Helpers]` → `[String Replace]` → `[Code]`**.
2. Mache einen **Doppelklick** auf die Sub-Action **Execute C# Code**.
3. Klicke unten links zuerst auf **Find Refs** und anschließend auf **Compile**.
4. Klicke unten rechts auf **Save and Compile**, um die Änderungen zu speichern.

![Streamer.bot Execute C# Code – Find Refs, Compile und Save and Compile](docs/streamerbot-compile.png)

---

## Verwendung & Argumente

### Eingabe-Argumente

| Argument | Typ | Beschreibung |
| :--- | :--- | :--- |
| `%inputText%` | `string` | Primärer Eingabetext. Falls leer oder nicht gesetzt, wird auf `%rawInput%` und danach auf `%message%` zurückgegriffen. |
| `%rawInput%` | `string` | Fallback-Eingabetext (z. B. bei Chat-Commands). |
| `%message%` | `string` | Zweiter Fallback (z. B. bei Twitch-Chat-Nachrichten). |
| `%findText%` | `string` | Optionaler einzelner Suchbegriff (case-insensitive). |
| `%replaceText%` | `string` | Optionaler Ersatztext für `%findText%` (Standard: `" "`, leerer String `""` löscht den Treffer). |
| `%filterRules%` | `string` | Optionale Liste mehrerer Regeln, getrennt durch `;` oder Zeilenumbrüche, z. B. `\n= ; badword=***`. Regeln ohne `=` ersetzen durch `" "`. |
| `%filePath%` | `string` | Pfad zur Ersetzungsdatei (Standard: `C:\StreamerBot\replacements.txt`). |
| `%reloadCache%` | `bool` / `string` | Bei `true` wird die Ersetzungsdatei sofort neu geladen (auch ohne geänderten Zeitstempel). |

### Ausgabe-Argument

| Argument | Typ | Beschreibung |
| :--- | :--- | :--- |
| `%cleanedText%` | `string` | Der bereinigte Text für nachfolgende Sub-Actions (bei leerer Eingabe `""`). |

---

## Format der `replacements.txt`

Beim ersten Aufruf wird unter `C:\StreamerBot\replacements.txt` (bzw. dem angegebenen `%filePath%`) automatisch eine Beispieldatei angelegt:

```ini
# Format: Suchbegriff=Ersatztext
# Zeilen, die mit # beginnen, werden ignoriert.

badword=***
http://=[LINK ENTFERNT]
https://=[LINK ENTFERNT]

:smile:=🙂
:heart:=❤️

# Zeilenumbrüche (\n durch ein Leerzeichen ersetzen)
\n= 

# Umlaute umwandeln
ä=ae
ö=oe
ü=ue
ß=ss
```

Änderungen an der Datei werden automatisch anhand des Zeitstempels erkannt und neu in den Cache geladen.

---

## Lokale Tests & CI

Das Repository enthält eine automatisierte Test-Suite (`tests/StringReplace.Tests`), die `main.cs` mit C# 7.3 gegen einen `CPH`-Mock kompiliert und prüft. Die Tests laufen automatisch über GitHub Actions (`.github/workflows/test.yml`) unter Linux und Windows.

Lokal ausführen (erfordert .NET 8 SDK):

```bash
dotnet run --project tests/StringReplace.Tests/StringReplace.Tests.csproj --configuration Release
```
