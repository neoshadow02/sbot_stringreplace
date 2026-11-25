using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public class CPHInline
{
    // Statische Cache-Variablen
    private static readonly object _cacheLock = new object();
    private static Dictionary<string, string> _cachedReplacements = null;
    private static DateTime _lastCacheTime = DateTime.MinValue;
    private static string _cachedFilePath = string.Empty;

    public bool Execute()
    {
        // 1. Eingabetext holen (%inputText%, %rawInput% oder %message%)
        if (!CPH.TryGetArg("inputText", out string inputText) || string.IsNullOrWhiteSpace(inputText))
        {
            if (!CPH.TryGetArg("rawInput", out inputText) || string.IsNullOrWhiteSpace(inputText))
            {
                if (!CPH.TryGetArg("message", out inputText))
                {
                    inputText = string.Empty;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(inputText))
        {
            CPH.SetArgument("cleanedText", string.Empty);
            return true;
        }

        string resultText = inputText;

        // 2. Einzelner Filter über %findText% und %replaceText%
        if (CPH.TryGetArg("findText", out string findText) && !string.IsNullOrEmpty(findText))
        {
            if (!CPH.TryGetArg("replaceText", out string replaceText) || replaceText == null)
            {
                replaceText = " ";
            }
            resultText = ApplyReplacement(resultText, findText, replaceText);
        }

        // 3. Mehrere Filterregeln über %filterRules% (z.B. "\n= ; badword=***")
        if (CPH.TryGetArg("filterRules", out string filterRules) && !string.IsNullOrWhiteSpace(filterRules))
        {
            string[] rules = filterRules.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rule in rules)
            {
                string[] parts = rule.Split(new[] { '=' }, 2);
                if (parts.Length == 2)
                {
                    string target = parts[0].Trim();
                    string replacement = parts[1];
                    resultText = ApplyReplacement(resultText, target, replacement);
                }
                else if (parts.Length == 1 && !string.IsNullOrWhiteSpace(parts[0]))
                {
                    resultText = ApplyReplacement(resultText, parts[0].Trim(), " ");
                }
            }
        }

        // 4. Ersetzungen aus Textdatei laden (mit automatischer Erstellung & Caching)
        if (!CPH.TryGetArg("filePath", out string filePath) || string.IsNullOrWhiteSpace(filePath))
        {
            filePath = @"C:\StreamerBot\replacements.txt"; // Standard-Dateipfad
        }

        bool forceReload = false;
        if (CPH.TryGetArg("reloadCache", out bool reloadArg))
        {
            forceReload = reloadArg;
        }
        else if (CPH.TryGetArg("reloadCache", out string reloadStr))
        {
            bool.TryParse(reloadStr, out forceReload);
        }

        var fileReplacements = GetCachedReplacements(filePath, forceReload);
        foreach (var entry in fileReplacements)
        {
            resultText = ApplyReplacement(resultText, entry.Key, entry.Value);
        }

        // 5. Mehrfache/doppelte Leerzeichen auf ein einzelnes Leerzeichen bereinigen
        resultText = Regex.Replace(resultText, @"\s+", " ").Trim();

        // 6. Das bereinigte Ergebnis in %cleanedText% speichern
        CPH.SetArgument("cleanedText", resultText);

        return true;
    }

    private string ApplyReplacement(string input, string target, string replacement)
    {
        if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(target))
            return input;

        if (replacement == null)
            replacement = string.Empty;

        // Spezialfall: Wenn nach \n gesucht wird, sowohl den Text "\n" als auch echte Zeilenumbrüche ersetzen
        if (target == "\\n" || target == "\n")
        {
            input = input.Replace("\\n", replacement);
            input = input.Replace("\r\n", replacement).Replace("\n", replacement).Replace("\r", replacement);
            return input;
        }

        // Normale Ersetzung (Case-Insensitive; MatchEvaluator verhindert Interpretation von $-Mustern)
        return Regex.Replace(
            input,
            Regex.Escape(target),
            match => replacement,
            RegexOptions.IgnoreCase
        );
    }

    private Dictionary<string, string> GetCachedReplacements(string path, bool forceReload)
    {
        lock (_cacheLock)
        {
            // Prüfen, ob die Datei existiert. Wenn nicht -> Automatisch erstellen!
            if (!EnsureFileExists(path))
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            try
            {
                DateTime lastWriteTime = File.GetLastWriteTimeUtc(path);
                bool isSamePath = string.Equals(_cachedFilePath, path, StringComparison.OrdinalIgnoreCase);

                // Cache neu laden wenn nötig
                if (_cachedReplacements == null ||
                    !isSamePath ||
                    lastWriteTime != _lastCacheTime ||
                    forceReload)
                {
                    if (TryLoadReplacementsFromFile(path, out Dictionary<string, string> loaded))
                    {
                        _cachedReplacements = loaded;
                        _lastCacheTime = lastWriteTime;
                        _cachedFilePath = path;
                        CPH.LogInfo($"[Ersetzungsskript] Cache geladen aus: {path} ({loaded.Count} Einträge)");
                    }
                    else if (_cachedReplacements == null || !isSamePath)
                    {
                        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                CPH.LogError($"[Ersetzungsskript] Fehler beim Zugriff auf '{path}': {ex.Message}");
                bool isSamePath = string.Equals(_cachedFilePath, path, StringComparison.OrdinalIgnoreCase);
                if (_cachedReplacements == null || !isSamePath)
                {
                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }
            }

            return _cachedReplacements;
        }
    }

    private bool EnsureFileExists(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                // Ordner erstellen, falls er noch nicht existiert
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Standardinhalt mit Beispielen schreiben
                var template = new StringBuilder();
                template.AppendLine("# ========================================================");
                template.AppendLine("# Ersetzungsliste für Streamer.bot");
                template.AppendLine("# Format: Suchbegriff=Ersatztext");
                template.AppendLine("# Zeilen, die mit # beginnen, werden ignoriert.");
                template.AppendLine("# ========================================================");
                template.AppendLine();
                template.AppendLine("# Wort- und Link-Filterung");
                template.AppendLine("badword=***");
                template.AppendLine("http://=[LINK ENTFERNT]");
                template.AppendLine("https://=[LINK ENTFERNT]");
                template.AppendLine();
                template.AppendLine("# Text-Emojis");
                template.AppendLine(":smile:=🙂");
                template.AppendLine(":heart:=❤️");
                template.AppendLine();
                template.AppendLine("# Zeilenumbrüche (\\n durch ein Leerzeichen ersetzen)");
                template.AppendLine("\\n= ");
                template.AppendLine();
                template.AppendLine("# Umlaute umwandeln");
                template.AppendLine("ä=ae");
                template.AppendLine("ö=oe");
                template.AppendLine("ü=ue");
                template.AppendLine("ß=ss");

                File.WriteAllText(path, template.ToString(), Encoding.UTF8);
                CPH.LogInfo($"[Ersetzungsskript] Neue Beispieldatei wurde automatisch erstellt unter: {path}");
            }

            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"[Ersetzungsskript] Konnte Datei nicht automatisch erstellen: {ex.Message}");
            return false;
        }
    }

    private bool TryLoadReplacementsFromFile(string path, out Dictionary<string, string> replacements)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            foreach (string line in lines)
            {
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#"))
                {
                    continue;
                }

                string[] parts = line.Split(new char[] { '=' }, 2);
                if (parts.Length == 2)
                {
                    string key = parts[0].Trim();
                    string value = parts[1];

                    if (!string.IsNullOrEmpty(key))
                    {
                        if (!dict.ContainsKey(key))
                        {
                            dict.Add(key, value);
                        }
                        else
                        {
                            CPH.LogWarn($"[Ersetzungsskript] Doppelter Eintrag '{key}' in '{path}' ignoriert.");
                        }
                    }
                }
            }

            replacements = dict;
            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"[Ersetzungsskript] Fehler beim Lesen der Datei: {ex.Message}");
            replacements = dict;
            return false;
        }
    }
}
