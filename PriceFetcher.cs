using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCFishAutoFarmer;

public static class PriceFetcher
{
    public const string SteamAppId = "4842670";
    private const string HtmlSearchUrl =
        "https://steamcommunity.com/market/search?appid=4842670&l=english&currency=1&query=&start=0&count=100&sort_column=popular&sort_dir=desc";
    private const string PriceOverviewUrlTemplate =
        "https://steamcommunity.com/market/priceoverview/?appid=4842670&currency=1&market_hash_name={0}";

    private static readonly string[] PriceUserAgents =
    {
        "Wget/1.21",
        "curl/8.0",
        "python-requests/2.31"
    };

    private static readonly string[] HtmlUserAgents =
    {
        "curl/8.0",
        "Wget/1.21",
        "python-requests/2.31",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36"
    };

    private static readonly Regex HtmlResultRegex = new(
        "\\\\\"strHash\\\\\":\\\\\"(?<hash>.*?)\\\\\",\\s*\\\\\"cSellOrders\\\\\":(?<sell>\\d+),.*?\\\\\"strMinSellSubtotal\\\\\":\\\\\"(?<price>.*?)\\\\\"",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex HtmlTotalRegex = new(
        "\\\\\"total_count\\\\\":(?<total>\\d+)",
        RegexOptions.Compiled);

    private static HttpClient CreateHttpClient(CookieContainer cookies, int timeoutSeconds)
    {
        var handler = new HttpClientHandler
        {
            UseCookies = true,
            CookieContainer = cookies,
            UseProxy = true,
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
    }

    public static async Task<PriceCache> FetchAllAsync(Action<string>? progress, CancellationToken ct)
    {
        var cookies = new CookieContainer();
        using var htmlHttp = CreateHttpClient(cookies, 45);
        using var apiHttp = CreateHttpClient(cookies, 25);
        htmlHttp.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        htmlHttp.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        apiHttp.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/javascript, */*; q=0.01");
        apiHttp.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        apiHttp.DefaultRequestHeaders.Referrer = new Uri("https://steamcommunity.com/market/search?appid=4842670");

        progress?.Invoke("PRICE FETCH: starting USD price fetch for PC FISH market items (appid 4842670)...");

        var quotes = new Dictionary<string, PriceQuote>(StringComparer.OrdinalIgnoreCase);
        int totalCount = -1;

        string? html = null;
        string? seedError = null;
        for (int attempt = 0; attempt < HtmlUserAgents.Length && html == null; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, HtmlSearchUrl);
                req.Headers.TryAddWithoutValidation("User-Agent", HtmlUserAgents[attempt]);
                using var resp = await htmlHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                int code = (int)resp.StatusCode;
                if (code == 200)
                {
                    string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    if (body.Contains("strHash", StringComparison.Ordinal)) html = body;
                    else seedError = "HTML page did not contain embedded listing data";
                }
                else
                {
                    seedError = $"HTTP {code}";
                    progress?.Invoke($"PRICE FETCH: market HTML page with UA #{attempt + 1} returned HTTP {code}; trying next UA...");
                    await Task.Delay(400, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                seedError = ex.Message;
            }
        }

        if (html != null)
        {
            var tm = HtmlTotalRegex.Match(html);
            if (tm.Success && int.TryParse(tm.Groups["total"].Value, out var tot)) totalCount = tot;
            int seedHits = 0;
            foreach (Match m in HtmlResultRegex.Matches(html))
            {
                string hash = CleanHtmlText(m.Groups["hash"].Value).Trim();
                string priceText = CleanHtmlText(m.Groups["price"].Value).Trim();
                decimal price = ParsePrice(priceText);
                if (string.IsNullOrWhiteSpace(hash) || price <= 0m) continue;
                int sellOrders = 0;
                int.TryParse(m.Groups["sell"].Value, out sellOrders);
                var q = BuildQuote(hash, price, null, priceText, 0, sellOrders);
                quotes[q.HashName] = q;
                seedHits++;
            }
            progress?.Invoke($"PRICE FETCH: market search page seeded {seedHits} rows (market total_count={totalCount})");
        }
        else
        {
            progress?.Invoke($"PRICE FETCH: market HTML seed unavailable ({seedError ?? "unknown"}); continuing with per-item price API...");
        }

        var candidateHashes = new List<string>();
        var hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sp in Catalog.Species)
        {
            if (sp.Tier <= 0) continue;
            if (sp.Season >= 3) continue;
            for (int star = 1; star <= 5; star++)
            {
                string hash = $"{sp.Name} {new string('★', star)}";
                if (hashSet.Add(hash)) candidateHashes.Add(hash);
            }
        }
        foreach (var existing in quotes.Keys)
        {
            if (hashSet.Add(existing)) candidateHashes.Add(existing);
        }
        var alreadyPriced = new HashSet<string>(quotes.Keys, StringComparer.OrdinalIgnoreCase);
        var toQuery = candidateHashes.Where(h => !alreadyPriced.Contains(h)).ToList();
        progress?.Invoke($"PRICE FETCH: {quotes.Count} items seeded from market page; querying price overview for remaining {toQuery.Count} fish/star market items (USD lowest/median)...");

        int completed = 0, okCount = 0, failCount = 0;
        var failedHashes = new System.Collections.Concurrent.ConcurrentBag<string>();
        var throttleGate = new SemaphoreSlim(1, 1);
        var concurrencyGate = new SemaphoreSlim(3, 3);
        var lastRequestUtc = DateTime.MinValue;
        var resultLock = new object();

        async Task ThrottleAsync()
        {
            await throttleGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var wait = TimeSpan.FromMilliseconds(110) - (DateTime.UtcNow - lastRequestUtc);
                if (wait > TimeSpan.Zero) await Task.Delay(wait, ct).ConfigureAwait(false);
                lastRequestUtc = DateTime.UtcNow;
            }
            finally { throttleGate.Release(); }
        }

        var tasks = toQuery.Select(async hash =>
        {
            await concurrencyGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await ThrottleAsync().ConfigureAwait(false);
                var q = await QueryPriceOverviewAsync(apiHttp, hash, progress, ct).ConfigureAwait(false);
                lock (resultLock)
                {
                    if (q != null)
                    {
                        quotes[q.HashName] = q;
                        okCount++;
                    }
                    else
                    {
                        failCount++;
                        failedHashes.Add(hash);
                    }
                    completed++;
                    if (completed % 20 == 0 || completed == toQuery.Count)
                    {
                        progress?.Invoke($"PRICE FETCH: progress {completed}/{toQuery.Count} (ok={okCount}, failed={failCount}, total quotes={quotes.Count})");
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            {
                lock (resultLock)
                {
                    failCount++;
                    failedHashes.Add(hash);
                    completed++;
                    if (completed % 20 == 0 || completed == toQuery.Count)
                        progress?.Invoke($"PRICE FETCH: progress {completed}/{toQuery.Count} (ok={okCount}, failed={failCount}, total quotes={quotes.Count})");
                }
            }
            finally { concurrencyGate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks).ConfigureAwait(false);

        if (!failedHashes.IsEmpty)
        {
            var retryList = failedHashes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            progress?.Invoke($"PRICE FETCH: retrying {retryList.Count} items that failed/rate-limited in a slower second pass...");
            int retriedOk = 0;
            foreach (var hash in retryList)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(420, ct).ConfigureAwait(false);
                var q = await QueryPriceOverviewAsync(apiHttp, hash, progress, ct).ConfigureAwait(false);
                if (q != null)
                {
                    lock (resultLock) { quotes[q.HashName] = q; okCount++; retriedOk++; failCount = Math.Max(0, failCount - 1); }
                }
            }
            progress?.Invoke($"PRICE FETCH: second pass recovered {retriedOk}/{retryList.Count} items (total quotes={quotes.Count}).");
        }

        if (quotes.Count == 0)
            throw new InvalidOperationException("Steam market returned zero usable quotes for PC FISH.");

        var cache = new PriceCache
        {
            Version = 1,
            FetchedAtUtc = DateTime.UtcNow,
            Currency = "USD",
            CurrencyCode = 1,
            TotalMarketItems = totalCount > 0 ? totalCount : quotes.Count,
            Items = quotes.Values
                .OrderBy(q => q.Type, StringComparer.OrdinalIgnoreCase).ThenBy(q => q.Stars).ThenBy(q => q.HashName)
                .ToList()
        };
        progress?.Invoke($"PRICE FETCH: completed {cache.Items.Count} quotes (price API ok={okCount}, failed={failCount}, seed={quotes.Count - okCount}). Matched species types: {cache.Items.Count(x => !string.IsNullOrWhiteSpace(x.Type))}/{cache.Items.Count}; above $1.00: {cache.Items.Count(x => x.LockPriceUsd > 1.00m)}.");
        return cache;
    }

    private static void ApplyApiUa(HttpRequestMessage req, int attempt)
    {
        req.Headers.TryAddWithoutValidation("User-Agent", PriceUserAgents[attempt % PriceUserAgents.Length]);
    }

    private static async Task<PriceQuote?> QueryPriceOverviewAsync(HttpClient http, string hashName, Action<string>? progress, CancellationToken ct)
    {
        string url = string.Format(CultureInfo.InvariantCulture, PriceOverviewUrlTemplate, Uri.EscapeDataString(hashName));
        for (int attempt = 0; attempt < 4; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                ApplyApiUa(req, attempt);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                int code = (int)resp.StatusCode;
                if (code == 429 || code == 403 || code >= 500)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500 + attempt * 650), ct).ConfigureAwait(false);
                    continue;
                }
                if (code == 404) return null;
                string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) return null;
                if (string.IsNullOrWhiteSpace(body) || body.Trim() == "null") return null;
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return null;
                if (!root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True) return null;
                string lowestText = root.TryGetProperty("lowest_price", out var lp) && lp.ValueKind == JsonValueKind.String ? (lp.GetString() ?? "") : "";
                string medianText = root.TryGetProperty("median_price", out var mp) && mp.ValueKind == JsonValueKind.String ? (mp.GetString() ?? "") : "";
                decimal lowest = ParsePrice(lowestText);
                decimal? median = null;
                decimal medVal = ParsePrice(medianText);
                if (medVal > 0m) median = medVal;
                if (lowest <= 0m && !median.HasValue) return null;
                int volume = 0;
                if (root.TryGetProperty("volume", out var vol))
                {
                    if (vol.ValueKind == JsonValueKind.String) int.TryParse(vol.GetString(), out volume);
                    else if (vol.ValueKind == JsonValueKind.Number && vol.TryGetInt32(out var vnum)) volume = vnum;
                }
                decimal display = lowest > 0m ? lowest : median!.Value;
                string priceText = !string.IsNullOrWhiteSpace(lowestText) ? lowestText.Trim() : (medianText ?? $"${display:0.00}").Trim();
                var q = BuildQuote(hashName, display, median, priceText, volume, 0);
                return q;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (JsonException) { return null; }
            catch (Exception)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400 + attempt * 600), ct).ConfigureAwait(false);
            }
        }
        return null;
    }

    private static PriceQuote BuildQuote(string hash, decimal priceUsd, decimal? medianUsd, string priceText, int volume, int sellOrders, decimal? lockPrice = null)
    {
        int stars = hash.Count(c => c == '★' || c == '☆');
        string plain = StripStars(hash);
        var species = Catalog.MatchNameToSpecies(plain);
        decimal lockUsd = priceUsd;
        return new PriceQuote
        {
            HashName = hash,
            PlainName = plain,
            Type = species?.Code ?? "",
            Name = species?.Name ?? plain,
            Stars = stars,
            PriceUsd = priceUsd,
            MedianPriceUsd = medianUsd,
            LockPriceUsd = lockUsd,
            Volume = volume,
            PriceText = priceText,
            SellPriceCents = (long)Math.Round(priceUsd * 100m, MidpointRounding.AwayFromZero),
            BuyPriceCents = null
        };
    }

    private static string CleanHtmlText(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        try
        {
            return Regex.Unescape(s).Replace("\\/", "/").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }
        catch { return s; }
    }

    public static string StripStars(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        int end = name.Length;
        bool sawStar = false;
        while (end > 0)
        {
            char c = name[end - 1];
            if (c == '★' || c == '☆') { sawStar = true; end--; }
            else if (sawStar && (char.IsWhiteSpace(c) || c == '-' || c == ':' || c == '(' || c == ')')) end--;
            else break;
        }
        return name[..end].Trim();
    }

    private static decimal ParsePrice(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0m;
        var cleaned = new string(text.Where(c => char.IsDigit(c) || c == '.' || c == ',').ToArray());
        if (cleaned.Length == 0) return 0m;
        if (decimal.TryParse(cleaned.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var v))
            return v;
        return 0m;
    }
}
