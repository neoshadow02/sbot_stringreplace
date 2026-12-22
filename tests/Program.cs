using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

public class MockCph
{
    public Dictionary<string, object> Args = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, object> Globals = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public List<string> Logs = new List<string>();
    public List<string> SentMessages = new List<string>();

    public bool TryGetArg<T>(string argName, out T value)
    {
        if (Args.TryGetValue(argName, out object obj) && obj is T typed)
        {
            value = typed;
            return true;
        }

        value = default(T);
        return false;
    }

    public void SetArgument(string name, object value)
    {
        Args[name] = value;
    }

    public T GetGlobalVar<T>(string varName, bool persisted = true)
    {
        if (Globals.TryGetValue(varName, out object obj) && obj is T typed)
        {
            return typed;
        }
        return default(T);
    }

    public void UnsetGlobalVar(string varName, bool persisted = true) { if (varName != null) Args.Remove(varName); }


    public void SetGlobalVar(string varName, object value, bool persisted = true)
    {
        Globals[varName] = value;
    }

    public void SendMessage(string message, bool bot = true)
    {
        SentMessages.Add(message);
    }

    public void LogInfo(string msg)
    {
        Logs.Add("INFO: " + msg);
    }

    public void LogWarn(string msg)
    {
        Logs.Add("WARN: " + msg);
    }

    public void LogError(string msg)
    {
        Logs.Add("ERROR: " + msg);
    }

    public MockTwitchUserInfo BroadcasterInfo;

    public MockTwitchUserInfo TwitchGetBroadcaster()
    {
        return BroadcasterInfo;
    }
}

public class MockTwitchUserInfo
{
    public string UserId { get; set; }
    public string UserLogin { get; set; }
    public string UserName { get; set; }
}

public class CPHInlineBase
{
    public MockCph CPH = new MockCph();
}

public class TestableCPHInline : CPHInline
{
    public DateTime FakeUtcNow = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    public Func<string, int, string> MockFetchReleaseJson;
    public Func<string, int, string> MockDownloadImport;
    public string MockBaseDir;
    public Func<string, string, bool> MockCreateReadmeShortcut;
    public bool MockClipboardResult = true;
    public string LastClipboardText;
    public List<string> RequestedDownloadUrls = new List<string>();

    public string MockOsCulture = "de-DE";

    protected override string GetOsCultureName()
    {
        return MockOsCulture;
    }

    public string TestDetectSystemLanguage() { return DetectSystemLanguage(); }
    public string TestResolveGuiLanguage(string lang) { return ResolveGuiLanguage(lang); }
    public string TestUiText(string key, string lang) { return UiText(key, lang); }

    protected override DateTime GetUtcNow()
    {
        return FakeUtcNow;
    }

    protected override string FetchLatestReleaseJson(string apiUrl, int timeoutMs)
    {
        return MockFetchReleaseJson != null ? MockFetchReleaseJson(apiUrl, timeoutMs) : null;
    }

    private string _lastMockPayload;

    protected override string DownloadImportString(string rawUrl, int timeoutMs)
    {
        if (rawUrl != null && rawUrl.EndsWith("/SHA256SUMS", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrEmpty(_lastMockPayload))
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    string h = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(_lastMockPayload))).Replace("-", "").ToLowerInvariant();
                    return h + "  import.sb\n" + h + "  update.sb\n";
                }
            }
            return null;
        }
        RequestedDownloadUrls.Add(rawUrl);
        string res = MockDownloadImport != null ? MockDownloadImport(rawUrl, timeoutMs) : null;
        if (!string.IsNullOrEmpty(res)) _lastMockPayload = res;
        return res;
    }

    protected override string GetBaseDirectory()
    {
        return !string.IsNullOrEmpty(MockBaseDir) ? MockBaseDir : base.GetBaseDirectory();
    }

    protected override bool TryCreatePluginReadmeShortcut(string pluginRoot, string repoUrl)
    {
        return MockCreateReadmeShortcut != null ? MockCreateReadmeShortcut(pluginRoot, repoUrl) : false;
    }

    public string TestGetPluginRootDirectory() => GetPluginRootDirectory();
    public string TestGetDataDirectory() => GetDataDirectory();
    public string TestGetUpdateVersionDirectory(string cleanVersion) => GetUpdateVersionDirectory(cleanVersion);
    public string TestGetOptionalGitHubToken() => GetOptionalGitHubToken();

    protected override bool TryCopyToClipboard(string text)
    {
        LastClipboardText = text;
        return MockClipboardResult;
    }
}

public class Program
{
    private static int _passed = 0;
    private static int _failed = 0;

    private static void RunTest(string name, Action testAction)
    {
        try
        {
            testAction();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string detail = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            string prefix = string.IsNullOrEmpty(detail) ? "" : detail + " - ";
            throw new Exception($"{prefix}Expected '{expected}', but got '{actual}'");
        }
    }

