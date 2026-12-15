namespace ZomboidManager;

public sealed record ServerDataPathInfo(
    string EffectivePath,
    string Source,
    bool IsAuto,
    string Hint,
    string Warning,
    string SuggestedPath,
    string SuggestedSource,
    bool ShowUseAuto);

public static class ServerDataPathInfoBuilder
{
    public static ServerDataPathInfo Build(
        AppConfig config,
        Func<string, object[], string> text,
        Func<ServerDataPathSource, string> sourceLabel,
        Func<string, bool>? directoryExists = null)
    {
        ServerDataPathResolution resolution = ServerDataPathResolver.ResolveConfigured(config, directoryExists);
        string effectivePath = resolution.DataPath ?? string.Empty;
        string source = sourceLabel(resolution.Source);
        string suggestedPath = resolution.SuggestedDataPath ?? string.Empty;
        string suggestedSource = sourceLabel(resolution.SuggestedSource);
        string hint = string.Empty;
        string warning = string.Empty;
        bool hasManualOverride = !string.IsNullOrWhiteSpace(config.ZomboidDataPath);
        bool showUseAuto = hasManualOverride && !resolution.MatchesAuto;

        if (resolution.IsAuto)
        {
            hint = string.IsNullOrWhiteSpace(effectivePath)
                ? text("settings.zomboidAutoNotFound", Array.Empty<object>())
                : resolution.DataPathExists
                    ? text("settings.zomboidAutoDetected", new object[] { effectivePath, source })
                    : text("settings.zomboidAutoPending", new object[] { effectivePath, source });
        }
        else if (hasManualOverride && resolution.Conflict == ServerDataPathConflict.None)
        {
            hint = resolution.MatchesAuto
                ? text("settings.zomboidMatchesAuto", Array.Empty<object>())
                : text("settings.zomboidManualOverride", Array.Empty<object>());
        }

        switch (resolution.Conflict)
        {
            case ServerDataPathConflict.ExplicitPathMissing:
                warning = string.IsNullOrWhiteSpace(suggestedPath)
                    ? text("settings.zomboidExplicitMissing", new object[] { effectivePath })
                    : text(
                        "settings.zomboidExplicitMissingSuggestion",
                        new object[] { effectivePath, suggestedPath, suggestedSource });
                break;

            case ServerDataPathConflict.ExplicitPathLooksLikeInstallFolder:
                warning = string.IsNullOrWhiteSpace(suggestedPath)
                    ? text("settings.zomboidInstallFolderNoSuggestion", Array.Empty<object>())
                    : text(
                        "settings.zomboidInstallFolder",
                        new object[] { suggestedPath, suggestedSource });
                break;

            case ServerDataPathConflict.AmbiguousAuto:
                warning = text("settings.zomboidAmbiguousAuto", Array.Empty<object>());
                break;
        }

        return new ServerDataPathInfo(
            effectivePath,
            source,
            resolution.IsAuto,
            hint,
            warning,
            suggestedPath,
            suggestedSource,
            showUseAuto);
    }
}
