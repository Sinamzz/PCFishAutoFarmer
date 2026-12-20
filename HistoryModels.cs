using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public sealed class HistoryFish
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Name { get; set; } = "";
    public int Tier { get; set; }
    public int Stars { get; set; }
    public int Bc { get; set; }
    public int Bm { get; set; }

    public string TierName => Catalog.TierName(Tier);
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Catalog.Name(Type) : Name;
    public string ShortId => string.IsNullOrEmpty(Id) ? "—" : (Id.Length <= 8 ? Id : Id[..8]);
}

public sealed class HistoryEvent
{
    public DateTimeOffset Timestamp { get; set; }
    public string Action { get; set; } = "";
    public bool IsBreed => string.Equals(Action, "breed", StringComparison.OrdinalIgnoreCase);
    public bool IsMerge => string.Equals(Action, "merge", StringComparison.OrdinalIgnoreCase);

    public HistoryFish? ParentA { get; set; }
    public HistoryFish? ParentB { get; set; }
    public HistoryFish? Child { get; set; }
    public List<HistoryFish> Consumed { get; set; } = new();
    public HistoryFish? ResultFish { get; set; }

    public int HeartsBefore { get; set; }
    public int HeartsAfter { get; set; }
    public bool ResultOk { get; set; }
    public string? ErrorKind { get; set; }
    public string? Msg { get; set; }
    public bool Verified { get; set; }
    public string RequestId { get; set; } = "";
    public string Key { get; set; } = "";
}

public sealed class HistorySeenState
{
    public DateTimeOffset LastViewedUtc { get; set; } = DateTimeOffset.MinValue;
    public List<string> SeenKeys { get; set; } = new();
}

public static class HistoryStore
{
    private static readonly JsonSerializerOptions StateJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static List<HistoryEvent> LoadHistory(int? hours)
    {
        var list = new List<HistoryEvent>();
        try
        {
            if (!File.Exists(AppPaths.HistoryFile)) return list;
            DateTimeOffset? cutoff = hours.HasValue ? DateTimeOffset.Now.AddHours(-hours.Value) : null;
            using var fs = new FileStream(AppPaths.HistoryFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var ev = ParseLine(line);
                if (ev == null) continue;
                if (cutoff.HasValue && ev.Timestamp < cutoff.Value) continue;
                list.Add(ev);
            }
        }
        catch (Exception ex)
        {
            Logger.Write("HISTORY VIEW: failed to read history file: " + ex.Message);
        }
        return list.OrderByDescending(e => e.Timestamp).ToList();
    }

    public static List<HistoryEvent> LoadLastHours(int hours) => LoadHistory(hours);

    public static HistorySeenState? LoadSeenState()
    {
        try
        {
            if (!File.Exists(AppPaths.HistorySeenFile)) return null;
            var state = JsonSerializer.Deserialize<HistorySeenState>(File.ReadAllText(AppPaths.HistorySeenFile, Encoding.UTF8), StateJson);
            return state;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveSeenState(DateTimeOffset viewedUpToUtc, IEnumerable<string> seenKeys)
    {
        try
        {
            var state = new HistorySeenState { LastViewedUtc = viewedUpToUtc, SeenKeys = seenKeys.Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList() };
            File.WriteAllText(AppPaths.HistorySeenFile, JsonSerializer.Serialize(state, StateJson), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Logger.Write("HISTORY VIEW: failed to save seen state: " + ex.Message);
        }
    }

    private static HistoryEvent? ParseLine(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            string action = GetString(root, "action");
            if (!string.Equals(action, "breed", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(action, "merge", StringComparison.OrdinalIgnoreCase))
                return null;

            string ts = GetString(root, "ts");
            if (!DateTimeOffset.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var when)) return null;

            var ev = new HistoryEvent
            {
                Timestamp = when,
                Action = action.ToLowerInvariant(),
                ResultOk = GetBool(root, "resultOk"),
                ErrorKind = GetStringOrNull(root, "errorKind"),
                Msg = GetStringOrNull(root, "msg"),
                Verified = GetBool(root, "verified"),
                RequestId = GetString(root, "requestId"),
                HeartsBefore = GetInt(root, "heartsBefore"),
                HeartsAfter = GetInt(root, "heartsAfter")
            };

            if (ev.IsBreed)
            {
                ev.ParentA = ReadFish(root, "parentA");
                ev.ParentB = ReadFish(root, "parentB");
                ev.Child = ReadFish(root, "child");
            }
            else
            {
                if (root.TryGetProperty("consumed", out var consumed) && consumed.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in consumed.EnumerateArray())
                    {
                        var f = ReadFishElement(item);
                        if (f != null) ev.Consumed.Add(f);
                    }
                }
                ev.ResultFish = ReadFish(root, "resultFish");
            }
            ev.Key = BuildKey(ev);
            return ev;
        }
        catch
        {
            return null;
        }
    }

    private static string BuildKey(HistoryEvent ev)
    {
        var ids = new List<string>();
        if (ev.ParentA != null) ids.Add(ev.ParentA.Id);
        if (ev.ParentB != null) ids.Add(ev.ParentB.Id);
        if (ev.Child != null) ids.Add(ev.Child.Id);
        foreach (var c in ev.Consumed) ids.Add(c.Id);
        if (ev.ResultFish != null) ids.Add(ev.ResultFish.Id);
        return $"{ev.Timestamp.UtcTicks}|{ev.Action}|{ev.RequestId}|{string.Join(",", ids)}";
    }

    private static HistoryFish? ReadFish(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el)) return null;
        return ReadFishElement(el);
    }

    private static HistoryFish? ReadFishElement(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        string type = GetString(el, "type");
        string name = GetString(el, "name");
        if (string.IsNullOrWhiteSpace(name)) name = Catalog.Name(type);
        int tier = GetInt(el, "tier");
        if (tier == 0)
        {
            var sp = Catalog.Find(type);
            if (sp != null) tier = sp.Tier;
        }
        return new HistoryFish
        {
            Id = GetString(el, "id"),
            Type = type,
            Name = name,
            Tier = tier,
            Stars = GetInt(el, "stars"),
            Bc = GetInt(el, "bc"),
            Bm = GetInt(el, "bm")
        };
    }

    private static string GetString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return "";
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString() ?? "",
            JsonValueKind.Number => el.GetRawText(),
            _ => ""
        };
    }

    private static string? GetStringOrNull(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return null;
        return el.ValueKind == JsonValueKind.String ? el.GetString() : null;
    }

    private static int GetInt(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return 0;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v)) return v;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var s)) return s;
        return 0;
    }

    private static bool GetBool(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return false;
        return el.ValueKind == JsonValueKind.True;
    }
}
