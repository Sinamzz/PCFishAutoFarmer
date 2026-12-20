using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public static class SelfTest
{
    public static void Run(bool pricesOnly)
    {
        var sb = new StringBuilder();
        void W(string s) { sb.AppendLine($"[{Logger.Timestamp()}] {s}"); Logger.Write("SELFTEST: " + s); }
        try
        {
            W($"catalog species={Catalog.Species.Count} seasonalProtectedTypes={Catalog.SeasonalProtectedTypes.Count}");
            if (!pricesOnly)
            {
                var file = Catalog.BuildSeasonalWatchFile();
                File.WriteAllText(AppPaths.SeasonalFile, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                W($"seasonal file written: {AppPaths.SeasonalFile} fish={file.SeasonalFishTypes.Count} recipes={file.Recipes.Count}");
            }
            var settings = SettingsStore.Load();
            W($"settings loaded: interval={settings.MinDelayMinutes}-{settings.MaxDelayMinutes} priceLock=${settings.PriceLockUsd:0.00} worker={AppPaths.ResolveWorkerPath(settings.WorkerPath)} game={AppPaths.ResolveGameExePath(settings.GameExePath)} steam={AppPaths.ResolveSteamExePath()}");
            W("starting Steam price fetch test (USD, full session, max 180s)...");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(180));
            try
            {
                var cache = PriceFetcher.FetchAllAsync(msg => W(msg), cts.Token).GetAwaiter().GetResult();
                W($"PRICE FETCH TEST OK: items={cache.Items.Count} totalMarket={cache.TotalMarketItems} fetched={cache.FetchedAtUtc:O}");
                try
                {
                    File.WriteAllText(AppPaths.PriceCacheFile, JsonSerializer.Serialize(cache, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                    W("saved cache to " + AppPaths.PriceCacheFile);
                }
                catch (Exception ex) { W("save cache failed: " + ex.Message); }
                int matched = cache.Items.Count(i => !string.IsNullOrWhiteSpace(i.Type));
                W($"matched types={matched}/{cache.Items.Count}; locked(> ${settings.PriceLockUsd:0.00})={cache.Items.Count(i => i.PriceUsd > settings.PriceLockUsd)}");
                foreach (var q in cache.Items.OrderByDescending(i => i.PriceUsd).Take(15))
                    W($"TOP: {q.Name} [{q.Type}] {q.Stars}★ = ${q.PriceUsd:0.00} (locked={q.PriceUsd > settings.PriceLockUsd}) hash={q.HashName}");
            }
            catch (Exception ex)
            {
                W("PRICE FETCH TEST FAILED: " + ex.Message);
            }
        }
        catch (Exception ex)
        {
            W("SELFTEST ERROR: " + ex);
        }
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "PCFishAutoFarmer.selftest.log"), sb.ToString(), new UTF8Encoding(false)); } catch { }
    }
}
