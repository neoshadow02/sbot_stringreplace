---
name: streamerbot-csharp
description: Entwickelt, refactored und debuggt C#-Inline-Code für Streamer.bot (CPHInline). Immer verwenden, wenn Streamer.bot-Actions, CPH-API-Aufrufe, persistente User-/Global-Variablen oder WebSocket-Events für Overlays erstellt werden.
---

# Streamer.bot C# Development Skill

## 1. Grundstruktur (`CPHInline`)
Jedes Streamer.bot-C#-Skript muss zwingend eine `CPHInline`-Klasse mit einer `Execute()`-Methode enthalten.

```csharp
using System;
using System.Collections.Generic;

public class CPHInline
{
    public bool Execute()
    {
        // Einstiegspunkt der Action
        return true;
    }
}
```

### Verbindliche Regeln
- **Rückgabewert:** `Execute()` gibt `bool` zurück (`true` = Action läuft weiter, `false` = nachfolgende Sub-Actions werden abgebrochen).
- **Keine Top-Level-Statements:** Immer vollständige Klassenstruktur (`public class CPHInline`).
- **Keine UI-Blockierung:** Statt `System.Threading.Thread.Sleep()` bevorzugt `CPH.Wait(ms)` nutzen.
- **Null-Safety:** `args` und Variablen-Lookups immer defensiv prüfen, da Trigger-Typen (Chat, Redeem, Timer, WebSocket) unterschiedliche Argumente liefern.

---

## 2. Argumente & Variablen

### Action-Argumente (`args`)
Argumente sicher über `CPH.TryGetArg` auslesen, niemals blind über `args["key"]` casten:

```csharp
if (!CPH.TryGetArg("user", out string user))
{
    CPH.LogWarn("Argument 'user' fehlt.");
    return false;
}

CPH.TryGetArg("rawInput", out string rawInput);
CPH.SetArgument("customResult", "wert"); // Für nachfolgende Sub-Actions
```

### Persistente Variablen (Global & User)
Für Punktesysteme, Cooldowns oder State-Management:

```csharp
// Global Variable lesen & schreiben (persisted: true überlebt Neustarts)
int counter = CPH.GetGlobalVar<int>("stream_counter", true);
CPH.SetGlobalVar("stream_counter", counter + 1, true);

// User-spezifische Variable (z. B. über userId oder user)
int points = CPH.GetUserVar<int>(user, "rupees", true);
CPH.SetUserVar(user, "rupees", points + 10, true);
```
*Hinweis:* Bei komplexen Objekten (Listen, Dictionaries) bevorzugt `Newtonsoft.Json` (`JsonConvert.SerializeObject` / `DeserializeObject`) verwenden und als `string` speichern.

---

## 3. Häufige `CPH`-Methoden

| Bereich | Methode | Zweck |
| :--- | :--- | :--- |
| **Chat** | `CPH.SendMessage(string msg, bool bot = true)` | Sendet Nachricht in den Twitch-Chat |
| **Logging** | `CPH.LogInfo(string msg)` / `LogWarn` / `LogError` | Schreibt ins Streamer.bot-Log |
| **WebSocket** | `CPH.WebsocketBroadcastJson(string json)` | Sendet JSON an verbundene Browser-Overlays |
| **Actions** | `CPH.RunAction(string actionName, bool runImmediately = true)` | Startet eine andere Action |
| **Timer/Delay** | `CPH.Wait(int milliseconds)` | Pausiert die aktuelle Action |

---

## 4. WebSocket-Integration (Overlays)
Wenn Daten an HTML/JS-Overlays gesendet werden, immer ein klares Event-Schema verwenden:

```csharp
var payload = new
{
    @event = "overlay_update",
    user = user,
    value = points
};

string json = Newtonsoft.Json.JsonConvert.SerializeObject(payload);
CPH.WebsocketBroadcastJson(json);
```

---

## 5. Fehlerbehandlung & Code-Qualität
- **Try-Catch:** Externe Aufrufe (HTTP, JSON-Parsing, File-I/O) immer in `try { ... } catch (Exception ex)` kapseln und mit `CPH.LogError($"Fehler in [ActionName]: {ex.Message}");` loggen.
- **Clean Code:** Hilfsmethoden als `private` innerhalb von `CPHInline` auslagern, um `Execute()` lesbar zu halten.
- **Assemblies:** Nur Standard-.NET-Namespaces oder in Streamer.bot standardmäßig geladene Referenzen (z. B. `Newtonsoft.Json`, `System.Net.Http`) verwenden, sofern keine externen DLLs explizit konfiguriert sind.

---

## 6. Umgang mit `docs.streamer.bot` & Referenzen
- **Keine Methodennamen raten:** Erfinde niemals `CPH.*`-Methoden oder Überladungen. Wenn eine Signatur (z. B. für OBS, Discord, VoiceMod oder Speaker.bot) nicht in `SKILL.md` steht, prüfe zuerst die Dateien im Ordner `references/`.
- **Doku-Abgleich:** Ist die Methode dort nicht dokumentiert, weise den User darauf hin und verweise auf `https://docs.streamer.bot/api/csharp`, statt eine ungetestete Signatur zu generieren.
