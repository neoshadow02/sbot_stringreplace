using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    // =========================================================================
    // VERSION & GITHUB UPDATE KONSTANTEN
    // =========================================================================
    private const string ScriptVersion = "1.0.0";
    private const string GitHubRepoOwner = "neoshadow02";
    private const string GitHubRepoName = "sbot_stringreplace";
    private const string GitHubRepoUrl = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName;
    private const string GitHubLatestReleaseUrl = "https://api.github.com/repos/" + GitHubRepoOwner + "/" + GitHubRepoName + "/releases/latest";
    private const string GitHubReleasesFallbackUrl = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/releases/latest";
    private const string GitHubReleaseUrlPrefix = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/";
    private const string GitHubRawFileUrlTemplate = "https://raw.githubusercontent.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/{0}/{1}";
    private const string PluginsRootFolderName = "plugins";
    private const string PluginUpdatesFolderName = "updates";
    private const string PluginUpdatesVersionFolderName = "version";
    private const string PluginDataFolderName = "data";
    private const string PluginReadmeLinkFileName = "readme.lnk";
    private const string PluginReadmeUrlFallbackFileName = "readme.url";
    private const string DefaultReplacementsFileName = "replacements.txt";
    private const string GitHubTokenFileName = "github_token.txt";
    private const string GitHubTokenEnvVar = "SBOT_STRINGREPLACE_GITHUB_TOKEN";
    private const string LogTag = "[StringReplace]";

    private const int UpdateCheckIntervalHours = 24;
    private const int ManualUpdateCooldownSeconds = 15;
    private const int UpdateCheckTimeoutMs = 3000;
    private const int UpdateDownloadTimeoutMs = 10000;
    private const int MaxChatMessageLength = 490;
    private const int MaxInputTextLength = 10000;
    private const int MaxReleaseJsonBytes = 512 * 1024;             // 512 KB
    private const int MaxImportDownloadBytes = 2 * 1024 * 1024;     // 2 MB
    private const int MaxImportDecompressedBytes = 4 * 1024 * 1024; // 4 MB (Zip-Bomb-Schutz)

    // Persistente Global-Variable-Keys (Prefix: STRREPLACE_)
    private const string GlobalPrefix = "STRREPLACE_";
    private const string VarLanguage = GlobalPrefix + "strReplaceLanguage";
    private const string VarDefaultFilePath = GlobalPrefix + "strReplaceDefaultFilePath";
    private const string VarCheckForUpdates = GlobalPrefix + "strReplaceCheckForUpdates";
    private const string VarUpdateNotifyChat = GlobalPrefix + "strReplaceUpdateNotifyChat";
    private const string VarScriptVersion = GlobalPrefix + "script_version";
    private const string VarLatestVersion = GlobalPrefix + "latest_version";
    private const string VarUpdateAvailable = GlobalPrefix + "update_available";
    private const string VarLastUpdateCheckIso = GlobalPrefix + "last_update_check_iso";
    private const string VarLastManualUpdateIso = GlobalPrefix + "last_manual_update_iso";

    private static readonly string[] CustomMessageKeys = new string[]
    {
        "strReplaceMsgUpdateAvailable",
        "strReplaceMsgUpdateUpToDate",
        "strReplaceMsgUpdateCheckFailed",
        "strReplaceMsgUpdateDenied",
        "strReplaceMsgUpdateDownloadSuccess",
        "strReplaceMsgUpdateDownloadFileOnly",
        "strReplaceMsgUpdateDownloadFailed",
        "strReplaceMsgUpdateDownloadDenied"
    };

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    private static readonly Regex StrictTagNameRegex = new Regex(
        @"^[vV]?\d+\.\d+(?:\.\d+){0,2}(?:-[0-9A-Za-z.-]+)?$",
        RegexOptions.Compiled,
        RegexTimeout);

    private static readonly Regex StrictCleanVersionRegex = new Regex(
        @"^\d+\.\d+(?:\.\d+){0,2}$",
        RegexOptions.Compiled,
        RegexTimeout);

    private static readonly Regex WhitespaceCollapseRegex = new Regex(
        @"\s+",
        RegexOptions.Compiled,
        RegexTimeout);

    // Statische Cache-Variablen (Thread-Safety über StateLock)
    private static readonly object StateLock = new object();
    private static Dictionary<string, string> _cachedReplacements = null;
    private static DateTime _lastCacheTime = DateTime.MinValue;
    private static string _cachedFilePath = string.Empty;

    // =========================================================================
    // ENTRY POINT 1: Haupt-Helper (String Replace)
    // =========================================================================
    public bool Execute()
    {
        try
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

            string resultText = inputText.Length > MaxInputTextLength
                ? inputText.Substring(0, MaxInputTextLength)
                : inputText;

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
            string filePath = ResolveFilePath();

            bool forceReload = false;
            if (TryGetArgBool("reloadCache", out bool reloadArg))
            {
                forceReload = reloadArg;
            }

            var fileReplacements = GetCachedReplacements(filePath, forceReload);
            foreach (var entry in fileReplacements)
            {
                resultText = ApplyReplacement(resultText, entry.Key, entry.Value);
            }

            // 5. Mehrfache/doppelte Leerzeichen auf ein einzelnes Leerzeichen bereinigen
            resultText = WhitespaceCollapseRegex.Replace(resultText, " ").Trim();

            // 6. Das bereinigte Ergebnis in %cleanedText% speichern
            CPH.SetArgument("cleanedText", resultText);

            // 7. Automatischer 24h-Update-Check (gecached, niemals blockierend für den Cache-Lock)
            TryRunScheduledUpdateCheck(GetStoredLanguageFast());

            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Fehler in Execute: {SanitizeLogText(ex.Message)}");
            return false;
        }
    }

    // =========================================================================
    // ENTRY POINT 2: Optionaler Startup-Check (Core -> System -> Streamer.bot Started)
    // =========================================================================
    public bool CheckForUpdate()
    {
        try
        {
            EnsurePluginDirectoryAndReadmeLink();
            string lang = GetLanguage();
            SyncSettingsFromArgs(lang);
            if (!IsConfigBoolTrue("strReplaceCheckForUpdates", VarCheckForUpdates, true))
                return true;

            RunUpdateCheck(lang, isManualCommand: false);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Error in CheckForUpdate: {SanitizeLogText(ex.Message)}");
        }
        return true;
    }

    // =========================================================================
    // ENTRY POINT 3: Manueller Update-Check (!strReplaceUpdate - NUR Broadcaster)
    // =========================================================================
    public bool CheckUpdateManual()
    {
        try
        {
            string lang = GetLanguage();
            SyncSettingsFromArgs(lang);

            string rawInput = GetArgString("rawInput").ToLowerInvariant();
            string[] tokens = rawInput.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > 0 && (tokens[0] == "get" || tokens[0] == "getupdate" || tokens[0] == "download"))
            {
                ParseUpdateDownloadFlags(rawInput, out bool forceDownload, out bool fullImport);
                HandleGetUpdateCommand(lang, forceDownload, fullImport);
                return true;
            }

            if (!HasBroadcasterPermission(out string userName))
            {
                SafeSendMessage(Msg("strReplaceMsgUpdateDenied", lang).Replace("%user%", SanitizeUserName(userName)));
                return true;
            }

            if (IsManualUpdateRateLimited())
            {
                CPH.LogInfo($"{LogTag} Manual update check throttled (cooldown active).");
                return true;
            }

            SetVar(VarLastManualUpdateIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));
            RunUpdateCheck(lang, isManualCommand: true);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Error in CheckUpdateManual: {SanitizeLogText(ex.Message)}");
        }
        return true;
    }

    // =========================================================================
    // ENTRY POINT 4: 1-Klick-Download (!strReplaceGetUpdate [force] [full] - NUR Broadcaster)
    //   Standard: lädt Safe Core-Update (update.sb) mit Fallback auf import.sb
    //   'full':   lädt vollständiges Erst-Setup (import.sb)
    // =========================================================================
    public bool DownloadUpdate()
    {
        try
        {
            string lang = GetLanguage();
            SyncSettingsFromArgs(lang);
            ParseUpdateDownloadFlags(GetArgString("rawInput"), out bool forceDownload, out bool fullImport);
            HandleGetUpdateCommand(lang, forceDownload, fullImport);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Error in DownloadUpdate: {SanitizeLogText(ex.Message)}");
        }
        return true;
    }

    // =========================================================================
    // STRING-REPLACEMENT-LOGIK & DATEI-CACHE
    // =========================================================================
    private string ResolveFilePath()
    {
        EnsurePluginDirectoryAndReadmeLink();

        if (CPH.TryGetArg("filePath", out string filePath) && !string.IsNullOrWhiteSpace(filePath))
        {
            return ResolveConfiguredPath(filePath);
        }

        string argDefault = GetArgString("strReplaceDefaultFilePath");
        if (!string.IsNullOrWhiteSpace(argDefault))
        {
            SetVar(VarDefaultFilePath, argDefault);
            return ResolveConfiguredPath(argDefault);
        }

        string savedDefault = GetGlobalStringRaw(VarDefaultFilePath);
        if (!string.IsNullOrWhiteSpace(savedDefault))
        {
            return ResolveConfiguredPath(savedDefault);
        }

        return Path.Combine(GetDataDirectory(), DefaultReplacementsFileName);
    }

    private string ResolveConfiguredPath(string rawPath)
    {
        string trimmed = rawPath.Trim();
        if (Path.IsPathRooted(trimmed))
            return trimmed;

        string normalized = trimmed.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(GetBaseDirectory(), normalized));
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
        try
        {
            return Regex.Replace(
                input,
                Regex.Escape(target),
                match => replacement,
                RegexOptions.IgnoreCase,
                RegexTimeout
            );
        }
        catch (RegexMatchTimeoutException)
        {
            CPH.LogWarn($"{LogTag} Regex-Timeout beim Ersetzen von '{SanitizeLogText(target)}'.");
            return input;
        }
    }

    private Dictionary<string, string> GetCachedReplacements(string path, bool forceReload)
    {
        lock (StateLock)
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
                        CPH.LogInfo($"{LogTag} Cache geladen aus: {SanitizeLogText(path)} ({loaded.Count} Einträge)");
                    }
                    else if (_cachedReplacements == null || !isSamePath)
                    {
                        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                CPH.LogError($"{LogTag} Fehler beim Zugriff auf '{SanitizeLogText(path)}': {SanitizeLogText(ex.Message)}");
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
                CPH.LogInfo($"{LogTag} Neue Beispieldatei wurde automatisch erstellt unter: {SanitizeLogText(path)}");
            }

            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Konnte Datei nicht automatisch erstellen: {SanitizeLogText(ex.Message)}");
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
                            CPH.LogWarn($"{LogTag} Doppelter Eintrag '{SanitizeLogText(key)}' in '{SanitizeLogText(path)}' ignoriert.");
                        }
                    }
                }
            }

            replacements = dict;
            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Fehler beim Lesen der Datei: {SanitizeLogText(ex.Message)}");
            replacements = dict;
            return false;
        }
    }

    // =========================================================================
    // GITHUB UPDATE-CHECKER & 1-KLICK-DOWNLOAD
    // =========================================================================
    private void ParseUpdateDownloadFlags(string rawInput, out bool forceDownload, out bool fullImport)
    {
        forceDownload = false;
        fullImport = false;
        if (string.IsNullOrWhiteSpace(rawInput)) return;

        string[] parts = rawInput.ToLowerInvariant().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            if (p == "force") forceDownload = true;
            else if (p == "full" || p == "all" || p == "init" || p == "initial") fullImport = true;
        }
    }

    private void HandleGetUpdateCommand(string lang, bool forceDownload, bool fullImport = false)
    {
        if (!HasBroadcasterPermission(out string userName))
        {
            SafeSendMessage(Msg("strReplaceMsgUpdateDownloadDenied", lang).Replace("%user%", SanitizeUserName(userName)));
            return;
        }

        string cleanLatest = ScriptVersion;
        try
        {
            string json = FetchLatestReleaseJson(GitHubLatestReleaseUrl, UpdateCheckTimeoutMs);
            if (string.IsNullOrEmpty(json))
            {
                CPH.LogWarn($"{LogTag} Update download aborted: could not query GitHub latest release.");
                SafeSendMessage(Msg("strReplaceMsgUpdateCheckFailed", lang).Replace("%currentVersion%", ScriptVersion));
                return;
            }

            JObject obj = JObject.Parse(json);
            string tagName = obj["tag_name"] != null ? obj["tag_name"].ToString().Trim() : "";
            string releaseUrl = ValidateReleaseUrl(obj["html_url"] != null ? obj["html_url"].ToString().Trim() : "");

            cleanLatest = NormalizeVersionString(tagName);
            if (!IsSafeTagName(tagName) || !IsSafeCleanVersion(cleanLatest))
            {
                CPH.LogWarn($"{LogTag} Update download aborted: invalid tag_name '{SanitizeLogText(tagName)}'.");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", ScriptVersion)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            bool updateAvailable = IsNewerVersion(ScriptVersion, cleanLatest);
            SetVar(VarScriptVersion, ScriptVersion);
            SetVar(VarLatestVersion, cleanLatest);
            SetVar(VarUpdateAvailable, updateAvailable ? "true" : "false");
            SetVar(VarLastUpdateCheckIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));

            if (!updateAvailable && !forceDownload)
            {
                SafeSendMessage(Msg("strReplaceMsgUpdateUpToDate", lang)
                    .Replace("%currentVersion%", ScriptVersion)
                    .Replace("%latestVersion%", cleanLatest)
                    .Replace("%url%", releaseUrl));
                return;
            }

            // Standard: Safe Core-Update (update.sb) lädt nur die Core-Action & erhält alle User-Settings.
            // Automatischer Fallback auf import.sb falls Release keine update.sb hat, oder bei Flag 'full'.
            string targetFileKind = fullImport ? "import" : "update";
            string rawUrl = string.Format(CultureInfo.InvariantCulture, GitHubRawFileUrlTemplate, Uri.EscapeDataString(tagName), targetFileKind + ".sb");
            string importContent = DownloadImportString(rawUrl, UpdateDownloadTimeoutMs);

            if (string.IsNullOrEmpty(importContent) && !fullImport)
            {
                CPH.LogInfo($"{LogTag} No update.sb found for {SanitizeLogText(tagName)}, falling back to full import.sb.");
                targetFileKind = "import";
                rawUrl = string.Format(CultureInfo.InvariantCulture, GitHubRawFileUrlTemplate, Uri.EscapeDataString(tagName), "import.sb");
                importContent = DownloadImportString(rawUrl, UpdateDownloadTimeoutMs);
            }

            if (string.IsNullOrEmpty(importContent))
            {
                CPH.LogError($"{LogTag} Failed to download {targetFileKind}.sb from {SanitizeLogText(rawUrl)}");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", cleanLatest)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            importContent = importContent.Trim();
            if (!ValidateStreamerBotImportPayload(importContent, out string validationError))
            {
                CPH.LogError($"{LogTag} Downloaded {targetFileKind}.sb failed integrity check: {SanitizeLogText(validationError)}");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", cleanLatest)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            EnsurePluginDirectoryAndReadmeLink();

            string updatesBaseDir = Path.GetFullPath(GetUpdateOutputDirectory());
            string versionDir = Path.GetFullPath(GetUpdateVersionDirectory(cleanLatest));
            string updatesBasePrefix = updatesBaseDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? updatesBaseDir
                : updatesBaseDir + Path.DirectorySeparatorChar;
            if (!versionDir.StartsWith(updatesBasePrefix, StringComparison.OrdinalIgnoreCase))
            {
                CPH.LogError($"{LogTag} Update download aborted: resolved version directory escaped updates directory.");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", cleanLatest)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            Directory.CreateDirectory(versionDir);
            string fileName = targetFileKind == "update" ? "update.sb" : "import.sb";
            string filePath = Path.GetFullPath(Path.Combine(versionDir, fileName));

            string expectedPrefix = versionDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? versionDir
                : versionDir + Path.DirectorySeparatorChar;
            if (!filePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                CPH.LogError($"{LogTag} Update download aborted: resolved path escaped version directory.");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", cleanLatest)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            File.WriteAllText(filePath, importContent, Encoding.ASCII);

            bool copiedToClipboard = TryCopyToClipboard(importContent);
            CPH.LogInfo($"{LogTag} Downloaded v{cleanLatest} {targetFileKind}.sb to '{SanitizeLogText(filePath)}' (clipboard: {copiedToClipboard}).");

            string templateKey = copiedToClipboard ? "strReplaceMsgUpdateDownloadSuccess" : "strReplaceMsgUpdateDownloadFileOnly";
            string safePath = FormatChatSafePath(filePath, false);
            string downloadMsg = Msg(templateKey, lang)
                .Replace("%latestVersion%", cleanLatest)
                .Replace("%currentVersion%", ScriptVersion)
                .Replace("%url%", releaseUrl);
            downloadMsg = FormatTemplateWithFallback(downloadMsg, "%filePath%", safePath, " (" + safePath + ")");
            SafeSendMessage(downloadMsg);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Update download error: {SanitizeLogText(ex.Message)}");
            SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                .Replace("%latestVersion%", cleanLatest)
                .Replace("%currentVersion%", ScriptVersion));
        }
    }

    private void TryRunScheduledUpdateCheck(string lang)
    {
        try
        {
            if (!IsConfigBoolTrue("strReplaceCheckForUpdates", VarCheckForUpdates, true))
                return;

            string rawLastCheck = GetGlobalStringRaw(VarLastUpdateCheckIso);
            if (TryParseIsoUtc(rawLastCheck, out DateTime lastCheckUtc))
            {
                if ((GetUtcNow() - lastCheckUtc).TotalHours < UpdateCheckIntervalHours)
                    return;
            }

            RunUpdateCheck(lang, isManualCommand: false);
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Scheduled update check skipped: {SanitizeLogText(ex.Message)}");
        }
    }

    private void RunUpdateCheck(string lang, bool isManualCommand)
    {
        SetVar(VarScriptVersion, ScriptVersion);
        SetVar(VarLastUpdateCheckIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));

        try
        {
            string json = FetchLatestReleaseJson(GitHubLatestReleaseUrl, UpdateCheckTimeoutMs);
            if (string.IsNullOrEmpty(json))
            {
                CPH.LogWarn($"{LogTag} Update check failed (no response). Current: v{ScriptVersion}");
                if (isManualCommand)
                    SafeSendMessage(Msg("strReplaceMsgUpdateCheckFailed", lang).Replace("%currentVersion%", ScriptVersion));
                return;
            }

            JObject obj = JObject.Parse(json);
            string tagName = obj["tag_name"] != null ? obj["tag_name"].ToString().Trim() : "";
            string releaseUrl = ValidateReleaseUrl(obj["html_url"] != null ? obj["html_url"].ToString().Trim() : "");
            string cleanLatest = NormalizeVersionString(tagName);

            if (!IsSafeCleanVersion(cleanLatest))
            {
                CPH.LogWarn($"{LogTag} Invalid tag_name '{SanitizeLogText(tagName)}'.");
                if (isManualCommand)
                    SafeSendMessage(Msg("strReplaceMsgUpdateCheckFailed", lang).Replace("%currentVersion%", ScriptVersion));
                return;
            }

            bool updateAvailable = IsNewerVersion(ScriptVersion, cleanLatest);
            SetVar(VarLatestVersion, cleanLatest);
            SetVar(VarUpdateAvailable, updateAvailable ? "true" : "false");

            if (updateAvailable)
            {
                CPH.LogWarn($"{LogTag} Update available! Current: v{ScriptVersion} -> Latest: v{cleanLatest} | {releaseUrl}");
                if (isManualCommand || IsConfigBoolTrue("strReplaceUpdateNotifyChat", VarUpdateNotifyChat, true))
                {
                    string updateMsg = Msg("strReplaceMsgUpdateAvailable", lang)
                        .Replace("%currentVersion%", ScriptVersion)
                        .Replace("%latestVersion%", cleanLatest);
                    updateMsg = FormatTemplateWithFallback(updateMsg, "%url%", releaseUrl, " | " + releaseUrl);
                    SafeSendMessage(updateMsg);
                }
            }
            else
            {
                CPH.LogInfo($"{LogTag} Up to date (v{ScriptVersion}, latest: v{cleanLatest}).");
                if (isManualCommand)
                {
                    SafeSendMessage(Msg("strReplaceMsgUpdateUpToDate", lang)
                        .Replace("%currentVersion%", ScriptVersion)
                        .Replace("%latestVersion%", cleanLatest)
                        .Replace("%url%", releaseUrl));
                }
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Update check failed: {SanitizeLogText(ex.Message)}");
            if (isManualCommand)
                SafeSendMessage(Msg("strReplaceMsgUpdateCheckFailed", lang).Replace("%currentVersion%", ScriptVersion));
        }
    }

    // =========================================================================
    // PROTECTED VIRTUAL HOOKS (für deterministische C#-Unit-Tests)
    // =========================================================================
    protected virtual DateTime GetUtcNow() { return DateTime.UtcNow; }

    protected virtual string FetchLatestReleaseJson(string apiUrl, int timeoutMs)
    {
        return HttpGetBounded(apiUrl, "api.github.com", "application/vnd.github+json", timeoutMs, MaxReleaseJsonBytes);
    }

    protected virtual string DownloadImportString(string rawUrl, int timeoutMs)
    {
        return HttpGetBounded(rawUrl, "raw.githubusercontent.com", "text/plain", timeoutMs, MaxImportDownloadBytes);
    }

    protected virtual string GetBaseDirectory()
    {
        return AppDomain.CurrentDomain.BaseDirectory;
    }

    protected virtual string GetPluginRootDirectory()
    {
        return Path.Combine(Path.Combine(GetBaseDirectory(), PluginsRootFolderName), GitHubRepoName);
    }

    protected virtual string GetUpdateOutputDirectory()
    {
        return Path.Combine(GetPluginRootDirectory(), PluginUpdatesFolderName);
    }

    protected virtual string GetUpdateVersionDirectory(string cleanVersion)
    {
        return Path.Combine(Path.Combine(GetUpdateOutputDirectory(), PluginUpdatesVersionFolderName), cleanVersion);
    }

    protected virtual string GetDataDirectory()
    {
        return Path.Combine(GetPluginRootDirectory(), PluginDataFolderName);
    }

    private void EnsurePluginDirectoryAndReadmeLink()
    {
        try
        {
            string pluginRoot = Path.GetFullPath(GetPluginRootDirectory());
            Directory.CreateDirectory(pluginRoot);

            string lnkPath = Path.Combine(pluginRoot, PluginReadmeLinkFileName);
            if (File.Exists(lnkPath))
                return;

            if (TryCreatePluginReadmeShortcut(pluginRoot, GitHubRepoUrl))
                return;

            string urlFallbackPath = Path.Combine(pluginRoot, PluginReadmeUrlFallbackFileName);
            if (!File.Exists(urlFallbackPath))
            {
                string content = "[InternetShortcut]\r\nURL=" + GitHubRepoUrl + "\r\n";
                File.WriteAllText(urlFallbackPath, content, new UTF8Encoding(false));
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Could not create plugin readme link: {SanitizeLogText(ex.Message)}");
        }
    }

    protected virtual bool TryCreatePluginReadmeShortcut(string pluginRoot, string repoUrl)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(pluginRoot) || string.IsNullOrWhiteSpace(repoUrl))
                return false;
            if (!repoUrl.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                return false;

            string lnkPath = Path.Combine(pluginRoot, PluginReadmeLinkFileName);
            string systemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (string.IsNullOrEmpty(systemDir))
                return false;

            string psPath = Path.Combine(Path.Combine(Path.Combine(systemDir, "WindowsPowerShell"), "v1.0"), "powershell.exe");
            if (!File.Exists(psPath))
                return false;

            var startInfo = new ProcessStartInfo
            {
                FileName = psPath,
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"$w = New-Object -ComObject WScript.Shell; $s = $w.CreateShortcut($env:SBOT_LNK_PATH); $s.TargetPath = Join-Path $env:SystemRoot 'explorer.exe'; $s.Arguments = $env:SBOT_LNK_URL; $s.Description = $env:SBOT_LNK_URL; $s.Save()\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.EnvironmentVariables["SBOT_LNK_PATH"] = lnkPath;
            startInfo.EnvironmentVariables["SBOT_LNK_URL"] = repoUrl;

            using (var process = Process.Start(startInfo))
            {
                if (process == null)
                    return false;
                if (!process.WaitForExit(3000))
                {
                    try { process.Kill(); } catch { }
                    return false;
                }
                return process.ExitCode == 0 && File.Exists(lnkPath);
            }
        }
        catch
        {
            return false;
        }
    }

    protected virtual string GetOptionalGitHubToken()
    {
        try
        {
            string dataDir = GetDataDirectory();
            if (!string.IsNullOrEmpty(dataDir))
            {
                string tokenPath = Path.Combine(dataDir, GitHubTokenFileName);
                if (File.Exists(tokenPath))
                {
                    string cleaned = StripControlChars(File.ReadAllText(tokenPath, Encoding.UTF8)).Trim();
                    if (!string.IsNullOrEmpty(cleaned)) return cleaned;
                }
            }
        }
        catch { }

        try
        {
            string envToken = Environment.GetEnvironmentVariable(GitHubTokenEnvVar);
            string cleaned = StripControlChars(envToken).Trim();
            if (!string.IsNullOrEmpty(cleaned)) return cleaned;
        }
        catch { }

        return "";
    }

    protected virtual bool TryCopyToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            string systemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string clipPath = !string.IsNullOrEmpty(systemDir) ? Path.Combine(systemDir, "clip.exe") : "clip.exe";
            if (!File.Exists(clipPath)) return false;

            var startInfo = new ProcessStartInfo
            {
                FileName = clipPath,
                UseShellExecute = false,
                RedirectStandardInput = true,
                CreateNoWindow = true
            };
            using (var process = Process.Start(startInfo))
            {
                if (process == null) return false;
                using (StreamWriter writer = process.StandardInput) { writer.Write(text); }
                if (!process.WaitForExit(3000))
                {
                    try { process.Kill(); } catch { }
                    return false;
                }
                return process.ExitCode == 0;
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Clipboard copy failed: {SanitizeLogText(ex.Message)}");
            return false;
        }
    }

    // =========================================================================
    // SECURITY-, HTTP- & VALIDIERUNGS-HELPER
    // =========================================================================
    private string HttpGetBounded(string url, string expectedHost, string acceptHeader, int timeoutMs, int maxBytes)
    {
        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri parsedUri) ||
                !string.Equals(parsedUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(parsedUri.Host, expectedHost, StringComparison.OrdinalIgnoreCase))
            {
                CPH.LogError($"{LogTag} Blocked unexpected URL/host: '{SanitizeLogText(url)}'");
                return null;
            }

            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }

            var request = (HttpWebRequest)WebRequest.Create(parsedUri);
            request.Method = "GET";
            if (!string.IsNullOrEmpty(acceptHeader)) request.Accept = acceptHeader;
            request.UserAgent = "Streamer.bot-" + GitHubRepoName + "/" + ScriptVersion;
            request.Timeout = timeoutMs;
            request.ReadWriteTimeout = timeoutMs;

            // Optionales Token für private GitHub-Repos (ausschließlich an erlaubte GitHub-Hosts, niemals geloggt)
            if (string.Equals(parsedUri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(parsedUri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
            {
                string token = GetOptionalGitHubToken();
                if (!string.IsNullOrEmpty(token))
                {
                    request.Headers["Authorization"] = "Bearer " + token;
                }
            }

            using (var response = (HttpWebResponse)request.GetResponse())
            {
                Uri finalUri = response.ResponseUri;
                if (finalUri == null ||
                    !string.Equals(finalUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                    (!string.Equals(finalUri.Host, expectedHost, StringComparison.OrdinalIgnoreCase) &&
                     !finalUri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                {
                    CPH.LogError($"{LogTag} Blocked unexpected HTTP redirect target.");
                    return null;
                }

                using (var responseStream = response.GetResponseStream())
                {
                    return responseStream == null ? "" : ReadStreamBoundedUtf8(responseStream, maxBytes);
                }
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} HTTP GET failed for '{expectedHost}': {SanitizeLogText(ex.Message)}");
            LogGitHubTokenHint(ex);
            return null;
        }
    }

    private void LogGitHubTokenHint(Exception ex)
    {
        try
        {
            var webEx = ex as WebException;
            var httpResp = webEx != null ? webEx.Response as HttpWebResponse : null;
            if (httpResp == null) return;

            int code = (int)httpResp.StatusCode;
            if (code != 404 && code != 401 && code != 403) return;

            string tokenPath = Path.Combine(GetDataDirectory(), GitHubTokenFileName);
            if (string.IsNullOrEmpty(GetOptionalGitHubToken()))
            {
                CPH.LogWarn($"{LogTag} HINT: HTTP {code} from GitHub. If the repository '{GitHubRepoOwner}/{GitHubRepoName}' is PRIVATE, a GitHub token is required. " +
                    $"Create the file '{SanitizeLogText(tokenPath)}' (1 line: Fine-Grained PAT with 'Contents: Read-only' for this repo) " +
                    $"or set the environment variable '{GitHubTokenEnvVar}' and restart Streamer.bot.");
            }
            else
            {
                CPH.LogWarn($"{LogTag} HINT: HTTP {code} from GitHub although a token was found. Check that the token is valid, not expired, and has 'Contents: Read-only' access to '{GitHubRepoOwner}/{GitHubRepoName}'.");
            }
        }
        catch { }
    }

    private string ReadStreamBoundedUtf8(Stream stream, int maxBytes)
    {
        using (var ms = new MemoryStream())
        {
            byte[] buffer = new byte[8192];
            int totalRead = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                totalRead += read;
                if (totalRead > maxBytes)
                    throw new InvalidOperationException("HTTP response exceeded maximum allowed size.");
                ms.Write(buffer, 0, read);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    private bool ValidateStreamerBotImportPayload(string importContent, out string error)
    {
        error = null;
        if (string.IsNullOrEmpty(importContent) || !importContent.StartsWith("U0JBRR", StringComparison.Ordinal))
        {
            error = "Missing Streamer.bot SBAE header.";
            return false;
        }
        if (importContent.Length > MaxImportDownloadBytes)
        {
            error = "Import string exceeds maximum allowed length.";
            return false;
        }
        try
        {
            byte[] rawBytes = Convert.FromBase64String(importContent);
            if (rawBytes.Length < 14 ||
                rawBytes[0] != (byte)'S' || rawBytes[1] != (byte)'B' ||
                rawBytes[2] != (byte)'A' || rawBytes[3] != (byte)'E' ||
                rawBytes[4] != 0x1F || rawBytes[5] != 0x8B)
            {
                error = "Invalid SBAE/GZip binary header.";
                return false;
            }
            string jsonText;
            using (var inputMs = new MemoryStream(rawBytes, 4, rawBytes.Length - 4))
            using (var gzip = new GZipStream(inputMs, CompressionMode.Decompress))
            {
                jsonText = ReadStreamBoundedUtf8(gzip, MaxImportDecompressedBytes);
            }
            JObject parsed = JObject.Parse(jsonText);
            if (parsed["version"] == null || parsed["meta"] == null || parsed["data"] == null)
            {
                error = "Decompressed JSON missing required 'version', 'meta', or 'data' fields.";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private string ValidateReleaseUrl(string rawUrl)
    {
        if (!string.IsNullOrEmpty(rawUrl) &&
            rawUrl.StartsWith(GitHubReleaseUrlPrefix, StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri uri) &&
            string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return rawUrl;
        }
        return GitHubReleasesFallbackUrl;
    }

    private bool IsSafeTagName(string tagName)
    {
        return !string.IsNullOrEmpty(tagName) && tagName.Length <= 32 && StrictTagNameRegex.IsMatch(tagName);
    }

    private bool IsSafeCleanVersion(string cleanVersion)
    {
        return !string.IsNullOrEmpty(cleanVersion) && cleanVersion.Length <= 24 && StrictCleanVersionRegex.IsMatch(cleanVersion);
    }

    private bool IsManualUpdateRateLimited()
    {
        string raw = GetGlobalStringRaw(VarLastManualUpdateIso);
        if (TryParseIsoUtc(raw, out DateTime lastUtc))
        {
            double delta = (GetUtcNow() - lastUtc).TotalSeconds;
            return delta >= 0 && delta < ManualUpdateCooldownSeconds;
        }
        return false;
    }

    private string NormalizeVersionString(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string s = raw.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
        int idx = s.IndexOfAny(new char[] { '-', '+' });
        if (idx >= 0) s = s.Substring(0, idx);
        return s.Trim();
    }

    private bool IsNewerVersion(string currentRaw, string latestRaw)
    {
        return Version.TryParse(NormalizeVersionString(currentRaw), out Version cur) &&
               Version.TryParse(NormalizeVersionString(latestRaw), out Version lat) &&
               lat > cur;
    }

    private bool IsArgTrue(string key)
    {
        return TryGetArgBool(key, out bool val) && val;
    }

    // Streamer.bot Twitch 'Command Triggered' does NOT populate %isBroadcaster%!
    // Always check Shared Chat guest protection, explicit flags, role=4,
    // %broadcastUserId%/%broadcastUserName%/%broadcastUser%, and CPH.TwitchGetBroadcaster() fallback.
    private bool IsCurrentUserBroadcaster()
    {
        if (IsArgTrue("isFromSharedChatGuest"))
            return false;

        if (IsArgTrue("isBroadcaster") || IsArgTrue("isOwner") || IsArgTrue("isChannelOwner"))
            return true;

        string role = GetArgString("role");
        if (role == "4" || string.Equals(role, "broadcaster", StringComparison.OrdinalIgnoreCase))
            return true;

        string userId = GetArgString("userId");
        string userLogin = GetArgString("userName");
        string userDisplay = GetArgString("user");
        string effectiveLogin = !string.IsNullOrEmpty(userLogin) ? userLogin : userDisplay;

        string bcId = GetArgString("broadcastUserId");
        string bcLogin = GetArgString("broadcastUserName");
        string bcDisplay = GetArgString("broadcastUser");

        if (!string.IsNullOrEmpty(userId) && !string.IsNullOrEmpty(bcId))
            return string.Equals(userId, bcId, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(effectiveLogin) && !string.IsNullOrEmpty(bcLogin))
            return string.Equals(effectiveLogin, bcLogin, StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrEmpty(userDisplay) && !string.IsNullOrEmpty(bcDisplay))
            return string.Equals(userDisplay, bcDisplay, StringComparison.OrdinalIgnoreCase);

        return IsConnectedTwitchBroadcaster(userId, effectiveLogin, userDisplay);
    }

    protected virtual bool IsConnectedTwitchBroadcaster(string userId, string userLogin, string userDisplay)
    {
        try
        {
            string source = GetArgString("commandSource").ToLowerInvariant();
            if (!string.IsNullOrEmpty(source) && source != "twitch" && source != "twitchwhisper" && source != "whisper")
                return false;

            var bc = CPH.TwitchGetBroadcaster();
            if (bc == null)
                return false;

            if (!string.IsNullOrEmpty(userId) && !string.IsNullOrEmpty(bc.UserId))
                return string.Equals(userId, bc.UserId, StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(userLogin) && !string.IsNullOrEmpty(bc.UserLogin))
                return string.Equals(userLogin, bc.UserLogin, StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(userDisplay) && !string.IsNullOrEmpty(bc.UserName))
                return string.Equals(userDisplay, bc.UserName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} TwitchGetBroadcaster fallback failed: {SanitizeLogText(ex.Message)}");
        }
        return false;
    }

    private bool HasBroadcasterPermission(out string userName)
    {
        string userId = GetArgString("userId");
        userName = GetArgString("userName");
        if (string.IsNullOrEmpty(userName)) userName = GetArgString("user");
        bool hasUserIdentity = !string.IsNullOrEmpty(userName) || !string.IsNullOrEmpty(userId);
        if (string.IsNullOrEmpty(userName)) userName = "User";

        if (IsCurrentUserBroadcaster())
            return true;

        // Manueller Test im Streamer.bot-Editor liefert keine User-Argumente
        if (!hasUserIdentity)
            return true;

        return false;
    }

    private string FormatChatSafePath(string fullPath, bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return isDirectory ? ".\\" : "";
        try
        {
            string normalizedTarget = Path.GetFullPath(fullPath).TrimEnd('\\', '/');
            string baseDirRaw = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(baseDirRaw))
            {
                string baseDir = Path.GetFullPath(baseDirRaw).TrimEnd('\\', '/');
                string basePrefix = baseDir + Path.DirectorySeparatorChar;
                if (normalizedTarget.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string rel = normalizedTarget.Substring(basePrefix.Length).Replace('/', '\\').Trim('\\');
                    string baseFolderName = Path.GetFileName(baseDir);
                    string combined = !string.IsNullOrEmpty(baseFolderName) ? ".\\" + baseFolderName + "\\" + rel : ".\\" + rel;
                    return isDirectory ? combined + "\\" : combined;
                }
            }
            if (isDirectory)
            {
                string leaf = Path.GetFileName(normalizedTarget);
                return !string.IsNullOrEmpty(leaf) ? ".\\" + leaf + "\\" : ".\\";
            }
            string fileName = Path.GetFileName(normalizedTarget);
            string parentDir = Path.GetDirectoryName(normalizedTarget);
            string parentName = !string.IsNullOrEmpty(parentDir) ? Path.GetFileName(parentDir.TrimEnd('\\', '/')) : "";
            return !string.IsNullOrEmpty(parentName) && !string.IsNullOrEmpty(fileName)
                ? ".\\" + parentName + "\\" + fileName
                : (!string.IsNullOrEmpty(fileName) ? ".\\" + fileName : ".\\");
        }
        catch
        {
            return isDirectory ? ".\\" + PluginsRootFolderName + "\\" + GitHubRepoName + "\\" : "update.sb";
        }
    }

    private void SafeSendMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        string sanitized = StripControlChars(message).Trim();
        if (string.IsNullOrEmpty(sanitized)) return;
        if (sanitized.StartsWith("/", StringComparison.Ordinal) || sanitized.StartsWith(".", StringComparison.Ordinal))
            sanitized = LogTag + " " + sanitized;
        if (sanitized.Length > MaxChatMessageLength)
            sanitized = sanitized.Substring(0, MaxChatMessageLength);
        try { CPH.SendMessage(sanitized, true); }
        catch (Exception ex) { CPH.LogWarn($"{LogTag} SendMessage failed: {SanitizeLogText(ex.Message)}"); }
    }

    private string StripControlChars(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        var sb = new StringBuilder(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c == '\r' || c == '\n' || c == '\t')
                sb.Append(' ');
            else if (!char.IsControl(c))
                sb.Append(c);
        }
        return sb.ToString();
    }

    private string SanitizeLogText(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        string cleaned = StripControlChars(input);
        return cleaned.Length > 300 ? cleaned.Substring(0, 300) + "..." : cleaned;
    }

    private string SanitizeUserName(string userName)
    {
        string cleaned = StripControlChars(userName).Trim();
        if (string.IsNullOrEmpty(cleaned)) return "User";
        return cleaned.Length > 64 ? cleaned.Substring(0, 64) : cleaned;
    }

    // =========================================================================
    // ARGUMENT- & GLOBAL-VARIABLE-HELPER
    // =========================================================================
    private void SetVar(string key, string value)
    {
        CPH.SetGlobalVar(key, value ?? "", true);
    }

    private string GetArgString(string key)
    {
        if (CPH.TryGetArg(key, out string strVal) && !string.IsNullOrEmpty(strVal))
            return strVal.Trim();
        if (CPH.TryGetArg(key, out object objVal) && objVal != null)
            return objVal.ToString().Trim();
        return "";
    }

    private string GetArgStringRaw(string key)
    {
        if (CPH.TryGetArg(key, out string strVal) && !string.IsNullOrEmpty(strVal))
            return strVal;
        if (CPH.TryGetArg(key, out object objVal) && objVal != null)
            return objVal.ToString();
        return "";
    }

    private bool TryGetArgBool(string key, out bool result)
    {
        if (CPH.TryGetArg(key, out bool boolVal))
        {
            result = boolVal;
            return true;
        }
        if (CPH.TryGetArg(key, out string strVal) && !string.IsNullOrWhiteSpace(strVal))
        {
            string s = strVal.Trim().ToLowerInvariant();
            if (s == "true" || s == "1" || s == "yes" || s == "ja" || s == "on")
            {
                result = true;
                return true;
            }
            if (s == "false" || s == "0" || s == "no" || s == "nein" || s == "off")
            {
                result = false;
                return true;
            }
        }
        result = false;
        return false;
    }

    private string GetGlobalStringRaw(string key)
    {
        string val = CPH.GetGlobalVar<string>(key, true);
        return string.IsNullOrEmpty(val) ? "" : val.Trim();
    }

    private string GetGlobalStringPreserveSpaces(string key)
    {
        string val = CPH.GetGlobalVar<string>(key, true);
        return string.IsNullOrEmpty(val) ? "" : val;
    }

    private bool IsConfigBoolTrue(string argName, string globalVarName, bool defaultValue)
    {
        if (TryGetArgBool(argName, out bool argBool))
        {
            SetVar(globalVarName, argBool ? "true" : "false");
            return argBool;
        }

        string globalRaw = GetGlobalStringRaw(globalVarName);
        if (!string.IsNullOrEmpty(globalRaw))
        {
            string s = globalRaw.ToLowerInvariant();
            if (s == "true" || s == "1" || s == "yes" || s == "ja" || s == "on") return true;
            if (s == "false" || s == "0" || s == "no" || s == "nein" || s == "off") return false;
        }

        return defaultValue;
    }

    private bool TryParseIsoUtc(string raw, out DateTime utcTime)
    {
        if (!string.IsNullOrWhiteSpace(raw) &&
            DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utcTime))
        {
            return true;
        }
        utcTime = DateTime.MinValue;
        return false;
    }

    // =========================================================================
    // MULTILINGUAL-SYSTEM (8 SPRACHEN + CUSTOM)
    // =========================================================================
    private string GetLanguage()
    {
        string argLang = GetArgString("strReplaceLanguage");
        if (!string.IsNullOrEmpty(argLang))
        {
            string normalizedArg = NormalizeLanguage(argLang);
            SetVar(VarLanguage, normalizedArg);
            return normalizedArg;
        }
        return GetStoredLanguageFast();
    }

    private string GetStoredLanguageFast()
    {
        string globalLang = GetGlobalStringRaw(VarLanguage);
        return !string.IsNullOrEmpty(globalLang) ? NormalizeLanguage(globalLang) : "de";
    }

    private string NormalizeLanguage(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "de";
        string s = raw.Trim().ToLowerInvariant().Replace("_", "-");
        switch (s)
        {
            case "custom": case "eigen": case "benutzerdefiniert": return "custom";
            case "de": case "german": case "deutsch": case "deu": return "de";
            case "en": case "english": case "eng": return "en";
            case "es": case "spanish": case "espanol": case "español": case "esp": return "es";
            case "fr": case "french": case "francais": case "français": case "fra": return "fr";
            case "pt": case "pt-br": case "ptbr": case "portuguese": case "portugues": case "português": case "por": return "pt-br";
            case "tr": case "turkish": case "turkce": case "türkçe": case "tur": return "tr";
            case "nl": case "dutch": case "nederlands": case "nld": return "nl";
            case "pl": case "polish": case "polski": case "pol": return "pl";
            default: return "de";
        }
    }

    private void SyncSettingsFromArgs(string lang)
    {
        string normalized = NormalizeLanguage(lang);
        SetVar(VarLanguage, normalized);

        if (TryGetArgBool("strReplaceCheckForUpdates", out bool checkUpdates))
            SetVar(VarCheckForUpdates, checkUpdates ? "true" : "false");

        if (TryGetArgBool("strReplaceUpdateNotifyChat", out bool notifyChat))
            SetVar(VarUpdateNotifyChat, notifyChat ? "true" : "false");

        string argDefaultPath = GetArgString("strReplaceDefaultFilePath");
        if (!string.IsNullOrWhiteSpace(argDefaultPath))
            SetVar(VarDefaultFilePath, argDefaultPath);

        // Custom-Texte nur persistieren, wenn wirklich 'custom' aktiv ist
        if (normalized == "custom")
        {
            for (int i = 0; i < CustomMessageKeys.Length; i++)
            {
                string key = CustomMessageKeys[i];
                string val = GetArgStringRaw(key);
                if (!string.IsNullOrEmpty(val))
                {
                    SetVar(GlobalPrefix + key, val);
                }
            }
        }
    }

    private string Msg(string key, string lang)
    {
        string normalized = NormalizeLanguage(lang);
        if (normalized == "custom")
        {
            string argVal = GetArgStringRaw(key);
            if (!string.IsNullOrEmpty(argVal))
            {
                SetVar(GlobalPrefix + key, argVal);
                return argVal;
            }
            string savedVal = GetGlobalStringPreserveSpaces(GlobalPrefix + key);
            if (!string.IsNullOrEmpty(savedVal))
                return savedVal;

            return GetBuiltInMessage(key, "de");
        }
        return GetBuiltInMessage(key, normalized);
    }

    private string FormatTemplateWithFallback(string template, string placeholder, string value, string fallbackSuffix)
    {
        if (string.IsNullOrEmpty(template)) return value;
        if (template.IndexOf(placeholder, StringComparison.Ordinal) >= 0)
            return template.Replace(placeholder, value);
        return template.TrimEnd() + fallbackSuffix;
    }

    private string GetBuiltInMessage(string key, string lang)
    {
        switch (lang)
        {
            case "en": return GetStandardMessagesEn(key);
            case "es": return GetStandardMessagesEs(key);
            case "fr": return GetStandardMessagesFr(key);
            case "pt-br": return GetStandardMessagesPtBr(key);
            case "tr": return GetStandardMessagesTr(key);
            case "nl": return GetStandardMessagesNl(key);
            case "pl": return GetStandardMessagesPl(key);
            default: return GetStandardMessagesDe(key);
        }
    }

    private string GetStandardMessagesDe(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 String Replace-Update verfügbar! Aktuell: v%currentVersion% → Neu: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace ist auf dem neuesten Stand (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Update-Prüfung fehlgeschlagen (aktuell: v%currentVersion%). Details im Streamer.bot-Log.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, nur der Broadcaster darf den Update-Check ausführen!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Update v%latestVersion% gespeichert (%filePath%) & in die Zwischenablage kopiert! In Streamer.bot: Import → Strg+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Update v%latestVersion% gespeichert unter: %filePath% (Inhalt kopieren → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Download von Update v%latestVersion% fehlgeschlagen. Details im Streamer.bot-Log.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, nur der Broadcaster darf das Update herunterladen!";
            default: return "";
        }
    }

    private string GetStandardMessagesEn(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 String Replace update available! Current: v%currentVersion% → Latest: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace is up to date (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Update check failed (current: v%currentVersion%). Check Streamer.bot logs for details.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, only the broadcaster can run the update check!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Update v%latestVersion% saved (%filePath%) & copied to clipboard! In Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Update v%latestVersion% saved to: %filePath% (copy contents → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Failed to download update v%latestVersion%. Check Streamer.bot logs for details.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, only the broadcaster can download updates!";
            default: return GetStandardMessagesDe(key);
        }
    }

    private string GetStandardMessagesEs(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 ¡Actualización de String Replace disponible! Actual: v%currentVersion% → Nueva: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace está actualizado (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Error al comprobar actualizaciones (actual: v%currentVersion%). Revisa el registro de Streamer.bot.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, ¡solo el broadcaster puede comprobar actualizaciones!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 ¡Actualización v%latestVersion% guardada (%filePath%) y copiada al portapapeles! En Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Actualización v%latestVersion% guardada en: %filePath% (copia el contenido → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Error al descargar la actualización v%latestVersion%. Revisa el registro de Streamer.bot.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, ¡solo el broadcaster puede descargar actualizaciones!";
            default: return GetStandardMessagesEn(key);
        }
    }

    private string GetStandardMessagesFr(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 Mise à jour String Replace disponible ! Actuelle : v%currentVersion% → Nouvelle : v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace est à jour (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Échec de la vérification de mise à jour (actuelle : v%currentVersion%). Voir les logs Streamer.bot.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, seul le broadcaster peut vérifier les mises à jour !";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Mise à jour v%latestVersion% enregistrée (%filePath%) et copiée dans le presse-papiers ! Streamer.bot : Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Mise à jour v%latestVersion% enregistrée dans : %filePath% (copiez le contenu → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Échec du téléchargement de la mise à jour v%latestVersion%. Voir les logs Streamer.bot.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, seul le broadcaster peut télécharger les mises à jour !";
            default: return GetStandardMessagesEn(key);
        }
    }

    private string GetStandardMessagesPtBr(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 Atualização de String Replace disponível! Atual: v%currentVersion% → Nova: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace está atualizado (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Falha ao verificar atualizações (atual: v%currentVersion%). Veja os logs do Streamer.bot.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, apenas o broadcaster pode verificar atualizações!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Atualização v%latestVersion% salva (%filePath%) e copiada para a área de transferência! Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Atualização v%latestVersion% salva em: %filePath% (copie o conteúdo → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Falha ao baixar a atualização v%latestVersion%. Veja os logs do Streamer.bot.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, apenas o broadcaster pode baixar atualizações!";
            default: return GetStandardMessagesEn(key);
        }
    }

    private string GetStandardMessagesTr(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 String Replace güncellemesi mevcut! Mevcut: v%currentVersion% → Yeni: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace güncel (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Güncelleme kontrolü başarısız (mevcut: v%currentVersion%). Streamer.bot loglarını kontrol edin.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, güncelleme kontrolünü sadece yayıncı yapabilir!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 v%latestVersion% güncellemesi kaydedildi (%filePath%) ve panoya kopyalandı! Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 v%latestVersion% güncellemesi şuraya kaydedildi: %filePath% (içeriği kopyala → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ v%latestVersion% güncellemesi indirilemedi. Streamer.bot loglarını kontrol edin.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, güncellemeleri sadece yayıncı indirebilir!";
            default: return GetStandardMessagesEn(key);
        }
    }

    private string GetStandardMessagesNl(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 String Replace-update beschikbaar! Huidig: v%currentVersion% → Nieuw: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace is up-to-date (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Update-controle mislukt (huidig: v%currentVersion%). Controleer de Streamer.bot-logs.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, alleen de broadcaster mag op updates controleren!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Update v%latestVersion% opgeslagen (%filePath%) & naar klembord gekopieerd! Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Update v%latestVersion% opgeslagen in: %filePath% (kopieer inhoud → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Downloaden van update v%latestVersion% mislukt. Controleer de Streamer.bot-logs.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, alleen de broadcaster mag updates downloaden!";
            default: return GetStandardMessagesEn(key);
        }
    }

    private string GetStandardMessagesPl(string key)
    {
        switch (key)
        {
            case "strReplaceMsgUpdateAvailable": return "🔔 Dostępna aktualizacja String Replace! Obecna: v%currentVersion% → Nowa: v%latestVersion% | %url%";
            case "strReplaceMsgUpdateUpToDate": return "✅ String Replace jest aktualny (v%currentVersion%).";
            case "strReplaceMsgUpdateCheckFailed": return "⚠️ Sprawdzanie aktualizacji nie powiodło się (obecna: v%currentVersion%). Sprawdź logi Streamer.bot.";
            case "strReplaceMsgUpdateDenied": return "❌ %user%, tylko streamer może sprawdzać aktualizacje!";
            case "strReplaceMsgUpdateDownloadSuccess": return "📦 Aktualizacja v%latestVersion% zapisana (%filePath%) i skopiowana do schowka! Streamer.bot: Import → Ctrl+V → Import.";
            case "strReplaceMsgUpdateDownloadFileOnly": return "📦 Aktualizacja v%latestVersion% zapisana w: %filePath% (skopiuj zawartość → Streamer.bot → Import).";
            case "strReplaceMsgUpdateDownloadFailed": return "❌ Pobieranie aktualizacji v%latestVersion% nie powiodło się. Sprawdź logi Streamer.bot.";
            case "strReplaceMsgUpdateDownloadDenied": return "❌ %user%, tylko streamer może pobierać aktualizacje!";
            default: return GetStandardMessagesEn(key);
        }
    }
}
