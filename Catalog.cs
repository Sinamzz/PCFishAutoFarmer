using System.Text;

namespace PCFishAutoFarmer;

public sealed record FishSpecies(string Code, string Name, int Tier, int Group, int Season);

public static class Catalog
{
    public const int BasicTier = 0;
    public const int CommonTier = 1;
    public const int UncommonTier = 2;
    public const int RareTier = 3;
    public const int LegendaryTier = 4;
    public const int MythicTier = 5;

    private static readonly FishSpecies[] All =
    {
        new("FS00000", "Goldfish", 0, 0, 0),
        new("FS00001", "Sunshine Tang", 1, 2, 0),
        new("FS00002", "Violet Dottyback", 1, 1, 0),
        new("FS00003", "Sapphire Chromis", 1, 3, 0),
        new("FS00004", "Flame Fantail", 1, 1, 0),
        new("FS00005", "Frostblue Sunfish", 1, 3, 0),
        new("FS00006", "Cherry Barb", 1, 2, 0),
        new("FS00007", "Moonhorn Tang", 1, 1, 0),
        new("FS00008", "Mossback Otocinclus", 1, 3, 0),
        new("FS00009", "Neon Cleaner Wrasse", 1, 2, 0),
        new("FS00041", "Frostblade", 1, 3, 0),

        new("FS00010", "Calico Koi", 2, 2, 0),
        new("FS00011", "Emberfin Snapper", 2, 1, 0),
        new("FS00012", "Pajama Cardinalfish", 2, 3, 0),
        new("FS00013", "Lagoon Chromis", 2, 2, 0),
        new("FS00014", "Copperband Butterflyfish", 2, 1, 0),
        new("FS00015", "Crimson Cardinalfish", 2, 3, 0),
        new("FS00016", "Banggai Starfin", 2, 1, 0),
        new("FS00017", "Golden Butterflyfish", 2, 2, 0),
        new("FS00018", "Neon Streak Tetra", 2, 3, 0),
        new("FS00042", "Sunburst Swirl", 2, 2, 0),
        new("FS00044", "Gingerbread Tadpole", 2, 3, 0),

        new("FS00019", "Prism Rainbowfish", 3, 3, 0),
        new("FS00020", "Cream Puff Puffer", 3, 1, 0),
        new("FS00021", "Blushing Firefish", 3, 2, 0),
        new("FS00022", "Royal Goldtail", 3, 3, 0),
        new("FS00023", "Skywing Flying Fish", 3, 2, 0),
        new("FS00024", "Jewel Mandarinfish", 3, 1, 0),
        new("FS00031", "Bluebolt Tuna", 3, 3, 0),
        new("FS00033", "Frostblue Ocean Sunfish", 3, 0, 1),
        new("FS00036", "Poltergold Goldfish", 3, 1, 0),
        new("FS00038", "Jack-o'-Bite Angler", 3, 0, 2),
        new("FS00043", "Pixelfin", 3, 2, 0),
        new("FS00045", "Velvet Ribbon Ray", 3, 1, 0),
        new("FS00046", "Marshmallow Puffer", 3, 3, 0),
        new("FS00049", "Snowball Fish", 3, 0, 3),

        new("FS00025", "Coral Clownfish", 4, 2, 0),
        new("FS00026", "Golden Seahorse", 4, 3, 0),
        new("FS00027", "Golden Moorish Idol", 4, 1, 0),
        new("FS00032", "Sunburst Ranchu", 4, 2, 0),
        new("FS00034", "Limeback Sea Turtle", 4, 0, 1),
        new("FS00037", "Bloodmoon Mola", 4, 3, 0),
        new("FS00039", "Frankenbolt Fish", 4, 0, 2),
        new("FS00047", "Sugarplum Pineconefish", 4, 1, 0),
        new("FS00048", "Treetop Starfin", 4, 1, 0),
        new("FS00050", "Tinsel Fantail", 4, 0, 3),
        new("FS00051", "Merry Giftfish", 4, 0, 3),

        new("FS00028", "Little Blue Whale", 5, 1, 0),
        new("FS00029", "Crimson Crown Lionfish", 5, 2, 0),
        new("FS00030", "Amethyst Betta", 5, 1, 0),
        new("FS00035", "Matsuri Octopus", 5, 0, 1),
        new("FS00040", "Will-o'-Wisp Jelly", 5, 0, 2),
        new("FS00052", "Nutcracker Lobster", 5, 0, 3),
        new("FS00053", "Jolly Reindeerfish", 5, 0, 3),
    };

