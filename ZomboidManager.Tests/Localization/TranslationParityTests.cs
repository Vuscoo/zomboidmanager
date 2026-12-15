using System.Text.RegularExpressions;

namespace ZomboidManager.Tests;

public class TranslationParityTests
{
    private static readonly string[] WebDictionaryNames = ["EN", "DE", "UK"];

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            bool hasWebTranslations = File.Exists(Path.Combine(directory.FullName, "wwwroot", "js", "i18n.js"));
            bool hasBackendTranslations = File.Exists(Path.Combine(directory.FullName, "Localization", "AppLocalizer.cs"));
            if (hasWebTranslations && hasBackendTranslations)
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Repository root with source translation files not found.");
    }

    private static Dictionary<string, string> ReadDictionary(string name)
    {
        string source = File.ReadAllText(
            Path.Combine(RepoRoot(), "wwwroot", "js", "locales", $"{name.ToLowerInvariant()}.js"));
        int start = source.IndexOf($"const {name} = {{", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Dictionary {name} not found.");

        int end = source.IndexOf("};", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Dictionary {name} is not terminated.");

        string block = source[start..end];
        MatchCollection matches = Regex.Matches(
            block,
            @"""([^""]+)""\s*:\s*""((?:[^""\\]|\\.)*)""",
            RegexOptions.CultureInvariant);

        return matches.ToDictionary(
            match => match.Groups[1].Value,
            match => match.Groups[2].Value,
            StringComparer.Ordinal);
    }

    private static Dictionary<string, string>[] ReadWebDictionaries() =>
        WebDictionaryNames.Select(ReadDictionary).ToArray();

    private static HashSet<string> UsedKeys()
    {
        string root = RepoRoot();
        string appJs = File.ReadAllText(Path.Combine(root, "wwwroot", "js", "app.js"));
        string html = File.ReadAllText(Path.Combine(root, "wwwroot", "index.html"));

        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match match in Regex.Matches(
                     appJs,
                     @"\btr\(\s*""([^""]+)""",
                     RegexOptions.CultureInvariant))
        {
            keys.Add(match.Groups[1].Value);
        }

        foreach (Match match in Regex.Matches(
                     appJs,
                     @"\bfillTemplate\(\s*""([^""]+)""",
                     RegexOptions.CultureInvariant))
        {
            keys.Add(match.Groups[1].Value);
        }

        foreach (Match match in Regex.Matches(
                     html,
                     @"data-i18n(?:-placeholder|-html|-aria-label)?=""([^""]+)""",
                     RegexOptions.CultureInvariant))
        {
            keys.Add(match.Groups[1].Value);
        }

        return keys;
    }

    [Fact]
    public void WebDictionaries_HaveSameKeys()
    {
        Dictionary<string, string>[] dictionaries = ReadWebDictionaries();
        for (int index = 1; index < dictionaries.Length; index++)
        {
            AssertSameKeys(
                dictionaries[0],
                dictionaries[index],
                WebDictionaryNames[0],
                WebDictionaryNames[index]);
        }
    }

    [Fact]
    public void EveryUsedKey_ExistsInEveryWebDictionary()
    {
        HashSet<string> used = UsedKeys();
        Dictionary<string, string>[] dictionaries = ReadWebDictionaries();

        for (int index = 0; index < dictionaries.Length; index++)
        {
            string[] missing = used
                .Except(dictionaries[index].Keys)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();
            Assert.True(
                missing.Length == 0,
                $"{WebDictionaryNames[index]} is missing used keys: {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void WebDictionaryValues_AreNotEmpty()
    {
        Dictionary<string, string>[] dictionaries = ReadWebDictionaries();

        foreach (Dictionary<string, string> dictionary in dictionaries)
        {
            Assert.Empty(dictionary.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key));
        }
    }

    [Fact]
    public void GermanAndUkrainianPlaceholders_MatchEnglishPlaceholders()
    {
        Dictionary<string, string> en = ReadDictionary("EN");

        foreach (string name in new[] { "DE", "UK" })
        {
            Dictionary<string, string> translated = ReadDictionary(name);
            foreach (KeyValuePair<string, string> pair in en)
            {
                Assert.True(translated.ContainsKey(pair.Key), $"{name} key missing: {pair.Key}");
                Assert.Equal(Placeholders(pair.Value), Placeholders(translated[pair.Key]));
            }
        }
    }

    [Fact]
    public void EnglishUiSources_DoNotContainGermanText()
    {
        var german = new Regex(
            @"[äöüßÄÖÜ]|\b(Quelle|Workshop-IDs|Mod-IDs|INI-Dateien|Alle Dateien|Einträge|Semikolon|gehören|Trenner|Übersicht|Sonstiges|Allgemein|Netzwerk|Sicherheit|Spieler|Kampf|Fahrzeuge|Wetter|Krankheit|Leistung|Welt|Stunden|Minuten|Löschen|Speichern|Abbrechen)\b",
            RegexOptions.CultureInvariant);

        string root = RepoRoot();
        Assert.DoesNotMatch(german, File.ReadAllText(Path.Combine(root, "wwwroot", "js", "app.js")));
        Assert.DoesNotMatch(german, File.ReadAllText(Path.Combine(root, "wwwroot", "index.html")));

        foreach (string file in Directory.GetFiles(Path.Combine(root, "UI"), "*.cs"))
        {
            Assert.False(
                german.IsMatch(File.ReadAllText(file)),
                $"German text in UI source '{Path.GetFileName(file)}'.");
        }

        Dictionary<string, string> en = ReadDictionary("EN");
        foreach (KeyValuePair<string, string> pair in en)
        {
            Assert.False(
                german.IsMatch(pair.Value),
                $"German text in EN key '{pair.Key}': {pair.Value}");
        }
    }

    [Fact]
    public void CSharpDictionaries_HaveSameKeys()
    {
        HashSet<string> en = ReadCSharpKeys("BuildEn()");

        foreach (string marker in new[] { "BuildDe()", "BuildUk()" })
        {
            HashSet<string> translated = ReadCSharpKeys(marker);
            string[] missing = en
                .Except(translated)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();
            string[] extra = translated
                .Except(en)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();

            Assert.True(missing.Length == 0, $"{marker} is missing keys: {string.Join(", ", missing)}");
            Assert.True(extra.Length == 0, $"{marker} has extra keys: {string.Join(", ", extra)}");
        }
    }

    [Fact]
    public void CSharpGermanAndUkrainianPlaceholders_MatchEnglishPlaceholders()
    {
        Dictionary<string, string> en = ReadCSharpDictionary("BuildEn()");

        foreach (string marker in new[] { "BuildDe()", "BuildUk()" })
        {
            Dictionary<string, string> translated = ReadCSharpDictionary(marker);
            foreach (KeyValuePair<string, string> pair in en)
            {
                Assert.True(translated.ContainsKey(pair.Key), $"{marker} key missing: {pair.Key}");
                Assert.Equal(Placeholders(pair.Value), Placeholders(translated[pair.Key]));
            }
        }
    }

    [Fact]
    public void EveryUiKey_ExistsInEveryCSharpDictionary()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        string uiDirectory = Path.Combine(RepoRoot(), "UI");
        foreach (string file in Directory.GetFiles(uiDirectory, "MainForm*.cs"))
        {
            foreach (Match match in Regex.Matches(
                         File.ReadAllText(file),
                         @"\bUi\(\s*""([^""]+)""",
                         RegexOptions.CultureInvariant))
            {
                used.Add(match.Groups[1].Value);
            }
        }

        foreach (string marker in new[] { "BuildEn()", "BuildDe()", "BuildUk()" })
        {
            HashSet<string> keys = ReadCSharpKeys(marker);
            string[] missing = used
                .Except(keys)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();
            Assert.True(missing.Length == 0, $"{marker} is missing UI keys: {string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void NormalizeLanguage_RecognizesUkrainian()
    {
        Assert.Equal("uk", AppLocalizer.NormalizeLanguage("uk"));
        Assert.Equal("uk", AppLocalizer.NormalizeLanguage("UK"));
        Assert.Equal("de", AppLocalizer.NormalizeLanguage("de"));
        Assert.Equal("en", AppLocalizer.NormalizeLanguage("fr"));
        Assert.Equal("en", AppLocalizer.NormalizeLanguage(null));
    }

    private static void AssertSameKeys(
        Dictionary<string, string> expected,
        Dictionary<string, string> actual,
        string expectedName,
        string actualName)
    {
        string[] missing = expected
            .Keys
            .Except(actual.Keys)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();
        string[] extra = actual
            .Keys
            .Except(expected.Keys)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        Assert.True(missing.Length == 0, $"{actualName} is missing keys from {expectedName}: {string.Join(", ", missing)}");
        Assert.True(extra.Length == 0, $"{actualName} has keys not in {expectedName}: {string.Join(", ", extra)}");
    }

    private static string[] Placeholders(string value) =>
        Regex.Matches(value, @"\{[^{}]+\}", RegexOptions.CultureInvariant)
            .Select(match => match.Value)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

    private static Dictionary<string, string> ReadCSharpDictionary(string methodMarker)
    {
        string fileName = methodMarker switch
        {
            "BuildEn()" => "AppLocalizer.En.cs",
            "BuildDe()" => "AppLocalizer.De.cs",
            "BuildUk()" => "AppLocalizer.Uk.cs",
            _ => throw new ArgumentOutOfRangeException(nameof(methodMarker), methodMarker),
        };
        string source = File.ReadAllText(Path.Combine(RepoRoot(), "Localization", fileName));
        int start = source.IndexOf(methodMarker + " =>", StringComparison.Ordinal);
        Assert.True(start >= 0, $"C# dictionary method {methodMarker} not found.");

        int end = source.IndexOf(".ToFrozenDictionary();", start, StringComparison.Ordinal);
        Assert.True(end > start, $"C# dictionary {methodMarker} is not terminated.");

        string block = source[start..end];
        MatchCollection matches = Regex.Matches(
            block,
            @"\[""([^""]+)""\]\s*=\s*""((?:[^""\\]|\\.)*)""",
            RegexOptions.CultureInvariant);

        Dictionary<string, string> dictionary = matches.ToDictionary(
            match => match.Groups[1].Value,
            match => match.Groups[2].Value,
            StringComparer.Ordinal);
        Assert.Equal(matches.Count, dictionary.Count);
        return dictionary;
    }

    private static HashSet<string> ReadCSharpKeys(string methodMarker) =>
        ReadCSharpDictionary(methodMarker).Keys.ToHashSet(StringComparer.Ordinal);
}
