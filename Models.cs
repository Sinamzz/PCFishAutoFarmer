using System.Text.Json.Serialization;

namespace PCFishAutoFarmer;

public sealed class FishDto
{
    public string id { get; set; } = "";
    public string sp { get; set; } = "";
    public string ty { get; set; } = "";
    public int tier { get; set; } = -1;
    public int stars { get; set; } = -1;
    public int variant { get; set; }
    public int growth { get; set; }
    public int bc { get; set; }
    public int bm { get; set; }
    public int serverBc { get; set; } = -1;
    public bool pl { get; set; }
    public bool lk { get; set; }
    public string? nx { get; set; }

    [JsonIgnore]
    public int Tier => tier >= 0 ? tier : 0;

    [JsonIgnore]
    public int Grade
    {
        get
        {
            if (stars >= 1 && stars <= 5) return stars;
            var parts = (sp ?? "").Split('_');
            if (parts.Length == 4 && int.TryParse(parts[3], out var v) && v >= 1 && v <= 5) return v;
            return 0;
        }
    }

    [JsonIgnore]
    public string Name => Catalog.Name(ty);

    [JsonIgnore]
    public string TierName => Catalog.TierName(Tier);

    [JsonIgnore]
    public string StarsText => new string('★', Math.Clamp(Grade, 0, 5)) + new string('☆', 5 - Math.Clamp(Grade, 0, 5));

    public string DescribeShort() => $"{Name} [{ty}] {TierName} {Grade}★ (bc={bc}/{bm}, id={ShortId})";

    public string ShortId => id.Length <= 8 ? id : id[..8];
}

public sealed class BridgeMessage
{
    public string? type { get; set; }
    public string? ver { get; set; }
    public string? mode { get; set; }
    public string? apiStatus { get; set; }
    public int port { get; set; }
    public int minInterval { get; set; }
    public string? cmd { get; set; }
    public bool ok { get; set; }
    public bool isNew { get; set; }
    public string? id { get; set; }
    public string? msg { get; set; }
    public string? errorKind { get; set; }
    public string? requestId { get; set; } = "";
    public bool terminal { get; set; } = true;

    public bool breedPending { get; set; }
    public bool gameBusy { get; set; }
    public bool inputBlocked { get; set; }
    public bool networkBusy { get; set; }
    public bool networkReady { get; set; }
    public string? networkReadyReason { get; set; } = "";
    public bool functionWindowOpen { get; set; }
    public bool serverInventoryReady { get; set; }
    public int actionWaitSeconds { get; set; }
    public bool game { get; set; }
    public bool armed { get; set; }
    public bool cfg { get; set; }
    public int actions { get; set; }
    public int total { get; set; }
    public int breedable { get; set; }
    public int exhausted { get; set; }
    public int maxMerge { get; set; }
    public string? summary { get; set; }
    public int charge { get; set; } = -1;
    public int tankLevel { get; set; } = -1;
    public int tankExp { get; set; } = -1;
    public bool canLevelUp { get; set; }
    public int secToHeart { get; set; } = -1;
    public string? detail { get; set; }
    public bool windowLocked { get; set; }
    public string? windowLockReason { get; set; }
    public int windowChecksOk { get; set; }
    public int count { get; set; }
    public List<FishDto>? fish { get; set; }
    public List<string>? collectionTypes { get; set; }
}

public sealed class AppSettings
{
    public bool AutoRun { get; set; } = true;
    public int MinDelayMinutes { get; set; } = 10;
    public int MaxDelayMinutes { get; set; } = 15;

    public int WorkerPort { get; set; } = 27778;
    public string WorkerPath { get; set; } = "";
    public string GameExePath { get; set; } = "";
    public string SteamAppId { get; set; } = "4842670";

    public bool LaunchGameViaSteam { get; set; } = true;
    public bool CloseGameAfterCycle { get; set; } = false;

