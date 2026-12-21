using System.Text;

namespace ZomboidManager;

public sealed record IniModListPatchResult(
    bool Changed,
    IReadOnlyList<string> AddedWorkshopIds,
    IReadOnlyList<string> AddedModIds,
    string? BackupPath);

/// <summary>
/// Changes the Workshop/Mod lists of an existing server.ini. Adding IDs neither reorders nor
/// normalizes the configured lists. Only the two target lines are rewritten.
/// </summary>
public static class IniModListPatcher
{
    public const string WorkshopItemsKey = "WorkshopItems";
    public const string ModsKey = "Mods";

    private static readonly object WriteGate = new();

    public static IniModListPatchResult AppendMissing(
        string iniPath,
        IEnumerable<string>? workshopIds,
        IEnumerable<string>? modIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iniPath);
        List<string> newWorkshops = NormalizeWorkshopIds(workshopIds);
        List<string> newMods = NormalizeModIds(modIds);
        if (newWorkshops.Count == 0 && newMods.Count == 0)
        {
            return new IniModListPatchResult(
                Changed: false,
                AddedWorkshopIds: Array.Empty<string>(),
                AddedModIds: Array.Empty<string>(),
                BackupPath: null);
        }

        lock (WriteGate)
        {
            return AppendMissingCore(iniPath, newWorkshops, newMods);
        }
    }

    private static IniModListPatchResult AppendMissingCore(
        string iniPath,
        List<string> newWorkshops,
        List<string> newMods)
    {
        if (!File.Exists(iniPath))
            throw new FileNotFoundException("INI file not found.", iniPath);

        (byte[] originalBytes, FileStamp originalStamp) = ReadSnapshot(iniPath);
        TextFileFormat format = TextFileFormat.Detect(originalBytes);
        string text = format.Decode(originalBytes);
        List<IniLine> lines = SplitLines(
            text,
            out string defaultNewline,
            out bool endsWithNewline);

        int workshopLine = FindUniqueLine(lines, WorkshopItemsKey);
        int modsLine = FindUniqueLine(lines, ModsKey);

        var addedWorkshops = new List<string>();
        var addedMods = new List<string>();

        if (workshopLine >= 0)
        {
            lines[workshopLine].Text = AppendToLine(
                lines[workshopLine].Text,
                newWorkshops,
                addedWorkshops);
        }
        else if (newWorkshops.Count > 0)
        {
            AppendLine(
                lines,
                $"{WorkshopItemsKey}={string.Join(';', newWorkshops)}",
                defaultNewline,
                endsWithNewline);
            addedWorkshops.AddRange(newWorkshops);
        }

        if (modsLine >= 0)
        {
            lines[modsLine].Text = AppendToLine(
                lines[modsLine].Text,
                newMods,
                addedMods);
        }
        else if (newMods.Count > 0)
        {
            AppendLine(
                lines,
                $"{ModsKey}={string.Join(';', newMods)}",
                defaultNewline,
                endsWithNewline);
            addedMods.AddRange(newMods);
        }

        if (addedWorkshops.Count == 0 && addedMods.Count == 0)
        {
            return new IniModListPatchResult(
                Changed: false,
                AddedWorkshopIds: Array.Empty<string>(),
                AddedModIds: Array.Empty<string>(),
                BackupPath: null);
        }

        string backupPath = WriteLines(iniPath, lines, format, originalStamp);

        return new IniModListPatchResult(
            Changed: true,
            AddedWorkshopIds: addedWorkshops,
            AddedModIds: addedMods,
            BackupPath: backupPath);
    }

    /// <summary>
    /// Writes the Mods= entries in a new order, leaving out entries that are not part of it, and
    /// removes Workshop items. The expected lists are what the user edited; when the file no
    /// longer matches them, nothing is written.
    /// </summary>
    /// <param name="order">
    /// Entries in the new order: non-negative values are indexes into
    /// <paramref name="expectedModIds"/>; negative values reference new entries in
    /// <paramref name="addedModIds"/> as <c>-(index + 1)</c>.
    /// </param>
    /// <returns>The backup path, or null when there was nothing to change.</returns>
    public static string? Rearrange(
        string iniPath,
        IReadOnlyList<string> expectedWorkshopIds,
        IReadOnlyList<string> expectedModIds,
        IReadOnlyList<int> order,
        IReadOnlyCollection<string> removeWorkshopIds,
        IReadOnlyList<string>? addedModIds = null,
        IReadOnlyList<string>? addedWorkshopIds = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iniPath);
        List<string> addedMods = NormalizeModIds(addedModIds);
        if (order.Distinct().Count() != order.Count
            || order.Any(index =>
                index >= expectedModIds.Count
                || (index < 0 && -index - 1 >= addedMods.Count)))
        {
            throw new ArgumentException("The new mod order is invalid.", nameof(order));
        }

        lock (WriteGate)
        {
            (byte[] originalBytes, FileStamp originalStamp) = ReadSnapshot(iniPath);
            TextFileFormat format = TextFileFormat.Detect(originalBytes);
            List<IniLine> lines = SplitLines(format.Decode(originalBytes), out _, out _);
            int workshopLine = FindUniqueLine(lines, WorkshopItemsKey);
            int modsLine = FindUniqueLine(lines, ModsKey);
            List<string> workshops = ReadTokens(lines, workshopLine);
            List<string> mods = ReadTokens(lines, modsLine);
            if (!workshops.SequenceEqual(expectedWorkshopIds, StringComparer.Ordinal)
                || !mods.SequenceEqual(expectedModIds, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    "The mod list in the INI file changed in the meantime. Nothing was written; refresh and try again.");
            }

            List<string> newMods = order
                .Select(index => index >= 0 ? mods[index] : addedMods[-index - 1])
                .ToList();
            List<string> newWorkshops = workshops.Where(id => !removeWorkshopIds.Contains(id)).ToList();
            foreach (string workshopId in NormalizeWorkshopIds(addedWorkshopIds))
            {
                if (!newWorkshops.Contains(workshopId, StringComparer.Ordinal))
                    newWorkshops.Add(workshopId);
            }
            bool modsChanged = !newMods.SequenceEqual(mods, StringComparer.Ordinal);
            bool workshopsChanged = !newWorkshops.SequenceEqual(workshops, StringComparer.Ordinal);
            if (!modsChanged && !workshopsChanged)
                return null;

            if (modsChanged)
                ReplaceTokens(lines[modsLine], newMods);
            if (workshopsChanged)
                ReplaceTokens(lines[workshopLine], newWorkshops);
            return WriteLines(iniPath, lines, format, originalStamp);
        }
    }

    /// <summary>Keeps only the first of every repeated entry. Returns the backup path, or null without duplicates.</summary>
    public static string? RemoveDuplicates(string iniPath)
    {
        lock (WriteGate)
        {
            (byte[] originalBytes, FileStamp originalStamp) = ReadSnapshot(iniPath);
            TextFileFormat format = TextFileFormat.Detect(originalBytes);
            List<IniLine> lines = SplitLines(format.Decode(originalBytes), out _, out _);
            bool changed = false;
            foreach (string key in new[] { WorkshopItemsKey, ModsKey })
            {
                int index = FindUniqueLine(lines, key);
                List<string> tokens = ReadTokens(lines, index);
                List<string> unique = tokens
                    .DistinctBy(ModListChecker.PlainId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (unique.Count == tokens.Count)
                    continue;
                ReplaceTokens(lines[index], unique);
                changed = true;
            }

            return changed ? WriteLines(iniPath, lines, format, originalStamp) : null;
        }
    }

    private static List<string> ReadTokens(IReadOnlyList<IniLine> lines, int index) =>
        index < 0
            ? []
            : lines[index].Text[(lines[index].Text.IndexOf('=') + 1)..]
                .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

    private static void ReplaceTokens(IniLine line, IEnumerable<string> tokens) =>
        line.Text = line.Text[..(line.Text.IndexOf('=') + 1)] + string.Join(';', tokens);

    /// <summary>Replaces the file unless it changed since it was read. Returns the backup path.</summary>
    private static string WriteLines(
        string iniPath,
        IEnumerable<IniLine> lines,
        TextFileFormat format,
        FileStamp originalStamp)
    {
        byte[] updatedBytes = format.Encode(JoinLines(lines));
        string backupPath = iniPath + ".bak";
        string tempPath = iniPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(tempPath, updatedBytes);

            if (File.GetLastWriteTimeUtc(iniPath) != originalStamp.WriteTimeUtc
                || new FileInfo(iniPath).Length != originalStamp.Length)
            {
                throw new InvalidOperationException(
                    "The INI file changed while the mod list was being updated. Nothing was written; refresh and try again.");
            }

            try
            {
                File.Replace(tempPath, iniPath, backupPath);
            }
            catch (PlatformNotSupportedException)
            {
                CopyAndMoveFallback(tempPath, iniPath, backupPath, originalStamp);
            }
            catch (IOException)
            {
                CopyAndMoveFallback(tempPath, iniPath, backupPath, originalStamp);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }

        return backupPath;
    }

    private static void CopyAndMoveFallback(
        string tempPath,
        string iniPath,
        string backupPath,
        FileStamp expected)
    {
        if (!File.Exists(tempPath))
            return;

        if (File.GetLastWriteTimeUtc(iniPath) != expected.WriteTimeUtc
            || new FileInfo(iniPath).Length != expected.Length)
        {
            throw new InvalidOperationException(
                "The INI file changed while the mod list was being updated. Nothing was written; refresh and try again.");
        }

        File.Copy(iniPath, backupPath, overwrite: true);
        File.Move(tempPath, iniPath, overwrite: true);
    }

    private static string AppendToLine(
        string line,
        IReadOnlyList<string> candidates,
        ICollection<string> added)
    {
        int separatorIndex = line.IndexOf('=');
        if (separatorIndex < 0)
            return line;

        string prefix = line[..separatorIndex];
        string value = line[(separatorIndex + 1)..];
        List<string> existing = value
            .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token => token.Trim())
            .Where(token => !string.IsNullOrWhiteSpace(token))
            .ToList();

        var seen = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        var toAdd = new List<string>();
        foreach (string candidate in candidates)
        {
            if (seen.Add(candidate))
            {
                toAdd.Add(candidate);
                added.Add(candidate);
            }
        }

        if (toAdd.Count == 0)
            return line;

        string trimmedValue = value.TrimEnd();
        string separator = trimmedValue.Length == 0
            || trimmedValue.EndsWith(';')
            || trimmedValue.EndsWith(',')
            ? ""
            : ";";
        return $"{prefix}={trimmedValue}{separator}{string.Join(';', toAdd)}";
    }

    private static int FindUniqueLine(IReadOnlyList<IniLine> lines, string key)
    {
        int found = -1;
        for (int i = 0; i < lines.Count; i++)
        {
            int separatorIndex = lines[i].Text.IndexOf('=');
            if (separatorIndex < 0)
                continue;

            string candidateKey = lines[i].Text[..separatorIndex].Trim();
            if (!string.Equals(candidateKey, key, StringComparison.OrdinalIgnoreCase))
                continue;

            if (found >= 0)
            {
                throw new InvalidDataException(
                    $"The INI file contains more than one '{key}' line. " +
                    "Refusing to edit it because the server load order would be ambiguous.");
            }

            found = i;
        }

        return found;
    }

    private static void AppendLine(
        List<IniLine> lines,
        string text,
        string defaultNewline,
        bool endsWithNewline)
    {
        if (lines.Count > 0 && lines[^1].Ending.Length == 0)
            lines[^1].Ending = defaultNewline;

        lines.Add(new IniLine
        {
            Text = text,
            Ending = endsWithNewline ? defaultNewline : ""
        });
    }

    private static List<IniLine> SplitLines(
        string text,
        out string defaultNewline,
        out bool endsWithNewline)
    {
        var lines = new List<IniLine>();
        defaultNewline = "";
        endsWithNewline = false;
        int start = 0;
        int index = 0;
        while (index < text.Length)
        {
            char current = text[index];
            if (current != '\r' && current != '\n')
            {
                index++;
                continue;
            }

            string ending = current == '\r'
                && index + 1 < text.Length
                && text[index + 1] == '\n'
                ? "\r\n"
                : current.ToString();
            lines.Add(new IniLine
            {
                Text = text[start..index],
                Ending = ending
            });
            if (defaultNewline.Length == 0)
                defaultNewline = ending;

            index += ending.Length;
            start = index;
            if (index == text.Length)
                endsWithNewline = true;
        }

        if (start < text.Length)
        {
            lines.Add(new IniLine
            {
                Text = text[start..],
                Ending = ""
            });
        }

        if (defaultNewline.Length == 0)
            defaultNewline = Environment.NewLine;

        return lines;
    }

    private static string JoinLines(IEnumerable<IniLine> lines) =>
        string.Concat(lines.Select(line => line.Text + line.Ending));

    private static List<string> NormalizeWorkshopIds(IEnumerable<string>? ids)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in ids ?? Array.Empty<string>())
        {
            string id = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(id))
                continue;

            if (!ModWorkshopScanner.IsNumericWorkshopId(id))
                throw new ArgumentException($"Invalid Workshop ID: '{id}'.");

            if (seen.Add(id))
                result.Add(id);
        }

        return result;
    }

    private static List<string> NormalizeModIds(IEnumerable<string>? ids)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in ids ?? Array.Empty<string>())
        {
            string id = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(id))
                continue;

            if (id.Length > 128
                || id.Contains(';')
                || id.Contains(',')
                || id.Contains('\r')
                || id.Contains('\n')
                || id.Any(char.IsControl))
            {
                throw new ArgumentException($"Invalid Mod ID: '{id}'.");
            }

            if (seen.Add(id))
                result.Add(id);
        }

        return result;
    }

    private static (byte[] Bytes, FileStamp Stamp) ReadSnapshot(string iniPath)
    {
        DateTime beforeWriteTime = File.GetLastWriteTimeUtc(iniPath);
        using var stream = new FileStream(
            iniPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read);
        long length = stream.Length;
        byte[] bytes = new byte[length];
        stream.ReadExactly(bytes);
        DateTime afterWriteTime = File.GetLastWriteTimeUtc(iniPath);

        if (beforeWriteTime != afterWriteTime)
        {
            throw new InvalidOperationException(
                "The INI file changed while it was being read. Nothing was written; refresh and try again.");
        }

        return (bytes, new FileStamp(afterWriteTime, length));
    }

    private sealed record FileStamp(DateTime WriteTimeUtc, long Length);

    private sealed class IniLine
    {
        public string Text { get; set; } = "";
        public string Ending { get; set; } = "";
    }

    private sealed class TextFileFormat
    {
        private TextFileFormat(Encoding encoding, byte[] preamble)
        {
            Encoding = encoding;
            Preamble = preamble;
        }

        private Encoding Encoding { get; }

        private byte[] Preamble { get; }

        public static TextFileFormat Detect(byte[] bytes)
        {
            if (bytes.Length >= 3
                && bytes[0] == 0xEF
                && bytes[1] == 0xBB
                && bytes[2] == 0xBF)
            {
                return new TextFileFormat(
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: true),
                    new byte[] { 0xEF, 0xBB, 0xBF });
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return new TextFileFormat(
                    Encoding.Unicode,
                    new byte[] { 0xFF, 0xFE });
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return new TextFileFormat(
                    Encoding.BigEndianUnicode,
                    new byte[] { 0xFE, 0xFF });
            }

            try
            {
                _ = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                    .GetString(bytes);
                return new TextFileFormat(
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    Array.Empty<byte>());
            }
            catch (DecoderFallbackException)
            {
                return new TextFileFormat(Encoding.Latin1, Array.Empty<byte>());
            }
        }

        public string Decode(byte[] bytes)
        {
            int offset = Preamble.Length > 0 && bytes.AsSpan().StartsWith(Preamble)
                ? Preamble.Length
                : 0;
            return Encoding.GetString(bytes, offset, bytes.Length - offset);
        }

        public byte[] Encode(string text)
        {
            byte[] body = Encoding.GetBytes(text);
            if (!string.Equals(Encoding.GetString(body), text, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "The INI file encoding cannot represent the new Mod IDs. Nothing was written.");
            }

            if (Preamble.Length == 0)
                return body;

            byte[] result = new byte[Preamble.Length + body.Length];
            Buffer.BlockCopy(Preamble, 0, result, 0, Preamble.Length);
            Buffer.BlockCopy(body, 0, result, Preamble.Length, body.Length);
            return result;
        }
    }
}