    private static readonly Dictionary<string, FishSpecies> ByCode =
        All.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, FishSpecies> ByNormalizedName = BuildNameMap();

    private static readonly Dictionary<string, List<string>> SeasonalRecipes = BuildSeasonalRecipes();

    public static IReadOnlyList<FishSpecies> Species => All;

    public static IReadOnlySet<string> SeasonalProtectedTypes { get; } = BuildSeasonalProtectedSet();

    private static readonly Dictionary<string, HashSet<int>> SeasonalTypeSeasonMap = BuildSeasonalTypeSeasonMap();

    private static Dictionary<string, HashSet<int>> BuildSeasonalTypeSeasonMap()
    {
        var map = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in SeasonalRecipes)
        {
            int season = SeasonOfTarget(kv.Key);
            void Add(string code)
            {
                if (!map.TryGetValue(code, out var set)) map[code] = set = new HashSet<int>();
                set.Add(season);
            }
            Add(kv.Key);
            foreach (var ing in kv.Value) Add(ing);
        }
        return map;
    }

    public static IReadOnlyCollection<int> RecipeSeasonsForType(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return Array.Empty<int>();
        return SeasonalTypeSeasonMap.TryGetValue(code!, out var set) ? set : Array.Empty<int>();
    }

    private static Dictionary<string, FishSpecies> BuildNameMap()
    {
        var map = new Dictionary<string, FishSpecies>(StringComparer.OrdinalIgnoreCase);
        foreach (var sp in All)
        {
            var key = NormalizeName(sp.Name);
            if (!map.ContainsKey(key)) map[key] = sp;
        }
        return map;
    }

    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var sb = new StringBuilder(value.Length);
        bool lastSpace = false;
        foreach (var ch in value.Trim())
        {
            char c = ch;
            if (c == '\u2019' || c == '\u2018' || c == '\u02bc' || c == '`') c = '\'';
            if (c == '\u2013' || c == '\u2014' || c == '\u2212') c = '-';
            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(char.ToLowerInvariant(c));
                lastSpace = false;
            }
        }
        return sb.ToString().Trim();
    }

    public static FishSpecies? Find(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        return ByCode.TryGetValue(code.Trim(), out var sp) ? sp : null;
    }

    public static string Name(string? code)
    {
        var sp = Find(code);
        return sp?.Name ?? (string.IsNullOrWhiteSpace(code) ? "Unknown Fish" : code!);
    }

    public static string TierName(int tier) => tier switch
    {
        0 => "Basic",
        1 => "Common",
        2 => "Uncommon",
        3 => "Rare",
        4 => "Legendary",
        5 => "Mythic",
        _ => $"Tier {tier}"
    };

    public static FishSpecies? MatchNameToSpecies(string? plainName)
    {
        var normalized = NormalizeName(plainName);
        if (normalized.Length == 0) return null;
        if (ByNormalizedName.TryGetValue(normalized, out var exact)) return exact;

        foreach (var prefix in new[] { "pc fish ", "pc fish: ", "pc fish - " })
        {
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = normalized[prefix.Length..].Trim();
                if (ByNormalizedName.TryGetValue(rest, out var p)) return p;
            }
        }

        FishSpecies? best = null;
        int bestLen = 0;
        foreach (var sp in All)
        {
            var n = NormalizeName(sp.Name);
            if (n.Length > bestLen && normalized.Contains(n, StringComparison.OrdinalIgnoreCase))
            {
                best = sp; bestLen = n.Length;
            }
        }
        return best;
    }

    public static List<(string Code, string Name)> FindCodeHints(string text)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        var t = text.Trim().ToUpperInvariant();
        foreach (var sp in All)
        {
            if (sp.Code.Contains(t, StringComparison.OrdinalIgnoreCase) || sp.Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
                list.Add((sp.Code, sp.Name));
            if (list.Count >= 10) break;
        }
        return list;
    }

    private static Dictionary<string, List<string>> BuildSeasonalRecipes()
    {

        return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
        {

            ["FS00033"] = new() { "FS00014", "FS00007", "FS00009", "FS00008" },
            ["FS00034"] = new() { "FS00021", "FS00016", "FS00017", "FS00018" },
            ["FS00035"] = new() { "FS00027", "FS00020", "FS00023", "FS00022" },

            ["FS00038"] = new() { "FS00013", "FS00001", "FS00002", "FS00005" },
            ["FS00039"] = new() { "FS00031", "FS00010", "FS00011", "FS00015" },
            ["FS00040"] = new() { "FS00026", "FS00019", "FS00021", "FS00024" },

            ["FS00049"] = new() { "FS00044", "FS00041", "FS00006", "FS00004" },
            ["FS00050"] = new() { "FS00045", "FS00042", "FS00013", "FS00014" },
            ["FS00051"] = new() { "FS00046", "FS00042", "FS00012", "FS00010" },
            ["FS00052"] = new() { "FS00047", "FS00036", "FS00031", "FS00022" },
            ["FS00053"] = new() { "FS00048", "FS00043", "FS00023", "FS00020" },
        };
    }

    private static IReadOnlySet<string> BuildSeasonalProtectedSet()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in SeasonalRecipes)
        {
            set.Add(kv.Key);
            foreach (var ing in kv.Value) set.Add(ing);
        }
        return set;
    }

    public static bool IsSeasonalRecipeType(string? code)
        => !string.IsNullOrWhiteSpace(code) && SeasonalProtectedTypes.Contains(code!);

    public static IReadOnlyDictionary<string, List<string>> SeasonalRecipeMap => SeasonalRecipes;

    public static IReadOnlyCollection<string> SeasonalTargetTypes => SeasonalRecipes.Keys;

    public static int SeasonOfTarget(string targetCode)
    {
        var sp = Find(targetCode);
        return sp?.Season ?? 0;
    }

    public static SeasonalWatchFile BuildSeasonalWatchFile()
    {
        var file = new SeasonalWatchFile { GeneratedAtUtc = DateTime.UtcNow };
        var fishMap = new Dictionary<string, SeasonalFishInfo>(StringComparer.OrdinalIgnoreCase);

        void AddFish(string code, int season, string role, string purpose)
        {
            var sp = Find(code);
            if (sp == null) return;
            if (fishMap.TryGetValue(code, out var existing))
            {
                if (!existing.Purpose.Contains(purpose, StringComparison.OrdinalIgnoreCase))
                    existing.Purpose += "; " + purpose;
                if (!existing.Role.Contains(role, StringComparison.OrdinalIgnoreCase))
                    existing.Role += ", " + role;
                return;
            }
            fishMap[code] = new SeasonalFishInfo
            {
                Code = sp.Code,
                Name = sp.Name,
                Tier = sp.Tier,
                TierName = TierName(sp.Tier),
                Season = season > 0 ? season : sp.Season,
                Role = role,
                Purpose = purpose
            };
        }

        foreach (var kv in SeasonalRecipes)
        {
            string target = kv.Key;
            int season = SeasonOfTarget(target);
            AddFish(target, season, "Seasonal Target", $"Season {season} recipe target");
            var ingInfo = new List<SeasonalRecipeIngredient>();
            var allTypes = new List<string> { target };
            for (int idx = 0; idx < kv.Value.Count; idx++)
            {
                string ing = kv.Value[idx];
                int count;
                string role;
                if (season == 3)
                {

                    count = idx < 2 ? 2 : 3;
                    role = idx == 0 ? "Grade-1 Core x2 (x1 at grade>1)" : (idx == 1 ? "Grade-1 Support A x2 (x2 at grade>1)" : (idx == 2 ? "Support B x3" : "Support C x3"));
                }
                else
                {

                    count = idx == 0 ? 1 : 3;
                    role = idx == 0 ? "Core x1" : "Support x3";
                }
                AddFish(ing, season, "Recipe Ingredient", $"Season {season} ingredient for {Name(target)}");
                ingInfo.Add(new SeasonalRecipeIngredient
                {
                    Type = ing,
                    Name = Name(ing),
                    Stars = 1,
                    Count = count,
                    Role = role
                });
                allTypes.Add(ing);
            }
            string recipeText;
            if (season == 3)
            {
                recipeText = "Grade 1: " + string.Join(" + ", ingInfo.Select(i => $"{i.Name} x{i.Count}")) +
                             " | Grade g>1: previous grade target x1 + " +
                             string.Join(" + ", ingInfo.Select((i, idx) => $"{i.Name} grade g x{(idx == 0 ? 1 : (idx == 1 ? 2 : 3))}"));
            }
            else
            {
                recipeText = "Any grade g: core fish grade g x1 + supports grade g x3 each = 10 fish";
            }
            file.Recipes.Add(new SeasonalRecipeInfo
            {
                Season = season,
                Target = target,
                TargetName = Name(target),
                IngredientsByGrade = recipeText,
                IngredientsGrade1 = ingInfo,
                AllTypes = allTypes
            });
        }

        file.SeasonalFishTypes = fishMap.Values.OrderBy(x => x.Season).ThenBy(x => x.Code).ToList();
        return file;
    }
}