    private static void AssertTrue(bool condition, string message)
    {
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private static string BuildValidSbaePayload(string version = "1.2.0")
    {
        string json = "{\"version\":24,\"exportedFrom\":\"1.0.7\",\"minimumVersion\":\"1.0.0-alpha.1\",\"meta\":{\"name\":\"Test\",\"version\":\"" + version + "\"},\"data\":{\"actions\":[]}}";
        byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
        using (var ms = new MemoryStream())
        {
            ms.Write(new byte[] { (byte)'S', (byte)'B', (byte)'A', (byte)'E' }, 0, 4);
            using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, true))
            {
                gzip.Write(jsonBytes, 0, jsonBytes.Length);
            }
            return Convert.ToBase64String(ms.ToArray());
        }
    }

    private static TestableCPHInline CreateSut(string baseDir, bool disableAutoUpdate = true)
    {
        var sut = new TestableCPHInline();
        sut.MockBaseDir = baseDir;
        if (disableAutoUpdate)
        {
            sut.CPH.Globals["sbot_stringreplace_strReplaceCheckForUpdates"] = "false";
        }
        return sut;
    }

    public static int Main()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "sbot_stringreplace_tests_" + Guid.NewGuid().ToString("N"));
        string updateDir = tempDir; // baseDir passed to CreateSut
        Directory.CreateDirectory(tempDir);

        try
        {
            string defaultReplFile = Path.Combine(tempDir, "replacements.txt");

            // =================================================================
            // 1. STRING REPLACE ENGINE TESTS
            // =================================================================
            RunTest("Empty or whitespace input sets cleanedText to empty string", () =>
            {
                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "   \t  ";
                bool result = sut.Execute();

                AssertTrue(result, "Execute() should return true");
                AssertEqual(string.Empty, (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Missing input falls back from inputText -> rawInput -> message", () =>
            {
                string emptyFile = Path.Combine(tempDir, "empty.txt");
                File.WriteAllText(emptyFile, "# no rules\n");

                var sutRaw = CreateSut(updateDir);
                sutRaw.CPH.Args["inputText"] = "   ";
                sutRaw.CPH.Args["rawInput"] = "from rawInput";
                sutRaw.CPH.Args["message"] = "from message";
                sutRaw.CPH.Args["filePath"] = emptyFile;
                sutRaw.Execute();
                AssertEqual("from rawInput", (string)sutRaw.CPH.Args["cleanedText"]);

                var sutMsg = CreateSut(updateDir);
                sutMsg.CPH.Args["inputText"] = "";
                sutMsg.CPH.Args["rawInput"] = "";
                sutMsg.CPH.Args["message"] = "from message";
                sutMsg.CPH.Args["filePath"] = emptyFile;
                sutMsg.Execute();
                AssertEqual("from message", (string)sutMsg.CPH.Args["cleanedText"]);
            });

            RunTest("Auto-creates replacements.txt and applies default rules", () =>
            {
                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "Hallo   über\\nWelt\r\n:smile: :heart: BADWORD https://example.com";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertTrue(File.Exists(defaultReplFile), "Default replacements.txt should be created");
                AssertEqual(
                    "Hallo ueber Welt 🙂 ❤️ *** [LINK ENTFERNT]example.com",
                    (string)sut.CPH.Args["cleanedText"]
                );
            });

            RunTest("Single filter (findText + replaceText) is case-insensitive and handles literal $", () =>
            {
                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "Preis: PRICE und price";
                sut.CPH.Args["findText"] = "price";
                sut.CPH.Args["replaceText"] = "$100 ($&) $$";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertEqual("Preis: $100 ($&) $$ und $100 ($&) $$", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Single filter with explicit empty replaceText removes target", () =>
            {
                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "Hallo GEHEIM Welt";
                sut.CPH.Args["findText"] = "geheim";
                sut.CPH.Args["replaceText"] = "";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertEqual("Hallo Welt", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Single filter without replaceText defaults to single space", () =>
            {
                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "foo|bar";
                sut.CPH.Args["findText"] = "|";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertEqual("foo bar", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("filterRules applies multiple rules with and without '='", () =>
            {
                string emptyFile = Path.Combine(tempDir, "empty_rules.txt");
                File.WriteAllText(emptyFile, "");

                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "Alpha\\nBeta\nGamma|Delta";
                sut.CPH.Args["filterRules"] = "\\n= ; Alpha=One; |";
                sut.CPH.Args["filePath"] = emptyFile;
                sut.Execute();

                AssertEqual("One Beta Gamma Delta", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Cache is reused on subsequent calls and reloads on file change or reloadCache", () =>
            {
                string cacheFile = Path.Combine(tempDir, "cache_test.txt");
                File.WriteAllText(cacheFile, "alpha=1\n");

                var first = CreateSut(updateDir);
                first.CPH.Args["inputText"] = "alpha";
                first.CPH.Args["filePath"] = cacheFile;
                first.Execute();
                AssertEqual("1", (string)first.CPH.Args["cleanedText"]);
                AssertTrue(first.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "First call should load cache");

                var second = CreateSut(updateDir);
                second.CPH.Args["inputText"] = "alpha";
                second.CPH.Args["filePath"] = cacheFile;
                second.Execute();
                AssertEqual("1", (string)second.CPH.Args["cleanedText"]);
                AssertTrue(!second.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "Second call should hit cache");

                var reloadStr = CreateSut(updateDir);
                reloadStr.CPH.Args["inputText"] = "alpha";
                reloadStr.CPH.Args["filePath"] = cacheFile;
                reloadStr.CPH.Args["reloadCache"] = "true";
                reloadStr.Execute();
                AssertTrue(reloadStr.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "reloadCache='true' should reload");

                var reloadBool = CreateSut(updateDir);
                reloadBool.CPH.Args["inputText"] = "alpha";
                reloadBool.CPH.Args["filePath"] = cacheFile;
                reloadBool.CPH.Args["reloadCache"] = true;
                reloadBool.Execute();
                AssertTrue(reloadBool.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "reloadCache=true should reload");

                Thread.Sleep(50);
                File.WriteAllText(cacheFile, "alpha=2\n");
                File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddSeconds(2));

                var updated = CreateSut(updateDir);
                updated.CPH.Args["inputText"] = "alpha";
                updated.CPH.Args["filePath"] = cacheFile;
                updated.Execute();
                AssertEqual("2", (string)updated.CPH.Args["cleanedText"]);
                AssertTrue(updated.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "Modified file should auto-reload");
            });

            RunTest("Duplicate keys in replacements file log a warning and keep first entry", () =>
            {
                string dupFile = Path.Combine(tempDir, "duplicates.txt");
                File.WriteAllText(dupFile, "word=first\nWORD=second\n");

                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "word";
                sut.CPH.Args["filePath"] = dupFile;
                sut.Execute();

                AssertEqual("first", (string)sut.CPH.Args["cleanedText"]);
                AssertTrue(sut.CPH.Logs.Exists(l => l.Contains("WARN:") && l.Contains("Doppelter Eintrag")), "Duplicate key warning expected");
            });

            RunTest("Invalid filePath degrades gracefully without logging false cache load", () =>
            {
                string blockerFile = Path.Combine(tempDir, "blocker");
                File.WriteAllText(blockerFile, "not a directory");
                string invalidPath = Path.Combine(blockerFile, "replacements.txt");

                var sut = CreateSut(updateDir);
                sut.CPH.Args["inputText"] = "  hello   world  ";
                sut.CPH.Args["filePath"] = invalidPath;
                bool ok = sut.Execute();

                AssertTrue(ok, "Execute() should still return true");
                AssertEqual("hello world", (string)sut.CPH.Args["cleanedText"]);
                AssertTrue(sut.CPH.Logs.Exists(l => l.Contains("ERROR:")), "Error should be logged");
                AssertTrue(!sut.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "Must not log fake cache load");
            });

            // =================================================================
            // 2. MULTILINGUAL (8 LANGUAGES + CUSTOM) TESTS
            // =================================================================
            RunTest("All 8 built-in languages work and UpdateDenied is strictly Broadcaster-only", () =>
            {
                var langChecks = new Dictionary<string, string>
                {
                    { "de", "nur der Broadcaster" },
                    { "en", "only the broadcaster" },
                    { "es", "solo el broadcaster" },
                    { "fr", "seul le broadcaster" },
                    { "pt-br", "apenas o broadcaster" },
                    { "tr", "sadece yayıncı" },
                    { "nl", "alleen de broadcaster" },
                    { "pl", "tylko streamer" }
                };

                foreach (var kv in langChecks)
                {
                    var sut = CreateSut(updateDir, disableAutoUpdate: false);
                    sut.CPH.Args["strReplaceLanguage"] = kv.Key;
                    sut.CPH.Args["userName"] = "ModUser";
                    sut.CPH.Args["isBroadcaster"] = false;
                    sut.CPH.Args["isModerator"] = true;
                    sut.CheckUpdateManual();

                    AssertEqual(1, sut.CPH.SentMessages.Count, $"Expected 1 denied msg for {kv.Key}");
                    string msg = sut.CPH.SentMessages[0];
                    AssertTrue(msg.IndexOf(kv.Value, StringComparison.OrdinalIgnoreCase) >= 0,
                        $"Language '{kv.Key}' denied message '{msg}' should contain '{kv.Value}'");
                    AssertTrue(msg.IndexOf("Moderator", StringComparison.OrdinalIgnoreCase) < 0 &&
                               msg.IndexOf("Moderatör", StringComparison.OrdinalIgnoreCase) < 0 &&
                               msg.IndexOf("Modérateur", StringComparison.OrdinalIgnoreCase) < 0,
                        $"Language '{kv.Key}' must NOT mention Moderators in UpdateDenied: '{msg}'");
                }
            });

            RunTest("Language aliases normalize properly and unknown falls back to 'de'", () =>
            {
                var sutEn = CreateSut(updateDir, disableAutoUpdate: false);
                sutEn.CPH.Args["strReplaceLanguage"] = "English";
                sutEn.CPH.Args["isBroadcaster"] = true;
                sutEn.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v1.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v1.0.0\"}";
                sutEn.CheckUpdateManual();
                AssertTrue(sutEn.CPH.SentMessages[0].Contains("is up to date"), "English alias should produce EN message");

                var sutFallback = CreateSut(updateDir, disableAutoUpdate: false);
                sutFallback.CPH.Args["strReplaceLanguage"] = "klingon";
                sutFallback.CPH.Args["isBroadcaster"] = true;
                sutFallback.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v1.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v1.0.0\"}";
                sutFallback.CheckUpdateManual();
                AssertTrue(sutFallback.CPH.SentMessages[0].Contains("up to date"), "Unknown language should fall back to EN");
            });

            RunTest("Custom language mode uses placeholders and appends fallback URL when omitted", () =>
            {
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["strReplaceLanguage"] = "eigen";
                sut.CPH.Args["strReplaceMsgUpdateAvailable"] = "CUSTOM NEW v%latestVersion%";
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.2.0\"}";
                sut.CheckUpdateManual();

                AssertEqual(1, sut.CPH.SentMessages.Count);
                AssertTrue(sut.CPH.SentMessages[0].Contains("CUSTOM NEW v2.2.0"), "Custom template should be used");
                AssertTrue(sut.CPH.SentMessages[0].Contains("https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.2.0"),
                    "FormatTemplateWithFallback should append release URL when %url% is omitted");
                AssertEqual("CUSTOM NEW v%latestVersion%", (string)sut.CPH.Globals["sbot_stringreplace_strReplaceMsgUpdateAvailable"]);
            });

            RunTest("Built-in language does NOT persist custom message globals", () =>
            {
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["strReplaceLanguage"] = "en";
                sut.CPH.Args["strReplaceMsgUpdateUpToDate"] = "SHOULD NOT BE SAVED";
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.0.0\"}";
                sut.CheckUpdateManual();

                AssertTrue(!sut.CPH.Globals.ContainsKey("sbot_stringreplace_strReplaceMsgUpdateUpToDate"),
                    "Custom message keys must only be persisted in custom mode");
            });

            // =================================================================
            // 3. UPDATE CHECKER & SECURITY TESTS (STRICTLY BROADCASTER-ONLY)
            // =================================================================
            RunTest("Manual update check and download reject Viewers and Moderators, allow Broadcaster & Editor Test", () =>
            {
                // Viewer rejected on CheckUpdateManual
                var viewerCheck = CreateSut(updateDir, disableAutoUpdate: false);
                viewerCheck.CPH.Args["user"] = "NormalViewer";
                viewerCheck.CPH.Args["isBroadcaster"] = false;
                viewerCheck.CheckUpdateManual();
                AssertTrue(viewerCheck.CPH.SentMessages[0].Contains("NormalViewer"), "Viewer should be denied");
                AssertTrue(!viewerCheck.CPH.Globals.ContainsKey("sbot_stringreplace_last_manual_update_iso"), "Denied user must not trigger check");

                // Moderator rejected on DownloadUpdate
                var modDl = CreateSut(updateDir, disableAutoUpdate: false);
                modDl.CPH.Args["userName"] = "SuperMod";
                modDl.CPH.Args["isModerator"] = true;
                modDl.CPH.Args["isBroadcaster"] = false;
                modDl.DownloadUpdate();
                AssertTrue(modDl.CPH.SentMessages[0].Contains("SuperMod"), "Moderator must be denied download");
                AssertEqual(0, modDl.RequestedDownloadUrls.Count);

                // User without isBroadcaster flag rejected
                var omittedFlag = CreateSut(updateDir, disableAutoUpdate: false);
                omittedFlag.CPH.Args["user"] = "SneakyUser";
                omittedFlag.CPH.Args["isModerator"] = true;
                omittedFlag.CheckUpdateManual();
                AssertTrue(omittedFlag.CPH.SentMessages[0].Contains("SneakyUser"), "Missing isBroadcaster with user identity must be denied");

                // Editor Test (no user args) allowed
                var editorTest = CreateSut(updateDir, disableAutoUpdate: false);
                editorTest.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.0.1\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.0.1\"}";
                editorTest.CheckUpdateManual();
                AssertTrue(editorTest.CPH.SentMessages[0].Contains("2.0.1"), "Editor test without user identity should be allowed");
            });

            RunTest("Phishing html_url is rejected and replaced with GitHubReleasesFallbackUrl", () =>
            {
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.1.0\",\"html_url\":\"https://evil.example.com/phishing\"}";
                sut.CheckUpdateManual();

                AssertEqual(1, sut.CPH.SentMessages.Count);
                AssertTrue(!sut.CPH.SentMessages[0].Contains("evil.example.com"), "Phishing URL must be blocked");
                AssertTrue(sut.CPH.SentMessages[0].Contains("https://github.com/neoshadow02/sbot_stringreplace/releases/latest"),
                    "Fallback URL must be used");
            });

            RunTest("Manual update check enforces 15s cooldown", () =>
            {
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                int fetchCount = 0;
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) =>
                {
                    fetchCount++;
                    return "{\"tag_name\":\"v2.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.0.0\"}";
                };

                sut.CheckUpdateManual();
                sut.FakeUtcNow = sut.FakeUtcNow.AddSeconds(5);
                sut.CheckUpdateManual();
                AssertEqual(1, fetchCount, "Second manual check within 15s should be throttled");

                sut.FakeUtcNow = sut.FakeUtcNow.AddSeconds(15);
                sut.CheckUpdateManual();
                AssertEqual(2, fetchCount, "Check after cooldown should proceed");
            });

            RunTest("Scheduled 24h update check in Execute() runs once per 24h", () =>
            {
                string schedDir = Path.Combine(tempDir, "sched_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(schedDir);
                string emptyFile = Path.Combine(tempDir, "sched_empty.txt");
                File.WriteAllText(emptyFile, "");

                var sut = CreateSut(schedDir, disableAutoUpdate: false);
                int fetchCount = 0;
                sut.MockFetchReleaseJson = (u, t) =>
                {
                    fetchCount++;
                    return "{\"tag_name\":\"v2.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.0.0\"}";
                };
                sut.CPH.Args["inputText"] = "hello";
                sut.CPH.Args["filePath"] = emptyFile;
                sut.CPH.Args["strReplaceCheckForUpdates"] = true;

                sut.Execute();
                sut.FakeUtcNow = sut.FakeUtcNow.AddHours(12);
                sut.Execute();
                AssertEqual(1, fetchCount, "Should not re-check within 24h");

                sut.FakeUtcNow = sut.FakeUtcNow.AddHours(13);
                sut.Execute();
                AssertEqual(2, fetchCount, "Should re-check after 24h");
            });

            // =================================================================
            // 4. DUAL-PACKAGE 1-CLICK DOWNLOAD TESTS (update.sb / import.sb)
            // =================================================================
            RunTest("DownloadUpdate defaults to update.sb, validates SBAE, writes file, copies clipboard & uses chat-safe path", () =>
            {
                string validPayload = BuildValidSbaePayload("2.2.0");
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.2.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.2.0\"}";
                sut.MockDownloadImport = (u, t) => u.EndsWith("/update.sb") ? validPayload : null;
                sut.MockClipboardResult = true;

                sut.DownloadUpdate();

                AssertEqual(1, sut.RequestedDownloadUrls.Count);
                AssertTrue(sut.RequestedDownloadUrls[0].EndsWith("/v2.2.0/update.sb"), "Default should request update.sb");
                string expectedFile = Path.Combine(sut.TestGetUpdateVersionDirectory("2.2.0"), "update.sb");
                AssertTrue(File.Exists(expectedFile), "plugins/sbot_stringreplace/updates/2.2.0/update.sb should be written");
                AssertEqual(validPayload, File.ReadAllText(expectedFile, Encoding.ASCII));
                AssertEqual(validPayload, sut.LastClipboardText);
                AssertEqual(1, sut.CPH.SentMessages.Count);
                AssertTrue(sut.CPH.SentMessages[0].Contains("update.sb"), "Chat message should show filename");
                AssertTrue(!sut.CPH.SentMessages[0].Contains(tempDir), "Chat message must NOT leak full absolute path");
            });

            RunTest("DownloadUpdate falls back to import.sb when update.sb is missing", () =>
            {
                string validPayload = BuildValidSbaePayload("2.3.0");
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["isBroadcaster"] = true;
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.3.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.3.0\"}";
                sut.MockDownloadImport = (u, t) => u.EndsWith("/import.sb") ? validPayload : null;
                sut.MockClipboardResult = false;

                sut.DownloadUpdate();

                AssertEqual(2, sut.RequestedDownloadUrls.Count);
                AssertTrue(sut.RequestedDownloadUrls[0].EndsWith("/update.sb"), "First tries update.sb");
                AssertTrue(sut.RequestedDownloadUrls[1].EndsWith("/import.sb"), "Falls back to import.sb");
                AssertTrue(File.Exists(Path.Combine(sut.TestGetUpdateVersionDirectory("2.3.0"), "import.sb")), "plugins/sbot_stringreplace/updates/2.3.0/import.sb should be saved");
                AssertTrue(sut.CPH.SentMessages[0].Contains("Inhalt kopieren"), "Clipboard failure should use FileOnly message");
            });

            RunTest("DownloadUpdate with 'force full' downloads import.sb directly even when up to date", () =>
            {
                string validPayload = BuildValidSbaePayload("2.0.0");
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["isBroadcaster"] = true;
                sut.CPH.Args["rawInput"] = "force full";
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.0.0\"}";
                sut.MockDownloadImport = (u, t) => validPayload;

                sut.DownloadUpdate();

                AssertEqual(1, sut.RequestedDownloadUrls.Count);
                AssertTrue(sut.RequestedDownloadUrls[0].EndsWith("/v2.0.0/import.sb"), "'full' flag must request import.sb directly");
                AssertTrue(File.Exists(Path.Combine(sut.TestGetUpdateVersionDirectory("2.0.0"), "import.sb")), "plugins/sbot_stringreplace/updates/2.0.0/import.sb should be written");
            });

            RunTest("DownloadUpdate rejects malicious tag_name and invalid SBAE payloads", () =>
            {
                var badTag = CreateSut(updateDir, disableAutoUpdate: false);
                badTag.CPH.Args["isBroadcaster"] = true;
                badTag.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"../../etc/passwd\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/latest\"}";
                badTag.DownloadUpdate();
                AssertEqual(0, badTag.RequestedDownloadUrls.Count, "Malicious tag_name must be rejected before download");
                AssertTrue(badTag.CPH.SentMessages[0].Contains("fehlgeschlagen"), "Failure message expected");

                var badPayload = CreateSut(updateDir, disableAutoUpdate: false);
                badPayload.CPH.Args["isBroadcaster"] = true;
                badPayload.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v9.9.9\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v9.9.9\"}";
                badPayload.MockDownloadImport = (u, t) => "NOT_A_VALID_SBAE_STRING";
                badPayload.DownloadUpdate();
                AssertTrue(!File.Exists(Path.Combine(badPayload.TestGetUpdateVersionDirectory("9.9.9"), "update.sb")), "Invalid payload must NOT be written to disk");
                AssertTrue(badPayload.CPH.SentMessages[0].Contains("fehlgeschlagen"), "Failure message expected for bad payload");
            });

            RunTest("CheckUpdateManual 'get' alias delegates to Broadcaster-only download", () =>
            {
                string validPayload = BuildValidSbaePayload("2.4.0");
                var sut = CreateSut(updateDir, disableAutoUpdate: false);
                sut.CPH.Args["isBroadcaster"] = true;
                sut.CPH.Args["rawInput"] = "get";
                sut.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v2.4.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v2.4.0\"}";
                sut.MockDownloadImport = (u, t) => validPayload;

                sut.CheckUpdateManual();
                AssertTrue(File.Exists(Path.Combine(sut.TestGetUpdateVersionDirectory("2.4.0"), "update.sb")), "!strReplaceUpdate get should download update.sb");
            });

            RunTest("Unified plugin directory: default/relative replacements.txt, readme.lnk/readme.url fallback & data/github_token.txt", () =>
            {
                // 1. Default replacements.txt + readme.url fallback when shortcut fails
                string isoBase1 = Path.Combine(tempDir, "iso_default_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(isoBase1);
                var sut1 = CreateSut(isoBase1);
                sut1.MockCreateReadmeShortcut = (root, url) => false;
                sut1.CPH.Args["inputText"] = "Hallo über badword";
                sut1.Execute();

                string expectedDefaultRepl = Path.Combine(sut1.TestGetDataDirectory(), "replacements.txt");
                AssertTrue(expectedDefaultRepl.Replace('\\', '/').EndsWith("/plugins/sbot_stringreplace/data/replacements.txt"), "Default replacements.txt must live under plugins/sbot_stringreplace/data/");
                AssertTrue(File.Exists(expectedDefaultRepl), "Default replacements.txt should be auto-created in data dir");
                AssertEqual("Hallo ueber ***", (string)sut1.CPH.Args["cleanedText"]);

                string urlFallbackPath = Path.Combine(sut1.TestGetPluginRootDirectory(), "readme.url");
                AssertTrue(File.Exists(urlFallbackPath), "readme.url fallback must be created when shortcut fails");
                AssertTrue(File.ReadAllText(urlFallbackPath, Encoding.UTF8).Contains("URL=https://github.com/neoshadow02/sbot_stringreplace"), "readme.url must point to GitHub repo");

                // 2. Relative strReplaceDefaultFilePath resolved against BaseDirectory + readme.lnk success
                string isoBase2 = Path.Combine(tempDir, "iso_rel_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(isoBase2);
                var sut2 = CreateSut(isoBase2);
                string capturedUrl = null;
                sut2.MockCreateReadmeShortcut = (root, url) =>
                {
                    capturedUrl = url;
                    File.WriteAllText(Path.Combine(root, "readme.lnk"), "MOCK_LNK");
                    return true;
                };
                sut2.CPH.Args["strReplaceDefaultFilePath"] = @"plugins\sbot_stringreplace\data\custom_repl.txt";
                sut2.CPH.Args["inputText"] = "Test :smile:";
                sut2.Execute();

                string expectedRelRepl = Path.Combine(sut2.TestGetDataDirectory(), "custom_repl.txt");
                AssertTrue(File.Exists(expectedRelRepl), "Relative strReplaceDefaultFilePath should resolve against BaseDirectory");
                AssertEqual("https://github.com/neoshadow02/sbot_stringreplace", capturedUrl);
                AssertTrue(File.Exists(Path.Combine(sut2.TestGetPluginRootDirectory(), "readme.lnk")), "readme.lnk must exist");
                AssertTrue(!File.Exists(Path.Combine(sut2.TestGetPluginRootDirectory(), "readme.url")), "readme.url must not be created when readme.lnk succeeds");

                // 3. GitHub token loaded from plugins/sbot_stringreplace/data/github_token.txt
                File.WriteAllText(Path.Combine(sut2.TestGetDataDirectory(), "github_token.txt"), "ghp_strreplace_999\r\n");
                AssertEqual("ghp_strreplace_999", sut2.TestGetOptionalGitHubToken(), "GitHub token must be read from plugins/sbot_stringreplace/data/github_token.txt");
            });

            RunTest("Real repo import.sb and update.sb pass CPHInline SBAE/GZip/JSON integrity validation", () =>
            {
                string dir = AppContext.BaseDirectory;
                string repoRoot = null;
                for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
                {
                    if (File.Exists(Path.Combine(dir, "import.sb")) && File.Exists(Path.Combine(dir, "update.sb")))
                    {
                        repoRoot = dir;
                        break;
                    }
                    dir = Path.GetDirectoryName(dir);
                }

                AssertTrue(!string.IsNullOrEmpty(repoRoot), "Could not locate import.sb and update.sb in parent directories");
                string realUpdateSb = File.ReadAllText(Path.Combine(repoRoot, "update.sb"), Encoding.ASCII).Trim();
                string realImportSb = File.ReadAllText(Path.Combine(repoRoot, "import.sb"), Encoding.ASCII).Trim();

                var sutUpdate = CreateSut(updateDir, disableAutoUpdate: false);
                sutUpdate.CPH.Args["isBroadcaster"] = true;
                sutUpdate.CPH.Args["rawInput"] = "force";
                sutUpdate.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v1.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v1.0.0\"}";
                sutUpdate.MockDownloadImport = (u, t) => realUpdateSb;
                sutUpdate.DownloadUpdate();
                AssertTrue(File.Exists(Path.Combine(sutUpdate.TestGetUpdateVersionDirectory("1.0.0"), "update.sb")), "Real update.sb should pass validation and be saved");

                var sutFull = CreateSut(updateDir, disableAutoUpdate: false);
                sutFull.CPH.Args["isBroadcaster"] = true;
                sutFull.CPH.Args["rawInput"] = "force full";
                sutFull.MockFetchReleaseJson = (u, t) => "{\"tag_name\":\"v1.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v1.0.0\"}";
                sutFull.MockDownloadImport = (u, t) => realImportSb;
                sutFull.DownloadUpdate();
                AssertTrue(File.Exists(Path.Combine(sutFull.TestGetUpdateVersionDirectory("1.0.0"), "import.sb")), "Real import.sb should pass validation and be saved");
            });

            RunTest("Twitch Broadcaster detection works without %isBroadcaster% (role=4, broadcastUserId, TwitchGetBroadcaster, Shared Chat guest block)", () =>
            {
                string releaseJson = "{\"tag_name\":\"v1.0.0\",\"html_url\":\"https://github.com/neoshadow02/sbot_stringreplace/releases/tag/v1.0.0\"}";

                // 1. role=4 without isBroadcaster
                var sutRole = CreateSut(updateDir, disableAutoUpdate: false);
                sutRole.CPH.Args["userName"] = "neoshadow02";
                sutRole.CPH.Args["userId"] = "12345";
                sutRole.CPH.Args["role"] = "4";
                sutRole.MockFetchReleaseJson = (u, t) => releaseJson;
                sutRole.CheckUpdateManual();
                AssertTrue(sutRole.CPH.SentMessages.Count == 1 && sutRole.CPH.SentMessages[0].Contains("neuesten Stand"), "role=4 should be recognized as broadcaster");

                // 2. broadcastUserId == userId without isBroadcaster or role
                var sutBcId = CreateSut(updateDir, disableAutoUpdate: false);
                sutBcId.CPH.Args["userName"] = "neoshadow02";
                sutBcId.CPH.Args["userId"] = "12345";
                sutBcId.CPH.Args["broadcastUserId"] = "12345";
                sutBcId.MockFetchReleaseJson = (u, t) => releaseJson;
                sutBcId.CheckUpdateManual();
                AssertTrue(sutBcId.CPH.SentMessages.Count == 1 && sutBcId.CPH.SentMessages[0].Contains("neuesten Stand"), "matching broadcastUserId should be recognized as broadcaster");

                // 3. CPH.TwitchGetBroadcaster() fallback without isBroadcaster, role, or broadcastUserId
                var sutApi = CreateSut(updateDir, disableAutoUpdate: false);
                sutApi.CPH.Args["userName"] = "neoshadow02";
                sutApi.CPH.Args["userId"] = "12345";
                sutApi.CPH.Args["commandSource"] = "twitch";
                sutApi.CPH.BroadcasterInfo = new MockTwitchUserInfo { UserId = "12345", UserLogin = "neoshadow02", UserName = "NEoShadow02" };
                sutApi.MockFetchReleaseJson = (u, t) => releaseJson;
                sutApi.CheckUpdateManual();
                AssertTrue(sutApi.CPH.SentMessages.Count == 1 && sutApi.CPH.SentMessages[0].Contains("neuesten Stand"), "TwitchGetBroadcaster fallback should recognize broadcaster");

                // 4. Shared Chat guest broadcaster MUST be blocked even with role=4 & isBroadcaster=true
                var sutGuest = CreateSut(updateDir, disableAutoUpdate: false);
                sutGuest.CPH.Args["userName"] = "guest_streamer";
                sutGuest.CPH.Args["userId"] = "99999";
                sutGuest.CPH.Args["role"] = "4";
                sutGuest.CPH.Args["isBroadcaster"] = true;
                sutGuest.CPH.Args["isFromSharedChatGuest"] = true;
                sutGuest.MockFetchReleaseJson = (u, t) => releaseJson;
                sutGuest.CheckUpdateManual();
                AssertTrue(sutGuest.CPH.SentMessages.Count == 1 && sutGuest.CPH.SentMessages[0].Contains("nur der Broadcaster"), "Shared Chat guest must be denied");

                // 5. Mismatched userId vs broadcastUserId MUST be blocked (anti-spoofing)
                var sutSpoof = CreateSut(updateDir, disableAutoUpdate: false);
                sutSpoof.CPH.Args["userName"] = "neoshadow02";
                sutSpoof.CPH.Args["userId"] = "99999";
                sutSpoof.CPH.Args["broadcastUserId"] = "12345";
                sutSpoof.CPH.Args["broadcastUserName"] = "neoshadow02";
                sutSpoof.MockFetchReleaseJson = (u, t) => releaseJson;
                sutSpoof.CheckUpdateManual();
                AssertTrue(sutSpoof.CPH.SentMessages.Count == 1 && sutSpoof.CPH.SentMessages[0].Contains("nur der Broadcaster"), "Mismatched userId vs broadcastUserId must be denied");

                // 6. role = 4 as int (as sent by Streamer.bot Twitch Command Triggered)
                var sutRoleInt = CreateSut(updateDir, disableAutoUpdate: false);
                sutRoleInt.CPH.Args["user"] = "NEoShadow02";
                sutRoleInt.CPH.Args["userName"] = "neoshadow02";
                sutRoleInt.CPH.Args["userId"] = "12345";
                sutRoleInt.CPH.Args["role"] = 4;
                sutRoleInt.MockFetchReleaseJson = (u, t) => releaseJson;
                sutRoleInt.CheckUpdateManual();
                AssertTrue(sutRoleInt.CPH.SentMessages.Count == 1 && sutRoleInt.CPH.SentMessages[0].Contains("neuesten Stand"), "Twitch int role=4 should be recognized as broadcaster");

                // 7. YouTube broadcaster via isOwner = true
                var sutYtOwner = CreateSut(updateDir, disableAutoUpdate: false);
                sutYtOwner.CPH.Args["user"] = "YTChannelOwner";
                sutYtOwner.CPH.Args["commandSource"] = "youtube";
                sutYtOwner.CPH.Args["isOwner"] = true;
                sutYtOwner.MockFetchReleaseJson = (u, t) => releaseJson;
                sutYtOwner.CheckUpdateManual();
                AssertTrue(sutYtOwner.CPH.SentMessages.Count == 1 && sutYtOwner.CPH.SentMessages[0].Contains("neuesten Stand"), "YouTube isOwner=true should be recognized as broadcaster");

                // 8. Non-Twitch commandSource skips TwitchGetBroadcaster() fallback
                var sutNonTwitch = CreateSut(updateDir, disableAutoUpdate: false);
                sutNonTwitch.CPH.Args["user"] = "NEoShadow02";
                sutNonTwitch.CPH.Args["userName"] = "neoshadow02";
                sutNonTwitch.CPH.Args["userId"] = "12345";
                sutNonTwitch.CPH.Args["commandSource"] = "youtube";
                sutNonTwitch.CPH.BroadcasterInfo = new MockTwitchUserInfo { UserId = "12345", UserLogin = "neoshadow02", UserName = "NEoShadow02" };
                sutNonTwitch.MockFetchReleaseJson = (u, t) => releaseJson;
                sutNonTwitch.CheckUpdateManual();
                AssertTrue(sutNonTwitch.CPH.SentMessages.Count == 1 && sutNonTwitch.CPH.SentMessages[0].Contains("nur der Broadcaster"), "YouTube command must not pass via TwitchGetBroadcaster()");

                // 9. Shared Chat guest without user identity must NOT pass via direct editor test fallback
                var sutAnonGuest = CreateSut(updateDir, disableAutoUpdate: false);
                sutAnonGuest.CPH.Args["isFromSharedChatGuest"] = true;
                sutAnonGuest.MockFetchReleaseJson = (u, t) => releaseJson;
                sutAnonGuest.CheckUpdateManual();
                AssertTrue(sutAnonGuest.CPH.SentMessages.Count == 1 && sutAnonGuest.CPH.SentMessages[0].Contains("nur der Broadcaster"), "Anonymous Shared Chat guest must be denied");
            });

            RunTest("Multilingual GUI: OS language detection, custom->en base & persistence", () =>
            {
                string i18nDir = Path.Combine(tempDir, "i18n_gui_test");
                Directory.CreateDirectory(i18nDir);
                var sut = CreateSut(i18nDir, disableAutoUpdate: true);

                var cases = new Dictionary<string, string>
                {
                    ["de-DE"] = "de",
                    ["en-US"] = "en",
                    ["es-ES"] = "es",
                    ["fr-FR"] = "fr",
                    ["pt-BR"] = "pt-br",
                    ["pt-PT"] = "pt-br",
                    ["tr-TR"] = "tr",
                    ["nl-NL"] = "nl",
                    ["pl-PL"] = "pl",
                    ["ja-JP"] = "en"
                };
                foreach (var kv in cases)
                {
                    sut.MockOsCulture = kv.Key;
                    AssertEqual(kv.Value, sut.TestDetectSystemLanguage(), "OS culture " + kv.Key);
                }

                // Custom mode: GUI uses English as base
                AssertEqual("en", sut.TestResolveGuiLanguage("custom"), "custom GUI base must be en");
                AssertEqual("💾 Save", sut.TestUiText("btn_save", "custom"), "custom GUI button must be English");
                AssertEqual("💾 Enregistrer", sut.TestUiText("btn_save", "fr"), "French GUI button must be French");
                AssertEqual("💾 Speichern", sut.TestUiText("btn_save", "de"), "German GUI button must be German");
            });

            Console.WriteLine($"\nSummary: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
