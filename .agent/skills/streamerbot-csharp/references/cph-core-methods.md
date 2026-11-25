# Streamer.bot C# Core-Methoden (Referenz)

Quelle: `https://docs.streamer.bot/api/csharp`

## Actions & Timing
- `CPH.RunAction(string actionName, bool runImmediately = true)` – Startet eine Action per Name.
- `CPH.RunActionById(string actionId, bool runImmediately = true)` – Startet eine Action per GUID (sicherer bei Umbenennungen).
- `CPH.Wait(int milliseconds)` – Pausiert die Ausführung ohne den Haupt-Thread zu blockieren.
- `CPH.DisableAction(string actionName)` / `CPH.EnableAction(string actionName)` – Schaltet Actions dynamisch ein/aus.

## Argumente & Variablen
- `CPH.TryGetArg<T>(string argName, out T value)` – Typsicheres Auslesen von `args`.
- `CPH.SetArgument(string name, object value)` – Setzt ein Argument für nachfolgende Sub-Actions.
- `CPH.GetGlobalVar<T>(string varName, bool persisted = true)` – Liest globale Variable.
- `CPH.SetGlobalVar(string varName, object value, bool persisted = true)` – Schreibt globale Variable.
- `CPH.UnsetGlobalVar(string varName, bool persisted = true)` – Löscht globale Variable.
- `CPH.GetUserVar<T>(string userName, string varName, bool persisted = true)` – Liest User-Variable.
- `CPH.SetUserVar(string userName, string varName, object value, bool persisted = true)` – Schreibt User-Variable.

## WebSocket & Overlays
- `CPH.WebsocketBroadcastJson(string json)` – Sendet JSON an alle verbundenen Custom-WebSocket-Clients.
- `CPH.WebsocketSend(string data, int connection = 0)` – Sendet Text an eine spezifische Client-Verbindung.

## Sound & TTS
- `CPH.PlaySound(string fileName, float volume = 1.0f, bool finishBeforeContinuing = false)` – Spielt lokale Audiodatei ab.
- `CPH.TtsSpeak(string voiceAlias, string message, bool badWordFilter = false)` – Löst TTS über konfiguriertes Alias aus.
