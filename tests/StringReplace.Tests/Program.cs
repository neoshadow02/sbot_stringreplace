using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public class MockCph
{
    public Dictionary<string, object> Args = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public List<string> Logs = new List<string>();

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
}

public class CPHInlineBase
{
    public MockCph CPH = new MockCph();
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

    public static int Main()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "sbot_stringreplace_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string defaultReplFile = Path.Combine(tempDir, "replacements.txt");

            RunTest("Empty or whitespace input sets cleanedText to empty string", () =>
            {
                var sut = new CPHInline();
                sut.CPH.Args["inputText"] = "   \t  ";
                bool result = sut.Execute();

                AssertTrue(result, "Execute() should return true");
                AssertEqual(string.Empty, (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Missing input falls back from inputText -> rawInput -> message", () =>
            {
                string emptyFile = Path.Combine(tempDir, "empty.txt");
                File.WriteAllText(emptyFile, "# no rules\n");

                var sutRaw = new CPHInline();
                sutRaw.CPH.Args["inputText"] = "   ";
                sutRaw.CPH.Args["rawInput"] = "from rawInput";
                sutRaw.CPH.Args["message"] = "from message";
                sutRaw.CPH.Args["filePath"] = emptyFile;
                sutRaw.Execute();
                AssertEqual("from rawInput", (string)sutRaw.CPH.Args["cleanedText"]);

                var sutMsg = new CPHInline();
                sutMsg.CPH.Args["inputText"] = "";
                sutMsg.CPH.Args["rawInput"] = "";
                sutMsg.CPH.Args["message"] = "from message";
                sutMsg.CPH.Args["filePath"] = emptyFile;
                sutMsg.Execute();
                AssertEqual("from message", (string)sutMsg.CPH.Args["cleanedText"]);
            });

            RunTest("Auto-creates replacements.txt and applies default rules", () =>
            {
                var sut = new CPHInline();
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
                var sut = new CPHInline();
                sut.CPH.Args["inputText"] = "Preis: PRICE und price";
                sut.CPH.Args["findText"] = "price";
                sut.CPH.Args["replaceText"] = "$100 ($&) $$";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertEqual("Preis: $100 ($&) $$ und $100 ($&) $$", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Single filter with explicit empty replaceText removes target", () =>
            {
                var sut = new CPHInline();
                sut.CPH.Args["inputText"] = "Hallo GEHEIM Welt";
                sut.CPH.Args["findText"] = "geheim";
                sut.CPH.Args["replaceText"] = "";
                sut.CPH.Args["filePath"] = defaultReplFile;
                sut.Execute();

                AssertEqual("Hallo Welt", (string)sut.CPH.Args["cleanedText"]);
            });

            RunTest("Single filter without replaceText defaults to single space", () =>
            {
                var sut = new CPHInline();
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

                var sut = new CPHInline();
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

                var first = new CPHInline();
                first.CPH.Args["inputText"] = "alpha";
                first.CPH.Args["filePath"] = cacheFile;
                first.Execute();
                AssertEqual("1", (string)first.CPH.Args["cleanedText"]);
                AssertTrue(first.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "First call should load cache");

                var second = new CPHInline();
                second.CPH.Args["inputText"] = "alpha";
                second.CPH.Args["filePath"] = cacheFile;
                second.Execute();
                AssertEqual("1", (string)second.CPH.Args["cleanedText"]);
                AssertTrue(!second.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "Second call should hit cache");

                // Force reload via string argument "true"
                var reloadStr = new CPHInline();
                reloadStr.CPH.Args["inputText"] = "alpha";
                reloadStr.CPH.Args["filePath"] = cacheFile;
                reloadStr.CPH.Args["reloadCache"] = "true";
                reloadStr.Execute();
                AssertTrue(reloadStr.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "reloadCache='true' should reload");

                // Force reload via bool argument true
                var reloadBool = new CPHInline();
                reloadBool.CPH.Args["inputText"] = "alpha";
                reloadBool.CPH.Args["filePath"] = cacheFile;
                reloadBool.CPH.Args["reloadCache"] = true;
                reloadBool.Execute();
                AssertTrue(reloadBool.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "reloadCache=true should reload");

                // File timestamp modification triggers automatic reload
                Thread.Sleep(50);
                File.WriteAllText(cacheFile, "alpha=2\n");
                File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddSeconds(2));

                var updated = new CPHInline();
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

                var sut = new CPHInline();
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

                var sut = new CPHInline();
                sut.CPH.Args["inputText"] = "  hello   world  ";
                sut.CPH.Args["filePath"] = invalidPath;
                bool ok = sut.Execute();

                AssertTrue(ok, "Execute() should still return true");
                AssertEqual("hello world", (string)sut.CPH.Args["cleanedText"]);
                AssertTrue(sut.CPH.Logs.Exists(l => l.Contains("ERROR:")), "Error should be logged");
                AssertTrue(!sut.CPH.Logs.Exists(l => l.Contains("Cache geladen")), "Must not log fake cache load");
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