    public decimal PriceLockUsd { get; set; } = 1.00m;
    public bool PriceFetchOnStartup { get; set; } = true;
    public bool ProtectLegendary { get; set; } = true;
    public bool ProtectMythic { get; set; } = true;
    public bool ProtectFiveStar { get; set; } = true;
    public bool ProtectSeasonalFish { get; set; } = true;
    public bool ProtectPriceLocked { get; set; } = true;
    public bool ProtectSeason1Recipes { get; set; } = false;
    public bool ProtectSeason2Recipes { get; set; } = false;
    public bool ProtectSeason3Recipes { get; set; } = true;

    public int RetryConnectAttempts { get; set; } = 3;
    public int RetryConnectDelaySeconds { get; set; } = 10;
    public int RetryActionAttempts { get; set; } = 2;
    public int RetryActionDelaySeconds { get; set; } = 5;
    public int ConnectionRecoveryGraceSeconds { get; set; } = 300;
    public int MaxGameRestarts { get; set; } = 5;
    public int ActionIntervalSeconds { get; set; } = 60;
    public int MaxBreedsPerCycle { get; set; } = 25;
    public int MaxMergesPerCycle { get; set; } = 30;
    public int MaxActionsPerCycle { get; set; } = 60;
    public bool DryRun { get; set; } = false;
    public int HistoryHours { get; set; } = 24;
    public string Language { get; set; } = "en";
    public bool EnableBreed { get; set; } = true;
    public bool EnableMerge { get; set; } = true;
    public List<string> UnrestrictedFishIds { get; set; } = new();

    public bool IsManuallyUnrestricted(string? fishId)
    {
        if (string.IsNullOrWhiteSpace(fishId) || UnrestrictedFishIds == null) return false;
        return UnrestrictedFishIds.Any(x => string.Equals(x, fishId, StringComparison.OrdinalIgnoreCase));
    }

    public string CycleTasksLabel()
    {
        if (EnableBreed && EnableMerge) return "Breed + Merge";
        if (EnableBreed) return "Breed only";
        if (EnableMerge) return "Merge only";
        return "None (both disabled)";
    }

    public IReadOnlyList<string> EnabledRestrictionFactors()
    {
        var list = new List<string>();
        if (ProtectLegendary) list.Add("Legendary");
        if (ProtectMythic) list.Add("Mythic");
        if (ProtectFiveStar) list.Add("5★");
        if (ProtectSeasonalFish) list.Add("Seasonal");
        if (ProtectSeason1Recipes) list.Add("S1 recipe");
        if (ProtectSeason2Recipes) list.Add("S2 recipe");
        if (ProtectSeason3Recipes) list.Add("S3 recipe");
        if (ProtectPriceLocked) list.Add($"Price>${PriceLockUsd:0.00}");
        return list;
    }

    public string DescribeRestrictionFactors()
    {
        var list = EnabledRestrictionFactors();
        return list.Count == 0 ? "none" : string.Join(", ", list);
    }

