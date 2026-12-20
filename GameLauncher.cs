using System.Diagnostics;

namespace PCFishAutoFarmer;

public static class GameLauncher
{
    public const double AttachGraceSeconds = 61.0;

    public static Process? FindGameProcess()
    {
        try
        {
            var procs = Process.GetProcessesByName("PCFish");
            if (procs.Length == 0) return null;
            return procs[0];
        }
        catch { return null; }
    }

    public static void CloseExtraProcesses(Process keep)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("PCFish"))
            {
                if (p.Id != keep.Id) { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
    }

    public static bool LaunchViaSteam(string appId, Action<string> log)
    {
        try
        {
            Process.Start(new ProcessStartInfo($"steam://rungameid/{appId}") { UseShellExecute = true });
            log($"GAME: requested Steam launch via steam://rungameid/{appId}");
            return true;
        }
        catch (Exception ex)
        {
            log($"GAME: steam:// launch failed: {ex.Message}; trying steam.exe -applaunch {appId}");
        }
        try
        {
            string? steam = AppPaths.ResolveSteamExePath();
            if (string.IsNullOrWhiteSpace(steam) || !File.Exists(steam))
            {
                log("GAME: steam.exe path not found. Configure Steam or launch the game manually.");
                return false;
            }
            Process.Start(new ProcessStartInfo(steam)
            {
                UseShellExecute = false,
                Arguments = $"-applaunch {appId}"
            });
            log($"GAME: requested Steam launch via {steam} -applaunch {appId}");
            return true;
        }
        catch (Exception ex)
        {
            log("GAME: Steam launch failed: " + ex.Message);
            return false;
        }
    }

    public static async Task<(bool Ready, bool LaunchedByUs, Process? Process, string Error)> EnsureGameReadyAsync(
        AppSettings settings, Action<string> log, CancellationToken ct)
    {
        bool launched = false;
        Process? process = FindGameProcess();
        if (process == null)
        {
            if (!settings.LaunchGameViaSteam)
                return (false, false, null, "PCFish is not running and LaunchGameViaSteam is disabled");
            if (!LaunchViaSteam(settings.SteamAppId, log))
                return (false, false, null, "Unable to launch PC Fish via Steam");
            launched = true;
            var deadline = DateTime.UtcNow.AddSeconds(120);
            int lastLog = 0;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                process = FindGameProcess();
                if (process != null) break;
                int elapsed = (int)(120 - (deadline - DateTime.UtcNow).TotalSeconds);
                if (elapsed - lastLog >= 15)
                {
                    lastLog = elapsed;
                    log($"GAME: waiting for PCFish process after Steam launch ({elapsed}s/120s)...");
                }
                await Task.Delay(1500, ct).ConfigureAwait(false);
            }
            if (process == null)
                return (false, launched, null, "PCFish process did not appear within 120s after Steam launch");
        }

        try
        {
            process.Refresh();
            var start = process.StartTime;
            double age = (DateTime.Now - start).TotalSeconds;
            if (age < AttachGraceSeconds)
            {
                double wait = AttachGraceSeconds - age + 1.0;
                log($"GAME: PCFish PID={process.Id} is only {age:0.0}s old; waiting {wait:0.0}s for Frida attach grace period (60s)...");
                await Task.Delay(TimeSpan.FromSeconds(wait), ct).ConfigureAwait(false);
                var still = FindGameProcess();
                if (still == null || still.Id != process.Id)
                    return (false, launched, null, "PCFish exited during startup grace period");
            }
        }
        catch (Exception ex)
        {
            log("GAME: could not read process start time: " + ex.Message);
        }

        try
        {
            string path = "";
            try { path = process.MainModule?.FileName ?? ""; } catch { }
            log($"GAME: PCFish ready PID={process.Id} path={path}");
        }
        catch { }
        return (true, launched, process, "");
    }

    public static async Task<bool> RestartGameAsync(AppSettings settings, Action<string> log, CancellationToken ct)
    {
        try
        {
            var procs = Process.GetProcessesByName("PCFish");
            if (procs.Length > 0)
            {
                log($"RECOVERY: closing PC Fish ({procs.Length} process(es)) for a clean relaunch...");
                foreach (var p in procs) { try { p.CloseMainWindow(); } catch { } }
                for (int i = 0; i < 12; i++)
                {
                    if (Process.GetProcessesByName("PCFish").Length == 0) break;
                    await Task.Delay(500, ct).ConfigureAwait(false);
                }
                foreach (var p in Process.GetProcessesByName("PCFish"))
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                }
                await Task.Delay(1200, ct).ConfigureAwait(false);
            }

            log("RECOVERY: relaunching PC Fish through Steam...");
            if (!LaunchViaSteam(settings.SteamAppId, log)) return false;

            var deadline = DateTime.UtcNow.AddSeconds(120);
            Process? process = null;
            int lastLog = 0;
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                process = FindGameProcess();
                if (process != null) break;
                int elapsed = (int)(120 - (deadline - DateTime.UtcNow).TotalSeconds);
                if (elapsed - lastLog >= 15)
                {
                    lastLog = elapsed;
                    log($"RECOVERY: waiting for PCFish process after relaunch ({elapsed}s/120s)...");
                }
                await Task.Delay(1500, ct).ConfigureAwait(false);
            }
            if (process == null)
            {
                log("RECOVERY: PCFish process did not appear within 120s after relaunch.");
                return false;
            }

            try
            {
                process.Refresh();
                double age = (DateTime.Now - process.StartTime).TotalSeconds;
                double wait = AttachGraceSeconds - age + 1.0;
                if (wait > 0)
                {
                    log($"RECOVERY: PCFish PID={process.Id} is {age:0.0}s old; waiting {wait:0.0}s for the helper attach grace period...");
                    await Task.Delay(TimeSpan.FromSeconds(wait), ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                log("RECOVERY: could not read relaunched game start time: " + ex.Message);
            }
            log("RECOVERY: PC Fish relaunched; retrying Frida connection.");
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            log("RECOVERY: game restart failed: " + ex.Message);
            return false;
        }
    }

    public static async Task CloseGameAsync(Action<string> log, CancellationToken ct)
    {
        try
        {
            var procs = Process.GetProcessesByName("PCFish");
            if (procs.Length == 0) return;
            log("GAME: CloseGameAfterCycle enabled; closing PCFish...");
            foreach (var p in procs)
            {
                try { p.CloseMainWindow(); } catch { }
            }
            for (int i = 0; i < 12; i++)
            {
                if (Process.GetProcessesByName("PCFish").Length == 0) { log("GAME: PCFish closed cleanly."); return; }
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
            foreach (var p in Process.GetProcessesByName("PCFish"))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
            }
            log("GAME: PCFish force-closed after timeout.");
        }
        catch (Exception ex)
        {
            log("GAME: close failed: " + ex.Message);
        }
    }
}
