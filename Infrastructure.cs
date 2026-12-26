using System.Drawing;
using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public static class AppPaths
{
    public static string BaseDir => AppContext.BaseDirectory;
    public static string SettingsFile => Path.Combine(BaseDir, "PCFishAutoFarmer.settings.json");
    public static string PriceCacheFile => Path.Combine(BaseDir, "PCFishAutoFarmer.prices.json");
    public static string SeasonalFile => Path.Combine(BaseDir, "PCFishAutoFarmer.seasonal_protected.json");
    public static string LogFile => Path.Combine(BaseDir, "PCFishAutoFarmer.log");
    public static string EventsFile => Path.Combine(BaseDir, "PCFishAutoFarmer.events.jsonl");
    public static string HistoryFile => Path.Combine(BaseDir, "PCFishAutoFarmer.history.jsonl");
    public static string HistorySeenFile => Path.Combine(BaseDir, "PCFishAutoFarmer.history_seen.json");

    public static string ResolveWorkerPath(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        var candidates = new List<string>();
        string dir = BaseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (int i = 0; i < 6; i++)
        {
            candidates.Add(Path.Combine(dir, "PCFishFrida.exe"));
            candidates.Add(Path.Combine(dir, "helper", "PCFishFrida.exe"));
            var parent = Directory.GetParent(dir);
            if (parent == null) break;
            dir = parent.FullName;
        }
        candidates.Add(Path.Combine(Directory.GetCurrentDirectory(), "PCFishFrida.exe"));
        candidates.Add(Path.Combine(Directory.GetCurrentDirectory(), "helper", "PCFishFrida.exe"));
        foreach (var c in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(c)) return c;
        }
        return configured ?? "";
    }

    public static string ResolveGameExePath(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;

        try
        {
            string? steamPath = null;
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                steamPath = k?.GetValue("SteamPath") as string;
            if (string.IsNullOrWhiteSpace(steamPath))
            {
                using var k2 = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
                steamPath = k2?.GetValue("InstallPath") as string;
            }
            if (!string.IsNullOrWhiteSpace(steamPath))
            {
                var libraries = new List<string> { steamPath };
                string vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                        libraries.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
                foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var p = Path.Combine(lib, "steamapps", "common", "PC FISH", "PCFish.exe");
                    if (File.Exists(p)) return p;
                }
            }
        }
        catch { }
        var fallbacks = new[]
        {
            @"C:\Program Files (x86)\Steam\steamapps\common\PC FISH\PCFish.exe",
            @"C:\Program Files\Steam\steamapps\common\PC FISH\PCFish.exe",
            @"D:\SteamLibrary\steamapps\common\PC FISH\PCFish.exe",
            @"E:\SteamLibrary\steamapps\common\PC FISH\PCFish.exe",
        };
        foreach (var p in fallbacks) if (File.Exists(p)) return p;
        return configured ?? "";
    }

    public static string? ResolveSteamExePath()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
            {
                var p = k?.GetValue("SteamPath") as string;
                if (!string.IsNullOrWhiteSpace(p))
                {
                    var exe = Path.Combine(p, "steam.exe");
                    if (File.Exists(exe)) return exe;
                    if (File.Exists(p)) return p;
                }
            }
            using (var k2 = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
            {
                var p = k2?.GetValue("InstallPath") as string;
                if (!string.IsNullOrWhiteSpace(p))
                {
                    var exe = Path.Combine(p, "steam.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        catch { }
        foreach (var p in new[] { @"C:\Program Files (x86)\Steam\steam.exe", @"C:\Program Files\Steam\steam.exe" })
            if (File.Exists(p)) return p;
        return null;
    }
}

public static class AppInfo
{
    public const string AuthorName = "Sina";
    public const string GitHubHandle = "Sinamzz";
    public const string ProfileUrl = "https://github.com/Sinamzz";
    public const string RepoUrl = "https://github.com/Sinamzz/PCFishAutoFarmer";
    public const string StarUrl = RepoUrl;
    public const string ForkUrl = RepoUrl + "/fork";

    public static string Version
    {
        get
        {
            try
            {
                var v = typeof(AppInfo).Assembly.GetName().Version;
                if (v != null) return $"{v.Major}.{v.Minor}.{v.Build}";
            }
            catch { }
            return "1.0.0";
        }
    }
}

public static class AppIcon
{
    private static Icon? _cached;

    public static Icon? Get()
    {
        if (_cached != null) return _cached;
        try
        {
            string path = Environment.ProcessPath ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                _cached = Icon.ExtractAssociatedIcon(path);
        }
        catch { }
        return _cached;
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Opt = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8), Opt);
                if (s != null) { s.Normalize(); return s; }
            }
        }
        catch { }
        var fresh = new AppSettings();
        fresh.WorkerPath = AppPaths.ResolveWorkerPath("");
        fresh.GameExePath = AppPaths.ResolveGameExePath("");
        fresh.Normalize();
        return fresh;
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            settings.Normalize();
            File.WriteAllText(AppPaths.SettingsFile, JsonSerializer.Serialize(settings, Opt), new UTF8Encoding(false));
        }
        catch { }
    }
}

public static class Logger
{
    private static readonly object Sync = new();
    public static event Action<string>? LineWritten;

    public static string Timestamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    public static void Write(string message)
    {
        string line = $"[{Timestamp()}] {message}";
        lock (Sync)
        {
            try { File.AppendAllText(AppPaths.LogFile, line + Environment.NewLine, new UTF8Encoding(false)); } catch { }
        }
        try { LineWritten?.Invoke(line); } catch { }
    }

    public static void Event(string eventName, object payload)
    {
        try
        {
            string json = JsonSerializer.Serialize(new { ts = DateTime.Now.ToString("O"), evt = eventName, data = payload });
            lock (Sync) { File.AppendAllText(AppPaths.EventsFile, json + Environment.NewLine, new UTF8Encoding(false)); }
        }
        catch { }
    }

    public static void History(object entry)
    {
        try
        {
            string json = JsonSerializer.Serialize(entry);
            lock (Sync) { File.AppendAllText(AppPaths.HistoryFile, json + Environment.NewLine, new UTF8Encoding(false)); }
        }
        catch { }
    }
}