    public void Normalize()
    {
        MinDelayMinutes = Math.Clamp(MinDelayMinutes, 1, 1440);
        MaxDelayMinutes = Math.Clamp(MaxDelayMinutes, MinDelayMinutes, 1440);
        WorkerPort = Math.Clamp(WorkerPort, 1024, 65535);
        PriceLockUsd = Math.Clamp(PriceLockUsd, 0m, 1000000m);
        RetryConnectAttempts = Math.Clamp(RetryConnectAttempts, 1, 20);
        RetryConnectDelaySeconds = Math.Clamp(RetryConnectDelaySeconds, 1, 600);
        RetryActionAttempts = Math.Clamp(RetryActionAttempts, 0, 10);
        RetryActionDelaySeconds = Math.Clamp(RetryActionDelaySeconds, 1, 600);
        ActionIntervalSeconds = Math.Clamp(ActionIntervalSeconds, 0, 600);
        MaxBreedsPerCycle = Math.Clamp(MaxBreedsPerCycle, 0, 200);
        MaxMergesPerCycle = Math.Clamp(MaxMergesPerCycle, 0, 200);
        MaxActionsPerCycle = Math.Clamp(MaxActionsPerCycle, 1, 500);
        HistoryHours = Math.Clamp(HistoryHours, 1, 8760);
        ConnectionRecoveryGraceSeconds = Math.Clamp(ConnectionRecoveryGraceSeconds, 30, 3600);
        MaxGameRestarts = Math.Clamp(MaxGameRestarts, 1, 20);
        Language = string.Equals(Language, "fa", StringComparison.OrdinalIgnoreCase) ? "fa" : "en";
        UnrestrictedFishIds = (UnrestrictedFishIds ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

public sealed class PlannedAction
{
    public string Kind { get; set; } = "";
    public string Group { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Details { get; set; } = "";
}

public sealed class DryRunPlan
{
    public int Cycle { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int Hearts { get; set; }
    public int FishCount { get; set; }
    public int RestrictedCount { get; set; }
    public int BreedEligible { get; set; }
    public int MergeEligible { get; set; }
    public List<PlannedAction> Actions { get; set; } = new();
    public int BreedCount => Actions.Count(a => string.Equals(a.Kind, "BREED", StringComparison.OrdinalIgnoreCase));
    public int MergeCount => Actions.Count(a => string.Equals(a.Kind, "MERGE", StringComparison.OrdinalIgnoreCase));
}

public sealed class PriceQuote
{
    public string HashName { get; set; } = "";
    public string PlainName { get; set; } = "";
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public int Stars { get; set; }
    public decimal PriceUsd { get; set; }
    public decimal? MedianPriceUsd { get; set; }
    public decimal LockPriceUsd { get; set; }
    public int Volume { get; set; }
    public string PriceText { get; set; } = "";
    public long? SellPriceCents { get; set; }
    public long? BuyPriceCents { get; set; }
    public bool Locked { get; set; }
}

public sealed class PriceCache
{
    public int Version { get; set; } = 1;
    public DateTime FetchedAtUtc { get; set; }
    public string Currency { get; set; } = "USD";
    public int CurrencyCode { get; set; } = 1;
    public int TotalMarketItems { get; set; }
    public List<PriceQuote> Items { get; set; } = new();
}

public sealed class SeasonalWatchFile
{
    public int SchemaVersion { get; set; } = 1;
    public DateTime GeneratedAtUtc { get; set; }
    public string Note { get; set; } = "Seasonal fish are always protected; seasonal recipe target/ingredient types are protected according to the per-season settings.";
    public List<SeasonalFishInfo> SeasonalFishTypes { get; set; } = new();
    public List<SeasonalRecipeInfo> Recipes { get; set; } = new();
}

public sealed class SeasonalFishInfo
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int Tier { get; set; }
    public string TierName { get; set; } = "";
    public int Season { get; set; }
    public string Role { get; set; } = "";
    public string Purpose { get; set; } = "";
}

public sealed class SeasonalRecipeIngredient
{
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public int Stars { get; set; } = 1;
    public int Count { get; set; } = 1;
    public string Role { get; set; } = "";
}

public sealed class SeasonalRecipeInfo
{
    public int Season { get; set; }
    public string Target { get; set; } = "";
    public string TargetName { get; set; } = "";
    public string IngredientsByGrade { get; set; } = "";
    public List<SeasonalRecipeIngredient> IngredientsGrade1 { get; set; } = new();
    public List<string> AllTypes { get; set; } = new();
}

public sealed class RestrictionInfo
{
    public bool Restricted { get; set; }
    public bool HardProtected { get; set; }
    public bool PriceProtected { get; set; }
    public bool BasicBlocked { get; set; }
    public bool ManualOverride { get; set; }
    public List<string> Reasons { get; set; } = new();
    public string ReasonText => string.Join("; ", Reasons);
    public bool CanAutomate => !Restricted && !BasicBlocked;
}
