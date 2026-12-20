using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public class CPHInline
{
    // =========================================================================
    // VERSION & GITHUB UPDATE KONSTANTEN
    // =========================================================================
    private const string ScriptVersion = "2.0.1";
    private const string GitHubRepoOwner = "neoshadow02";
    private const string GitHubRepoName = "sbot_stringreplace";
    private const string GitHubRepoUrl = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName;
    private const string GitHubLatestReleaseUrl = "https://api.github.com/repos/" + GitHubRepoOwner + "/" + GitHubRepoName + "/releases/latest";
    private const string GitHubDevCommitUrl = "https://api.github.com/repos/" + GitHubRepoOwner + "/" + GitHubRepoName + "/commits/dev";
    private const string GitHubCommitsApiUrlTemplate = "https://api.github.com/repos/" + GitHubRepoOwner + "/" + GitHubRepoName + "/commits?sha={0}&per_page=25";
    private const string GitHubReleasesApiUrl = "https://api.github.com/repos/" + GitHubRepoOwner + "/" + GitHubRepoName + "/releases?per_page=15";
    private const string GitHubReleasesFallbackUrl = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/releases/latest";
    private const string GitHubReleaseUrlPrefix = "https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/";
    private const string GitHubRawFileUrlTemplate = "https://raw.githubusercontent.com/" + GitHubRepoOwner + "/" + GitHubRepoName + "/{0}/{1}";
    private const bool RequireSha256Verification = true; // Strict supply-chain integrity check against SHA256SUMS
    private const string Sha256SumsFileName = "SHA256SUMS";
    private const int MaxSha256SumsBytes = 64 * 1024;
    private const string PluginsRootFolderName = "plugins";
    private const string PluginUpdatesFolderName = "updates";
    private const string PluginDataFolderName = "data";
    private const string SettingsFileName = "settings.json";
    private const string SettingsBackupsFolderName = "backups";
    private const int MaxSettingsBackups = 10;
    private const string PluginReadmeLinkFileName = "readme.lnk";
    private const string PluginReadmeUrlFallbackFileName = "readme.url";
    private const string DefaultReplacementsFileName = "replacements.txt";
    private const string GitHubTokenFileName = "github_token.txt";
    private const string GitHubTokenEnvVar = "SBOT_STRINGREPLACE_GITHUB_TOKEN";
    private const string LogTag = "[StringReplace]";

    private const int UpdateCheckIntervalHours = 24;
    private const int ManualUpdateCooldownSeconds = 15;
    private const int UpdateCheckTimeoutMs = 8000;
    private const int UpdateDownloadTimeoutMs = 15000;
    private const int MaxChatMessageLength = 490;
    private const int MaxInputTextLength = 10000;
    private const int MaxReleaseJsonBytes = 512 * 1024;             // 512 KB
    private const int MaxChangelogJsonBytes = 512 * 1024;           // 512 KB
    private const int MaxImportDownloadBytes = 2 * 1024 * 1024;     // 2 MB
    private const int MaxImportDecompressedBytes = 4 * 1024 * 1024; // 4 MB (Zip-Bomb-Schutz)

    // Persistente Global-Variable-Keys (Prefix: sbot_stringreplace_)
    private const string GlobalPrefix = "sbot_stringreplace_";
    private const string LegacyGlobalPrefix = "STRREPLACE_";
    private const string VarLanguage = GlobalPrefix + "strReplaceLanguage";
    private const string VarDefaultFilePath = GlobalPrefix + "strReplaceDefaultFilePath";
    private const string VarCheckForUpdates = GlobalPrefix + "strReplaceCheckForUpdates";
    private const string VarUpdateNotifyChat = GlobalPrefix + "strReplaceUpdateNotifyChat";
    private const string VarUpdateChannel = GlobalPrefix + "strReplaceUpdateChannel";
    private const string VarScriptVersion = GlobalPrefix + "script_version";
    private const string VarLatestVersion = GlobalPrefix + "latest_version";
    private const string VarUpdateAvailable = GlobalPrefix + "update_available";
    private const string VarLastUpdateCheckIso = GlobalPrefix + "last_update_check_iso";
    private const string VarLastManualUpdateIso = GlobalPrefix + "last_manual_update_iso";
    private const string VarInstalledDevSha = GlobalPrefix + "installed_dev_sha";
    private const string VarLatestDevSha = GlobalPrefix + "latest_dev_sha";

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

    private static readonly Regex StrictCommitShaRegex = new Regex(
        @"^[0-9a-fA-F]{7,64}$",
        RegexOptions.Compiled,
        RegexTimeout);

    private static readonly Regex StrictUpdateFolderNameRegex = new Regex(
        @"^(?:\d+\.\d+(?:\.\d+){0,2}|dev-[0-9a-fA-F]{7,12})$",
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
    private static StringReplaceSettings _cachedSettings = null;
    private static DateTime _cachedSettingsWriteUtc = DateTime.MinValue;
    private static Window _activeSettingsWindow = null;
    private static readonly object _guiLock = new object();
    private static Dictionary<string, List<ChangelogEntry>> _changelogCache = new Dictionary<string, List<ChangelogEntry>>(StringComparer.OrdinalIgnoreCase);

    // =========================================================================
    // ENTRY POINT 1: Haupt-Helper (String Replace)
    // =========================================================================
    private bool IsDebugModeEnabled()
    {
        try
        {
            StringReplaceSettings s = GetLoadedSettings();
            return s != null && s.DebugMode;
        }
        catch { return false; }
    }

    private void LogDebug(string message)
    {
        if (string.IsNullOrEmpty(message) || !IsDebugModeEnabled()) return;
        try { CPH.LogInfo($"{LogTag} [DEBUG] {SanitizeLogText(message)}"); } catch { }
    }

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
                LogDebug("Execute: empty input -> cleanedText set to empty string.");
                CPH.SetArgument("cleanedText", string.Empty);
                return true;
            }

            StringReplaceSettings settings = GetLoadedSettings();
            bool debug = settings != null && settings.DebugMode;
            int maxLen = settings.MaxInputLength > 0 ? settings.MaxInputLength : MaxInputTextLength;
            string resultText = inputText.Length > maxLen
                ? inputText.Substring(0, maxLen)
                : inputText;

            if (debug)
                CPH.LogInfo($"{LogTag} [DEBUG] Execute input (len={inputText.Length}, maxLen={maxLen}): '{SanitizeLogText(resultText)}'");

            // 2. Einzelner Filter über %findText% und %replaceText%
            if (CPH.TryGetArg("findText", out string findText) && !string.IsNullOrEmpty(findText))
            {
                if (!CPH.TryGetArg("replaceText", out string replaceText) || replaceText == null)
                {
                    replaceText = " ";
                }
                string before = resultText;
                resultText = ApplyReplacement(resultText, findText, replaceText);
                if (debug && !string.Equals(before, resultText, StringComparison.Ordinal))
                    CPH.LogInfo($"{LogTag} [DEBUG] Inline filter matched: '{SanitizeLogText(findText)}' -> '{SanitizeLogText(replaceText)}'");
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
                        string before = resultText;
                        resultText = ApplyReplacement(resultText, target, replacement);
                        if (debug && !string.Equals(before, resultText, StringComparison.Ordinal))
                            CPH.LogInfo($"{LogTag} [DEBUG] Rule matched: '{SanitizeLogText(target)}' -> '{SanitizeLogText(replacement)}'");
                    }
                    else if (parts.Length == 1 && !string.IsNullOrWhiteSpace(parts[0]))
                    {
                        string target = parts[0].Trim();
                        string before = resultText;
                        resultText = ApplyReplacement(resultText, target, " ");
                        if (debug && !string.Equals(before, resultText, StringComparison.Ordinal))
                            CPH.LogInfo($"{LogTag} [DEBUG] Rule matched: '{SanitizeLogText(target)}' -> ' '");
                    }
                }
            }

            // 4. Ersetzungen aus Textdatei laden (mit automatischer Erstellung & Caching)
            string filePath = ResolveFilePath(settings);

            bool forceReload = false;
            if (TryGetArgBool("reloadCache", out bool reloadArg))
            {
                forceReload = reloadArg;
            }

            var fileReplacements = GetCachedReplacements(filePath, forceReload);
            int fileMatches = 0;
            foreach (var entry in fileReplacements)
            {
                string before = resultText;
                resultText = ApplyReplacement(resultText, entry.Key, entry.Value);
                if (debug && !string.Equals(before, resultText, StringComparison.Ordinal))
                {
                    fileMatches++;
                    CPH.LogInfo($"{LogTag} [DEBUG] File rule matched: '{SanitizeLogText(entry.Key)}' -> '{SanitizeLogText(entry.Value)}'");
                }
            }

            // 5. Mehrfache/doppelte Leerzeichen auf ein einzelnes Leerzeichen bereinigen
            if (settings.CollapseWhitespace)
            {
                resultText = WhitespaceCollapseRegex.Replace(resultText, " ").Trim();
            }

            // 6. Das bereinigte Ergebnis in %cleanedText% speichern
            CPH.SetArgument("cleanedText", resultText);
            if (debug)
                CPH.LogInfo($"{LogTag} [DEBUG] Execute output (fileRules={fileReplacements.Count}, fileMatches={fileMatches}, collapseWs={settings.CollapseWhitespace}): '{SanitizeLogText(resultText)}'");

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
            StringReplaceSettings settings = GetLoadedSettings();
            string lang = GetLanguage();
            SyncSettingsFromArgs(lang);
            if (!IsConfigBoolTrue("strReplaceCheckForUpdates", VarCheckForUpdates, settings.CheckForUpdates))
                return true;

            RunUpdateCheck(lang, isManualCommand: false, channelOverride: null);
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
                ParseUpdateDownloadFlags(rawInput, out bool forceDownload, out bool fullImport, out string channelOverride);
                bool allowDowngrade = string.Equals(channelOverride, "stable", StringComparison.OrdinalIgnoreCase);
                HandleGetUpdateCommand(lang, forceDownload, fullImport, channelOverride, allowDowngrade);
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

            string checkChannel = null;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (tokens[i] == "stable" || tokens[i] == "dev")
                {
                    checkChannel = tokens[i];
                    break;
                }
            }

            SetVar(VarLastManualUpdateIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));
            RunUpdateCheck(lang, isManualCommand: true, channelOverride: checkChannel);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Error in CheckUpdateManual: {SanitizeLogText(ex.Message)}");
        }
        return true;
    }

    // =========================================================================
    // ENTRY POINT 4: 1-Klick-Download (!strReplaceGetUpdate [force] [full] [stable|dev] - NUR Broadcaster)
    //   Standard: lädt Safe Core-Update (update.sb) mit Fallback auf import.sb
    //   'full':   lädt vollständiges Erst-Setup (import.sb)
    //   'stable': lädt letztes Stable-Release (inkl. Rollback von dev -> stable)
    //   'dev':    lädt neuesten Build vom dev-Branch
    // =========================================================================
    public bool DownloadUpdate()
    {
        try
        {
            string lang = GetLanguage();
            SyncSettingsFromArgs(lang);
            ParseUpdateDownloadFlags(GetArgString("rawInput"), out bool forceDownload, out bool fullImport, out string channelOverride);
            bool allowDowngrade = string.Equals(channelOverride, "stable", StringComparison.OrdinalIgnoreCase);
            HandleGetUpdateCommand(lang, forceDownload, fullImport, channelOverride, allowDowngrade);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Error in DownloadUpdate: {SanitizeLogText(ex.Message)}");
        }
        return true;
    }

    // =========================================================================
    // ENTRY POINT 5: Native WPF Settings-GUI (Settings - Open GUI)
    // =========================================================================
    public bool OpenSettingsGui()
    {
        try
        {
            EnsurePluginDirectoryAndReadmeLink();
            Window existing = null;
            lock (_guiLock)
            {
                existing = _activeSettingsWindow;
            }

            if (existing != null)
            {
                try
                {
                    existing.Dispatcher.Invoke(new Action(() =>
                    {
                        if (existing.WindowState == WindowState.Minimized)
                            existing.WindowState = WindowState.Normal;
                        existing.Activate();
                        existing.Topmost = true;
                        existing.Topmost = false;
                        existing.Focus();
                    }));
                    return true;
                }
                catch
                {
                    lock (_guiLock) { _activeSettingsWindow = null; }
                }
            }

            Thread guiThread = new Thread(RunSettingsGuiThread);
            guiThread.SetApartmentState(ApartmentState.STA);
            guiThread.IsBackground = true;
            guiThread.Start();
            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Failed to open Settings GUI: {SanitizeLogText(ex.Message)}");
            return false;
        }
    }

    // =========================================================================
    // STRING-REPLACEMENT-LOGIK & DATEI-CACHE
    // =========================================================================
    private string ResolveFilePath(StringReplaceSettings settings = null)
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

        if (settings != null && !string.IsNullOrWhiteSpace(settings.DefaultFilePath))
        {
            return ResolveConfiguredPath(settings.DefaultFilePath);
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
    // GITHUB UPDATE-CHECKER & 1-KLICK-DOWNLOAD (DUAL-CHANNEL: STABLE / DEV + ROLLBACK)
    // =========================================================================
    private string NormalizeUpdateChannel(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "stable";
        string s = raw.Trim().ToLowerInvariant();
        if (s == "dev" || s == "beta") return "dev";
        return "stable";
    }

    private string GetEffectiveUpdateChannel(string channelOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(channelOverride))
            return NormalizeUpdateChannel(channelOverride);

        string argChan = GetArgString("strReplaceUpdateChannel");
        if (!string.IsNullOrWhiteSpace(argChan))
            return NormalizeUpdateChannel(argChan);

        StringReplaceSettings settings = GetLoadedSettings();
        return NormalizeUpdateChannel(settings.UpdateChannel);
    }

    private void ParseUpdateDownloadFlags(string rawInput, out bool forceDownload, out bool fullImport, out string channelOverride)
    {
        forceDownload = false;
        fullImport = false;
        channelOverride = null;
        if (string.IsNullOrWhiteSpace(rawInput)) return;

        string[] parts = rawInput.ToLowerInvariant().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            if (p == "force") forceDownload = true;
            else if (p == "full" || p == "all" || p == "init" || p == "initial") fullImport = true;
            else if (p == "stable" || p == "dev") channelOverride = p;
        }
    }

    private class UpdateCheckResult
    {
        public bool Success;
        public string Channel = "stable";
        public bool UpdateAvailable;
        public string LatestVersion = "";
        public string DisplayVersion = "";
        public string RefForRaw = "";
        public string FolderName = "";
        public string ReleaseUrl = "";
        public string ErrorMessage = "";
    }

    private UpdateCheckResult QueryUpdateInfo(string channelOverride = null)
    {
        string channel = GetEffectiveUpdateChannel(channelOverride);
        var res = new UpdateCheckResult { Channel = channel };

        try
        {
            if (channel == "dev")
            {
                string json = FetchLatestReleaseJson(GitHubDevCommitUrl, UpdateCheckTimeoutMs);
                if (string.IsNullOrEmpty(json))
                {
                    res.ErrorMessage = "No response from GitHub dev branch.";
                    return res;
                }

                JObject obj = JObject.Parse(json);
                string sha = obj["sha"] != null ? obj["sha"].ToString().Trim() : "";
                string htmlUrl = ValidateReleaseUrl(obj["html_url"] != null ? obj["html_url"].ToString().Trim() : "");
                if (!StrictCommitShaRegex.IsMatch(sha))
                {
                    res.ErrorMessage = "Invalid commit SHA from GitHub.";
                    return res;
                }

                string shortSha = sha.Substring(0, 7).ToLowerInvariant();
                string installedSha = GetGlobalStringRaw(VarInstalledDevSha); installedSha = ResolveInstalledDevShaWithFolderFallback(installedSha);
                bool isDevScript = ScriptVersion.IndexOf("-dev", StringComparison.OrdinalIgnoreCase) >= 0;
                bool updateAvailable = string.IsNullOrEmpty(installedSha) ||
                    !installedSha.StartsWith(shortSha, StringComparison.OrdinalIgnoreCase);

                res.Success = true;
                res.UpdateAvailable = updateAvailable;
                res.LatestVersion = "dev-" + shortSha;
                res.DisplayVersion = ScriptVersion + " (" + shortSha + ")";
                res.RefForRaw = sha;
                res.FolderName = "dev-" + shortSha;
                res.ReleaseUrl = htmlUrl;

                SetVar(VarScriptVersion, ScriptVersion);
                SetVar(VarLatestVersion, res.LatestVersion);
                SetVar(VarLatestDevSha, shortSha);
                SetVar(VarUpdateAvailable, updateAvailable ? "true" : "false");
                SetVar(VarLastUpdateCheckIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));
                return res;
            }
            else
            {
                string json = FetchLatestReleaseJson(GitHubLatestReleaseUrl, UpdateCheckTimeoutMs);
                if (string.IsNullOrEmpty(json))
                {
                    res.ErrorMessage = "No response from GitHub latest release.";
                    return res;
                }

                JObject obj = JObject.Parse(json);
                string tagName = obj["tag_name"] != null ? obj["tag_name"].ToString().Trim() : "";
                string releaseUrl = ValidateReleaseUrl(obj["html_url"] != null ? obj["html_url"].ToString().Trim() : "");
                string cleanLatest = NormalizeVersionString(tagName);

                if (!IsSafeTagName(tagName) || !IsSafeCleanVersion(cleanLatest))
                {
                    res.ErrorMessage = "Invalid tag_name '" + SanitizeLogText(tagName) + "'.";
                    return res;
                }

                bool updateAvailable = IsNewerVersion(ScriptVersion, cleanLatest);

                res.Success = true;
                res.UpdateAvailable = updateAvailable;
                res.LatestVersion = cleanLatest;
                res.DisplayVersion = cleanLatest;
                res.RefForRaw = tagName;
                res.FolderName = cleanLatest;
                res.ReleaseUrl = releaseUrl;

                SetVar(VarScriptVersion, ScriptVersion);
                SetVar(VarLatestVersion, cleanLatest);
                SetVar(VarUpdateAvailable, updateAvailable ? "true" : "false");
                SetVar(VarLastUpdateCheckIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));
                return res;
            }
        }
        catch (Exception ex)
        {
            res.ErrorMessage = SanitizeLogText(ex.Message);
            return res;
        }
    }

    private class UpdateDownloadResult
    {
        public bool Success;
        public bool UpToDate;
        public bool CopiedToClipboard;
        public string FilePath = "";
        public string DisplayVersion = "";
        public string ReleaseUrl = "";
        public string ErrorMessage = "";
    }

    private UpdateDownloadResult ExecuteUpdateDownload(bool forceDownload, bool fullImport, string channelOverride, bool allowDowngrade)
    {
        var dl = new UpdateDownloadResult();
        UpdateCheckResult info = QueryUpdateInfo(channelOverride);
        if (!info.Success)
        {
            dl.ErrorMessage = info.ErrorMessage;
            return dl;
        }

        dl.DisplayVersion = info.DisplayVersion;
        dl.ReleaseUrl = info.ReleaseUrl;

        if (!info.UpdateAvailable && !forceDownload && !allowDowngrade)
        {
            dl.UpToDate = true;
            return dl;
        }

        if (!StrictUpdateFolderNameRegex.IsMatch(info.FolderName))
        {
            dl.ErrorMessage = "Unsafe update folder name.";
            return dl;
        }

        string targetFileKind = fullImport ? "import" : "update";
        string rawUrl = string.Format(CultureInfo.InvariantCulture, GitHubRawFileUrlTemplate, Uri.EscapeDataString(info.RefForRaw), targetFileKind + ".sb");
        string importContent = DownloadImportString(rawUrl, UpdateDownloadTimeoutMs);

        if (string.IsNullOrEmpty(importContent) && !fullImport)
        {
            CPH.LogInfo($"{LogTag} No update.sb found for {SanitizeLogText(info.RefForRaw)}, falling back to full import.sb.");
            targetFileKind = "import";
            rawUrl = string.Format(CultureInfo.InvariantCulture, GitHubRawFileUrlTemplate, Uri.EscapeDataString(info.RefForRaw), "import.sb");
            importContent = DownloadImportString(rawUrl, UpdateDownloadTimeoutMs);
        }

        if (string.IsNullOrEmpty(importContent))
        {
            dl.ErrorMessage = "Failed to download " + targetFileKind + ".sb";
            return dl;
        }

        importContent = importContent.Trim();
        if (!ValidateStreamerBotImportPayload(importContent, out string validationError))
        {
            dl.ErrorMessage = "Integrity check failed: " + validationError;
            return dl;
        }

        if (RequireSha256Verification)
        {
            string shaFileName = targetFileKind == "update" ? "update.sb" : "import.sb";
            string sumsUrl = string.Format(CultureInfo.InvariantCulture, GitHubRawFileUrlTemplate, Uri.EscapeDataString(info.RefForRaw), Sha256SumsFileName);
            string sumsContent = DownloadImportString(sumsUrl, UpdateCheckTimeoutMs);
            if (!VerifyPayloadSha256(importContent, shaFileName, sumsContent, out string shaError))
            {
                dl.ErrorMessage = "SHA-256 verification failed: " + shaError;
                return dl;
            }
        }

        EnsurePluginDirectoryAndReadmeLink();

        string updatesBaseDir = Path.GetFullPath(GetUpdateOutputDirectory());
        string versionDir = Path.GetFullPath(GetUpdateVersionDirectory(info.FolderName));
        string updatesBasePrefix = updatesBaseDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? updatesBaseDir
            : updatesBaseDir + Path.DirectorySeparatorChar;
        if (!versionDir.StartsWith(updatesBasePrefix, StringComparison.OrdinalIgnoreCase))
        {
            dl.ErrorMessage = "Resolved version directory escaped updates directory.";
            return dl;
        }

        Directory.CreateDirectory(versionDir);
        string fileName = targetFileKind == "update" ? "update.sb" : "import.sb";
        string filePath = Path.GetFullPath(Path.Combine(versionDir, fileName));

        string expectedPrefix = versionDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? versionDir
            : versionDir + Path.DirectorySeparatorChar;
        if (!filePath.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            dl.ErrorMessage = "Resolved path escaped version directory.";
            return dl;
        }

        File.WriteAllText(filePath, importContent, Encoding.ASCII);

        if (info.Channel == "dev" && info.FolderName.StartsWith("dev-", StringComparison.OrdinalIgnoreCase))
        {
            SetVar(VarInstalledDevSha, info.FolderName.Substring(4));
        }

        dl.CopiedToClipboard = TryCopyToClipboard(importContent);
        dl.FilePath = filePath;
        dl.Success = true;
        CPH.LogInfo($"{LogTag} Downloaded {info.DisplayVersion} {targetFileKind}.sb to '{SanitizeLogText(filePath)}' (clipboard: {dl.CopiedToClipboard}).");
        return dl;
    }

    private void HandleGetUpdateCommand(string lang, bool forceDownload, bool fullImport = false, string channelOverride = null, bool allowDowngrade = false)
    {
        if (!HasBroadcasterPermission(out string userName))
        {
            SafeSendMessage(Msg("strReplaceMsgUpdateDownloadDenied", lang).Replace("%user%", SanitizeUserName(userName)));
            return;
        }

        string displayLatest = ScriptVersion;
        try
        {
            UpdateDownloadResult dl = ExecuteUpdateDownload(forceDownload, fullImport, channelOverride, allowDowngrade);
            if (!string.IsNullOrEmpty(dl.DisplayVersion))
                displayLatest = dl.DisplayVersion;

            if (dl.UpToDate)
            {
                SafeSendMessage(Msg("strReplaceMsgUpdateUpToDate", lang)
                    .Replace("%currentVersion%", ScriptVersion)
                    .Replace("%latestVersion%", displayLatest)
                    .Replace("%url%", dl.ReleaseUrl));
                return;
            }

            if (!dl.Success)
            {
                CPH.LogError($"{LogTag} Update download failed: {SanitizeLogText(dl.ErrorMessage)}");
                SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                    .Replace("%latestVersion%", displayLatest)
                    .Replace("%currentVersion%", ScriptVersion));
                return;
            }

            string templateKey = dl.CopiedToClipboard ? "strReplaceMsgUpdateDownloadSuccess" : "strReplaceMsgUpdateDownloadFileOnly";
            string safePath = FormatChatSafePath(dl.FilePath, false);
            string downloadMsg = Msg(templateKey, lang)
                .Replace("%latestVersion%", displayLatest)
                .Replace("%currentVersion%", ScriptVersion)
                .Replace("%url%", dl.ReleaseUrl);
            downloadMsg = FormatTemplateWithFallback(downloadMsg, "%filePath%", safePath, " (" + safePath + ")");
            SafeSendMessage(downloadMsg);
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Update download error: {SanitizeLogText(ex.Message)}");
            SafeSendMessage(Msg("strReplaceMsgUpdateDownloadFailed", lang)
                .Replace("%latestVersion%", displayLatest)
                .Replace("%currentVersion%", ScriptVersion));
        }
    }

    private void TryRunScheduledUpdateCheck(string lang)
    {
        try
        {
            StringReplaceSettings settings = GetLoadedSettings();
            if (!IsConfigBoolTrue("strReplaceCheckForUpdates", VarCheckForUpdates, settings.CheckForUpdates))
                return;

            string rawLastCheck = GetGlobalStringRaw(VarLastUpdateCheckIso);
            if (TryParseIsoUtc(rawLastCheck, out DateTime lastCheckUtc))
            {
                if ((GetUtcNow() - lastCheckUtc).TotalHours < UpdateCheckIntervalHours)
                    return;
            }

            RunUpdateCheck(lang, isManualCommand: false, channelOverride: null);
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Scheduled update check skipped: {SanitizeLogText(ex.Message)}");
        }
    }

    private void RunUpdateCheck(string lang, bool isManualCommand, string channelOverride = null)
    {
        SetVar(VarScriptVersion, ScriptVersion);
        SetVar(VarLastUpdateCheckIso, GetUtcNow().ToString("o", CultureInfo.InvariantCulture));

        try
        {
            UpdateCheckResult info = QueryUpdateInfo(channelOverride);
            if (!info.Success)
            {
                CPH.LogWarn($"{LogTag} Update check failed ({SanitizeLogText(info.ErrorMessage)}). Current: v{ScriptVersion}");
                if (isManualCommand)
                    SafeSendMessage(Msg("strReplaceMsgUpdateCheckFailed", lang).Replace("%currentVersion%", ScriptVersion));
                return;
            }

            if (info.UpdateAvailable)
            {
                CPH.LogWarn($"{LogTag} Update available ({info.Channel})! Current: v{ScriptVersion} -> Latest: v{info.DisplayVersion} | {info.ReleaseUrl}");
                StringReplaceSettings settings = GetLoadedSettings();
                if (isManualCommand || IsConfigBoolTrue("strReplaceUpdateNotifyChat", VarUpdateNotifyChat, settings.UpdateNotifyChat))
                {
                    string updateMsg = Msg("strReplaceMsgUpdateAvailable", lang)
                        .Replace("%currentVersion%", ScriptVersion)
                        .Replace("%latestVersion%", info.DisplayVersion);
                    updateMsg = FormatTemplateWithFallback(updateMsg, "%url%", info.ReleaseUrl, " | " + info.ReleaseUrl);
                    SafeSendMessage(updateMsg);
                }
            }
            else
            {
                CPH.LogInfo($"{LogTag} Up to date ({info.Channel}, v{ScriptVersion}, latest: v{info.DisplayVersion}).");
                if (isManualCommand)
                {
                    SafeSendMessage(Msg("strReplaceMsgUpdateUpToDate", lang)
                        .Replace("%currentVersion%", ScriptVersion)
                        .Replace("%latestVersion%", info.DisplayVersion)
                        .Replace("%url%", info.ReleaseUrl));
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

    protected virtual string GetUpdateVersionDirectory(string folderName)
    {
        return Path.Combine(GetUpdateOutputDirectory(), folderName);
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

    private const string DpapiSecretPrefix = "dpapi:";

    private static bool ResolveProtectedDataTypes(out Type pdType, out Type scopeType)
    {
        pdType = Type.GetType("System.Security.Cryptography.ProtectedData, System.Security, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", false)
            ?? Type.GetType("System.Security.Cryptography.ProtectedData, System.Security.Cryptography.ProtectedData", false)
            ?? Type.GetType("System.Security.Cryptography.ProtectedData, System.Security", false);
        scopeType = Type.GetType("System.Security.Cryptography.DataProtectionScope, System.Security, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", false)
            ?? Type.GetType("System.Security.Cryptography.DataProtectionScope, System.Security.Cryptography.ProtectedData", false)
            ?? Type.GetType("System.Security.Cryptography.DataProtectionScope, System.Security", false);
        if (pdType == null || scopeType == null)
        {
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.Load("System.Security, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a");
                if (asm != null)
                {
                    pdType = asm.GetType("System.Security.Cryptography.ProtectedData", false);
                    scopeType = asm.GetType("System.Security.Cryptography.DataProtectionScope", false);
                }
            }
            catch { }
        }
        return pdType != null && scopeType != null;
    }

    private static bool TryProtectSecretDpapi(string plainText, out string protectedText)
    {
        protectedText = null;
        try
        {
            if (!ResolveProtectedDataTypes(out Type pdType, out Type scopeType))
                return false;

            object currentUserScope = Enum.Parse(scopeType, "CurrentUser");
            var method = pdType.GetMethod("Protect", new Type[] { typeof(byte[]), typeof(byte[]), scopeType });
            if (method == null)
                return false;

            byte[] plainBytes = new UTF8Encoding(false).GetBytes(plainText);
            byte[] cipherBytes = (byte[])method.Invoke(null, new object[] { plainBytes, null, currentUserScope });
            if (cipherBytes == null || cipherBytes.Length == 0)
                return false;

            protectedText = DpapiSecretPrefix + Convert.ToBase64String(cipherBytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryUnprotectSecretDpapi(string storedText, out string plainText)
    {
        plainText = null;
        try
        {
            if (string.IsNullOrEmpty(storedText) || !storedText.StartsWith(DpapiSecretPrefix, StringComparison.Ordinal))
                return false;

            if (!ResolveProtectedDataTypes(out Type pdType, out Type scopeType))
                return false;

            object currentUserScope = Enum.Parse(scopeType, "CurrentUser");
            var method = pdType.GetMethod("Unprotect", new Type[] { typeof(byte[]), typeof(byte[]), scopeType });
            if (method == null)
                return false;

            byte[] cipherBytes = Convert.FromBase64String(storedText.Substring(DpapiSecretPrefix.Length).Trim());
            byte[] plainBytes = (byte[])method.Invoke(null, new object[] { cipherBytes, null, currentUserScope });
            if (plainBytes == null)
                return false;

            plainText = new UTF8Encoding(false).GetString(plainBytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    protected string ReadSecretFile(string fileName)
    {
        try
        {
            string safeName = Path.GetFileName(fileName ?? "");
            if (string.IsNullOrEmpty(safeName)) return "";
            string dataDir = GetDataDirectory();
            if (string.IsNullOrEmpty(dataDir)) return "";
            string path = Path.Combine(dataDir, safeName);
            if (!File.Exists(path)) return "";
            string raw = StripControlChars(File.ReadAllText(path, Encoding.UTF8)).Trim();
            if (raw.StartsWith(DpapiSecretPrefix, StringComparison.Ordinal))
            {
                return TryUnprotectSecretDpapi(raw, out string decrypted)
                    ? StripControlChars(decrypted).Trim()
                    : "";
            }
            if (!string.IsNullOrEmpty(raw))
            {
                try { SaveSecretFile(safeName, raw); } catch { }
            }
            return raw;
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Optional secret file could not be read: {SanitizeLogText(ex.Message)}");
            return "";
        }
    }

    protected bool SaveSecretFile(string fileName, string secretValue)
    {
        try
        {
            string safeName = Path.GetFileName(fileName ?? "");
            if (string.IsNullOrEmpty(safeName)) return false;
            string dataDir = GetDataDirectory();
            if (string.IsNullOrEmpty(dataDir)) return false;
            Directory.CreateDirectory(dataDir);
            string path = Path.Combine(dataDir, safeName);
            string cleaned = StripControlChars(secretValue ?? "").Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            if (!TryProtectSecretDpapi(cleaned, out string toWrite) || string.IsNullOrEmpty(toWrite) || !toWrite.StartsWith(DpapiSecretPrefix, StringComparison.Ordinal))
            {
                CPH.LogWarn($"{LogTag} DPAPI nicht verfügbar - Secret wurde NICHT gespeichert (kein Klartext-Fallback).");
                return false;
            }
            string tmpPath = path + ".tmp";
            File.WriteAllText(tmpPath, toWrite, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(tmpPath, path, null);
            else
                File.Move(tmpPath, path);
            return true;
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Failed to save secret file: {SanitizeLogText(ex.Message)}");
            return false;
        }
    }

    protected virtual string GetOptionalGitHubToken()
    {
        string fileToken = ReadSecretFile(GitHubTokenFileName);
        if (!string.IsNullOrEmpty(fileToken)) return fileToken;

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

    private bool VerifyPayloadSha256(string payloadText, string expectedFileName, string sha256SumsContent, out string error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(sha256SumsContent))
        {
            error = "SHA256SUMS fehlt oder konnte nicht geladen werden.";
            return false;
        }

        string expectedHash = null;
        string[] lines = sha256SumsContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                continue;

            int sep = line.IndexOfAny(new char[] { ' ', '\t' });
            if (sep <= 0)
                continue;

            string hashPart = line.Substring(0, sep).Trim().ToLowerInvariant();
            string namePart = line.Substring(sep).Trim().TrimStart('*');
            if (string.Equals(Path.GetFileName(namePart), expectedFileName, StringComparison.OrdinalIgnoreCase) &&
                hashPart.Length == 64)
            {
                expectedHash = hashPart;
                break;
            }
        }

        if (string.IsNullOrEmpty(expectedHash))
        {
            error = "Kein SHA-256-Eintrag für '" + expectedFileName + "' in SHA256SUMS gefunden.";
            return false;
        }

        using (var sha = SHA256.Create())
        {
            Func<string, string> computeHex = delegate (string txt)
            {
                byte[] h = sha.ComputeHash(new UTF8Encoding(false).GetBytes(txt ?? ""));
                var hex = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++)
                    hex.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            };
            string rawPayload = payloadText ?? "";
            string actualHash = computeHex(rawPayload);
            bool matched = string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase);
            if (!matched && !rawPayload.EndsWith("\n", StringComparison.Ordinal))
                matched = string.Equals(computeHex(rawPayload + "\n"), expectedHash, StringComparison.OrdinalIgnoreCase);
            if (!matched)
            {
                string trimmedPayload = rawPayload.Trim();
                if (trimmedPayload.Length != rawPayload.Length)
                    matched = string.Equals(computeHex(trimmedPayload), expectedHash, StringComparison.OrdinalIgnoreCase);
            }

            if (!matched)
            {
                error = "Hash-Abweichung für '" + expectedFileName + "' (erwartet: " + expectedHash.Substring(0, 12) + "..., erhalten: " + actualHash.Substring(0, 12) + "...).";
                return false;
            }
        }
        return true;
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
        if (!hasUserIdentity && !IsArgTrue("isFromSharedChatGuest"))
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
        StringReplaceSettings settings = GetLoadedSettings();
        if (settings != null && !string.IsNullOrEmpty(settings.Language))
            return NormalizeLanguage(settings.Language);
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
            StringReplaceSettings settings = GetLoadedSettings();
            if (settings != null && settings.CustomMessages != null &&
                settings.CustomMessages.TryGetValue(key, out string jsonVal) &&
                !string.IsNullOrEmpty(jsonVal))
            {
                return jsonVal;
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

    // =========================================================================
    // JSON-PERSISTENZ (plugins\sbot_stringreplace\data\settings.json + BACKUPS)
    // =========================================================================
    private class StringReplaceSettings
    {
        public string DefaultFilePath { get; set; }
        public bool CollapseWhitespace { get; set; }
        public int MaxInputLength { get; set; }
        public int CacheTtlSeconds { get; set; }
        public bool AutoCreateDefaultFile { get; set; }
        public string Language { get; set; }
        public Dictionary<string, string> CustomMessages { get; set; }
        public bool CheckForUpdates { get; set; }
        public bool UpdateNotifyChat { get; set; }
        public string UpdateChannel { get; set; }
        public bool DebugMode { get; set; }

        public StringReplaceSettings()
        {
            DefaultFilePath = "";
            CollapseWhitespace = true;
            MaxInputLength = 10000;
            CacheTtlSeconds = 30;
            AutoCreateDefaultFile = true;
            Language = "de";
            CustomMessages = new Dictionary<string, string>(StringComparer.Ordinal);
            CheckForUpdates = true;
            UpdateNotifyChat = true;
            UpdateChannel = "stable";
            DebugMode = false;
        }
    }

    private string GetSettingsFilePath()
    {
        return Path.Combine(GetDataDirectory(), SettingsFileName);
    }

    private string GetSettingsBackupsDirectory()
    {
        return Path.Combine(GetDataDirectory(), SettingsBackupsFolderName);
    }

    private StringReplaceSettings NormalizeSettings(StringReplaceSettings s)
    {
        if (s == null) s = new StringReplaceSettings();
        s.DefaultFilePath = s.DefaultFilePath != null ? s.DefaultFilePath.Trim() : "";
        if (s.MaxInputLength < 100) s.MaxInputLength = 100;
        if (s.MaxInputLength > 100000) s.MaxInputLength = 100000;
        if (s.CacheTtlSeconds < 0) s.CacheTtlSeconds = 0;
        if (s.CacheTtlSeconds > 3600) s.CacheTtlSeconds = 3600;
        s.Language = NormalizeLanguage(s.Language);
        s.UpdateChannel = NormalizeUpdateChannel(s.UpdateChannel);
        if (s.CustomMessages == null)
            s.CustomMessages = new Dictionary<string, string>(StringComparer.Ordinal);
        return s;
    }

    private StringReplaceSettings GetLoadedSettings(bool forceReload = false)
    {
        string path = GetSettingsFilePath();
        lock (StateLock)
        {
            try
            {
                if (File.Exists(path))
                {
                    DateTime writeUtc = File.GetLastWriteTimeUtc(path);
                    if (!forceReload && _cachedSettings != null && writeUtc == _cachedSettingsWriteUtc)
                    {
                        return _cachedSettings;
                    }

                    string json = File.ReadAllText(path, Encoding.UTF8);
                    StringReplaceSettings loaded = JsonConvert.DeserializeObject<StringReplaceSettings>(json);
                    _cachedSettings = NormalizeSettings(loaded);
                    _cachedSettingsWriteUtc = writeUtc;
                    return _cachedSettings;
                }
            }
            catch (Exception ex)
            {
                CPH.LogWarn($"{LogTag} Failed to read settings.json: {SanitizeLogText(ex.Message)}");
            }

            if (_cachedSettings != null && !forceReload)
                return _cachedSettings;

            StringReplaceSettings defaults = new StringReplaceSettings();
            if (HasLegacySettings())
            {
                ApplyLegacySettingsTo(defaults);
                try
                {
                    SaveSettingsInternal(defaults, createBackup: false);
                    CPH.LogInfo($"{LogTag} Migrated legacy GlobalVars to settings.json.");
                }
                catch { }
            }
            _cachedSettings = NormalizeSettings(defaults);
            return _cachedSettings;
        }
    }

    private string GetLegacyOrCurrentGlobal(string unifiedKey)
    {
        string v = GetGlobalStringRaw(unifiedKey);
        if (!string.IsNullOrEmpty(v)) return v;
        if (unifiedKey != null && unifiedKey.StartsWith(GlobalPrefix, StringComparison.Ordinal))
            return GetGlobalStringRaw(LegacyGlobalPrefix + unifiedKey.Substring(GlobalPrefix.Length));
        return "";
    }

    private string GetLegacyOrCurrentGlobalPreserveSpaces(string unifiedKey)
    {
        string v = GetGlobalStringPreserveSpaces(unifiedKey);
        if (!string.IsNullOrEmpty(v)) return v;
        if (unifiedKey != null && unifiedKey.StartsWith(GlobalPrefix, StringComparison.Ordinal))
            return GetGlobalStringPreserveSpaces(LegacyGlobalPrefix + unifiedKey.Substring(GlobalPrefix.Length));
        return "";
    }

    private bool HasLegacySettings()
    {
        if (!string.IsNullOrEmpty(GetLegacyOrCurrentGlobal(VarLanguage))) return true;
        if (!string.IsNullOrEmpty(GetLegacyOrCurrentGlobal(VarDefaultFilePath))) return true;
        if (!string.IsNullOrEmpty(GetLegacyOrCurrentGlobal(VarCheckForUpdates))) return true;
        if (!string.IsNullOrEmpty(GetLegacyOrCurrentGlobal(VarUpdateNotifyChat))) return true;
        if (!string.IsNullOrEmpty(GetLegacyOrCurrentGlobal(VarUpdateChannel))) return true;

        for (int i = 0; i < CustomMessageKeys.Length; i++)
        {
            string key = CustomMessageKeys[i];
            string val = GetLegacyOrCurrentGlobalPreserveSpaces(GlobalPrefix + key);
            if (!string.IsNullOrEmpty(val) &&
                !string.Equals(val, GetStandardMessagesDe(key), StringComparison.Ordinal) &&
                !string.Equals(val, GetStandardMessagesEn(key), StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private void ApplyLegacySettingsTo(StringReplaceSettings target)
    {
        string legacyLang = GetLegacyOrCurrentGlobal(VarLanguage);
        if (!string.IsNullOrEmpty(legacyLang)) target.Language = NormalizeLanguage(legacyLang);

        string legacyPath = GetLegacyOrCurrentGlobal(VarDefaultFilePath);
        if (!string.IsNullOrEmpty(legacyPath)) target.DefaultFilePath = legacyPath;

        string legacyCheck = GetLegacyOrCurrentGlobal(VarCheckForUpdates);
        if (!string.IsNullOrEmpty(legacyCheck))
        {
            string s = legacyCheck.ToLowerInvariant();
            target.CheckForUpdates = (s == "true" || s == "1" || s == "yes" || s == "ja" || s == "on");
        }

        string legacyNotify = GetLegacyOrCurrentGlobal(VarUpdateNotifyChat);
        if (!string.IsNullOrEmpty(legacyNotify))
        {
            string s = legacyNotify.ToLowerInvariant();
            target.UpdateNotifyChat = (s == "true" || s == "1" || s == "yes" || s == "ja" || s == "on");
        }

        string legacyChan = GetLegacyOrCurrentGlobal(VarUpdateChannel);
        if (!string.IsNullOrEmpty(legacyChan)) target.UpdateChannel = NormalizeUpdateChannel(legacyChan);

        if (target.CustomMessages == null)
            target.CustomMessages = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int i = 0; i < CustomMessageKeys.Length; i++)
        {
            string key = CustomMessageKeys[i];
            string val = GetLegacyOrCurrentGlobalPreserveSpaces(GlobalPrefix + key);
            if (!string.IsNullOrEmpty(val))
            {
                target.CustomMessages[key] = val;
            }
        }
    }

    private bool SaveSettingsWithBackup(StringReplaceSettings settings)
    {
        lock (StateLock)
        {
            return SaveSettingsInternal(settings, createBackup: true);
        }
    }

    private bool SaveSettingsInternal(StringReplaceSettings settings, bool createBackup)
    {
        try
        {
            EnsurePluginDirectoryAndReadmeLink();
            StringReplaceSettings normalized = NormalizeSettings(settings);
            string dataDir = GetDataDirectory();
            Directory.CreateDirectory(dataDir);

            string settingsPath = GetSettingsFilePath();
            if (createBackup && File.Exists(settingsPath))
            {
                try
                {
                    string backupsDir = GetSettingsBackupsDirectory();
                    Directory.CreateDirectory(backupsDir);
                    string backupName = "settings_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".json";
                    File.Copy(settingsPath, Path.Combine(backupsDir, backupName), true);

                    string[] existingBackups = Directory.GetFiles(backupsDir, "settings_*.json");
                    if (existingBackups.Length > MaxSettingsBackups)
                    {
                        Array.Sort(existingBackups, StringComparer.OrdinalIgnoreCase);
                        int toDelete = existingBackups.Length - MaxSettingsBackups;
                        for (int i = 0; i < toDelete; i++)
                        {
                            try { File.Delete(existingBackups[i]); } catch { }
                        }
                    }
                }
                catch { }
            }

            string json = JsonConvert.SerializeObject(normalized, Formatting.Indented);
            string tmpPath = settingsPath + ".tmp";
            File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
            if (File.Exists(settingsPath))
            {
                File.Copy(tmpPath, settingsPath, true);
                File.Delete(tmpPath);
            }
            else
            {
                File.Move(tmpPath, settingsPath);
            }

            _cachedSettings = normalized;
            _cachedSettingsWriteUtc = File.GetLastWriteTimeUtc(settingsPath);

            ApplySettingsToRuntimeGlobals(normalized);

            return true;
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Failed to save settings.json: {SanitizeLogText(ex.Message)}");
            return false;
        }
    }

    private void ApplySettingsToRuntimeGlobals(StringReplaceSettings normalized)
    {
        if (normalized == null) return;
        SetVar(VarLanguage, normalized.Language);
        SetVar(VarCheckForUpdates, normalized.CheckForUpdates ? "true" : "false");
        SetVar(VarUpdateNotifyChat, normalized.UpdateNotifyChat ? "true" : "false");
        SetVar(VarUpdateChannel, normalized.UpdateChannel);
        if (!string.IsNullOrWhiteSpace(normalized.DefaultFilePath))
            SetVar(VarDefaultFilePath, normalized.DefaultFilePath);
    }

    // =========================================================================
    // GITHUB CHANGELOG LOADER (ASYNC)
    // =========================================================================
    private class ChangelogEntry
    {
        public string BadgeType = "CHORE";
        public string ShortRef = "";
        public string DateText = "";
        public string Title = "";
        public string HtmlUrl = "";
    }

    private List<ChangelogEntry> FetchChangelogEntries(string mode, bool forceRefresh)
    {
        string cacheKey = string.Equals(mode, "releases", StringComparison.OrdinalIgnoreCase) ? "releases" : "dev";
        lock (StateLock)
        {
            if (!forceRefresh && _changelogCache.TryGetValue(cacheKey, out List<ChangelogEntry> cached) && cached != null)
            {
                return cached;
            }
        }

        var list = new List<ChangelogEntry>();
        try
        {
            if (cacheKey == "releases")
            {
                string json = HttpGetBounded(GitHubReleasesApiUrl, "api.github.com", "application/vnd.github+json", UpdateDownloadTimeoutMs, MaxChangelogJsonBytes);
                if (!string.IsNullOrEmpty(json))
                {
                    JArray arr = JArray.Parse(json);
                    foreach (JToken item in arr)
                    {
                        string tag = item["tag_name"] != null ? item["tag_name"].ToString().Trim() : "";
                        string name = item["name"] != null ? item["name"].ToString().Trim() : tag;
                        string pub = item["published_at"] != null ? item["published_at"].ToString().Trim() : "";
                        string url = ValidateReleaseUrl(item["html_url"] != null ? item["html_url"].ToString().Trim() : "");
                        string dateText = pub.Length >= 10 ? pub.Substring(0, 10) : "";

                        list.Add(new ChangelogEntry
                        {
                            BadgeType = "RELEASE",
                            ShortRef = tag,
                            DateText = dateText,
                            Title = string.IsNullOrEmpty(name) ? tag : name,
                            HtmlUrl = url
                        });
                    }
                }
            }
            else
            {
                string urlApi = string.Format(CultureInfo.InvariantCulture, GitHubCommitsApiUrlTemplate, "dev");
                string json = HttpGetBounded(urlApi, "api.github.com", "application/vnd.github+json", UpdateDownloadTimeoutMs, MaxChangelogJsonBytes);
                if (!string.IsNullOrEmpty(json))
                {
                    JArray arr = JArray.Parse(json);
                    foreach (JToken item in arr)
                    {
                        string sha = item["sha"] != null ? item["sha"].ToString().Trim() : "";
                        string shortSha = sha.Length >= 7 ? sha.Substring(0, 7) : sha;
                        string msg = item["commit"] != null && item["commit"]["message"] != null
                            ? item["commit"]["message"].ToString().Trim()
                            : "";
                        int nl = msg.IndexOf('\n');
                        if (nl >= 0) msg = msg.Substring(0, nl).Trim();
                        string dateRaw = item["commit"] != null && item["commit"]["author"] != null && item["commit"]["author"]["date"] != null
                            ? item["commit"]["author"]["date"].ToString().Trim()
                            : "";
                        string dateText = dateRaw.Length >= 10 ? dateRaw.Substring(0, 10) : "";
                        string htmlUrl = ValidateReleaseUrl(item["html_url"] != null ? item["html_url"].ToString().Trim() : "");

                        list.Add(new ChangelogEntry
                        {
                            BadgeType = ClassifyCommitBadge(msg),
                            ShortRef = shortSha,
                            DateText = dateText,
                            Title = msg,
                            HtmlUrl = htmlUrl
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            CPH.LogWarn($"{LogTag} Failed to load changelog ({cacheKey}): {SanitizeLogText(ex.Message)}");
        }

        lock (StateLock)
        {
            _changelogCache[cacheKey] = list;
        }
        return list;
    }

    private string ClassifyCommitBadge(string title)
    {
        if (string.IsNullOrEmpty(title)) return "CHORE";
        string low = title.ToLowerInvariant();
        if (low.StartsWith("fix") || low.Contains("bugfix") || low.Contains("hotfix")) return "FIX";
        if (low.StartsWith("feat") || low.Contains("add ") || low.Contains("new ")) return "FEAT";
        if (low.StartsWith("refactor") || low.StartsWith("perf") || low.StartsWith("improve") || low.StartsWith("style")) return "IMPROVE";
        if (low.StartsWith("release") || low.StartsWith("v")) return "RELEASE";
        return "CHORE";
    }

    // =========================================================================
    // NATIVE WPF + XAML DARK-MODE SETTINGS-GUI (STA THREAD + DWM DARK TITLEBAR)
    // =========================================================================
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static void EnableDarkTitleBar(Window win)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;
            int useDark = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
            }
        }
        catch { }
    }

    private static ImageSource CreatePluginWindowIcon()
    {
        try
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Brush bgBrush = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString("#772CE8"),
                    (Color)ColorConverter.ConvertFromString("#A970FF"),
                    45.0);
                dc.DrawRoundedRectangle(bgBrush, null, new Rect(1, 1, 30, 30), 7, 7);

                Pen pen = new Pen(Brushes.White, 2.4);
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                // Top arrow ->
                dc.DrawLine(pen, new Point(8, 12), new Point(24, 12));
                dc.DrawLine(pen, new Point(19, 8), new Point(24, 12));
                dc.DrawLine(pen, new Point(19, 16), new Point(24, 12));
                // Bottom arrow <-
                dc.DrawLine(pen, new Point(24, 21), new Point(8, 21));
                dc.DrawLine(pen, new Point(13, 17), new Point(8, 21));
                dc.DrawLine(pen, new Point(13, 25), new Point(8, 21));
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private void RunSettingsGuiThread()
    {
        try
        {
            Window win = (Window)XamlReader.Parse(GetSettingsWindowXaml());
            win.Icon = CreatePluginWindowIcon();
            win.SourceInitialized += (s, e) => EnableDarkTitleBar(win);

            bool isWindowClosed = false;
            DispatcherTimer liveTimer = null;

            lock (_guiLock)
            {
                _activeSettingsWindow = win;
            }

            win.Closed += (s, e) =>
            {
                isWindowClosed = true;
                if (liveTimer != null)
                {
                    try { liveTimer.Stop(); } catch { }
                }
                lock (_guiLock)
                {
                    if (_activeSettingsWindow == win)
                        _activeSettingsWindow = null;
                }
                try { Dispatcher.CurrentDispatcher.InvokeShutdown(); } catch { }
            };

            StringReplaceSettings settings = GetLoadedSettings(forceReload: true);

            // --- Header & Navigation ---
            var txtHeaderVersion = (TextBlock)win.FindName("TxtHeaderVersion");
            var bdChanBadge = (Border)win.FindName("BdChanBadge");
            var txtChanBadge = (TextBlock)win.FindName("TxtChanBadge");
            var ellStatusDot = (System.Windows.Shapes.Ellipse)win.FindName("EllStatusDot");
            var txtFooterStatus = (TextBlock)win.FindName("TxtFooterStatus");
            var btnDefaults = (Button)win.FindName("BtnDefaults");
            var btnSave = (Button)win.FindName("BtnSave");
            var btnClose = (Button)win.FindName("BtnClose");

            var navBtns = new Button[]
            {
                (Button)win.FindName("NavBtn0"),
                (Button)win.FindName("NavBtn1"),
                (Button)win.FindName("NavBtn2"),
                (Button)win.FindName("NavBtn3"),
                (Button)win.FindName("NavBtn4")
            };

            var panelRules = (UIElement)win.FindName("PanelRules");
            var panelLang = (ScrollViewer)win.FindName("PanelLang");
            var panelUpdate = (ScrollViewer)win.FindName("PanelUpdate");
            var panelSystem = (ScrollViewer)win.FindName("PanelSystem");
            var panelChangelog = (ScrollViewer)win.FindName("PanelChangelog");
            var tabPanels = new UIElement[] { panelRules, panelLang, panelUpdate, panelSystem, panelChangelog };

            // --- Tab 1: Regeln & Datei ---
            var txtDefaultFilePath = (TextBox)win.FindName("TxtDefaultFilePath");
            var btnOpenReplacementsFile = (Button)win.FindName("BtnOpenReplacementsFile");
            var btnReloadCache = (Button)win.FindName("BtnReloadCache");
            var chkCollapseWhitespace = (CheckBox)win.FindName("ChkCollapseWhitespace");
            var chkAutoCreateDefaultFile = (CheckBox)win.FindName("ChkAutoCreateDefaultFile");
            var txtMaxInputLength = (TextBox)win.FindName("TxtMaxInputLength");
            var txtCacheTtlSeconds = (TextBox)win.FindName("TxtCacheTtlSeconds");
            var txtRulesEditor = (TextBox)win.FindName("TxtRulesEditor");
            var txtRulesCount = (TextBlock)win.FindName("TxtRulesCount");
            var btnSaveRules = (Button)win.FindName("BtnSaveRules");
            var btnReloadRulesEditor = (Button)win.FindName("BtnReloadRulesEditor");
            var txtTestInput = (TextBox)win.FindName("TxtTestInput");
            var btnRunTest = (Button)win.FindName("BtnRunTest");
            var txtTestOutput = (TextBox)win.FindName("TxtTestOutput");

            // --- Tab 2: Sprache & Texte ---
            var cmbLanguage = (ComboBox)win.FindName("CmbLanguage");
            var cmbTemplateLang = (ComboBox)win.FindName("CmbTemplateLang");
            var btnCopyTemplate = (Button)win.FindName("BtnCopyTemplate");
            var lstMessages = (ListBox)win.FindName("LstMessages");
            var wrapTokens = (WrapPanel)win.FindName("WrapTokens");
            var txtMessageEdit = (TextBox)win.FindName("TxtMessageEdit");
            var txtMessagePreview = (TextBlock)win.FindName("TxtMessagePreview");
            var btnResetMessage = (Button)win.FindName("BtnResetMessage");

            // --- Tab 3: Update & Kanal ---
            var bdChanStable = (Border)win.FindName("BdChanStable");
            var bdChanDev = (Border)win.FindName("BdChanDev");
            var rbChanStable = (RadioButton)win.FindName("RbChanStable");
            var rbChanDev = (RadioButton)win.FindName("RbChanDev");
            var chkCheckForUpdates = (CheckBox)win.FindName("ChkCheckForUpdates");
            var chkUpdateNotifyChat = (CheckBox)win.FindName("ChkUpdateNotifyChat");
            var bdUpdBanner = (Border)win.FindName("BdUpdBanner");
            var txtUpdVersion = (TextBlock)win.FindName("TxtUpdVersion");
            var txtUpdBannerRemote = (TextBlock)win.FindName("TxtUpdBannerRemote");
            var txtUpdStatus = (TextBlock)win.FindName("TxtUpdStatus");
            var btnUpdCheck = (Button)win.FindName("BtnUpdCheck");
            var btnUpdDownload = (Button)win.FindName("BtnUpdDownload");
            var btnUpdRollback = (Button)win.FindName("BtnUpdRollback");
            var btnUpdOpenFolder = (Button)win.FindName("BtnUpdOpenFolder");
            var txtTokenStatus = (TextBlock)win.FindName("TxtTokenStatus");
            var pwdGitHubToken = (PasswordBox)win.FindName("PwdGitHubToken");
            var btnSaveToken = (Button)win.FindName("BtnSaveToken");
            var btnClearToken = (Button)win.FindName("BtnClearToken");

            // --- Tab 4: System & Status ---
            var dotLiveBadge = (System.Windows.Shapes.Ellipse)win.FindName("DotLiveBadge");
            var txtLiveBadge = (TextBlock)win.FindName("TxtLiveBadge");
            var txtSysRulesCount = (TextBlock)win.FindName("TxtSysRulesCount");
            var txtSysCacheTime = (TextBlock)win.FindName("TxtSysCacheTime");
            var txtSysActiveFile = (TextBlock)win.FindName("TxtSysActiveFile");
            var txtSysSettingsPath = (TextBlock)win.FindName("TxtSysSettingsPath");
            var btnReloadSettings = (Button)win.FindName("BtnReloadSettings");
            var btnOpenGitHub = (Button)win.FindName("BtnOpenGitHub");
            var chkDebugMode = (CheckBox)win.FindName("ChkDebugMode");
            var btnOpenPluginDir = (Button)win.FindName("BtnOpenPluginDir");
            var btnOpenDataDir = (Button)win.FindName("BtnOpenDataDir");
            var btnOpenBackupsDir = (Button)win.FindName("BtnOpenBackupsDir");
            var btnMigrateLegacy = (Button)win.FindName("BtnMigrateLegacy");

            // --- Tab 5: Changelog ---
            var btnChangelogDev = (Button)win.FindName("BtnChangelogDev");
            var btnChangelogReleases = (Button)win.FindName("BtnChangelogReleases");
            var btnChangelogRefresh = (Button)win.FindName("BtnChangelogRefresh");
            var txtChangelogStatus = (TextBlock)win.FindName("TxtChangelogStatus");
            var spChangelogList = (StackPanel)win.FindName("SpChangelogList");

            txtHeaderVersion.Text = "v" + ScriptVersion;

            // Helper: Footer status
            Action<string, string> setStatus = (msg, hexColor) =>
            {
                txtFooterStatus.Text = msg;
                try
                {
                    var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor));
                    ellStatusDot.Fill = brush;
                    txtFooterStatus.Foreground = string.Equals(hexColor, "#9A9AB0", StringComparison.OrdinalIgnoreCase)
                        ? brush
                        : new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xB0));
                }
                catch { }
            };

            // Tab 1 Sub-Navigation (Allgemein / Erweitert - Live-Variablen-Editor)
            var tab1SubBtns = new Button[]
            {
                (Button)win.FindName("Tab1SubBtn0"),
                (Button)win.FindName("Tab1SubBtn1")
            };
            var tab1SubPanels = new UIElement[]
            {
                (UIElement)win.FindName("Tab1SubPanel0"),
                (UIElement)win.FindName("Tab1SubPanel1")
            };

            var cmbVarCat = (ComboBox)win.FindName("CmbVarCat");
            var txtVarSearch = (TextBox)win.FindName("TxtVarSearch");
            var btnVarReload = (Button)win.FindName("BtnVarReload");
            var listPluginVars = (ListBox)win.FindName("ListPluginVars");
            var txtVarSelKey = (TextBlock)win.FindName("TxtVarSelKey");
            var txtVarSelDesc = (TextBlock)win.FindName("TxtVarSelDesc");
            var pnlVarEditInt = (StackPanel)win.FindName("PnlVarEditInt");
            var txtVarIntVal = (TextBox)win.FindName("TxtVarIntVal");
            var btnVarMinus10 = (Button)win.FindName("BtnVarMinus10");
            var btnVarMinus1 = (Button)win.FindName("BtnVarMinus1");
            var btnVarPlus1 = (Button)win.FindName("BtnVarPlus1");
            var btnVarPlus10 = (Button)win.FindName("BtnVarPlus10");
            var btnVarZero = (Button)win.FindName("BtnVarZero");
            var pnlVarEditBool = (StackPanel)win.FindName("PnlVarEditBool");
            var btnVarBoolTrue = (Button)win.FindName("BtnVarBoolTrue");
            var btnVarBoolFalse = (Button)win.FindName("BtnVarBoolFalse");
            var pnlVarEditStr = (StackPanel)win.FindName("PnlVarEditStr");
            var txtVarStrVal = (TextBox)win.FindName("TxtVarStrVal");
            var btnVarApply = (Button)win.FindName("BtnVarApply");
            var btnVarReset = (Button)win.FindName("BtnVarReset");
            var btnVarUnset = (Button)win.FindName("BtnVarUnset");
            var txtCustomVarKey = (TextBox)win.FindName("TxtCustomVarKey");
            var cmbCustomVarType = (ComboBox)win.FindName("CmbCustomVarType");
            var txtCustomVarVal = (TextBox)win.FindName("TxtCustomVarVal");
            var btnCustomVarApply = (Button)win.FindName("BtnCustomVarApply");

            cmbCustomVarType.Items.Add("string");
            cmbCustomVarType.Items.Add("int");
            cmbCustomVarType.Items.Add("long");
            cmbCustomVarType.Items.Add("bool");
            cmbCustomVarType.SelectedIndex = 0;

            PluginVarDescriptor[] allPluginVars = GetKnownPluginVariables();
            List<PluginVarDescriptor> filteredPluginVars = new List<PluginVarDescriptor>();
            bool pluginVarBoolDraft = false;
            bool suppressPluginVarCatChange = false;

            Func<byte, byte, byte, SolidColorBrush> tab1Brush = delegate (byte r, byte g, byte b)
            {
                return new SolidColorBrush(Color.FromRgb(r, g, b));
            };

            Action rebuildPluginVarCategories = delegate
            {
                suppressPluginVarCatChange = true;
                string prevCat = cmbVarCat.SelectedItem != null ? cmbVarCat.SelectedItem.ToString() : "Alle Kategorien";
                cmbVarCat.Items.Clear();
                cmbVarCat.Items.Add("Alle Kategorien");
                var seenCats = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < allPluginVars.Length; i++)
                {
                    string c = allPluginVars[i].Category;
                    if (!string.IsNullOrEmpty(c) && !seenCats.ContainsKey(c)) { seenCats[c] = true; cmbVarCat.Items.Add(c); }
                }
                int catIdx = 0;
                for (int i = 0; i < cmbVarCat.Items.Count; i++)
                {
                    if (string.Equals(cmbVarCat.Items[i].ToString(), prevCat, StringComparison.OrdinalIgnoreCase))
                    {
                        catIdx = i;
                        break;
                    }
                }
                cmbVarCat.SelectedIndex = catIdx;
                suppressPluginVarCatChange = false;
            };
            rebuildPluginVarCategories();

            Action<bool> updatePluginVarBoolDraftUi = delegate (bool val)
            {
                pluginVarBoolDraft = val;
                btnVarBoolTrue.Opacity = val ? 1.0 : 0.45;
                btnVarBoolFalse.Opacity = val ? 0.45 : 1.0;
            };

            Action loadSelectedPluginVarIntoEditor = delegate
            {
                int idx = listPluginVars.SelectedIndex;
                if (idx < 0 || idx >= filteredPluginVars.Count) return;
                PluginVarDescriptor d = filteredPluginVars[idx];
                string curVal = ReadLivePluginVariable(d.Key, d.Type, d.Persisted);
                string persistTag = d.Persisted ? "" : "  [TEMP]";
                txtVarSelKey.Text = d.Key + "  [" + d.Type.ToUpperInvariant() + "]" + persistTag;
                txtVarSelDesc.Text = d.Description;
                bool isNum = d.Type == "int" || d.Type == "long";
                pnlVarEditInt.Visibility = isNum ? Visibility.Visible : Visibility.Collapsed;
                pnlVarEditBool.Visibility = d.Type == "bool" ? Visibility.Visible : Visibility.Collapsed;
                pnlVarEditStr.Visibility = (!isNum && d.Type != "bool") ? Visibility.Visible : Visibility.Collapsed;
                if (isNum) txtVarIntVal.Text = string.IsNullOrEmpty(curVal) ? "0" : curVal;
                else if (d.Type == "bool") updatePluginVarBoolDraftUi(string.Equals(curVal, "true", StringComparison.OrdinalIgnoreCase));
                else txtVarStrVal.Text = curVal;
            };

            Action<bool> refreshPluginVarsList = delegate (bool reloadDescriptors)
            {
                if (reloadDescriptors)
                {
                    allPluginVars = GetKnownPluginVariables();
                    rebuildPluginVarCategories();
                }
                string prevKey = (listPluginVars.SelectedIndex >= 0 && listPluginVars.SelectedIndex < filteredPluginVars.Count)
                    ? filteredPluginVars[listPluginVars.SelectedIndex].Key : null;
                string cat = cmbVarCat.SelectedItem != null ? cmbVarCat.SelectedItem.ToString() : "Alle Kategorien";
                string q = (txtVarSearch.Text ?? "").Trim().ToLowerInvariant();
                filteredPluginVars.Clear();
                listPluginVars.Items.Clear();
                int selIdx = -1;
                for (int i = 0; i < allPluginVars.Length; i++)
                {
                    PluginVarDescriptor d = allPluginVars[i];
                    if (cat != "Alle Kategorien" && !string.Equals(d.Category, cat, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(q) &&
                        d.Key.ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) < 0 &&
                        d.Description.ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) < 0) continue;
                    filteredPluginVars.Add(d);
                    string liveVal = ReadLivePluginVariable(d.Key, d.Type, d.Persisted);
                    string shortVal = liveVal.Length > 28 ? (liveVal.Substring(0, 25) + "...") : liveVal;
                    string tag = d.Type == "int" ? "[INT] " : (d.Type == "long" ? "[LONG]" : (d.Type == "bool" ? "[BOOL]" : "[STR] "));
                    string tempTag = d.Persisted ? "" : "[TEMP] ";
                    listPluginVars.Items.Add(tag + " " + tempTag + d.Key + "  =  " + (string.IsNullOrEmpty(shortVal) ? "\"\"" : shortVal));
                    if (prevKey != null && string.Equals(prevKey, d.Key, StringComparison.OrdinalIgnoreCase))
                        selIdx = filteredPluginVars.Count - 1;
                }
                if (selIdx >= 0) listPluginVars.SelectedIndex = selIdx;
                else if (listPluginVars.Items.Count > 0) listPluginVars.SelectedIndex = 0;
                loadSelectedPluginVarIntoEditor();
            };

            var svTab1Sub0 = (ScrollViewer)win.FindName("Tab1SubPanel0");
            var wpTab1Wrap0 = (WrapPanel)win.FindName("Tab1Wrap0");

            Action<ScrollViewer, WrapPanel> resizeFluidCards = delegate (ScrollViewer sv, WrapPanel wp)
            {
                if (sv == null || wp == null) return;
                double sbAllowance = sv.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 16.0 : 4.0;
                double avail = Math.Floor(sv.ActualWidth - sbAllowance);
                if (avail <= 40) return;
                const double gap = 14.0;
                int childCount = wp.Children.Count;
                int maxCols = avail >= 1240 && childCount >= 3 ? 3 : (avail >= 760 && childCount >= 2 ? 2 : 1);
                double cardW = Math.Floor((avail - (maxCols - 1) * gap) / maxCols);
                if (cardW < 280) cardW = 280;
                wp.Width = avail;
                for (int ci = 0; ci < childCount; ci++)
                {
                    FrameworkElement fe = wp.Children[ci] as FrameworkElement;
                    if (fe == null) continue;
                    bool isLastInRow = ((ci + 1) % maxCols == 0) || (maxCols == 1);
                    fe.Width = cardW;
                    fe.Margin = new Thickness(0, 0, isLastInRow ? 0 : gap, gap);
                }
            };
            Action<ScrollViewer, WrapPanel> scheduleFluidResize = delegate (ScrollViewer sv, WrapPanel wp)
            {
                resizeFluidCards(sv, wp);
                win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate { resizeFluidCards(sv, wp); });
            };

            if (svTab1Sub0 != null && wpTab1Wrap0 != null)
            {
                svTab1Sub0.SizeChanged += delegate { scheduleFluidResize(svTab1Sub0, wpTab1Wrap0); };
                svTab1Sub0.ScrollChanged += delegate (object s, ScrollChangedEventArgs e)
                {
                    if (Math.Abs(e.ViewportWidthChange) > 0.1)
                        scheduleFluidResize(svTab1Sub0, wpTab1Wrap0);
                };
                win.SizeChanged += delegate { scheduleFluidResize(svTab1Sub0, wpTab1Wrap0); };
                win.Loaded += delegate { scheduleFluidResize(svTab1Sub0, wpTab1Wrap0); };
            }

            Action<int> selectTab1Sub = delegate (int idx)
            {
                for (int i = 0; i < tab1SubPanels.Length; i++)
                {
                    bool active = (i == idx);
                    tab1SubPanels[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    tab1SubBtns[i].Background = active ? tab1Brush(46, 34, 72) : tab1Brush(42, 42, 56);
                    tab1SubBtns[i].BorderBrush = active ? tab1Brush(145, 70, 255) : tab1Brush(66, 66, 86);
                    tab1SubBtns[i].Foreground = active ? tab1Brush(215, 194, 255) : tab1Brush(220, 220, 235);
                }
                if (idx == 0) scheduleFluidResize(svTab1Sub0, wpTab1Wrap0);
                if (idx == 1) refreshPluginVarsList(true);
            };
            tab1SubBtns[0].Click += delegate { selectTab1Sub(0); };
            tab1SubBtns[1].Click += delegate { selectTab1Sub(1); };
            selectTab1Sub(0);

            cmbVarCat.SelectionChanged += delegate { if (!suppressPluginVarCatChange) refreshPluginVarsList(false); };
            txtVarSearch.TextChanged += delegate { refreshPluginVarsList(false); };
            btnVarReload.Click += delegate { refreshPluginVarsList(true); setStatus("🔄 Alle Live-Variablen frisch aus Streamer.bot geladen.", "#4ADE80"); };
            listPluginVars.SelectionChanged += delegate { loadSelectedPluginVarIntoEditor(); };

            Action<long> stepPluginVarNum = delegate (long delta)
            {
                long cur;
                long.TryParse((txtVarIntVal.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cur);
                txtVarIntVal.Text = (cur + delta).ToString(CultureInfo.InvariantCulture);
            };
            btnVarMinus10.Click += delegate { stepPluginVarNum(-10); };
            btnVarMinus1.Click += delegate { stepPluginVarNum(-1); };
            btnVarPlus1.Click += delegate { stepPluginVarNum(1); };
            btnVarPlus10.Click += delegate { stepPluginVarNum(10); };
            btnVarZero.Click += delegate { txtVarIntVal.Text = "0"; };
            btnVarBoolTrue.Click += delegate { updatePluginVarBoolDraftUi(true); };
            btnVarBoolFalse.Click += delegate { updatePluginVarBoolDraftUi(false); };

            btnVarApply.Click += delegate
            {
                int idx = listPluginVars.SelectedIndex;
                if (idx < 0 || idx >= filteredPluginVars.Count) return;
                PluginVarDescriptor d = filteredPluginVars[idx];
                bool isNum = d.Type == "int" || d.Type == "long";
                string raw = isNum ? txtVarIntVal.Text : (d.Type == "bool" ? (pluginVarBoolDraft ? "true" : "false") : txtVarStrVal.Text);
                string err;
                if (WriteLivePluginVariable(d.Key, d.Type, raw, d.Persisted, out err))
                {
                    refreshPluginVarsList(false);
                    setStatus("✅ Live gesetzt: " + d.Key + " = " + raw, "#4ADE80");
                }
                else
                {
                    setStatus("⚠️ Fehler: " + err, "#F59E0B");
                }
            };
            btnVarReset.Click += delegate
            {
                int idx = listPluginVars.SelectedIndex;
                if (idx < 0 || idx >= filteredPluginVars.Count) return;
                PluginVarDescriptor d = filteredPluginVars[idx];
                string err;
                if (WriteLivePluginVariable(d.Key, d.Type, d.DefaultValue, d.Persisted, out err))
                {
                    refreshPluginVarsList(false);
                    setStatus("↺ Auf Standard zurückgesetzt: " + d.Key + " = " + d.DefaultValue, "#4ADE80");
                }
            };
            btnVarUnset.Click += delegate
            {
                int idx = listPluginVars.SelectedIndex;
                if (idx < 0 || idx >= filteredPluginVars.Count) return;
                PluginVarDescriptor d = filteredPluginVars[idx];
                try
                {
                    CPH.UnsetGlobalVar(d.Key, d.Persisted);
                    refreshPluginVarsList(false);
                    setStatus("🗑️ Variable gelöscht (Unset): " + d.Key, "#F59E0B");
                }
                catch (Exception ex) { setStatus("⚠️ Unset fehlgeschlagen: " + SanitizeLogText(ex.Message), "#EF4444"); }
            };
            btnCustomVarApply.Click += delegate
            {
                string k = (txtCustomVarKey.Text ?? "").Trim();
                string t = cmbCustomVarType.SelectedItem != null ? cmbCustomVarType.SelectedItem.ToString() : "string";
                string v = txtCustomVarVal.Text ?? "";
                string err;
                if (WriteLivePluginVariable(k, t, v, true, out err))
                {
                    refreshPluginVarsList(true);
                    setStatus("✅ Freie Variable live gesetzt: " + k + " (" + t + ") = " + v, "#4ADE80");
                }
                else
                {
                    setStatus("⚠️ " + err, "#F59E0B");
                }
            };

            // Helper: 3-State Update Banner Styling (ok = Green, outdated = Red, unknown = Orange)
            bool isBindingUi = false;
            int updateCheckSeq = 0;

            Action<string> styleUpdateBanner = (state) =>
            {
                if (state == "ok")
                {
                    bdUpdBanner.Background = new SolidColorBrush(Color.FromRgb(20, 43, 32));
                    bdUpdBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                    txtUpdVersion.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
                    txtUpdBannerRemote.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));
                    txtUpdStatus.Foreground = new SolidColorBrush(Color.FromRgb(208, 245, 224));
                }
                else if (state == "outdated")
                {
                    bdUpdBanner.Background = new SolidColorBrush(Color.FromRgb(46, 22, 27));
                    bdUpdBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    txtUpdVersion.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                    txtUpdBannerRemote.Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165));
                    txtUpdStatus.Foreground = new SolidColorBrush(Color.FromRgb(254, 202, 202));
                }
                else
                {
                    bdUpdBanner.Background = new SolidColorBrush(Color.FromRgb(46, 36, 20));
                    bdUpdBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                    txtUpdVersion.Foreground = new SolidColorBrush(Color.FromRgb(252, 211, 77));
                    txtUpdBannerRemote.Foreground = new SolidColorBrush(Color.FromRgb(252, 211, 77));
                    txtUpdStatus.Foreground = new SolidColorBrush(Color.FromRgb(253, 230, 138));
                }
            };

            Action<string, bool> runAsyncUpdateCheck = (selChan, showFooterStatus) =>
            {
                string ch = string.Equals(selChan, "dev", StringComparison.OrdinalIgnoreCase) ? "dev" : "stable";
                string chLabel = ch == "dev" ? "DEV" : "STABLE";
                int mySeq = ++updateCheckSeq;

                styleUpdateBanner("unknown");
                txtUpdVersion.Text = "v" + ScriptVersion + " (" + chLabel + ")";
                txtUpdBannerRemote.Text = "Remote-Version: wird geprüft...";
                txtUpdStatus.Text = "Automatischer Abgleich mit GitHub läuft...";
                if (showFooterStatus)
                    setStatus("Prüfe GitHub (" + ch + ")...", "#F59E0B");

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    UpdateCheckResult res;
                    try
                    {
                        res = QueryUpdateInfo(ch);
                    }
                    catch (Exception ex)
                    {
                        res = new UpdateCheckResult { Success = false, Channel = ch, ErrorMessage = SanitizeLogText(ex.Message) };
                    }

                    if (isWindowClosed) return;
                    try
                    {
                        win.Dispatcher.Invoke(new Action(() =>
                        {
                            if (isWindowClosed || mySeq != updateCheckSeq) return;
                            txtUpdVersion.Text = "v" + ScriptVersion + " (" + chLabel + ")";
                            if (!res.Success)
                            {
                                string err = SanitizeLogText(string.IsNullOrWhiteSpace(res.ErrorMessage) ? "GitHub nicht erreichbar" : res.ErrorMessage);
                                styleUpdateBanner("unknown");
                                txtUpdBannerRemote.Text = "Remote-Version: unbekannt";
                                txtUpdStatus.Text = "Status unbekannt (" + err + ")";
                                if (showFooterStatus)
                                    setStatus("Update-Check fehlgeschlagen.", "#F59E0B");
                            }
                            else
                            {
                                string rawVer = string.IsNullOrWhiteSpace(res.DisplayVersion) ? "unbekannt" : res.DisplayVersion.Trim();
                                string remoteVer = rawVer.StartsWith("v", StringComparison.OrdinalIgnoreCase) || rawVer == "unbekannt" ? rawVer : ("v" + rawVer);
                                string _uRemClean = (remoteVer ?? "").Trim();
                                if (_uRemClean.StartsWith("vdev-", StringComparison.OrdinalIgnoreCase)) _uRemClean = _uRemClean.Substring(1);
                                bool _uIsDev = (rbChanDev != null && rbChanDev.IsChecked == true) || _uRemClean.StartsWith("dev-", StringComparison.OrdinalIgnoreCase);
                                if (_uIsDev)
                                {
                                    string _uRemSha = _uRemClean.StartsWith("dev-", StringComparison.OrdinalIgnoreCase) ? _uRemClean.Substring(4).Trim() : ((_uRemClean.LastIndexOf('(') >= 0 && _uRemClean.LastIndexOf(')') > _uRemClean.LastIndexOf('(') + 1) ? _uRemClean.Substring(_uRemClean.LastIndexOf('(') + 1, _uRemClean.LastIndexOf(')') - _uRemClean.LastIndexOf('(') - 1).Trim() : _uRemClean); if (_uRemSha.Length > 7) _uRemSha = _uRemSha.Substring(0, 7);
                                    string _uLocSha = "";
                                    try { _uLocSha = (CPH.GetGlobalVar<string>(VarInstalledDevSha, true) ?? "").Trim(); } catch { }
                                    _uLocSha = ResolveInstalledDevShaWithFolderFallback(_uLocSha); string _uLocShort = _uLocSha.Length >= 7 ? _uLocSha.Substring(0, 7).ToLowerInvariant() : (_uLocSha.Length > 0 ? _uLocSha.ToLowerInvariant() : "unbekannt");
                                    txtUpdVersion.Text = "v" + ScriptVersion + " • Commit " + _uLocShort + " (DEV)";
                                    txtUpdBannerRemote.Text = "Remote-Version: v" + ScriptVersion + " • Commit " + _uRemSha + " (DEV)";
                                }
                                else
                                {
                                    txtUpdVersion.Text = "v" + ScriptVersion + " (STABLE)";
                                    txtUpdBannerRemote.Text = "Remote-Version: " + (_uRemClean == "unbekannt" || _uRemClean.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? _uRemClean : ("v" + _uRemClean));
                                }
                                if (res.UpdateAvailable)
                                {
                                    styleUpdateBanner("outdated");
                                    txtUpdStatus.Text = "Update erforderlich! Neue Version auf GitHub verfügbar.";
                                    if (showFooterStatus)
                                        setStatus("Neues Update verfügbar: " + remoteVer, "#F87171");
                                }
                                else
                                {
                                    styleUpdateBanner("ok");
                                    txtUpdStatus.Text = "Aktuell — du nutzt die neueste Version.";
                                    if (showFooterStatus)
                                        setStatus("Du nutzt die aktuellste Version (" + remoteVer + ").", "#4ADE80");
                                }
                            }
                        }));
                    }
                    catch { }
                });
            };

            // Helper: Channel Radio Card border highlight & header channel badge
            Action updateChannelCardBorders = () =>
            {
                bool isDev = rbChanDev.IsChecked == true;
                bdChanStable.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDev ? "#323242" : "#9146FF"));
                bdChanDev.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDev ? "#9146FF" : "#323242"));
                bdChanBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDev ? "#3A2B12" : "#143222"));
                bdChanBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDev ? "#B47409" : "#22C55E"));
                txtChanBadge.Text = isDev ? "CHANNEL: DEV" : "CHANNEL: STABLE";
                txtChanBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isDev ? "#FBBF24" : "#4ADE80"));
                win.Title = "String Replace Settings — v" + ScriptVersion + (isDev ? " (DEV)" : " (STABLE)");
            };

            // Helper: Load replacements.txt into editor
            Action loadRulesIntoEditor = () =>
            {
                try
                {
                    string activePath = ResolveFilePath(settings);
                    EnsureFileExists(activePath);
                    string content = File.Exists(activePath) ? File.ReadAllText(activePath, Encoding.UTF8) : "";
                    txtRulesEditor.Text = content;
                    var parsed = GetCachedReplacements(activePath, true);
                    txtRulesCount.Text = parsed.Count + " aktive Regeln";
                }
                catch (Exception ex)
                {
                    txtRulesCount.Text = "Fehler: " + ex.Message;
                }
            };

            // Helper: Populate all fields from settings
            Action populateUiFromSettings = () =>
            {
                isBindingUi = true;
                try
                {
                    txtDefaultFilePath.Text = settings.DefaultFilePath ?? "";
                    chkCollapseWhitespace.IsChecked = settings.CollapseWhitespace;
                    chkAutoCreateDefaultFile.IsChecked = settings.AutoCreateDefaultFile;
                    txtMaxInputLength.Text = settings.MaxInputLength.ToString(CultureInfo.InvariantCulture);
                    txtCacheTtlSeconds.Text = settings.CacheTtlSeconds.ToString(CultureInfo.InvariantCulture);
                    chkCheckForUpdates.IsChecked = settings.CheckForUpdates;
                    chkUpdateNotifyChat.IsChecked = settings.UpdateNotifyChat;
                    chkDebugMode.IsChecked = settings.DebugMode;

                    bool isDevChan = string.Equals(settings.UpdateChannel, "dev", StringComparison.OrdinalIgnoreCase);
                    rbChanDev.IsChecked = isDevChan;
                    rbChanStable.IsChecked = !isDevChan;
                    updateChannelCardBorders();

                    string chanLabel = isDevChan ? "DEV" : "STABLE";
                    txtUpdVersion.Text = "v" + ScriptVersion + " (" + chanLabel + ")";

                    // Language ComboBox
                    foreach (ComboBoxItem item in cmbLanguage.Items)
                    {
                        if (string.Equals(item.Tag as string, settings.Language, StringComparison.OrdinalIgnoreCase))
                        {
                            cmbLanguage.SelectedItem = item;
                            break;
                        }
                    }
                    if (cmbLanguage.SelectedIndex < 0) cmbLanguage.SelectedIndex = 0;
                    if (cmbTemplateLang.SelectedIndex < 0) cmbTemplateLang.SelectedIndex = 0;

                    loadRulesIntoEditor();
                }
                finally
                {
                    isBindingUi = false;
                }
            };

            // --- Tab 2: Messages & Tokens ---
            bool suppressMsgEdit = false;
            string[] messageTokens = new string[] { "%user%", "%currentVersion%", "%latestVersion%", "%filePath%", "%url%" };

            foreach (string key in CustomMessageKeys)
            {
                lstMessages.Items.Add(key);
            }

            Action updateMessagePreview = () =>
            {
                string raw = txtMessageEdit.Text ?? "";
                string preview = raw
                    .Replace("%user%", "Streamer")
                    .Replace("%currentVersion%", ScriptVersion)
                    .Replace("%latestVersion%", "2.1.0")
                    .Replace("%filePath%", @"plugins\sbot_stringreplace\updates\2.1.0\update.sb")
                    .Replace("%url%", GitHubReleasesFallbackUrl);
                txtMessagePreview.Text = string.IsNullOrEmpty(preview) ? "(leer)" : preview;
            };

            Action loadSelectedMessage = () =>
            {
                string key = lstMessages.SelectedItem as string;
                if (string.IsNullOrEmpty(key)) return;
                suppressMsgEdit = true;
                string selectedLang = (cmbLanguage.SelectedItem as ComboBoxItem) != null
                    ? ((cmbLanguage.SelectedItem as ComboBoxItem).Tag as string ?? "de")
                    : "de";

                string val = "";
                if (selectedLang == "custom")
                {
                    if (settings.CustomMessages != null && settings.CustomMessages.TryGetValue(key, out string cv) && !string.IsNullOrEmpty(cv))
                        val = cv;
                    else
                        val = GetBuiltInMessage(key, "de");
                    txtMessageEdit.IsReadOnly = false;
                }
                else
                {
                    val = GetBuiltInMessage(key, selectedLang);
                    txtMessageEdit.IsReadOnly = true;
                }
                txtMessageEdit.Text = val;
                suppressMsgEdit = false;
                updateMessagePreview();
            };

            foreach (string tok in messageTokens)
            {
                string tokenCapture = tok;
                Button chip = new Button
                {
                    Content = tokenCapture,
                    Margin = new Thickness(0, 0, 6, 6),
                    Padding = new Thickness(8, 3, 8, 3),
                    FontSize = 11,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2B2240")),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C4B5FD")),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5B3CA6")),
                    BorderThickness = new Thickness(1)
                };
                chip.Click += (s, e) =>
                {
                    if (txtMessageEdit.IsReadOnly) return;
                    int caret = txtMessageEdit.CaretIndex;
                    string current = txtMessageEdit.Text ?? "";
                    txtMessageEdit.Text = current.Insert(caret, tokenCapture);
                    txtMessageEdit.CaretIndex = caret + tokenCapture.Length;
                    txtMessageEdit.Focus();
                };
                wrapTokens.Children.Add(chip);
            }

            lstMessages.SelectionChanged += (s, e) => loadSelectedMessage();
            cmbLanguage.SelectionChanged += (s, e) =>
            {
                if (cmbLanguage.SelectedItem is ComboBoxItem ci && ci.Tag is string tag)
                {
                    settings.Language = NormalizeLanguage(tag);
                    loadSelectedMessage();
                }
            };
            txtMessageEdit.TextChanged += (s, e) =>
            {
                if (suppressMsgEdit) return;
                if (lstMessages.SelectedItem is string key && settings.Language == "custom")
                {
                    if (settings.CustomMessages == null)
                        settings.CustomMessages = new Dictionary<string, string>(StringComparer.Ordinal);
                    settings.CustomMessages[key] = txtMessageEdit.Text ?? "";
                }
                updateMessagePreview();
            };
            btnCopyTemplate.Click += (s, e) =>
            {
                string tplLang = (cmbTemplateLang.SelectedItem as ComboBoxItem) != null
                    ? ((cmbTemplateLang.SelectedItem as ComboBoxItem).Tag as string ?? "de")
                    : "de";
                if (settings.CustomMessages == null)
                    settings.CustomMessages = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string key in CustomMessageKeys)
                {
                    settings.CustomMessages[key] = GetBuiltInMessage(key, tplLang);
                }
                settings.Language = "custom";
                foreach (ComboBoxItem item in cmbLanguage.Items)
                {
                    if (string.Equals(item.Tag as string, "custom", StringComparison.OrdinalIgnoreCase))
                    {
                        cmbLanguage.SelectedItem = item;
                        break;
                    }
                }
                loadSelectedMessage();
                setStatus("Vorlage (" + tplLang.ToUpperInvariant() + ") in Custom übernommen.", "#4ADE80");
            };
            btnResetMessage.Click += (s, e) =>
            {
                if (lstMessages.SelectedItem is string key)
                {
                    string defVal = GetBuiltInMessage(key, "de");
                    if (settings.CustomMessages != null) settings.CustomMessages[key] = defVal;
                    loadSelectedMessage();
                    setStatus("Nachricht zurückgesetzt.", "#9A9AB0");
                }
            };

            // --- Tab 1 Events ---
            btnOpenReplacementsFile.Click += (s, e) =>
            {
                try
                {
                    string p = ResolveFilePath(settings);
                    EnsureFileExists(p);
                    Process.Start(new ProcessStartInfo { FileName = p, UseShellExecute = true });
                }
                catch (Exception ex) { setStatus("Fehler: " + ex.Message, "#F87171"); }
            };
            btnReloadCache.Click += (s, e) =>
            {
                loadRulesIntoEditor();
                setStatus("Regel-Cache neu geladen.", "#4ADE80");
            };
            btnReloadRulesEditor.Click += (s, e) =>
            {
                loadRulesIntoEditor();
                setStatus("replacements.txt neu geladen.", "#9A9AB0");
            };
            btnSaveRules.Click += (s, e) =>
            {
                try
                {
                    string p = ResolveFilePath(settings);
                    string dir = Path.GetDirectoryName(p);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(p, txtRulesEditor.Text ?? "", new UTF8Encoding(false));
                    var parsed = GetCachedReplacements(p, true);
                    txtRulesCount.Text = parsed.Count + " aktive Regeln";
                    setStatus("Regeln gespeichert (" + parsed.Count + " Regeln aktiv).", "#4ADE80");
                }
                catch (Exception ex) { setStatus("Fehler beim Speichern: " + ex.Message, "#F87171"); }
            };
            btnRunTest.Click += (s, e) =>
            {
                try
                {
                    string input = txtTestInput.Text ?? "";
                    string p = ResolveFilePath(settings);
                    var rules = GetCachedReplacements(p, false);
                    string result = input;
                    foreach (var entry in rules)
                    {
                        result = ApplyReplacement(result, entry.Key, entry.Value);
                    }
                    if (chkCollapseWhitespace.IsChecked == true)
                    {
                        result = WhitespaceCollapseRegex.Replace(result, " ").Trim();
                    }
                    txtTestOutput.Text = result;
                }
                catch (Exception ex) { txtTestOutput.Text = "Fehler: " + ex.Message; }
            };

            // --- Tab 3 Events (Update & Kanal) ---
            rbChanStable.Checked += (s, e) =>
            {
                updateChannelCardBorders();
                if (!isBindingUi) runAsyncUpdateCheck("stable", false);
            };
            rbChanDev.Checked += (s, e) =>
            {
                updateChannelCardBorders();
                if (!isBindingUi) runAsyncUpdateCheck("dev", false);
            };

            Action refreshTokenStatus = delegate
            {
                try
                {
                    string tokenPath = Path.Combine(GetDataDirectory(), GitHubTokenFileName);
                    if (File.Exists(tokenPath))
                    {
                        string raw = File.ReadAllText(tokenPath, Encoding.UTF8).Trim();
                        if (raw.StartsWith(DpapiSecretPrefix, StringComparison.Ordinal))
                        {
                            txtTokenStatus.Text = "🔒 Gespeichert in data\\github_token.txt (Windows DPAPI verschlüsselt)";
                            txtTokenStatus.Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128));
                            return;
                        }
                        if (!string.IsNullOrEmpty(raw))
                        {
                            txtTokenStatus.Text = "⚠️ Klartext in data\\github_token.txt gefunden (wird beim Prüfen migriert)";
                            txtTokenStatus.Foreground = new SolidColorBrush(Color.FromRgb(252, 211, 77));
                            return;
                        }
                    }
                    string envTok = Environment.GetEnvironmentVariable(GitHubTokenEnvVar);
                    if (!string.IsNullOrWhiteSpace(envTok))
                    {
                        txtTokenStatus.Text = "🌐 Aktiv über Umgebungsvariable " + GitHubTokenEnvVar;
                        txtTokenStatus.Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172));
                        return;
                    }
                    txtTokenStatus.Text = "Kein Token hinterlegt (nur für private Repos oder höhere API-Limits nötig)";
                    txtTokenStatus.Foreground = new SolidColorBrush(Color.FromRgb(154, 154, 176));
                }
                catch { }
            };
            try { GetOptionalGitHubToken(); } catch { }
            refreshTokenStatus();

            btnSaveToken.Click += delegate
            {
                string entered = StripControlChars(pwdGitHubToken.Password ?? "").Trim();
                if (string.IsNullOrEmpty(entered))
                {
                    MessageBox.Show(win, "Bitte einen gültigen GitHub-Token eingeben (oder 'Entfernen' klicken).", "GitHub-Token", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                if (SaveSecretFile(GitHubTokenFileName, entered))
                {
                    pwdGitHubToken.Password = "";
                    refreshTokenStatus();
                    setStatus("🔒 GitHub-Token DPAPI-verschlüsselt gespeichert.", "#4ADE80");
                }
                else
                {
                    MessageBox.Show(win, "Token konnte nicht gespeichert werden. Details siehe Streamer.bot-Log.", "Fehler", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };

            btnClearToken.Click += delegate
            {
                if (SaveSecretFile(GitHubTokenFileName, ""))
                {
                    pwdGitHubToken.Password = "";
                    refreshTokenStatus();
                    setStatus("🗑️ GitHub-Token entfernt.", "#F59E0B");
                }
            };

            btnUpdCheck.Click += (s, e) =>
            {
                string selectedChan = rbChanDev.IsChecked == true ? "dev" : "stable";
                runAsyncUpdateCheck(selectedChan, true);
            };

            Action saveGuiSettingsBeforeClose = () =>
            {
                settings.DefaultFilePath = (txtDefaultFilePath.Text ?? "").Trim();
                settings.CollapseWhitespace = chkCollapseWhitespace.IsChecked == true;
                settings.AutoCreateDefaultFile = chkAutoCreateDefaultFile.IsChecked == true;
                if (int.TryParse(txtMaxInputLength.Text, out int maxLen)) settings.MaxInputLength = maxLen;
                if (int.TryParse(txtCacheTtlSeconds.Text, out int ttl)) settings.CacheTtlSeconds = ttl;
                settings.CheckForUpdates = chkCheckForUpdates.IsChecked == true;
                settings.UpdateNotifyChat = chkUpdateNotifyChat.IsChecked == true;
                settings.UpdateChannel = rbChanDev.IsChecked == true ? "dev" : "stable";
                settings.DebugMode = chkDebugMode.IsChecked == true;
                if (cmbLanguage.SelectedItem is ComboBoxItem ci && ci.Tag is string langTag)
                    settings.Language = NormalizeLanguage(langTag);
                SaveSettingsWithBackup(settings);
            };

            btnUpdDownload.Click += (s, e) =>
            {
                string selectedChan = rbChanDev.IsChecked == true ? "dev" : "stable";
                btnUpdDownload.IsEnabled = false;
                setStatus("Lade update.sb (" + selectedChan + ") herunter...", "#F59E0B");
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    UpdateDownloadResult dl = ExecuteUpdateDownload(forceDownload: true, fullImport: false, channelOverride: selectedChan, allowDowngrade: false);
                    if (isWindowClosed) return;
                    try
                    {
                        win.Dispatcher.Invoke(new Action(() =>
                        {
                            btnUpdDownload.IsEnabled = true;
                            if (dl.Success)
                            {
                                if (!dl.CopiedToClipboard && !string.IsNullOrEmpty(dl.FilePath) && File.Exists(dl.FilePath))
                                {
                                    try
                                    {
                                        Clipboard.SetText(File.ReadAllText(dl.FilePath, Encoding.UTF8));
                                        dl.CopiedToClipboard = true;
                                    }
                                    catch { }
                                }
                                saveGuiSettingsBeforeClose();
                                string version = !string.IsNullOrEmpty(dl.DisplayVersion) ? dl.DisplayVersion : selectedChan;
                                setStatus("Update gespeichert & in Zwischenablage kopiert: " + FormatChatSafePath(dl.FilePath, false), "#4ADE80");
                                MessageBox.Show(
                                    win,
                                    "Update " + version + " gespeichert (" + FormatChatSafePath(dl.FilePath, false) + ") & in Zwischenablage kopiert!\n\nIn Streamer.bot: Import → Strg+V → Overwrite Existing → Import.\n\nAlle Einstellungen wurden gespeichert und dieses Fenster wird jetzt automatisch geschlossen, damit der Import in Streamer.bot nicht hängt.",
                                    "Update bereit",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                                win.Close();
                            }
                            else
                            {
                                setStatus("Download fehlgeschlagen: " + dl.ErrorMessage, "#F87171");
                            }
                        }));
                    }
                    catch { }
                });
            };

            btnUpdRollback.Click += (s, e) =>
            {
                btnUpdRollback.IsEnabled = false;
                setStatus("Lade letztes Stable-Release (Rollback)...", "#F59E0B");
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    UpdateDownloadResult dl = ExecuteUpdateDownload(forceDownload: true, fullImport: false, channelOverride: "stable", allowDowngrade: true);
                    if (isWindowClosed) return;
                    try
                    {
                        win.Dispatcher.Invoke(new Action(() =>
                        {
                            btnUpdRollback.IsEnabled = true;
                            if (dl.Success)
                            {
                                if (!dl.CopiedToClipboard && !string.IsNullOrEmpty(dl.FilePath) && File.Exists(dl.FilePath))
                                {
                                    try
                                    {
                                        Clipboard.SetText(File.ReadAllText(dl.FilePath, Encoding.UTF8));
                                        dl.CopiedToClipboard = true;
                                    }
                                    catch { }
                                }
                                saveGuiSettingsBeforeClose();
                                string version = !string.IsNullOrEmpty(dl.DisplayVersion) ? dl.DisplayVersion : "stable";
                                setStatus("Stable-Rollback gespeichert & in Zwischenablage kopiert: " + FormatChatSafePath(dl.FilePath, false), "#4ADE80");
                                MessageBox.Show(
                                    win,
                                    "Rollback auf " + version + " gespeichert (" + FormatChatSafePath(dl.FilePath, false) + ") & in Zwischenablage kopiert!\n\nIn Streamer.bot: Import → Strg+V → Overwrite Existing → Import.\n\nAlle Einstellungen wurden gespeichert und dieses Fenster wird jetzt automatisch geschlossen, damit der Import in Streamer.bot nicht hängt.",
                                    "Rollback bereit",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                                win.Close();
                            }
                            else
                            {
                                setStatus("Rollback fehlgeschlagen: " + dl.ErrorMessage, "#F87171");
                            }
                        }));
                    }
                    catch { }
                });
            };

            btnUpdOpenFolder.Click += (s, e) =>
            {
                try
                {
                    string dir = GetUpdateOutputDirectory();
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
                catch (Exception ex) { setStatus("Fehler: " + ex.Message, "#F87171"); }
            };

            // --- Tab 4 Events (System & Status) ---
            btnOpenPluginDir.Click += (s, e) =>
            {
                try
                {
                    string dir = GetPluginRootDirectory();
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
                catch (Exception ex) { setStatus("Fehler: " + ex.Message, "#F87171"); }
            };
            btnOpenDataDir.Click += (s, e) =>
            {
                try
                {
                    string dir = GetDataDirectory();
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
                catch (Exception ex) { setStatus("Fehler: " + ex.Message, "#F87171"); }
            };
            btnOpenBackupsDir.Click += (s, e) =>
            {
                try
                {
                    string dir = GetSettingsBackupsDirectory();
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
                catch (Exception ex) { setStatus("Fehler: " + ex.Message, "#F87171"); }
            };
            // --- Bidirectional Live Settings Sync (settings.json Watch) ---
            Func<DateTime> readSettingsWriteUtc = () =>
            {
                try
                {
                    string p = GetSettingsFilePath();
                    return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue;
                }
                catch { return DateTime.MinValue; }
            };
            DateTime lastKnownSettingsWriteUtc = readSettingsWriteUtc();

            btnMigrateLegacy.Click += (s, e) =>
            {
                if (!HasLegacySettings())
                {
                    setStatus("Keine Legacy-Einstellungen in GlobalVars gefunden.", "#F59E0B");
                    return;
                }
                ApplyLegacySettingsTo(settings);
                SaveSettingsWithBackup(settings);
                lastKnownSettingsWriteUtc = readSettingsWriteUtc();
                populateUiFromSettings();
                setStatus("Legacy-Einstellungen erfolgreich nach settings.json migriert.", "#4ADE80");
            };

            // --- Tab 5: Changelog ---
            string activeChangelogMode = string.Equals(settings.UpdateChannel, "dev", StringComparison.OrdinalIgnoreCase) ? "dev" : "releases";
            bool changelogLoadedOnce = false;

            Action<string, bool> loadChangelogAsync = (mode, forceRefresh) =>
            {
                activeChangelogMode = mode;
                btnChangelogDev.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(mode == "dev" ? "#9146FF" : "#2A2A38"));
                btnChangelogReleases.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(mode == "releases" ? "#9146FF" : "#2A2A38"));
                txtChangelogStatus.Text = "Lade GitHub-Verlauf (" + (mode == "dev" ? "Dev-Commits" : "Releases") + ")...";
                spChangelogList.Children.Clear();

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<ChangelogEntry> entries = FetchChangelogEntries(mode, forceRefresh);
                    if (isWindowClosed) return;
                    try
                    {
                        win.Dispatcher.Invoke(new Action(() =>
                        {
                            spChangelogList.Children.Clear();
                            if (entries == null || entries.Count == 0)
                            {
                                txtChangelogStatus.Text = "Keine Einträge gefunden (oder GitHub-Limit erreicht).";
                                return;
                            }
                            txtChangelogStatus.Text = entries.Count + " Einträge geladen (" + (mode == "dev" ? "Dev-Branch" : "GitHub Releases") + ")";
                            foreach (ChangelogEntry entry in entries)
                            {
                                string badgeBg = "#374151";
                                if (entry.BadgeType == "FIX") badgeBg = "#991B1B";
                                else if (entry.BadgeType == "FEAT") badgeBg = "#5B21B6";
                                else if (entry.BadgeType == "IMPROVE") badgeBg = "#1E40AF";
                                else if (entry.BadgeType == "RELEASE") badgeBg = "#065F46";

                                Border card = new Border
                                {
                                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1C1C26")),
                                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2E2E3E")),
                                    BorderThickness = new Thickness(1),
                                    CornerRadius = new CornerRadius(6),
                                    Padding = new Thickness(10, 8, 10, 8),
                                    Margin = new Thickness(0, 0, 0, 8)
                                };

                                DockPanel row = new DockPanel();

                                Border badge = new Border
                                {
                                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeBg)),
                                    CornerRadius = new CornerRadius(4),
                                    Padding = new Thickness(6, 2, 6, 2),
                                    Margin = new Thickness(0, 0, 8, 0),
                                    VerticalAlignment = VerticalAlignment.Center
                                };
                                badge.Child = new TextBlock
                                {
                                    Text = entry.BadgeType,
                                    FontSize = 10,
                                    FontWeight = FontWeights.Bold,
                                    Foreground = Brushes.White
                                };
                                DockPanel.SetDock(badge, Dock.Left);
                                row.Children.Add(badge);

                                if (!string.IsNullOrEmpty(entry.HtmlUrl))
                                {
                                    string linkUrl = entry.HtmlUrl;
                                    Button btnLink = new Button
                                    {
                                        Content = "↗ GitHub",
                                        Padding = new Thickness(8, 2, 8, 2),
                                        FontSize = 11,
                                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2A38")),
                                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C4B5FD")),
                                        BorderThickness = new Thickness(0),
                                        Cursor = System.Windows.Input.Cursors.Hand,
                                        VerticalAlignment = VerticalAlignment.Center,
                                        Margin = new Thickness(8, 0, 0, 0)
                                    };
                                    btnLink.Click += (ls, le) =>
                                    {
                                        try { Process.Start(new ProcessStartInfo { FileName = linkUrl, UseShellExecute = true }); } catch { }
                                    };
                                    DockPanel.SetDock(btnLink, Dock.Right);
                                    row.Children.Add(btnLink);
                                }

                                StackPanel textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                                textStack.Children.Add(new TextBlock
                                {
                                    Text = entry.Title,
                                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F0F0F8")),
                                    FontSize = 12.5,
                                    TextWrapping = TextWrapping.Wrap
                                });
                                textStack.Children.Add(new TextBlock
                                {
                                    Text = entry.ShortRef + "  •  " + entry.DateText,
                                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8A8AA6")),
                                    FontSize = 11,
                                    Margin = new Thickness(0, 2, 0, 0)
                                });
                                row.Children.Add(textStack);

                                card.Child = row;
                                spChangelogList.Children.Add(card);
                            }
                        }));
                    }
                    catch { }
                });
            };

            btnChangelogDev.Click += (s, e) => loadChangelogAsync("dev", false);
            btnChangelogReleases.Click += (s, e) => loadChangelogAsync("releases", false);
            btnChangelogRefresh.Click += (s, e) => loadChangelogAsync(activeChangelogMode, true);

            // --- Navigation Switching ---
            Action<int> selectTab = idx =>
            {
                for (int i = 0; i < tabPanels.Length; i++)
                {
                    bool active = (i == idx);
                    tabPanels[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    navBtns[i].Foreground = new SolidColorBrush(active ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x9A, 0x9A, 0xB0));
                    navBtns[i].Background = active ? new SolidColorBrush(Color.FromRgb(0x22, 0x1D, 0x31)) : Brushes.Transparent;
                    navBtns[i].BorderBrush = active ? new SolidColorBrush(Color.FromRgb(0x91, 0x46, 0xFF)) : Brushes.Transparent;
                    navBtns[i].FontWeight = active ? FontWeights.Bold : FontWeights.Medium;
                }
                if (idx == 4 && !changelogLoadedOnce)
                {
                    changelogLoadedOnce = true;
                    loadChangelogAsync(activeChangelogMode, false);
                }
            };

            for (int i = 0; i < navBtns.Length; i++)
            {
                int target = i;
                navBtns[i].Click += (s, e) =>
                {
                    selectTab(target);
                    if (target == 0) scheduleFluidResize(svTab1Sub0, wpTab1Wrap0);
                };
            }
            selectTab(0);

            // --- 1-Second Live Status DispatcherTimer ---
            Action refreshLiveStatus = () =>
            {
                int ruleCount = 0;
                DateTime cacheTime = DateTime.MinValue;
                string cachedPath = "";
                lock (StateLock)
                {
                    if (_cachedReplacements != null) ruleCount = _cachedReplacements.Count;
                    cacheTime = _lastCacheTime;
                    cachedPath = _cachedFilePath;
                }
                bool active = ruleCount > 0;
                dotLiveBadge.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#22C55E" : "#F59E0B"));
                txtLiveBadge.Text = active ? "BEREIT" : "CACHE LEER";
                txtLiveBadge.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(active ? "#4ADE80" : "#FBBF24"));

                txtSysRulesCount.Text = ruleCount.ToString(CultureInfo.InvariantCulture);
                txtSysCacheTime.Text = cacheTime == DateTime.MinValue ? "Noch nicht geladen" : cacheTime.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                txtSysActiveFile.Text = string.IsNullOrEmpty(cachedPath) ? ResolveFilePath(settings) : cachedPath;
                txtSysSettingsPath.Text = GetSettingsFilePath();
            };

            btnReloadSettings.Click += (s, e) =>
            {
                settings = GetLoadedSettings(forceReload: true);
                lastKnownSettingsWriteUtc = readSettingsWriteUtc();
                ApplySettingsToRuntimeGlobals(settings);
                populateUiFromSettings();
                refreshLiveStatus();
                setStatus("settings.json von Disk neu geladen.", "#22C55E");
            };

            btnOpenGitHub.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("https://github.com/" + GitHubRepoOwner + "/" + GitHubRepoName) { UseShellExecute = true }); }
                catch (Exception ex) { setStatus("Browser konnte nicht geöffnet werden: " + ex.Message, "#EF4444"); }
            };

            liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            liveTimer.Tick += (s, e) =>
            {
                if (isWindowClosed) return;
                DateTime diskWriteUtc = readSettingsWriteUtc();
                if (diskWriteUtc != DateTime.MinValue && diskWriteUtc != lastKnownSettingsWriteUtc)
                {
                    lastKnownSettingsWriteUtc = diskWriteUtc;
                    settings = GetLoadedSettings(forceReload: true);
                    ApplySettingsToRuntimeGlobals(settings);
                    populateUiFromSettings();
                    setStatus("🔄 settings.json extern aktualisiert — live synchronisiert.", "#4ADE80");
                }
                refreshLiveStatus();
            };
            liveTimer.Start();

            // --- Defaults, Save & Close ---
            btnDefaults.Click += (s, e) =>
            {
                MessageBoxResult confirm = MessageBox.Show(
                    win,
                    "Alle Einstellungen auf Standardwerte zurücksetzen?\n\nEin automatisches Backup der aktuellen settings.json wird vorher angelegt und die Standardwerte werden sofort gespeichert.",
                    "Standardwerte wiederherstellen",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;

                settings = new StringReplaceSettings();
                if (SaveSettingsWithBackup(settings))
                {
                    lastKnownSettingsWriteUtc = readSettingsWriteUtc();
                    populateUiFromSettings();
                    refreshLiveStatus();
                    setStatus("↺ Standardwerte gespeichert & live synchronisiert (Backup erstellt).", "#4ADE80");
                }
                else
                {
                    populateUiFromSettings();
                    setStatus("Fehler beim Speichern der Standardwerte!", "#EF4444");
                }
            };

            btnSave.Click += (s, e) =>
            {
                settings.DefaultFilePath = (txtDefaultFilePath.Text ?? "").Trim();
                settings.CollapseWhitespace = chkCollapseWhitespace.IsChecked == true;
                settings.AutoCreateDefaultFile = chkAutoCreateDefaultFile.IsChecked == true;
                if (int.TryParse(txtMaxInputLength.Text, out int maxLen)) settings.MaxInputLength = maxLen;
                if (int.TryParse(txtCacheTtlSeconds.Text, out int ttl)) settings.CacheTtlSeconds = ttl;
                settings.CheckForUpdates = chkCheckForUpdates.IsChecked == true;
                settings.UpdateNotifyChat = chkUpdateNotifyChat.IsChecked == true;
                settings.UpdateChannel = rbChanDev.IsChecked == true ? "dev" : "stable";
                settings.DebugMode = chkDebugMode.IsChecked == true;
                if (cmbLanguage.SelectedItem is ComboBoxItem ci && ci.Tag is string langTag)
                    settings.Language = NormalizeLanguage(langTag);

                if (SaveSettingsWithBackup(settings))
                {
                    lastKnownSettingsWriteUtc = readSettingsWriteUtc();
                    setStatus("Einstellungen gespeichert (Backup erstellt).", "#22C55E");
                }
                else
                {
                    setStatus("Fehler beim Speichern von settings.json!", "#EF4444");
                }
            };

            btnClose.Click += (s, e) => win.Close();

            // Initial population
            populateUiFromSettings();
            runAsyncUpdateCheck(rbChanDev.IsChecked == true ? "dev" : "stable", false);
            if (lstMessages.Items.Count > 0) lstMessages.SelectedIndex = 0;
            refreshLiveStatus();
            setStatus("Bereit • " + FormatChatSafePath(GetSettingsFilePath(), false), "#22C55E");

            win.Show();
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            CPH.LogError($"{LogTag} Settings GUI crashed: {SanitizeLogText(ex.Message)}");
        }
    }

    private class PluginVarDescriptor
    {
        public string Key { get; set; }
        public string Category { get; set; }
        public string Type { get; set; } // "int", "long", "bool", "string"
        public string DefaultValue { get; set; }
        public string Description { get; set; }
        public bool Persisted { get; set; }

        public PluginVarDescriptor(string key, string category, string type, string defaultValue, string description, bool persisted = true)
        {
            Key = key;
            Category = category;
            Type = type;
            DefaultValue = defaultValue;
            Description = description;
            Persisted = persisted;
        }
    }

    private PluginVarDescriptor[] GetKnownPluginVariables()
    {
        return new PluginVarDescriptor[]
        {
            new PluginVarDescriptor(VarLanguage, "Konfiguration", "string", "de", "Gespeicherte Sprache (Legacy / Sync)"),
            new PluginVarDescriptor(VarDefaultFilePath, "Konfiguration", "string", "", "Standard-Pfad zur replacements.txt (Legacy / Sync)"),
            new PluginVarDescriptor(VarCheckForUpdates, "Updater & System", "bool", "true", "Automatische Update-Prüfung aktiv"),
            new PluginVarDescriptor(VarUpdateNotifyChat, "Updater & System", "bool", "true", "Update-Hinweis im Chat senden"),
            new PluginVarDescriptor(VarUpdateChannel, "Updater & System", "string", "dev", "Aktiver Update-Kanal (stable / dev)"),
            new PluginVarDescriptor(VarScriptVersion, "Updater & System", "string", ScriptVersion, "Installierte Script-Version"),
            new PluginVarDescriptor(VarLatestVersion, "Updater & System", "string", "", "Zuletzt ermittelte Zielversion"),
            new PluginVarDescriptor(VarUpdateAvailable, "Updater & System", "string", "false", "Update verfügbar (true / false)"),
            new PluginVarDescriptor(VarLastUpdateCheckIso, "Updater & System", "string", "", "Letzte Update-Prüfung (ISO-8601 UTC)"),
            new PluginVarDescriptor(VarLastManualUpdateIso, "Updater & System", "string", "", "Letzte manuelle Update-Prüfung"),
            new PluginVarDescriptor(VarInstalledDevSha, "Updater & System", "string", "", "Installierter Dev-Commit-SHA"),
            new PluginVarDescriptor(VarLatestDevSha, "Updater & System", "string", "", "Aktuellster Dev-Commit-SHA auf GitHub")
        };
    }

    private string ReadLivePluginVariable(string key, string type, bool persisted)
    {
        if (string.IsNullOrWhiteSpace(key)) return "";
        try
        {
            if (string.Equals(type, "int", StringComparison.OrdinalIgnoreCase))
                return CPH.GetGlobalVar<int>(key, persisted).ToString(CultureInfo.InvariantCulture);
            if (string.Equals(type, "long", StringComparison.OrdinalIgnoreCase))
                return CPH.GetGlobalVar<long>(key, persisted).ToString(CultureInfo.InvariantCulture);
            if (string.Equals(type, "bool", StringComparison.OrdinalIgnoreCase))
                return CPH.GetGlobalVar<bool>(key, persisted) ? "true" : "false";
            object rawObj = CPH.GetGlobalVar<object>(key, persisted);
            return rawObj != null ? rawObj.ToString() : "";
        }
        catch
        {
            return "";
        }
    }

    private bool WriteLivePluginVariable(string key, string type, string rawValue, bool persisted, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(key))
        {
            error = "Variablenname darf nicht leer sein.";
            return false;
        }
        string cleanKey = key.Trim();
        try
        {
            if (string.Equals(type, "int", StringComparison.OrdinalIgnoreCase))
            {
                int parsedInt;
                if (!int.TryParse((rawValue ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedInt))
                {
                    error = "Ungültige Ganzzahl für '" + cleanKey + "'.";
                    return false;
                }
                CPH.SetGlobalVar(cleanKey, parsedInt, persisted);
                return true;
            }
            if (string.Equals(type, "long", StringComparison.OrdinalIgnoreCase))
            {
                long parsedLong;
                if (!long.TryParse((rawValue ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedLong))
                {
                    error = "Ungültige Ganzzahl (long) für '" + cleanKey + "'.";
                    return false;
                }
                CPH.SetGlobalVar(cleanKey, parsedLong, persisted);
                return true;
            }
            if (string.Equals(type, "bool", StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = (rawValue ?? "").Trim();
                bool parsedBool = string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) ||
                                  trimmed == "1" ||
                                  string.Equals(trimmed, "yes", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(trimmed, "on", StringComparison.OrdinalIgnoreCase);
                CPH.SetGlobalVar(cleanKey, parsedBool, persisted);
                return true;
            }
            CPH.SetGlobalVar(cleanKey, rawValue ?? "", persisted);
            return true;
        }
        catch (Exception ex)
        {
            error = SanitizeLogText(ex.Message);
            return false;
        }
    }

    private static string GetSettingsWindowXaml()
    {
        return @"<Window xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
        xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
        Title=""String Replace Settings""
        Width=""980"" Height=""710"" MinWidth=""860"" MinHeight=""620""
        WindowStartupLocation=""CenterScreen""
        Background=""#1C1C23"" Foreground=""#F0F0F8"" FontFamily=""Segoe UI"" FontSize=""13""
        UseLayoutRounding=""True"" SnapsToDevicePixels=""True"">
  <Window.Resources>
    <SolidColorBrush x:Key=""BgWindow"" Color=""#1C1C23""/>
    <SolidColorBrush x:Key=""BgHeader"" Color=""#16161C""/>
    <SolidColorBrush x:Key=""BgNav"" Color=""#191920""/>
    <SolidColorBrush x:Key=""BgCard"" Color=""#23232D""/>
    <SolidColorBrush x:Key=""BgInput"" Color=""#17171E""/>
    <SolidColorBrush x:Key=""BorderCard"" Color=""#323242""/>
    <SolidColorBrush x:Key=""BorderInput"" Color=""#3A3A4C""/>
    <SolidColorBrush x:Key=""AccentPurple"" Color=""#9146FF""/>
    <SolidColorBrush x:Key=""AccentPurpleHover"" Color=""#A970FF""/>
    <SolidColorBrush x:Key=""TextPrimary"" Color=""#F0F0F8""/>
    <SolidColorBrush x:Key=""TextMuted"" Color=""#9A9AB0""/>

    <Style TargetType=""ScrollBar"">
      <Setter Property=""Width"" Value=""8""/>
      <Setter Property=""MinWidth"" Value=""8""/>
      <Setter Property=""Background"" Value=""#15151C""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""ScrollBar"">
            <Border Background=""#15151C"" CornerRadius=""4"" Margin=""2,0,0,0"">
              <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType=""Thumb"">
                        <Border x:Name=""thumbBd"" Background=""#3A3A4E"" CornerRadius=""4""/>
                        <ControlTemplate.Triggers>
                          <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""thumbBd"" Property=""Background"" Value=""#9146FF""/>
                          </Trigger>
                        </ControlTemplate.Triggers>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""CardStyle"" TargetType=""Border"">
      <Setter Property=""Background"" Value=""{StaticResource BgCard}""/>
      <Setter Property=""BorderBrush"" Value=""{StaticResource BorderCard}""/>
      <Setter Property=""BorderThickness"" Value=""1""/>
      <Setter Property=""CornerRadius"" Value=""8""/>
      <Setter Property=""Padding"" Value=""16""/>
      <Setter Property=""Margin"" Value=""0,0,0,14""/>
    </Style>

    <Style x:Key=""SectionTitle"" TargetType=""TextBlock"">
      <Setter Property=""FontSize"" Value=""12""/>
      <Setter Property=""FontWeight"" Value=""Bold""/>
      <Setter Property=""Foreground"" Value=""#C4B5FD""/>
      <Setter Property=""Margin"" Value=""0,0,0,10""/>
    </Style>

    <Style TargetType=""TextBox"">
      <Setter Property=""Background"" Value=""{StaticResource BgInput}""/>
      <Setter Property=""Foreground"" Value=""{StaticResource TextPrimary}""/>
      <Setter Property=""BorderBrush"" Value=""{StaticResource BorderInput}""/>
      <Setter Property=""BorderThickness"" Value=""1""/>
      <Setter Property=""Padding"" Value=""8,6""/>
      <Setter Property=""VerticalContentAlignment"" Value=""Center""/>
      <Setter Property=""CaretBrush"" Value=""#A970FF""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""TextBox"">
            <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""5"">
              <ScrollViewer x:Name=""PART_ContentHost"" Margin=""2""/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsKeyboardFocused"" Value=""True"">
                <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#9146FF""/>
              </Trigger>
              <Trigger Property=""IsEnabled"" Value=""False"">
                <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""DarkButton"" TargetType=""Button"">
      <Setter Property=""Background"" Value=""#272733""/>
      <Setter Property=""Foreground"" Value=""#E8E8F4""/>
      <Setter Property=""BorderBrush"" Value=""#3C3C4E""/>
      <Setter Property=""BorderThickness"" Value=""1""/>
      <Setter Property=""Padding"" Value=""14,7""/>
      <Setter Property=""FontWeight"" Value=""SemiBold""/>
      <Setter Property=""FontSize"" Value=""12.5""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""Button"">
            <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
              <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsMouseOver"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Background"" Value=""#333344""/>
              </Trigger>
              <Trigger Property=""IsPressed"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.85""/>
              </Trigger>
              <Trigger Property=""IsEnabled"" Value=""False"">
                <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""PrimaryButton"" TargetType=""Button"" BasedOn=""{StaticResource DarkButton}"">
      <Setter Property=""Background"" Value=""#9146FF""/>
      <Setter Property=""BorderBrush"" Value=""#A970FF""/>
      <Setter Property=""Foreground"" Value=""#FFFFFF""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""Button"">
            <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""1"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
              <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsMouseOver"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Background"" Value=""#A970FF""/>
              </Trigger>
              <Trigger Property=""IsPressed"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Background"" Value=""#772CE8""/>
              </Trigger>
              <Trigger Property=""IsEnabled"" Value=""False"">
                <Setter TargetName=""bd"" Property=""Opacity"" Value=""0.45""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""AmberButton"" TargetType=""Button"" BasedOn=""{StaticResource DarkButton}"">
      <Setter Property=""Background"" Value=""#2E2414""/>
      <Setter Property=""BorderBrush"" Value=""#F59E0B""/>
      <Setter Property=""Foreground"" Value=""#FCD34D""/>
    </Style>

    <Style x:Key=""NavButton"" TargetType=""Button"">
      <Setter Property=""Background"" Value=""Transparent""/>
      <Setter Property=""Foreground"" Value=""#9A9AB0""/>
      <Setter Property=""BorderThickness"" Value=""0,0,0,2""/>
      <Setter Property=""BorderBrush"" Value=""Transparent""/>
      <Setter Property=""Padding"" Value=""13,10""/>
      <Setter Property=""FontSize"" Value=""12.5""/>
      <Setter Property=""FontWeight"" Value=""Medium""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""Button"">
            <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" Padding=""{TemplateBinding Padding}"">
              <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsMouseOver"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Background"" Value=""#22222C""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType=""CheckBox"">
      <Setter Property=""Foreground"" Value=""#F0F0F8""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""CheckBox"">
            <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
              <Border x:Name=""box"" Width=""18"" Height=""18"" CornerRadius=""4"" Background=""#17171E"" BorderBrush=""#4A4A62"" BorderThickness=""1.5"" Margin=""0,0,8,0"">
                <TextBlock x:Name=""chk"" Text=""✓"" Foreground=""White"" FontWeight=""Bold"" FontSize=""12"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" Visibility=""Collapsed""/>
              </Border>
              <ContentPresenter VerticalAlignment=""Center""/>
            </StackPanel>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsChecked"" Value=""True"">
                <Setter TargetName=""box"" Property=""Background"" Value=""#9146FF""/>
                <Setter TargetName=""box"" Property=""BorderBrush"" Value=""#A970FF""/>
                <Setter TargetName=""chk"" Property=""Visibility"" Value=""Visible""/>
              </Trigger>
              <Trigger Property=""IsMouseOver"" Value=""True"">
                <Setter TargetName=""box"" Property=""BorderBrush"" Value=""#A970FF""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType=""RadioButton"">
      <Setter Property=""Foreground"" Value=""#F0F0F8""/>
      <Setter Property=""FontSize"" Value=""13""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""RadioButton"">
            <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
              <Border x:Name=""outer"" Width=""16"" Height=""16"" CornerRadius=""8"" Background=""#16161D"" BorderBrush=""#6A6A84"" BorderThickness=""2"" Margin=""0,0,9,0"" VerticalAlignment=""Center"">
                <Ellipse x:Name=""dot"" Width=""7"" Height=""7"" Fill=""#A970FF"" Visibility=""Collapsed""/>
              </Border>
              <ContentPresenter VerticalAlignment=""Center""/>
            </StackPanel>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsChecked"" Value=""True"">
                <Setter TargetName=""outer"" Property=""BorderBrush"" Value=""#A970FF""/>
                <Setter TargetName=""dot"" Property=""Visibility"" Value=""Visible""/>
              </Trigger>
              <Trigger Property=""IsMouseOver"" Value=""True"">
                <Setter TargetName=""outer"" Property=""BorderBrush"" Value=""#A970FF""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""DarkComboBox"" TargetType=""ComboBox"">
      <Setter Property=""Background"" Value=""#17171E""/>
      <Setter Property=""Foreground"" Value=""#F0F0F8""/>
      <Setter Property=""BorderBrush"" Value=""#3A3A4C""/>
      <Setter Property=""BorderThickness"" Value=""1""/>
      <Setter Property=""Padding"" Value=""10,5""/>
      <Setter Property=""MinHeight"" Value=""32""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""ComboBox"">
            <Grid MinHeight=""32"">
              <ToggleButton x:Name=""ToggleButton"" Focusable=""False"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" IsChecked=""{Binding Path=IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"" ClickMode=""Press"">
                <ToggleButton.Template>
                  <ControlTemplate TargetType=""ToggleButton"">
                    <Border x:Name=""bd"" MinHeight=""30"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""5"">
                      <Grid>
                        <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""28""/></Grid.ColumnDefinitions>
                        <TextBlock Grid.Column=""1"" Text=""▾"" Foreground=""#A8A8C0"" HorizontalAlignment=""Center"" VerticalAlignment=""Center"" FontSize=""12""/>
                      </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                      <Trigger Property=""IsMouseOver"" Value=""True"">
                        <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#9146FF""/>
                      </Trigger>
                      <Trigger Property=""IsChecked"" Value=""True"">
                        <Setter TargetName=""bd"" Property=""BorderBrush"" Value=""#9146FF""/>
                      </Trigger>
                    </ControlTemplate.Triggers>
                  </ControlTemplate>
                </ToggleButton.Template>
              </ToggleButton>
              <ContentPresenter x:Name=""ContentSite"" IsHitTestVisible=""False"" Content=""{TemplateBinding SelectionBoxItem}"" ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}"" Margin=""10,4,26,4"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
              <Popup x:Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}"" AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Slide"">
                <Border MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""240"" Background=""#1C1C23"" BorderBrush=""#52526B"" BorderThickness=""1"" CornerRadius=""6"" Margin=""0,2,0,0"" Padding=""2"">
                  <ScrollViewer VerticalScrollBarVisibility=""Auto"">
                    <ItemsPresenter/>
                  </ScrollViewer>
                </Border>
              </Popup>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType=""ComboBox"" BasedOn=""{StaticResource DarkComboBox}""/>

    <Style TargetType=""ComboBoxItem"">
      <Setter Property=""Foreground"" Value=""#F0F0F8""/>
      <Setter Property=""Background"" Value=""#1C1C23""/>
      <Setter Property=""Padding"" Value=""10,6""/>
      <Setter Property=""Cursor"" Value=""Hand""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""ComboBoxItem"">
            <Border x:Name=""bd"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"">
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsHighlighted"" Value=""True""><Setter TargetName=""bd"" Property=""Background"" Value=""#3A285C""/></Trigger>
              <Trigger Property=""IsSelected"" Value=""True""><Setter TargetName=""bd"" Property=""Background"" Value=""#4D3182""/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType=""ListBoxItem"">
      <Setter Property=""Foreground"" Value=""#D0D0E4""/>
      <Setter Property=""Padding"" Value=""8,6""/>
      <Setter Property=""Template"">
        <Setter.Value>
          <ControlTemplate TargetType=""ListBoxItem"">
            <Border x:Name=""bd"" Background=""Transparent"" CornerRadius=""4"" Padding=""{TemplateBinding Padding}"" Margin=""2,1"">
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""bd"" Property=""Background"" Value=""#252534""/></Trigger>
              <Trigger Property=""IsSelected"" Value=""True"">
                <Setter TargetName=""bd"" Property=""Background"" Value=""#2D2147""/>
                <Setter Property=""Foreground"" Value=""White""/>
                <Setter Property=""FontWeight"" Value=""SemiBold""/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key=""GreenButton"" TargetType=""Button"" BasedOn=""{StaticResource DarkButton}"">
      <Setter Property=""Background"" Value=""#143222""/>
      <Setter Property=""BorderBrush"" Value=""#22C55E""/>
      <Setter Property=""Foreground"" Value=""#86EFAC""/>
    </Style>

    <Style x:Key=""DangerButton"" TargetType=""Button"" BasedOn=""{StaticResource DarkButton}"">
      <Setter Property=""Background"" Value=""#331A1D""/>
      <Setter Property=""BorderBrush"" Value=""#EF4444""/>
      <Setter Property=""Foreground"" Value=""#FCA5A5""/>
    </Style>

    <Style x:Key=""HintStyle"" TargetType=""TextBlock"">
      <Setter Property=""Foreground"" Value=""#9A9AB0""/>
      <Setter Property=""FontSize"" Value=""11""/>
      <Setter Property=""TextWrapping"" Value=""Wrap""/>
    </Style>
  </Window.Resources>

  <DockPanel LastChildFill=""True"">
    <!-- HEADER -->
    <Border DockPanel.Dock=""Top"" Background=""{StaticResource BgHeader}"" BorderBrush=""#323242"" BorderThickness=""0,0,0,1"" Padding=""18,10"">
      <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
        <TextBlock Text=""🔄 String Replace Settings"" FontSize=""15"" FontWeight=""Bold"" Foreground=""#F5F5FF"" VerticalAlignment=""Center""/>
        <Border Background=""#2E2248"" BorderBrush=""#6B3FA0"" BorderThickness=""1"" CornerRadius=""10"" Padding=""9,2"" Margin=""12,0,0,0"" VerticalAlignment=""Center"">
          <TextBlock x:Name=""TxtHeaderVersion"" Text=""v2.0.0-dev"" Foreground=""#C49BFF"" FontSize=""11"" FontWeight=""Bold""/>
        </Border>
        <Border x:Name=""BdChanBadge"" Background=""#3A2B12"" BorderBrush=""#B47409"" BorderThickness=""1"" CornerRadius=""10"" Padding=""9,2"" Margin=""8,0,0,0"" VerticalAlignment=""Center"">
          <TextBlock x:Name=""TxtChanBadge"" Text=""CHANNEL: DEV"" Foreground=""#FBBF24"" FontSize=""11"" FontWeight=""Bold""/>
        </Border>
      </StackPanel>
    </Border>

    <!-- TOP NAVIGATION -->
    <Border DockPanel.Dock=""Top"" Background=""{StaticResource BgNav}"" BorderBrush=""#323242"" BorderThickness=""0,0,0,1"" Padding=""12,0"">
      <StackPanel Orientation=""Horizontal"">
        <Button x:Name=""NavBtn0"" Content=""1. Regeln &amp; Datei"" Style=""{StaticResource NavButton}""/>
        <Button x:Name=""NavBtn1"" Content=""2. Sprache &amp; Texte"" Style=""{StaticResource NavButton}""/>
        <Button x:Name=""NavBtn2"" Content=""3. Update &amp; Kanal"" Style=""{StaticResource NavButton}""/>
        <Button x:Name=""NavBtn3"" Content=""4. System &amp; Status"" Style=""{StaticResource NavButton}""/>
        <Button x:Name=""NavBtn4"" Content=""5. Changelog"" Style=""{StaticResource NavButton}""/>
      </StackPanel>
    </Border>

    <!-- FOOTER -->
    <Border DockPanel.Dock=""Bottom"" Background=""{StaticResource BgHeader}"" BorderBrush=""#323242"" BorderThickness=""0,1,0,0"" Padding=""18,10"">
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width=""*""/>
          <ColumnDefinition Width=""Auto""/>
        </Grid.ColumnDefinitions>
        <StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center"">
          <Ellipse x:Name=""EllStatusDot"" Width=""8"" Height=""8"" Fill=""#22C55E"" Margin=""0,0,8,0""/>
          <TextBlock x:Name=""TxtFooterStatus"" Text=""Bereit."" Foreground=""{StaticResource TextMuted}"" FontSize=""12"" VerticalAlignment=""Center""/>
        </StackPanel>
        <StackPanel Grid.Column=""1"" Orientation=""Horizontal"">
          <Button x:Name=""BtnDefaults"" Content=""↺ Standardwerte"" Style=""{StaticResource DarkButton}"" Margin=""0,0,8,0"" MinWidth=""125""/>
          <Button x:Name=""BtnSave"" Content=""💾 Speichern"" Style=""{StaticResource PrimaryButton}"" Margin=""0,0,8,0"" MinWidth=""125""/>
          <Button x:Name=""BtnClose"" Content=""Schließen"" Style=""{StaticResource DarkButton}""/>
        </StackPanel>
      </Grid>
    </Border>

    <!-- MAIN CONTENT -->
    <Grid Margin=""18,16"">
      <!-- TAB 1: REGELN & DATEI -->
      <Grid x:Name=""PanelRules"" Visibility=""Visible"">
        <Grid.RowDefinitions>
          <RowDefinition Height=""Auto""/>
          <RowDefinition Height=""12""/>
          <RowDefinition Height=""*""/>
        </Grid.RowDefinitions>

        <Border Grid.Row=""0"" Style=""{StaticResource CardStyle}"" Padding=""12,8"" Margin=""0"">
          <WrapPanel>
            <Button x:Name=""Tab1SubBtn0"" Content=""⚙️ Allgemein"" Style=""{StaticResource DarkButton}"" Margin=""0,0,8,0"" Padding=""14,6""/>
            <Button x:Name=""Tab1SubBtn1"" Content=""🔧 Erweitert (Variablen)"" Style=""{StaticResource DarkButton}"" Padding=""14,6""/>
          </WrapPanel>
        </Border>

        <!-- TAB 1 SUBMENÜ 0: ALLGEMEIN (100%-FLUID-KACHEL-LAYOUT) -->
        <ScrollViewer x:Name=""Tab1SubPanel0"" Grid.Row=""2"" Visibility=""Visible"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"">
          <WrapPanel x:Name=""Tab1Wrap0"">
            <Border Style=""{StaticResource CardStyle}"" VerticalAlignment=""Top"">
              <StackPanel>
                <TextBlock Text=""📂 STANDARD-REGELDATEI &amp; VERARBEITUNG"" Style=""{StaticResource SectionTitle}""/>
                <TextBlock Text=""Standard-Dateipfad (leer = plugins\sbot_stringreplace\data\replacements.txt):"" Foreground=""#9A9AB0"" FontSize=""12"" TextWrapping=""Wrap"" Margin=""0,0,0,4""/>
                <DockPanel Margin=""0,0,0,12"">
                  <Button x:Name=""BtnReloadCache"" DockPanel.Dock=""Right"" Content=""🔄 Cache"" Style=""{StaticResource DarkButton}"" Padding=""10,6"" Margin=""6,0,0,0""/>
                  <Button x:Name=""BtnOpenReplacementsFile"" DockPanel.Dock=""Right"" Content=""📄 Öffnen"" Style=""{StaticResource DarkButton}"" Padding=""10,6"" Margin=""6,0,0,0""/>
                  <TextBox x:Name=""TxtDefaultFilePath""/>
                </DockPanel>
                <Grid Margin=""0,0,0,10"">
                  <Grid.ColumnDefinitions>
                    <ColumnDefinition Width=""*""/>
                    <ColumnDefinition Width=""12""/>
                    <ColumnDefinition Width=""*""/>
                  </Grid.ColumnDefinitions>
                  <StackPanel Grid.Column=""0"">
                    <TextBlock Text=""Max. Eingabelänge (Zeichen):"" Foreground=""#9A9AB0"" FontSize=""12"" Margin=""0,0,0,4""/>
                    <TextBox x:Name=""TxtMaxInputLength""/>
                  </StackPanel>
                  <StackPanel Grid.Column=""2"">
                    <TextBlock Text=""Cache-TTL (Sekunden):"" Foreground=""#9A9AB0"" FontSize=""12"" Margin=""0,0,0,4""/>
                    <TextBox x:Name=""TxtCacheTtlSeconds""/>
                  </StackPanel>
                </Grid>
                <CheckBox x:Name=""ChkCollapseWhitespace"" Margin=""0,4,0,8"">
                  <TextBlock Text=""Mehrfache Leerzeichen automatisch auf ein einzelnes Leerzeichen bereinigen"" TextWrapping=""Wrap""/>
                </CheckBox>
                <CheckBox x:Name=""ChkAutoCreateDefaultFile"">
                  <TextBlock Text=""Standard-replacements.txt automatisch anlegen, falls nicht vorhanden"" TextWrapping=""Wrap""/>
                </CheckBox>
              </StackPanel>
            </Border>

            <Border Style=""{StaticResource CardStyle}"" VerticalAlignment=""Top"">
              <StackPanel>
                <DockPanel Margin=""0,0,0,8"">
                  <TextBlock x:Name=""TxtRulesCount"" DockPanel.Dock=""Right"" Text=""0 aktive Regeln"" Foreground=""#4ADE80"" FontSize=""12"" VerticalAlignment=""Center""/>
                  <TextBlock Text=""📝 REGEL-EDITOR (replacements.txt)"" Style=""{StaticResource SectionTitle}"" Margin=""0""/>
                </DockPanel>
                <TextBox x:Name=""TxtRulesEditor"" AcceptsReturn=""True"" VerticalContentAlignment=""Top"" Height=""170"" FontFamily=""Consolas"" FontSize=""12"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Auto"" TextWrapping=""NoWrap"" Margin=""0,0,0,10""/>
                <StackPanel Orientation=""Horizontal"">
                  <Button x:Name=""BtnSaveRules"" Content=""💾 Regeln speichern"" Style=""{StaticResource PrimaryButton}"" Margin=""0,0,8,0""/>
                  <Button x:Name=""BtnReloadRulesEditor"" Content=""🔄 Neu laden"" Style=""{StaticResource DarkButton}""/>
                </StackPanel>
              </StackPanel>
            </Border>

            <Border Style=""{StaticResource CardStyle}"" VerticalAlignment=""Top"">
              <StackPanel>
                <TextBlock Text=""🧪 SCHNELL-TEST (LIVE-SANDBOX)"" Style=""{StaticResource SectionTitle}""/>
                <TextBlock Text=""Eingabetext gegen aktive Regeln testen:"" Foreground=""#9A9AB0"" FontSize=""12"" Margin=""0,0,0,4""/>
                <DockPanel Margin=""0,0,0,8"">
                  <Button x:Name=""BtnRunTest"" DockPanel.Dock=""Right"" Content=""▶️ Testen"" Style=""{StaticResource PrimaryButton}"" Margin=""8,0,0,0""/>
                  <TextBox x:Name=""TxtTestInput"" Text=""Hallo   Welt! Test-Text...""/>
                </DockPanel>
                <TextBlock Text=""Ergebnis (%cleanedText%):"" Foreground=""#9A9AB0"" FontSize=""12"" Margin=""0,0,0,4""/>
                <TextBox x:Name=""TxtTestOutput"" IsReadOnly=""True"" Foreground=""#4ADE80""/>
              </StackPanel>
            </Border>
          </WrapPanel>
        </ScrollViewer>
        <!-- TAB 1 SUBMENÜ 1: ERWEITERT (LIVE-VARIABLEN-EDITOR) -->
        <Grid x:Name=""Tab1SubPanel1"" Grid.Row=""2"" Visibility=""Collapsed"">
          <Grid.RowDefinitions>
            <RowDefinition Height=""Auto""/>
            <RowDefinition Height=""10""/>
            <RowDefinition Height=""*""/>
          </Grid.RowDefinitions>

          <Border Grid.Row=""0"" Style=""{StaticResource CardStyle}"" Padding=""12,8"" Margin=""0"">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width=""185""/>
                <ColumnDefinition Width=""8""/>
                <ColumnDefinition Width=""*""/>
                <ColumnDefinition Width=""8""/>
                <ColumnDefinition Width=""Auto""/>
              </Grid.ColumnDefinitions>
              <ComboBox x:Name=""CmbVarCat"" Grid.Column=""0"" Style=""{StaticResource DarkComboBox}""/>
              <TextBox x:Name=""TxtVarSearch"" Grid.Column=""2"" ToolTip=""Nach Variablenname oder Beschreibung filtern""/>
              <Button x:Name=""BtnVarReload"" Grid.Column=""4"" Content=""🔄 Live laden"" Style=""{StaticResource PrimaryButton}"" Padding=""12,5""/>
            </Grid>
          </Border>

          <Grid Grid.Row=""2"">
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width=""*""/>
              <ColumnDefinition Width=""14""/>
              <ColumnDefinition Width=""380""/>
            </Grid.ColumnDefinitions>

            <Border Grid.Column=""0"" Style=""{StaticResource CardStyle}"" Padding=""12,10"">
              <DockPanel LastChildFill=""True"">
                <TextBlock DockPanel.Dock=""Top"" Text=""📋 STREAMER.BOT GLOBAL VARIABLES (LIVE)"" Style=""{StaticResource SectionTitle}""/>
                <ListBox x:Name=""ListPluginVars"" Background=""#16161D"" BorderBrush=""#323242"" Foreground=""#ECECF4"" FontFamily=""Consolas"" FontSize=""12""/>
              </DockPanel>
            </Border>

            <Border Grid.Column=""2"" Style=""{StaticResource CardStyle}"" Padding=""12,10"">
              <DockPanel LastChildFill=""False"">
                <StackPanel DockPanel.Dock=""Top"">
                  <TextBlock Text=""✏️ WERT KORRIGIEREN / LIVE SETZEN"" Style=""{StaticResource SectionTitle}""/>
                  <Border Height=""1"" Background=""#30303E"" Margin=""0,0,0,10""/>

                  <TextBlock x:Name=""TxtVarSelKey"" Text=""—"" FontFamily=""Consolas"" FontSize=""13.5"" FontWeight=""Bold"" Foreground=""#C49BFF""/>
                  <TextBlock x:Name=""TxtVarSelDesc"" Text=""Wähle links eine Variable aus."" Style=""{StaticResource HintStyle}"" Margin=""0,2,0,10""/>

                  <!-- INT / LONG EDITOR -->
                  <StackPanel x:Name=""PnlVarEditInt"" Visibility=""Collapsed"" Margin=""0,0,0,10"">
                    <TextBlock Text=""Ganzzahl-Wert:"" Style=""{StaticResource HintStyle}"" Margin=""0,0,0,4""/>
                    <TextBox x:Name=""TxtVarIntVal"" FontFamily=""Consolas"" FontSize=""13""/>
                    <WrapPanel Margin=""0,6,0,0"">
                      <Button x:Name=""BtnVarMinus10"" Content=""-10"" Style=""{StaticResource DarkButton}"" Padding=""8,3"" Margin=""0,0,5,0""/>
                      <Button x:Name=""BtnVarMinus1"" Content=""-1"" Style=""{StaticResource DarkButton}"" Padding=""8,3"" Margin=""0,0,5,0""/>
                      <Button x:Name=""BtnVarPlus1"" Content=""+1"" Style=""{StaticResource DarkButton}"" Padding=""8,3"" Margin=""0,0,5,0""/>
                      <Button x:Name=""BtnVarPlus10"" Content=""+10"" Style=""{StaticResource DarkButton}"" Padding=""8,3"" Margin=""0,0,5,0""/>
                      <Button x:Name=""BtnVarZero"" Content=""= 0"" Style=""{StaticResource DarkButton}"" Padding=""8,3""/>
                    </WrapPanel>
                  </StackPanel>

                  <!-- BOOL EDITOR -->
                  <StackPanel x:Name=""PnlVarEditBool"" Visibility=""Collapsed"" Margin=""0,0,0,10"">
                    <TextBlock Text=""Status (Boolean):"" Style=""{StaticResource HintStyle}"" Margin=""0,0,0,6""/>
                    <Grid>
                      <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""8""/><ColumnDefinition Width=""*""/></Grid.ColumnDefinitions>
                      <Button x:Name=""BtnVarBoolTrue"" Grid.Column=""0"" Content=""🟢 true"" Style=""{StaticResource GreenButton}"" Padding=""8,6""/>
                      <Button x:Name=""BtnVarBoolFalse"" Grid.Column=""2"" Content=""🔴 false"" Style=""{StaticResource DangerButton}"" Padding=""8,6""/>
                    </Grid>
                  </StackPanel>

                  <!-- STRING EDITOR -->
                  <StackPanel x:Name=""PnlVarEditStr"" Visibility=""Visible"" Margin=""0,0,0,10"">
                    <TextBlock Text=""Text-Wert:"" Style=""{StaticResource HintStyle}"" Margin=""0,0,0,4""/>
                    <TextBox x:Name=""TxtVarStrVal"" FontFamily=""Consolas"" AcceptsReturn=""True"" TextWrapping=""Wrap"" Height=""66"" VerticalContentAlignment=""Top""/>
                  </StackPanel>

                  <Grid Margin=""0,2,0,0"">
                    <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""6""/><ColumnDefinition Width=""Auto""/><ColumnDefinition Width=""6""/><ColumnDefinition Width=""Auto""/></Grid.ColumnDefinitions>
                    <Button x:Name=""BtnVarApply"" Grid.Column=""0"" Content=""✅ Live setzen"" Style=""{StaticResource GreenButton}"" Padding=""10,6""/>
                    <Button x:Name=""BtnVarReset"" Grid.Column=""2"" Content=""↺ Standard"" Style=""{StaticResource DarkButton}"" Padding=""10,6""/>
                    <Button x:Name=""BtnVarUnset"" Grid.Column=""4"" Content=""🗑️"" Style=""{StaticResource DangerButton}"" Padding=""10,6"" ToolTip=""Variable in Streamer.bot löschen (Unset)""/>
                  </Grid>
                </StackPanel>

                <!-- FREIE VARIABLE -->
                <Border DockPanel.Dock=""Bottom"" Background=""#17171E"" BorderBrush=""#323242"" BorderThickness=""1"" CornerRadius=""6"" Padding=""10,8"">
                  <StackPanel>
                    <TextBlock Text=""➕ Freie Global-Variable setzen"" FontWeight=""Bold"" FontSize=""11.5"" Foreground=""#C4C4DC"" Margin=""0,0,0,6""/>
                    <Grid Margin=""0,0,0,6"">
                      <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""6""/><ColumnDefinition Width=""82""/></Grid.ColumnDefinitions>
                      <TextBox x:Name=""TxtCustomVarKey"" Grid.Column=""0"" FontFamily=""Consolas"" ToolTip=""Variablenname (z. B. sbot_stringreplace_custom)""/>
                      <ComboBox x:Name=""CmbCustomVarType"" Grid.Column=""2"" Style=""{StaticResource DarkComboBox}""/>
                    </Grid>
                    <Grid>
                      <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""6""/><ColumnDefinition Width=""Auto""/></Grid.ColumnDefinitions>
                      <TextBox x:Name=""TxtCustomVarVal"" Grid.Column=""0"" FontFamily=""Consolas""/>
                      <Button x:Name=""BtnCustomVarApply"" Grid.Column=""2"" Content=""Setzen"" Style=""{StaticResource PrimaryButton}"" Padding=""10,4""/>
                    </Grid>
                  </StackPanel>
                </Border>
              </DockPanel>
            </Border>
          </Grid>
        </Grid>
      </Grid>

      <!-- TAB 2: SPRACHE & TEXTE -->
      <ScrollViewer x:Name=""PanelLang"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"" Visibility=""Collapsed"">
        <StackPanel>
          <Border Style=""{StaticResource CardStyle}"">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width=""*""/>
                <ColumnDefinition Width=""14""/>
                <ColumnDefinition Width=""*""/>
              </Grid.ColumnDefinitions>
              <StackPanel Grid.Column=""0"">
                <TextBlock Text=""🌍 AKTIVE SPRACHE"" Style=""{StaticResource SectionTitle}""/>
                <ComboBox x:Name=""CmbLanguage"" Style=""{StaticResource DarkComboBox}"">
                  <ComboBoxItem Tag=""de"" Content=""🇩🇪 Deutsch (de)""/>
                  <ComboBoxItem Tag=""en"" Content=""🇬🇧 English (en)""/>
                  <ComboBoxItem Tag=""es"" Content=""🇪🇸 Español (es)""/>
                  <ComboBoxItem Tag=""fr"" Content=""🇫🇷 Français (fr)""/>
                  <ComboBoxItem Tag=""pt-br"" Content=""🇧🇷 Português (pt-br)""/>
                  <ComboBoxItem Tag=""tr"" Content=""🇹🇷 Türkçe (tr)""/>
                  <ComboBoxItem Tag=""nl"" Content=""🇳🇱 Nederlands (nl)""/>
                  <ComboBoxItem Tag=""pl"" Content=""🇵🇱 Polski (pl)""/>
                  <ComboBoxItem Tag=""custom"" Content=""✏️ Benutzerdefiniert (custom)""/>
                </ComboBox>
              </StackPanel>
              <StackPanel Grid.Column=""2"">
                <TextBlock Text=""📋 VORLAGE IN CUSTOM KOPIEREN"" Style=""{StaticResource SectionTitle}""/>
                <DockPanel>
                  <Button x:Name=""BtnCopyTemplate"" DockPanel.Dock=""Right"" Content=""Übernehmen"" Style=""{StaticResource DarkButton}"" Margin=""8,0,0,0""/>
                  <ComboBox x:Name=""CmbTemplateLang"" Style=""{StaticResource DarkComboBox}"">
                    <ComboBoxItem Tag=""de"" Content=""Deutsch (de)""/>
                    <ComboBoxItem Tag=""en"" Content=""English (en)""/>
                    <ComboBoxItem Tag=""es"" Content=""Español (es)""/>
                    <ComboBoxItem Tag=""fr"" Content=""Français (fr)""/>
                    <ComboBoxItem Tag=""pt-br"" Content=""Português (pt-br)""/>
                    <ComboBoxItem Tag=""tr"" Content=""Türkçe (tr)""/>
                    <ComboBoxItem Tag=""nl"" Content=""Nederlands (nl)""/>
                    <ComboBoxItem Tag=""pl"" Content=""Polski (pl)""/>
                  </ComboBox>
                </DockPanel>
              </StackPanel>
            </Grid>
          </Border>

          <Border Style=""{StaticResource CardStyle}"">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width=""240""/>
                <ColumnDefinition Width=""14""/>
                <ColumnDefinition Width=""*""/>
              </Grid.ColumnDefinitions>
              <StackPanel Grid.Column=""0"">
                <TextBlock Text=""💬 NACHRICHTEN"" Style=""{StaticResource SectionTitle}""/>
                <ListBox x:Name=""LstMessages"" Background=""#17171E"" BorderBrush=""#323242"" Height=""240""/>
              </StackPanel>
              <StackPanel Grid.Column=""2"">
                <DockPanel Margin=""0,0,0,6"">
                  <Button x:Name=""BtnResetMessage"" DockPanel.Dock=""Right"" Content=""↺ Standard"" Style=""{StaticResource DarkButton}"" Padding=""8,3"" FontSize=""11""/>
                  <TextBlock Text=""✏️ TEXT BEARBEITEN (NUR BEI CUSTOM)"" Style=""{StaticResource SectionTitle}"" Margin=""0"" VerticalAlignment=""Center""/>
                </DockPanel>
                <WrapPanel x:Name=""WrapTokens"" Margin=""0,0,0,6""/>
                <TextBox x:Name=""TxtMessageEdit"" AcceptsReturn=""True"" VerticalContentAlignment=""Top"" TextWrapping=""Wrap"" Height=""90"" Margin=""0,0,0,10""/>
                <TextBlock Text=""👁️ LIVE-CHAT-VORSCHAU"" Foreground=""#9A9AB0"" FontSize=""11"" FontWeight=""Bold"" Margin=""0,0,0,4""/>
                <Border Background=""#14141B"" BorderBrush=""#2E2E3E"" BorderThickness=""1"" CornerRadius=""6"" Padding=""10,8"">
                  <TextBlock x:Name=""TxtMessagePreview"" TextWrapping=""Wrap"" Foreground=""#E2E2F0"" FontSize=""12.5""/>
                </Border>
              </StackPanel>
            </Grid>
          </Border>
        </StackPanel>
      </ScrollViewer>

      <!-- TAB 3: UPDATE & KANAL (EXAKTES 2-SPALTEN-EINHEITSLAYOUT) -->
      <ScrollViewer x:Name=""PanelUpdate"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"" Visibility=""Collapsed"">
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width=""*""/>
            <ColumnDefinition Width=""16""/>
            <ColumnDefinition Width=""*""/>
          </Grid.ColumnDefinitions>

          <!-- LINKE CARD: UPDATE-KANAL & AUTOMATIK -->
          <Border Grid.Column=""0"" Style=""{StaticResource CardStyle}"" VerticalAlignment=""Stretch"">
            <StackPanel>
              <TextBlock Text=""📡 UPDATE-KANAL &amp; AUTOMATIK"" Style=""{StaticResource SectionTitle}""/>

              <Border x:Name=""BdChanStable"" Background=""#191922"" BorderBrush=""#9146FF"" BorderThickness=""1.5"" CornerRadius=""6"" Padding=""12,10"" Margin=""0,0,0,10"">
                <RadioButton x:Name=""RbChanStable"" GroupName=""UpdateChannel"" Foreground=""#F0F0F8"" IsChecked=""True"">
                  <StackPanel Margin=""4,0,0,0"">
                    <TextBlock Text=""📦 Stable (GitHub-Releases)"" FontWeight=""Bold"" FontSize=""13""/>
                    <TextBlock Text=""Stabile Releases von main."" Foreground=""#9A9AB0"" FontSize=""11.5"" Margin=""0,2,0,0""/>
                  </StackPanel>
                </RadioButton>
              </Border>

              <Border x:Name=""BdChanDev"" Background=""#191922"" BorderBrush=""#323242"" BorderThickness=""1.5"" CornerRadius=""6"" Padding=""12,10"" Margin=""0,0,0,14"">
                <RadioButton x:Name=""RbChanDev"" GroupName=""UpdateChannel"" Foreground=""#F0F0F8"">
                  <StackPanel Margin=""4,0,0,0"">
                    <TextBlock Text=""🧪 Dev / Beta (dev-Branch)"" FontWeight=""Bold"" FontSize=""13""/>
                    <TextBlock Text=""Neueste Builds direkt vom dev-Branch."" Foreground=""#9A9AB0"" FontSize=""11.5"" Margin=""0,2,0,0""/>
                  </StackPanel>
                </RadioButton>
              </Border>

              <CheckBox x:Name=""ChkCheckForUpdates"" Content=""Automatisch auf Updates prüfen (alle 24h)"" Margin=""0,0,0,8""/>
              <CheckBox x:Name=""ChkUpdateNotifyChat"" Content=""Bei neuem Update im Twitch-Chat benachrichtigen"" Margin=""0,0,0,14""/>

              <Border Height=""1"" Background=""#30303E"" Margin=""0,0,0,12""/>
              <TextBlock Text=""🔑 GITHUB-TOKEN (OPTIONAL, DPAPI-VERSCHLÜSSELT)"" Style=""{StaticResource SectionTitle}""/>
              <TextBlock x:Name=""TxtTokenStatus"" Text=""Status: wird geprüft..."" Style=""{StaticResource HintStyle}"" Margin=""0,0,0,6""/>
              <PasswordBox x:Name=""PwdGitHubToken"" Background=""#17171E"" Foreground=""#F0F0F8"" BorderBrush=""#3A3A4C"" BorderThickness=""1"" Padding=""8,5"" CaretBrush=""#F0F0F8"" Margin=""0,0,0,8""/>
              <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/><ColumnDefinition Width=""8""/><ColumnDefinition Width=""Auto""/></Grid.ColumnDefinitions>
                <Button x:Name=""BtnSaveToken"" Grid.Column=""0"" Content=""🔒 Token verschlüsselt speichern"" Style=""{StaticResource DarkButton}""/>
                <Button x:Name=""BtnClearToken"" Grid.Column=""2"" Content=""🗑️ Entfernen"" Style=""{StaticResource DangerButton}""/>
              </Grid>
            </StackPanel>
          </Border>

          <!-- RECHTE CARD: UPDATE-STEUERUNG -->
          <Border Grid.Column=""2"" Style=""{StaticResource CardStyle}"" VerticalAlignment=""Stretch"">
            <DockPanel LastChildFill=""True"">
              <TextBlock DockPanel.Dock=""Bottom"" Text=""Ablage: plugins\sbot_stringreplace\updates\&lt;ver|dev-sha&gt;\update.sb"" Foreground=""#7E7E98"" FontSize=""11"" Margin=""0,12,0,0"" TextWrapping=""Wrap""/>

              <StackPanel>
                <TextBlock Text=""🚀 UPDATE-STEUERUNG"" Style=""{StaticResource SectionTitle}""/>

                <Border x:Name=""BdUpdBanner"" Background=""#2E2414"" BorderBrush=""#F59E0B"" BorderThickness=""1.5"" CornerRadius=""6"" Padding=""12,10"" Margin=""0,0,0,14"">
                  <StackPanel>
                    <TextBlock Text=""Installierte Version:"" Foreground=""#9A9AB0"" FontSize=""11""/>
                    <TextBlock x:Name=""TxtUpdVersion"" Text=""v2.0.0-dev (STABLE)"" FontSize=""15"" FontWeight=""Bold"" Foreground=""#FCD34D"" Margin=""0,2,0,2""/>
                    <TextBlock x:Name=""TxtUpdBannerRemote"" Text=""Remote-Version: wird geprüft..."" Foreground=""#FCD34D"" FontSize=""12"" Margin=""0,0,0,2""/>
                    <TextBlock x:Name=""TxtUpdStatus"" Text=""Automatischer Abgleich mit GitHub läuft..."" Foreground=""#FDE68A"" FontSize=""12"" TextWrapping=""Wrap""/>
                  </StackPanel>
                </Border>

                <Button x:Name=""BtnUpdCheck"" Content=""🔍 Jetzt auf Updates prüfen"" Style=""{StaticResource DarkButton}"" Margin=""0,0,0,8""/>
                <Button x:Name=""BtnUpdDownload"" Content=""⬇️ Update herunterladen (update.sb)"" Style=""{StaticResource PrimaryButton}"" Margin=""0,0,0,8""/>
                <Button x:Name=""BtnUpdRollback"" Content=""⏪ Rollback auf letztes Stable-Release"" Style=""{StaticResource AmberButton}"" Margin=""0,0,0,8""/>
                <Button x:Name=""BtnUpdOpenFolder"" Content=""📂 Update-Ordner öffnen"" Style=""{StaticResource DarkButton}""/>
              </StackPanel>
            </DockPanel>
          </Border>
        </Grid>
      </ScrollViewer>

      <!-- TAB 4: SYSTEM & STATUS -->
      <ScrollViewer x:Name=""PanelSystem"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"" Visibility=""Collapsed"">
        <Grid>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width=""*""/>
            <ColumnDefinition Width=""16""/>
            <ColumnDefinition Width=""*""/>
          </Grid.ColumnDefinitions>

          <Border Grid.Column=""0"" Style=""{StaticResource CardStyle}"" Margin=""0"">
            <DockPanel LastChildFill=""False"">
              <StackPanel DockPanel.Dock=""Top"">
                <DockPanel Margin=""0,0,0,8"">
                  <TextBlock Text=""📡 LIVE-STATUS &amp; WARTUNG (1s AUTO-REFRESH)"" Foreground=""#D7C2FF"" FontWeight=""Bold"" FontSize=""12.5"" VerticalAlignment=""Center""/>
                  <StackPanel DockPanel.Dock=""Right"" Orientation=""Horizontal"" HorizontalAlignment=""Right"" VerticalAlignment=""Center"">
                    <Ellipse x:Name=""DotLiveBadge"" Width=""8"" Height=""8"" Fill=""#22C55E"" Margin=""0,0,6,0""/>
                    <TextBlock x:Name=""TxtLiveBadge"" Text=""BEREIT"" Foreground=""#4ADE80"" FontSize=""11.5"" FontWeight=""Bold""/>
                  </StackPanel>
                </DockPanel>
                <Border Height=""1"" Background=""#30303E"" Margin=""0,0,0,12""/>

                <Border Background=""#17171E"" BorderBrush=""#3E3E54"" BorderThickness=""1"" CornerRadius=""6"" Padding=""12,10"" Margin=""0,0,0,14"">
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width=""145""/>
                      <ColumnDefinition Width=""*""/>
                    </Grid.ColumnDefinitions>
                    <Grid.RowDefinitions>
                      <RowDefinition Height=""Auto""/>
                      <RowDefinition Height=""Auto""/>
                      <RowDefinition Height=""Auto""/>
                      <RowDefinition Height=""Auto""/>
                    </Grid.RowDefinitions>
                    <TextBlock Grid.Row=""0"" Grid.Column=""0"" Text=""Geladene Regeln:"" Foreground=""#9A9AB0"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""0"" Grid.Column=""1"" x:Name=""TxtSysRulesCount"" Text=""0"" FontWeight=""SemiBold"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""1"" Grid.Column=""0"" Text=""Letzter Cache-Load:"" Foreground=""#9A9AB0"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""1"" Grid.Column=""1"" x:Name=""TxtSysCacheTime"" Text=""-"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""2"" Grid.Column=""0"" Text=""Aktive Regeldatei:"" Foreground=""#9A9AB0"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""2"" Grid.Column=""1"" x:Name=""TxtSysActiveFile"" Text=""-"" TextWrapping=""Wrap"" Margin=""0,0,0,6""/>
                    <TextBlock Grid.Row=""3"" Grid.Column=""0"" Text=""Settings-Datei:"" Foreground=""#9A9AB0""/>
                    <TextBlock Grid.Row=""3"" Grid.Column=""1"" x:Name=""TxtSysSettingsPath"" Text=""-"" TextWrapping=""Wrap""/>
                  </Grid>
                </Border>

                <Button x:Name=""BtnReloadSettings"" Content=""🔄 settings.json von Disk neu laden"" Style=""{StaticResource DarkButton}"" Margin=""0,0,0,9""/>
                <Button x:Name=""BtnOpenGitHub"" Content=""🌐 GitHub-Repository öffnen"" Style=""{StaticResource DarkButton}""/>
              </StackPanel>

              <TextBlock DockPanel.Dock=""Bottom"" Text=""Hinweis: Änderungen werden nach Klick auf „Speichern“ sofort von allen laufenden Actions übernommen."" Foreground=""#9A9AB0"" FontSize=""11"" TextWrapping=""Wrap""/>
            </DockPanel>
          </Border>

          <Border Grid.Column=""2"" Style=""{StaticResource CardStyle}"" Margin=""0"">
            <DockPanel LastChildFill=""False"">
              <StackPanel DockPanel.Dock=""Top"">
                <TextBlock Text=""🛠️ DIAGNOSE, DEBUG &amp; ABLAGE"" Style=""{StaticResource SectionTitle}""/>
                <Border Height=""1"" Background=""#30303E"" Margin=""0,0,0,12""/>

                <CheckBox x:Name=""ChkDebugMode"" Content=""Erweitertes Debug-Logging im Streamer.bot-Log aktivieren"" Margin=""0,0,0,14""/>

                <Border Background=""#17171E"" BorderBrush=""#3E3E54"" BorderThickness=""1"" CornerRadius=""6"" Padding=""12,10"" Margin=""0,0,0,14"">
                  <TextBlock Text=""💾 Einheitliche Plugin-Ablagestruktur:&#10;• settings.json: plugins\sbot_stringreplace\data\settings.json&#10;• Auto-Backups: plugins\sbot_stringreplace\data\backups\ (letzte 10)&#10;• GitHub Token: plugins\sbot_stringreplace\data\github_token.txt&#10;• Updates: plugins\sbot_stringreplace\updates\&lt;ver|dev-sha&gt;\"" Foreground=""#9A9AB0"" FontSize=""11"" TextWrapping=""Wrap"" LineHeight=""18""/>
                </Border>
              </StackPanel>

              <StackPanel DockPanel.Dock=""Bottom"">
                <Grid Margin=""0,0,0,8"">
                  <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/> <ColumnDefinition Width=""10""/> <ColumnDefinition Width=""*""/></Grid.ColumnDefinitions>
                  <Button x:Name=""BtnOpenPluginDir"" Grid.Column=""0"" Content=""📂 Plugin-Ordner"" Style=""{StaticResource DarkButton}""/>
                  <Button x:Name=""BtnOpenDataDir"" Grid.Column=""2"" Content=""📁 Data-Ordner"" Style=""{StaticResource DarkButton}""/>
                </Grid>
                <Grid>
                  <Grid.ColumnDefinitions><ColumnDefinition Width=""*""/> <ColumnDefinition Width=""10""/> <ColumnDefinition Width=""*""/></Grid.ColumnDefinitions>
                  <Button x:Name=""BtnOpenBackupsDir"" Grid.Column=""0"" Content=""🗂️ Backups-Ordner"" Style=""{StaticResource DarkButton}""/>
                  <Button x:Name=""BtnMigrateLegacy"" Grid.Column=""2"" Content=""📋 Legacy-Migration"" Style=""{StaticResource AmberButton}""/>
                </Grid>
              </StackPanel>
            </DockPanel>
          </Border>
        </Grid>
      </ScrollViewer>

      <!-- TAB 5: CHANGELOG -->
      <ScrollViewer x:Name=""PanelChangelog"" VerticalScrollBarVisibility=""Auto"" HorizontalScrollBarVisibility=""Disabled"" Visibility=""Collapsed"">
        <StackPanel>
          <Border Style=""{StaticResource CardStyle}"">
            <StackPanel>
              <DockPanel Margin=""0,0,0,10"">
                <StackPanel DockPanel.Dock=""Right"" Orientation=""Horizontal"">
                  <Button x:Name=""BtnChangelogDev"" Content=""🧪 Dev-Commits"" Style=""{StaticResource DarkButton}"" Margin=""0,0,6,0""/>
                  <Button x:Name=""BtnChangelogReleases"" Content=""📦 Releases"" Style=""{StaticResource DarkButton}"" Margin=""0,0,6,0""/>
                  <Button x:Name=""BtnChangelogRefresh"" Content=""🔄 Aktualisieren"" Style=""{StaticResource DarkButton}""/>
                </StackPanel>
                <TextBlock Text=""📜 GITHUB-CHANGELOG"" Style=""{StaticResource SectionTitle}"" Margin=""0"" VerticalAlignment=""Center""/>
              </DockPanel>
              <TextBlock x:Name=""TxtChangelogStatus"" Text=""Wird beim Öffnen geladen..."" Foreground=""#9A9AB0"" FontSize=""12"" Margin=""0,0,0,10""/>
              <StackPanel x:Name=""SpChangelogList""/>
            </StackPanel>
          </Border>
        </StackPanel>
      </ScrollViewer>
    </Grid>
  </DockPanel>
</Window>";
    }

    private string ResolveInstalledDevShaWithFolderFallback(string rawSha)
    {
        string s = (rawSha ?? "").Trim().ToLowerInvariant();
        if (s.StartsWith("dev-", StringComparison.Ordinal)) s = s.Substring(4).Trim();
        if (string.IsNullOrEmpty(s))
        {
            try
            {
                string updDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", GitHubRepoName, "updates");
                if (Directory.Exists(updDir))
                {
                    string latestDir = null;
                    DateTime latestWt = DateTime.MinValue;
                    string[] dirs = Directory.GetDirectories(updDir, "dev-*");
                    for (int di = 0; di < dirs.Length; di++)
                    {
                        DateTime wt = Directory.GetLastWriteTimeUtc(dirs[di]);
                        if (wt > latestWt) { latestWt = wt; latestDir = Path.GetFileName(dirs[di]); }
                    }
                    if (!string.IsNullOrEmpty(latestDir) && latestDir.Length > 4)
                        s = latestDir.Substring(4).Trim().ToLowerInvariant();
                }
            }
            catch { }
        }
        return s.Length > 7 ? s.Substring(0, 7) : s;
    }
}
