using System.Text.Json;

namespace PCFishAutoFarmer;

public sealed class ProtectionService
{
    private readonly AppSettings _settings;
    private Dictionary<string, PriceQuote> _byTypeStars = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, PriceQuote> _byHash = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _seasonalPurpose = new(StringComparer.OrdinalIgnoreCase);

    public PriceCache? Cache { get; private set; }
    public decimal ThresholdUsd => _settings.PriceLockUsd;

    public event Action? Changed;

    public ProtectionService(AppSettings settings)
    {
        _settings = settings;
        RebuildSeasonalPurpose();
    }

    private void RebuildSeasonalPurpose()
    {
        _seasonalPurpose = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var file = Catalog.BuildSeasonalWatchFile();
            foreach (var f in file.SeasonalFishTypes)
            {
                string desc = $"Seasonal {(f.Purpose.Contains("target", StringComparison.OrdinalIgnoreCase) ? "Target" : "Recipe Ingredient")} S{f.Season}";
                _seasonalPurpose[f.Code] = desc;
            }
        }
        catch { }
    }

    public void LoadCacheFromDisk()
    {
        try
        {
            if (!File.Exists(AppPaths.PriceCacheFile)) return;
            var cache = JsonSerializer.Deserialize<PriceCache>(File.ReadAllText(AppPaths.PriceCacheFile), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (cache != null)
            {
                ApplyCache(cache, announceLocks: true);
            }
        }
        catch (Exception ex)
        {
            Logger.Write($"PRICE CACHE: failed to load {AppPaths.PriceCacheFile}: {ex.Message}");
        }
    }

    public void ApplyCache(PriceCache? cache, bool announceLocks)
    {
        Cache = cache;
        var byType = new Dictionary<string, PriceQuote>(StringComparer.OrdinalIgnoreCase);
        var byHash = new Dictionary<string, PriceQuote>(StringComparer.OrdinalIgnoreCase);
        if (cache?.Items != null)
        {
            foreach (var q in cache.Items)
            {
                q.Locked = q.PriceUsd > _settings.PriceLockUsd;
                if (!string.IsNullOrWhiteSpace(q.HashName)) byHash[q.HashName] = q;
                if (!string.IsNullOrWhiteSpace(q.Type) && q.Stars >= 1 && q.Stars <= 5)
                {
                    string key = Key(q.Type, q.Stars);
                    if (!byType.TryGetValue(key, out var old) || q.PriceUsd < old.PriceUsd) byType[key] = q;
                }
            }
        }
        _byTypeStars = byType;
        _byHash = byHash;

        if (announceLocks && cache != null)
        {
            var locked = GetLockedQuotes();
            if (_settings.ProtectPriceLocked)
            {
                Logger.Write($"PRICE LOCK: evaluated {cache.Items.Count} market quotes at threshold ${_settings.PriceLockUsd:F2}; {locked.Count} items are above threshold and locked (restricted).");
                foreach (var q in locked.OrderByDescending(x => x.LockPriceUsd))
                {
                    Logger.Write($"PRICE LOCKED: {q.Name} [{q.Type}] {q.Stars}★ lowest=${q.PriceUsd:F2}" + (q.MedianPriceUsd.HasValue ? $" median=${q.MedianPriceUsd.Value:F2}" : "") + $" > ${_settings.PriceLockUsd:F2} -> RESTRICTED (do not breed/merge)");
                }
            }
            else
            {
                Logger.Write($"PRICE LOCK: evaluated {cache.Items.Count} market quotes at threshold ${_settings.PriceLockUsd:F2}; {locked.Count} items are above threshold, but price-lock restriction is DISABLED in Settings -> not restricted by price.");
            }
        }
        Changed?.Invoke();
    }

    public List<PriceQuote> GetLockedQuotes()
    {
        if (Cache?.Items == null) return new List<PriceQuote>();
        return Cache.Items.Where(x => x.PriceUsd > _settings.PriceLockUsd)
            .OrderByDescending(x => x.PriceUsd).ToList();
    }

    public static string Key(string type, int stars) => $"{type?.Trim().ToUpperInvariant()}|{stars}";

    public bool TryGetQuote(string type, int stars, out PriceQuote quote)
    {
        quote = new PriceQuote();
        if (string.IsNullOrWhiteSpace(type) || stars < 1 || stars > 5) return false;
        return _byTypeStars.TryGetValue(Key(type, stars), out quote!);
    }

    public bool TryGetQuoteByHash(string hash, out PriceQuote quote)
    {
        quote = new PriceQuote();
        if (string.IsNullOrWhiteSpace(hash)) return false;
        return _byHash.TryGetValue(hash, out quote!);
    }

    public string PriceTextFor(FishDto f)
    {
        if (TryGetQuote(f.ty, f.Grade, out var q)) return $"${q.PriceUsd:0.00}";
        return "N/A";
    }

    public RestrictionInfo Evaluate(FishDto f, bool includePrice = true)
    {
        var info = new RestrictionInfo();
        if (f == null) return info;
        var reasons = new List<string>();

        if (_settings.ProtectLegendary && f.Tier == Catalog.LegendaryTier)
        {
            info.HardProtected = true;
            reasons.Add("Legendary (do not touch)");
        }
        if (_settings.ProtectMythic && f.Tier >= Catalog.MythicTier)
        {
            info.HardProtected = true;
            reasons.Add("Mythic (do not touch)");
        }
        if (_settings.ProtectFiveStar && f.Grade >= 5)
        {
            info.HardProtected = true;
            reasons.Add("5★ (do not touch)");
        }
        var sp = Catalog.Find(f.ty);
        if (_settings.ProtectSeasonalFish && sp != null && sp.Season > 0)
        {
            info.HardProtected = true;
            reasons.Add($"Seasonal Fish S{sp.Season}");
        }
        if (Catalog.IsSeasonalRecipeType(f.ty))
        {
            var recipeSeasons = Catalog.RecipeSeasonsForType(f.ty);
            bool protectThis = false;
            foreach (var s in recipeSeasons)
            {
                if (s == 1 && _settings.ProtectSeason1Recipes) protectThis = true;
                if (s == 2 && _settings.ProtectSeason2Recipes) protectThis = true;
                if (s == 3 && _settings.ProtectSeason3Recipes) protectThis = true;
            }
            if (protectThis)
            {
                info.HardProtected = true;
                string purpose = _seasonalPurpose.TryGetValue(f.ty, out var p) ? p : "Seasonal Recipe Fish";
                reasons.Add(purpose);
            }
            else if (recipeSeasons.Count > 0)
            {
                reasons.Add("Seasonal recipe fish (protection disabled for its season in Settings)");
            }
        }
        if (_settings.ProtectPriceLocked && includePrice && TryGetQuote(f.ty, f.Grade, out var q) && q.PriceUsd > _settings.PriceLockUsd)
        {
            info.PriceProtected = true;
            string median = q.MedianPriceUsd.HasValue ? $", median ${q.MedianPriceUsd.Value:0.00}" : "";
            reasons.Add($"Market lowest price ${q.PriceUsd:0.00}{median} > ${_settings.PriceLockUsd:0.00} (price locked)");
        }
        if (f.Tier <= Catalog.BasicTier)
        {
            info.BasicBlocked = true;
            reasons.Add("Basic fish (cannot be selected)");
        }
        info.Reasons = reasons.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (_settings.IsManuallyUnrestricted(f.id) && (info.HardProtected || info.PriceProtected))
        {
            info.ManualOverride = true;
            string original = string.Join("; ", info.Reasons);
            info.Reasons = new List<string> { "Manually un-restricted by user" + (original.Length > 0 ? $" (overrides: {original})" : "") };
        }
        info.Restricted = (info.HardProtected || info.PriceProtected) && !info.ManualOverride;
        return info;
    }

    public int ManualOverrideCount
    {
        get
        {
            var ids = _settings.UnrestrictedFishIds;
            return ids == null ? 0 : ids.Count(x => !string.IsNullOrWhiteSpace(x));
        }
    }

    public bool AllowFish(FishDto? f)
    {
        if (f == null || string.IsNullOrWhiteSpace(f.id)) return false;
        _settings.UnrestrictedFishIds ??= new List<string>();
        if (_settings.UnrestrictedFishIds.Any(x => string.Equals(x, f.id, StringComparison.OrdinalIgnoreCase))) return false;
        string reasons = string.Join("; ", Evaluate(f, includePrice: true).Reasons);
        _settings.UnrestrictedFishIds.Add(f.id);
        _settings.Normalize();
        SettingsStore.Save(_settings);
        Logger.Write($"RESTRICTED: manually un-restricted {f.Name} [{f.ty}] {f.TierName} {f.Grade}★ id={f.id} | was: {reasons}");
        Logger.Event("manual_unrestrict", new { id = f.id, type = f.ty, tier = f.Tier, stars = f.Grade, was = reasons });
        Changed?.Invoke();
        return true;
    }

    public int PruneManualOverrides(IEnumerable<string> presentIds)
    {
        if (_settings.UnrestrictedFishIds == null || _settings.UnrestrictedFishIds.Count == 0) return 0;
        var set = new HashSet<string>(presentIds.Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.OrdinalIgnoreCase);
        int removed = _settings.UnrestrictedFishIds.RemoveAll(id => !set.Contains(id));
        if (removed > 0)
        {
            SettingsStore.Save(_settings);
            Logger.Write($"RESTRICTED: removed {removed} manual un-restrict override(s) for fish that are no longer in the inventory.");
        }
        return removed;
    }

    public int ClearManualOverrides(string reason)
    {
        int n = ManualOverrideCount;
        if (n == 0)
        {
            Logger.Write($"RESTRICTIONS REFRESH ({reason}): no manual overrides to clear; all restriction rules already applied.");
            Changed?.Invoke();
            return 0;
        }
        _settings.UnrestrictedFishIds.Clear();
        SettingsStore.Save(_settings);
        Logger.Write($"RESTRICTIONS REFRESH ({reason}): cleared {n} manual override(s); re-applied all restriction rules to every fish.");
        Logger.Event("restrictions_refresh", new { reason, cleared = n });
        Changed?.Invoke();
        return n;
    }
}
