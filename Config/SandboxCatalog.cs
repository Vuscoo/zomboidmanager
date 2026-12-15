namespace ZomboidManager;

/// <summary>
/// Dedicated category map for SandboxVars.lua (independent from server.ini IniCatalog).
/// Labels are resolved per UI language; unknown keys fall back to a prettified key.
/// </summary>
public static class SandboxCatalog
{
    public sealed record Meta(string DisplayName, string Category, string InputType = "text", int Order = 100);

    private sealed record Entry(string En, string De, string Uk, string CategoryKey, string InputType, int Order);

    private sealed record Category(string Key, string En, string De, string Uk);

    private static readonly Category[] Categories =
    [
        new("worldTime", "World & Time", "Welt & Zeit", "Світ і час"),
        new("zombies", "Zombies", "Zombies", "Зомбі"),
        new("loot", "Loot", "Loot", "Лут"),
        new("character", "Character & Skills", "Charakter & Skills", "Персонаж і навички"),
        new("combat", "Combat", "Kampf", "Бій"),
        new("vehicles", "Vehicles", "Fahrzeuge", "Транспорт"),
        new("farming", "Farming & Animals", "Landwirtschaft & Tiere", "Фермерство і тварини"),
        new("weather", "Weather & Nature", "Wetter & Natur", "Погода і природа"),
        new("illness", "Illness & Injury", "Krankheit & Verletzung", "Хвороби й травми"),
        new("map", "Map & Meta", "Map & Meta", "Карта і події"),
        new("multiplayer", "Multiplayer", "Multiplayer", "Мультиплеєр"),
        new("other", "Other", "Sonstiges", "Інше")
    ];

    private static readonly Dictionary<string, Entry> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MultiHitZombies"] = new("Multiple hits on zombies", "Mehrfachtreffer bei Zombies", "Декілька ударів по зомбі", "combat", "checkbox", 10),
        ["AttackBlockMovements"] = new("Attacks block movement", "Angriff blockiert Bewegung", "Атаки блокують рух", "combat", "checkbox", 20),
        ["MeleeHitReaction"] = new("Melee hit reaction", "Nahkampf-Trefferreaktion", "Реакція на удар у ближньому бою", "combat", "text", 30)
    };

    public static IReadOnlyCollection<string> KnownKeys => Map.Keys;

    public static Meta Resolve(string key, string value, string? language)
    {
        string lang = AppLocalizer.NormalizeLanguage(language);
        if (Map.TryGetValue(key, out Entry? entry))
        {
            return new Meta(
                lang == "de" ? entry.De : lang == "uk" ? entry.Uk : entry.En,
                CategoryName(entry.CategoryKey, lang),
                entry.InputType,
                entry.Order);
        }

        return new Meta(
            IniCatalog.PrettifyKey(key),
            CategoryName(Categorize(key), lang),
            InferInputType(key, value),
            500);
    }

    public static int CategorySortIndex(string category, string? language)
    {
        string lang = AppLocalizer.NormalizeLanguage(language);
        for (int index = 0; index < Categories.Length; index++)
        {
            Category candidate = Categories[index];
            string name = lang == "de" ? candidate.De : lang == "uk" ? candidate.Uk : candidate.En;
            if (string.Equals(name, category, StringComparison.OrdinalIgnoreCase))
                return index;
        }

        return 999;
    }

    private static string Categorize(string key)
    {
        if (Matches(key,
                "Zombie", "Zombies", "Population", "RespawnHours", "Rally", "Sight", "Hearing",
                "Memory", "Speed", "Strength", "Toughness", "Cognition", "Crawl", "FakeDead",
                "Thump", "Door", "Fence", "Sprinter", "Shambler", "Fast", "Slow", "Distribution"))
            return "zombies";

        if (Matches(key,
                "Loot", "Food", "Weapon", "Ammo", "Medical", "Literature", "Mechanic", "OtherLoot",
                "Rarity", "Container", "Refrigerator", "Freezer", "SurvivorHouse"))
            return "loot";

        if (Matches(key,
                "XP", "Skill", "Perk", "Character", "Stats", "Endurance", "Hunger", "Thirst",
                "Fatigue", "Stress", "Morale", "Panic", "Boredom", "Unhappiness", "Nutrition",
                "Calories", "Weight", "StarterKit", "Trait", "Profession"))
            return "character";

        if (Matches(key,
                "Hit", "Damage", "Combat", "Weapon", "Firearm", "Reload", "Aim", "Melee",
                "MultiHit", "Attack", "Injury", "Fracture", "Wound"))
            return "combat";

        if (Matches(key,
                "Car", "Vehicle", "Gas", "Fuel", "Engine", "Traffic", "Parking", "Siren"))
            return "vehicles";

        if (Matches(key,
                "Farm", "Plant", "Crop", "Animal", "Livestock", "Compost", "Nature", "Erosion",
                "PlantResilience", "Farming"))
            return "farming";

        if (Matches(key,
                "Weather", "Rain", "Snow", "Temperature", "Climate", "Fog", "Wind", "Day",
                "Night", "Moon", "Season", "Temperature"))
            return "weather";

        if (Matches(key,
                "Virus", "Infection", "Poison", "Illness", "Sickness", "Blood", "Mortality",
                "Transmission", "Incubation", "Zombification"))
            return "illness";

        if (Matches(key,
                "Map", "World", "Meta", "Helicopter", "MetaEvent", "Alarm", "HouseAlarm",
                "Generator", "Power", "Water", "Shutoff", "Electricity", "HoursFor",
                "Time", "StartMonth", "StartDay", "StartYear", "StartTime", "DayLength",
                "Fire", "Smoke", "Light"))
            return "worldTime";

        if (Matches(key,
                "Map", "Tile", "Room", "Building", "World", "Spawn", "Safehouse", "Faction"))
            return "map";

        if (Matches(key,
                "Player", "PVP", "Sleep", "Chat", "Voice", "Admin", "Connected", "Multiplayer"))
            return "multiplayer";

        return "other";
    }

    private static bool Matches(string key, params string[] needles) =>
        needles.Any(needle => key.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private static string InferInputType(string key, string value)
    {
        if (SandboxManager.IsLuaTableLiteral(value))
            return "lua_table";

        if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase))
            return "checkbox";

        if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            return "number";

        return "text";
    }

    private static string CategoryName(string key, string lang)
    {
        foreach (Category category in Categories)
        {
            if (string.Equals(category.Key, key, StringComparison.OrdinalIgnoreCase))
                return lang == "de" ? category.De : lang == "uk" ? category.Uk : category.En;
        }

        return lang == "de" ? "Sonstiges" : lang == "uk" ? "Інше" : "Other";
    }
}
