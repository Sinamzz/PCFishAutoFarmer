using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public sealed class AutomationEngine : IDisposable
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };
    private readonly AppSettings _settings;
    private readonly WorkerClient _worker;
    private readonly Random _rng = new();
    private readonly SemaphoreSlim _cycleLock = new(1, 1);
    private readonly SemaphoreSlim _priceLock = new(1, 1);
    private readonly SemaphoreSlim _wakeSignal = new(0, 1);
    private readonly CancellationTokenSource _lifetimeCts = new();

    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private volatile bool _autoRunning;
    private volatile bool _cycleInProgress;
    private int _cycleNumber;
    private DateTime? _nextRunAt;
    private DateTime? _currentCycleStartedAt;
    private string _phase = "Idle";
    private string _status = "Stopped";
    private List<FishDto> _lastFish = new();
    private BridgeMessage? _lastState;
    private int _lastCharge = -1;
    private int _lastCycleBreeds;
    private int _lastCycleMerges;
    private int _actionCount;
    private string _lastPriceFetchMessage = "No price fetch yet.";
    private DateTime? _lastPriceFetchAttemptAt;
    private bool _isPriceFetching;
    private bool _disposed;
    private DryRunPlan? _currentPlan;
    private DateTime? _connectionFailureSinceUtc;
    private int _gameRestartCount;
    private volatile bool _gaveUpConnection;
    private volatile bool _pendingImmediateRecovery;
    private bool _stateCheckFailedInCycle;
    private const int RecoveryRetrySeconds = 15;

    public bool HasGivenUpConnection => _gaveUpConnection;
    public int GameRestartCount => _gameRestartCount;

    public AppSettings Settings => _settings;
    public ProtectionService Protection { get; }
    public bool AutoRunning => _autoRunning;
    public bool CycleInProgress => _cycleInProgress;
    public int CycleNumber => _cycleNumber;
    public DateTime? NextRunAt => _nextRunAt;
    public DateTime? CurrentCycleStartedAt => _currentCycleStartedAt;
    public string Phase => _phase;
    public string StatusText => _status;
    public bool IsPriceFetching => _isPriceFetching;
    public string LastPriceFetchMessage => _lastPriceFetchMessage;
    public DateTime? LastPriceFetchAttemptAt => _lastPriceFetchAttemptAt;
    public int LastCycleBreeds => _lastCycleBreeds;
    public int LastCycleMerges => _lastCycleMerges;
    public int LastCharge => _lastCharge;
    public BridgeMessage? LastState => _lastState;
    public IReadOnlyList<FishDto> LastFish => _lastFish;
    public WorkerClient Worker => _worker;

    public event Action? DataChanged;
    public event Action? StatusChanged;
    public event Action<bool>? AutoRunningChanged;
    public event Func<DryRunPlan, CancellationToken, Task<bool>>? PlanApprovalRequested;
    public event Action<string, string, bool>? NotificationRequested;

    public DryRunPlan? CurrentPlan => _currentPlan;

    public AutomationEngine(AppSettings settings, ProtectionService protection)
    {
        _settings = settings;
        Protection = protection;
        _worker = new WorkerClient(settings);
        _worker.Log += msg => Logger.Write(msg);
        _worker.TickReceived += _ => {  };
        _worker.ConnectionChanged += connected =>
        {
            Logger.Write(connected ? "BRIDGE: connection state -> CONNECTED" : "BRIDGE: connection state -> DISCONNECTED");
            StatusChanged?.Invoke();
        };
        Protection.Changed += () => DataChanged?.Invoke();
    }

    public async Task InitializeAndMaybeStartAsync()
    {
        try
        {
            SaveSeasonalWatchFile();
            Protection.LoadCacheFromDisk();
            UpdatePriceFetchStatusFromCache("loaded cached prices");
            DataChanged?.Invoke();

            if (_settings.PriceFetchOnStartup)
            {
                bool hasCache = Protection.Cache != null && Protection.Cache.Items.Count > 0;
                bool hasFreshCache = hasCache && (DateTime.UtcNow - Protection.Cache!.FetchedAtUtc) < TimeSpan.FromHours(6);
                if (hasFreshCache)
                {
                    Logger.Write($"PRICE FETCH startup skipped: using fresh cache ({Protection.Cache!.Items.Count} quotes, fetched {Protection.Cache.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}); use 'Fetch Steam Prices' to refresh manually.");
                    _lastPriceFetchMessage = $"Cached: {Protection.Cache.Items.Count} quotes fetched {Protection.Cache.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}; above ${_settings.PriceLockUsd:0.00} = {Protection.GetLockedQuotes().Count}; price protection={(_settings.ProtectPriceLocked ? "ON" : "OFF")}";
                }
                else if (hasCache)
                {
                    Logger.Write($"PRICE FETCH startup: cached prices are older than 6 hours (fetched {Protection.Cache!.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}) -> refreshing in the background; the first cycle starts immediately using the cached locks.");
                    _ = Task.Run(() => FetchPricesInternalAsync("startup background", _lifetimeCts.Token));
                }
                else
                {
                    Logger.Write("PRICE FETCH startup: no price cache found -> fetching prices once before the first cycle so price locks are active from the start.");
                    await FetchPricesInternalAsync("startup", _lifetimeCts.Token).ConfigureAwait(false);
                }
            }
            if (_settings.AutoRun && !_disposed)
            {
                StartAuto();
            }
            else
            {
                _status = "Stopped";
                StatusChanged?.Invoke();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.Write("INIT ERROR: " + ex);
        }
    }

    private void UpdatePriceFetchStatusFromCache(string action)
    {
        if (Protection.Cache != null)
        {
            var c = Protection.Cache;
            _lastPriceFetchMessage = $"{action}: {c.Items.Count} quotes, fetched {c.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}, above ${_settings.PriceLockUsd:0.00}={Protection.GetLockedQuotes().Count}, price protection={(_settings.ProtectPriceLocked ? "ON" : "OFF")}";
        }
    }

    private void SaveSeasonalWatchFile()
    {
        try
        {
            var file = Catalog.BuildSeasonalWatchFile();
            File.WriteAllText(AppPaths.SeasonalFile, JsonSerializer.Serialize(file, PrettyJson), new UTF8Encoding(false));
            Logger.Write($"SEASONAL: saved protected seasonal fish/recipe data ({file.SeasonalFishTypes.Count} fish types, {file.Recipes.Count} recipes, {Catalog.SeasonalProtectedTypes.Count} protected type codes) -> {AppPaths.SeasonalFile}");
        }
        catch (Exception ex)
        {
            Logger.Write("SEASONAL: failed to save seasonal watch file: " + ex.Message);
        }
    }

    public void StartAuto()
    {
        if (_disposed) return;
        if (_autoRunning)
        {
            if (_cycleInProgress)
            {
                Logger.Write("AUTO: Start pressed while a cycle is already running -> interval reset ignored for now; the next random interval is chosen when this cycle ends.");
                return;
            }
            try { if (_wakeSignal.CurrentCount == 0) _wakeSignal.Release(); } catch { }
            Logger.Write("AUTO: Start pressed while running -> interval reset to zero; starting a cycle now, then a fresh random interval.");
            StatusChanged?.Invoke();
            return;
        }
        try { while (_wakeSignal.Wait(0)) { } } catch { }
        _gaveUpConnection = false;
        _connectionFailureSinceUtc = null;
        _gameRestartCount = 0;
        _pendingImmediateRecovery = false;
        _autoRunning = true;
        _nextRunAt = null;
        _loopCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _loopTask = Task.Run(() => LoopAsync(_loopCts.Token));
        Logger.Write("AUTO: scheduler started -> interval starts at zero, first cycle runs immediately; a fresh random interval begins after this cycle.");
        AutoRunningChanged?.Invoke(true);
        StatusChanged?.Invoke();
    }

    public void StopAuto()
    {
        if (!_autoRunning && _loopCts == null) return;
        _autoRunning = false;
        try { _loopCts?.Cancel(); } catch { }
        Logger.Write("AUTO: scheduler stopped by user.");
        AutoRunningChanged?.Invoke(false);
        StatusChanged?.Invoke();
    }

    public void TriggerRunNow()
    {
        if (_disposed) return;
        if (_cycleInProgress)
        {
            Logger.Write("RUN NOW: ignored because a cycle is already running.");
            return;
        }
        if (_autoRunning)
        {
            try { if (_wakeSignal.CurrentCount == 0) _wakeSignal.Release(); } catch { }
            Logger.Write("RUN NOW: wait skipped by user -> next cycle starts immediately; after it finishes a fresh random interval is scheduled.");
        }
        else
        {
            Logger.Write("RUN NOW: auto is stopped -> starting one-off cycle now.");
            _ = Task.Run(async () =>
            {
                try { await RunCycleGuardedAsync(_lifetimeCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Logger.Write("RUN NOW ERROR: " + ex.Message); }
            });
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await RunCycleGuardedAsync(ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested || _gaveUpConnection || !_autoRunning) break;

                if (_pendingImmediateRecovery)
                {
                    _pendingImmediateRecovery = false;
                    _nextRunAt = DateTime.Now;
                    _status = "Waiting";
                    _phase = "Idle";
                    Logger.Write("SCHEDULE: connection problem detected during the cycle -> starting recovery attempt immediately.");
                    StatusChanged?.Invoke();
                    await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                    _nextRunAt = null;
                    continue;
                }

                int min = Math.Max(1, _settings.MinDelayMinutes);
                int max = Math.Max(min, _settings.MaxDelayMinutes);
                int delayMinutes = _rng.Next(min, max + 1);
                _nextRunAt = DateTime.Now.AddMinutes(delayMinutes);
                _status = "Waiting";
                _phase = "Idle";
                Logger.Write($"SCHEDULE: next cycle scheduled in {delayMinutes} minute(s) at {_nextRunAt:yyyy-MM-dd HH:mm:ss} (random range {min}-{max} min).");
                StatusChanged?.Invoke();

                try
                {
                    var delayTask = Task.Delay(TimeSpan.FromMinutes(delayMinutes), ct);
                    var wakeTask = _wakeSignal.WaitAsync(ct);
                    var done = await Task.WhenAny(delayTask, wakeTask).ConfigureAwait(false);
                    if (done == wakeTask && !ct.IsCancellationRequested)
                    {
                        Logger.Write("SCHEDULE: wait skipped by user -> starting cycle now; next interval will be picked after this cycle.");
                    }
                }
                catch (OperationCanceledException) { break; }
                _nextRunAt = null;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.Write("AUTO LOOP ERROR: " + ex);
        }
        finally
        {
            _nextRunAt = null;
            _status = "Stopped";
            _phase = "Idle";
            StatusChanged?.Invoke();
            Logger.Write("AUTO: loop ended.");
        }
    }

    private async Task RunCycleGuardedAsync(CancellationToken ct)
    {
        if (!await _cycleLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            Logger.Write("CYCLE: skipped because another cycle is already running.");
            return;
        }
        _cycleInProgress = true;
        _cycleNumber++;
        _cycleStartedAt = DateTime.Now;
        try
        {
            await RunCycleAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Logger.Write($"CYCLE #{_cycleNumber}: CANCELLED");
        }
        catch (Exception ex)
        {
            Logger.Write($"CYCLE #{_cycleNumber}: UNHANDLED ERROR: {ex}");
            Logger.Event("cycle_error", new { cycle = _cycleNumber, error = ex.ToString() });
        }
        finally
        {
            _cycleInProgress = false;
            _phase = "Idle";
            _status = _autoRunning ? "Waiting" : "Stopped";
            StatusChanged?.Invoke();
            DataChanged?.Invoke();
            _cycleLock.Release();
        }
    }

    private DateTime? _cycleStartedAtField;
    private DateTime? _cycleStartedAt
    {
        get => _cycleStartedAtField;
        set { _cycleStartedAtField = value; _currentCycleStartedAt = value; }
    }

    private async Task ReviewDryRunPlanAsync(DryRunPlan plan, CancellationToken ct)
    {
        _phase = "Dry-Run Review";
        StatusChanged?.Invoke();
        Logger.Write($"DRY-RUN REVIEW: cycle #{plan.Cycle} plan is ready ({plan.BreedCount} breed(s), {plan.MergeCount} merge(s), hearts={plan.Hearts}); waiting for user decision (Approve / Reject)...");
        Logger.Event("dry_run_review_waiting", new { cycle = _cycleNumber, breeds = plan.BreedCount, merges = plan.MergeCount, actions = plan.Actions.Count });

        bool approved = true;
        var handler = PlanApprovalRequested;
        if (handler == null)
        {
            Logger.Write("DRY-RUN REVIEW: no review dialog attached -> plan marked approved by default (Dry-Run sends nothing anyway).");
        }
        else
        {
            try
            {
                approved = await handler(plan, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Logger.Write("DRY-RUN REVIEW: review dialog error: " + ex.Message);
                approved = false;
            }
        }

        Logger.History(new
        {
            ts = DateTime.Now.ToString("O"),
            action = "dry_run_review",
            cycle = _cycleNumber,
            approved,
            hearts = plan.Hearts,
            breeds = plan.BreedCount,
            merges = plan.MergeCount,
            plan = plan.Actions
        });
        Logger.Event("dry_run_review_decision", new { cycle = _cycleNumber, approved, breeds = plan.BreedCount, merges = plan.MergeCount });
        if (approved)
            Logger.Write($"DRY-RUN REVIEW: user APPROVED the plan ({plan.BreedCount} breed(s), {plan.MergeCount} merge(s)). Dry-Run sends nothing to the game; continuing to the next scheduled cycle.");
        else
            Logger.Write($"DRY-RUN REVIEW: user REJECTED the plan ({plan.BreedCount} breed(s), {plan.MergeCount} merge(s)). Plan skipped; continuing to the next scheduled cycle.");
        _phase = "Idle";
        StatusChanged?.Invoke();
    }

    private async Task<BridgeMessage?> TryAcquireReadyStateAsync(CancellationToken ct)
    {
        bool connected = await ConnectWithRetriesAsync(ct).ConfigureAwait(false);
        if (!connected) return null;
        Logger.Write($"STATE REFRESH: cycle #{_cycleNumber} is due -> reading fresh inventory from the game (manual changes between intervals are picked up)...");
        var st = await WaitForReadyStateAsync(ct).ConfigureAwait(false);
        if (st == null || !st.ok) return null;
        return st;
    }

    private async Task<BridgeMessage?> ConnectWithRecoveryAsync(CancellationToken ct)
    {
        int grace = Math.Max(30, _settings.ConnectionRecoveryGraceSeconds);
        int maxRestarts = Math.Max(1, _settings.MaxGameRestarts);
        while (!ct.IsCancellationRequested)
        {
            var st = await TryAcquireReadyStateAsync(ct).ConfigureAwait(false);
            if (st != null)
            {
                if (_connectionFailureSinceUtc != null || _gameRestartCount > 0)
                {
                    Logger.Write($"CONNECTION RECOVERED: Frida/game link is healthy again (game restarts used during this outage={_gameRestartCount}).");
                    Logger.Event("connection_recovered", new { restartsUsed = _gameRestartCount });
                    NotificationRequested?.Invoke(L.T("Connection restored"), L.T("Connection to Frida and the game was restored. Auto continues."), false);
                }
                _connectionFailureSinceUtc = null;
                _gameRestartCount = 0;
                _stateCheckFailedInCycle = false;
                StatusChanged?.Invoke();
                return st;
            }

            if (_connectionFailureSinceUtc == null)
            {
                _connectionFailureSinceUtc = DateTime.UtcNow;
                Logger.Write($"CONNECTION LOST: could not reach Frida/game after retries. Watchdog will close and relaunch the game if still disconnected after {grace}s (max {maxRestarts} game restarts).");
                Logger.Event("connection_lost", new { graceSeconds = grace, maxRestarts });
            }

            var elapsed = DateTime.UtcNow - _connectionFailureSinceUtc.Value;
            if (elapsed < TimeSpan.FromSeconds(grace))
            {
                int remaining = (int)Math.Ceiling((TimeSpan.FromSeconds(grace) - elapsed).TotalSeconds);
                Logger.Write($"CONNECTION WATCHDOG: still disconnected; retrying in {RecoveryRetrySeconds}s ({remaining}s left before game restart {_gameRestartCount + 1}/{maxRestarts}).");
                _phase = "Recovery";
                _status = "Connection lost - retrying";
                StatusChanged?.Invoke();
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(RecoveryRetrySeconds, Math.Max(1, remaining))), ct).ConfigureAwait(false);
                continue;
            }

            if (_gameRestartCount >= maxRestarts)
            {
                _gaveUpConnection = true;
                _autoRunning = false;
                _connectionFailureSinceUtc = null;
                _pendingImmediateRecovery = false;
                _status = "Stopped - connection failed";
                _phase = "Idle";
                Logger.Write($"CONNECTION GAVE UP: game was restarted {maxRestarts} times and Frida/game is still unreachable. Auto stopped; waiting for manual Start.");
                Logger.Event("connection_gave_up", new { restarts = maxRestarts });
                NotificationRequested?.Invoke(L.T("Connection failed"),
                    L.F("Tried {0} times to restart the game and reconnect to Frida, but it did not work. Auto stopped.", maxRestarts), true);
                StatusChanged?.Invoke();
                AutoRunningChanged?.Invoke(false);
                try { _loopCts?.Cancel(); } catch { }
                return null;
            }

            _gameRestartCount++;
            Logger.Write($"RECOVERY: Frida/game disconnected for {grace}s -> closing PC Fish and relaunching via Steam (restart {_gameRestartCount}/{maxRestarts})...");
            Logger.Event("game_restart_attempt", new { attempt = _gameRestartCount, maxRestarts });
            _phase = "Restarting game";
            _status = $"Restarting game ({_gameRestartCount}/{maxRestarts})";
            StatusChanged?.Invoke();
            await PerformGameRestartAsync(ct).ConfigureAwait(false);
            _connectionFailureSinceUtc = DateTime.UtcNow;
        }
        return null;
    }

    private async Task PerformGameRestartAsync(CancellationToken ct)
    {
        try { _worker.Disconnect(); _worker.StopOwnWorker(); _worker.KillAllHelperProcesses(); } catch { }
        bool ready = await GameLauncher.RestartGameAsync(_settings, Logger.Write, ct).ConfigureAwait(false);
        if (!ready) Logger.Write("RECOVERY: game relaunch did not complete cleanly; keeping the connection retry loop running.");
        await Task.Delay(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        _actionCount = 0;
        _stateCheckFailedInCycle = false;
        _lastCycleBreeds = 0;
        _lastCycleMerges = 0;
        _phase = "Connect";
        _status = "Running";
        StatusChanged?.Invoke();
        Logger.Write($"================ CYCLE #{_cycleNumber} START | {DateTime.Now:yyyy-MM-dd HH:mm:ss} ================");
        Logger.Write($"RESTRICTION FACTORS: {_settings.DescribeRestrictionFactors()} | threshold=${_settings.PriceLockUsd:0.00} | priceProtection={(_settings.ProtectPriceLocked ? "ON" : "OFF")}");
        Logger.Write($"CYCLE TASKS: {(_settings.EnableBreed ? "Breed=ON" : "Breed=OFF")} | {(_settings.EnableMerge ? "Merge=ON" : "Merge=OFF")}");
        Logger.Event("cycle_start", new { cycle = _cycleNumber, at = DateTime.Now.ToString("O"), dryRun = _settings.DryRun, factors = _settings.EnabledRestrictionFactors(), enableBreed = _settings.EnableBreed, enableMerge = _settings.EnableMerge });

        var state = await ConnectWithRecoveryAsync(ct).ConfigureAwait(false);
        if (state == null)
        {
            Logger.Write($"CYCLE #{_cycleNumber}: ABORTED - failed to connect to game/Frida worker or read a ready state.");
            Logger.Event("cycle_aborted", new { cycle = _cycleNumber, reason = _gaveUpConnection ? "connection_gave_up" : "connect_failed" });
            return;
        }
        UpdateState(state);
        {
            var f = state.fish ?? new List<FishDto>();
            int restrictedCount = f.Count(x => Restriction(x).Restricted);
            int breedEligible = f.Count(IsBreedEligible);
            int mergeEligible = f.Count(IsMergeEligible);
            Logger.Write($"STATE REFRESHED at cycle start: fish={f.Count} | hearts={state.charge} | tankLevel={state.tankLevel} tankExp={state.tankExp} | restricted={restrictedCount} | breedEligible={breedEligible} | mergeEligible(bc=0)={mergeEligible}");
            Logger.Event("state_summary", new { cycle = _cycleNumber, fish = f.Count, hearts = state.charge, restricted = restrictedCount, breedEligible, mergeEligible });
            _currentPlan = _settings.DryRun
                ? new DryRunPlan
                {
                    Cycle = _cycleNumber,
                    CreatedAt = DateTime.Now,
                    Hearts = state.charge,
                    FishCount = f.Count,
                    RestrictedCount = restrictedCount,
                    BreedEligible = breedEligible,
                    MergeEligible = mergeEligible
                }
                : null;
        }

        await WaitForNetworkReadyAsync(ct).ConfigureAwait(false);

        int breeds = 0;
        if (_settings.EnableBreed)
        {
            _phase = "Breed";
            StatusChanged?.Invoke();
            breeds = await RunBreedPhaseAsync(ct).ConfigureAwait(false);
        }
        else
        {
            Logger.Write("--- BREED PHASE SKIPPED: Breed is disabled in the cycle task selection ---");
            Logger.Event("breed_skipped", new { cycle = _cycleNumber, reason = "disabled_in_settings" });
        }
        _lastCycleBreeds = breeds;

        int merges = 0;
        if (_settings.EnableMerge)
        {
            _phase = "Merge";
            StatusChanged?.Invoke();
            merges = await RunMergePhaseAsync(ct).ConfigureAwait(false);
        }
        else
        {
            Logger.Write("--- MERGE PHASE SKIPPED: Merge is disabled in the cycle task selection ---");
            Logger.Event("merge_skipped", new { cycle = _cycleNumber, reason = "disabled_in_settings" });
        }
        _lastCycleMerges = merges;

        if (_settings.DryRun && _currentPlan != null)
        {
            await ReviewDryRunPlanAsync(_currentPlan, ct).ConfigureAwait(false);
        }

        int finalHearts = _lastCharge;
        double durationSec = (_cycleStartedAt.HasValue) ? (DateTime.Now - _cycleStartedAt.Value).TotalSeconds : 0;
        Logger.Write($"================ CYCLE #{_cycleNumber} END | breeds={breeds} merges={merges} actions={_actionCount} hearts={finalHearts} duration={durationSec:0.0}s ================");
        Logger.Event("cycle_end", new { cycle = _cycleNumber, breeds, merges, actions = _actionCount, hearts = finalHearts, durationSec });

        if (_settings.CloseGameAfterCycle)
        {
            await GameLauncher.CloseGameAsync(Logger.Write, ct).ConfigureAwait(false);
            _worker.Disconnect();
        }
        else if (!_worker.IsConnected || _stateCheckFailedInCycle)
        {
            _pendingImmediateRecovery = true;
            Logger.Write("CONNECTION WATCHDOG: worker/game state was unavailable during this cycle -> scheduling an immediate recovery check.");
        }
        DataChanged?.Invoke();
    }

    private async Task<bool> ConnectWithRetriesAsync(CancellationToken ct)
    {
        int attempts = Math.Max(1, _settings.RetryConnectAttempts);
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var (ready, launched, proc, err) = await GameLauncher.EnsureGameReadyAsync(_settings, msg => Logger.Write(msg), ct).ConfigureAwait(false);
                if (!ready)
                    throw new InvalidOperationException(err);

                await _worker.EnsureWorkerStartedAsync(ct).ConfigureAwait(false);
                if (!_worker.IsConnected)
                {
                    Logger.Write($"BRIDGE: connecting to Frida worker on 127.0.0.1:{_settings.WorkerPort} (attempt {attempt}/{attempts})...");
                    await _worker.ConnectAsync(TimeSpan.FromSeconds(45), ct).ConfigureAwait(false);
                }
                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Logger.Write($"CONNECT: attempt {attempt}/{attempts} failed: {ex.Message}");
                Logger.Event("connect_failed", new { cycle = _cycleNumber, attempt, error = ex.Message });
                _worker.Disconnect();
                if (attempt < attempts)
                {
                    int wait = Math.Max(1, _settings.RetryConnectDelaySeconds);
                    Logger.Write($"CONNECT: retrying in {wait}s...");
                    await Task.Delay(TimeSpan.FromSeconds(wait), ct).ConfigureAwait(false);
                }
            }
        }
        return false;
    }

    private async Task<BridgeMessage?> WaitForReadyStateAsync(CancellationToken ct)
    {
        for (int i = 1; i <= 5; i++)
        {
            ct.ThrowIfCancellationRequested();
            var state = await _worker.RequestStateAsync(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
            if (state != null)
            {
                if (state.ok && state.fish != null)
                    return state;
                Logger.Write($"STATE: game not ready yet (attempt {i}/5): ok={state.ok} msg={state.msg}");
            }
            else
            {
                Logger.Write($"STATE: no response/timeout waiting for state (attempt {i}/5).");
            }
            await Task.Delay(2500, ct).ConfigureAwait(false);
        }
        return null;
    }

    private async Task<bool> WaitForNetworkReadyAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var tick = _worker.LastTick;
            bool fresh = tick != null && _worker.LastTickAtUtc >= _worker.ConnectedAtUtc && (DateTime.UtcNow - _worker.LastTickAtUtc).TotalSeconds < 5;
            if (fresh && tick != null && tick.networkReady && !tick.networkBusy && !tick.inputBlocked && !tick.gameBusy)
            {
                Logger.Write("GAME: network session stable (networkReady=true, gameBusy=false).");
                return true;
            }
            await Task.Delay(500, ct).ConfigureAwait(false);
        }
        var last = _worker.LastTick;
        Logger.Write($"GAME: network stability not confirmed within 15s (networkReady={last?.networkReady}, gameBusy={last?.gameBusy}, networkBusy={last?.networkBusy}, inputBlocked={last?.inputBlocked}); proceeding with STATE-based checks.");
        return false;
    }

    private void UpdateState(BridgeMessage state)
    {
        _lastState = state;
        if (state.fish != null) _lastFish = state.fish.ToList();
        if (state.charge >= 0) _lastCharge = state.charge;
        DataChanged?.Invoke();
    }

    private async Task<BridgeMessage?> RefreshStateAsync(CancellationToken ct, int tries = 3)
    {
        for (int i = 1; i <= tries; i++)
        {
            ct.ThrowIfCancellationRequested();
            var st = await _worker.RequestStateAsync(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
            if (st != null)
            {
                UpdateState(st);
                if (st.ok) return st;
            }
            await Task.Delay(700, ct).ConfigureAwait(false);
        }
        _stateCheckFailedInCycle = true;
        return null;
    }

    private RestrictionInfo Restriction(FishDto f) => Protection.Evaluate(f, includePrice: true);

    private static DateTime? ParseNextTime(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim();
        if (DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc))
            return utc.ToLocalTime();
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return dto.LocalDateTime;
        return null;
    }

    private static bool IsOffCooldown(FishDto f)
    {
        if (string.IsNullOrWhiteSpace(f.nx)) return true;
        var next = ParseNextTime(f.nx);
        if (!next.HasValue) return false;
        return next.Value <= DateTime.Now;
    }

    private bool IsBreedEligible(FishDto f)
    {
        if (f == null || string.IsNullOrWhiteSpace(f.id)) return false;
        if (f.Tier < Catalog.CommonTier) return false;
        if (f.Grade is < 1 or > 5) return false;
        if (f.bc <= 0) return false;
        if (f.lk || f.pl) return false;
        if (!IsOffCooldown(f)) return false;
        var r = Restriction(f);
        return !r.Restricted && !r.BasicBlocked;
    }

    private bool IsMergeEligible(FishDto f)
    {
        if (f == null || string.IsNullOrWhiteSpace(f.id)) return false;
        if (f.Tier < Catalog.CommonTier) return false;
        if (f.Grade is < 1 or > 5) return false;
        if (f.bc != 0) return false;
        if (f.lk || f.pl) return false;
        var r = Restriction(f);
        return !r.Restricted && !r.BasicBlocked;
    }

    private static string FishLine(FishDto f) => $"{f.Name} [{f.ty}] {f.TierName} {f.Grade}★ id={f.id} bc={f.bc}/{f.bm}";

    private static FishDto? FindChild(IEnumerable<FishDto> beforeFish, IEnumerable<FishDto> afterFish, string? preferredId)
    {
        var beforeIds = new HashSet<string>(beforeFish.Select(f => f.id), StringComparer.OrdinalIgnoreCase);
        var added = afterFish.Where(f => !beforeIds.Contains(f.id)).ToList();
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            var exact = added.FirstOrDefault(f => string.Equals(f.id, preferredId, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
        }
        return added.FirstOrDefault();
    }

    private bool LogOutcomeAndVerify(List<FishDto> beforeFish, BridgeMessage? afterState, FishDto parentA, FishDto parentB,
        BridgeMessage result, int heartsBefore, string reqId, bool timedOutOrFailed)
    {
        var after = afterState?.fish;
        if (afterState == null || !afterState.ok || after == null)
        {
            Logger.Write($"BREED {(timedOutOrFailed ? "UNVERIFIED" : "RESULT")}: req={reqId} | A={FishLine(parentA)} + B={FishLine(parentB)} | result ok={result.ok} errorKind={result.errorKind} msg={result.msg} | no fresh state available");
            return false;
        }
        int heartsAfter = afterState.charge;
        var child = FindChild(beforeFish, after, result.id);
        var beforeA = beforeFish.FirstOrDefault(f => f.id == parentA.id);
        var afterA = after.FirstOrDefault(f => f.id == parentA.id);
        var beforeB = beforeFish.FirstOrDefault(f => f.id == parentB.id);
        var afterB = after.FirstOrDefault(f => f.id == parentB.id);
        bool parentConsumed = beforeA != null && afterA != null && afterA.bc < beforeA.bc &&
                              beforeB != null && afterB != null && afterB.bc < beforeB.bc;
        bool addedFish = child != null;
        bool verified = parentConsumed || addedFish;
        if (timedOutOrFailed && !verified)
        {
            Logger.Write($"BREED VERIFY FAILED: req={reqId} | A={FishLine(parentA)} + B={FishLine(parentB)} | errorKind={result.errorKind} msg={result.msg} | parents/child unchanged");
            return false;
        }

        string prefix = timedOutOrFailed ? "BREED VERIFIED (despite error/timeout)" : "BREED OK";
        Logger.Write($"{prefix}: req={reqId} | A={FishLine(parentA)} + B={FishLine(parentB)} | hearts={heartsBefore}->{heartsAfter} | resultOk={result.ok} msg={result.msg}");
        if (child == null)
        {
            Logger.Write($"BREED OFFSPRING: no new fish entry found in state diff (result id={result.id})");
        }
        else
        {
            Logger.Write($"BREED OFFSPRING: CHILD id={child.id} | {child.Name} [{child.ty}] | {child.TierName} (tier {child.Tier}) | {child.Grade}★ | bc={child.bc}/{child.bm}");
            var cr = Restriction(child);
            if (cr.Restricted)
            {
                Logger.Write($"CHILD PROTECTED -> moved to RESTRICTED list: {child.Name} [{child.ty}] {child.TierName} {child.Grade}★ reasons=[{cr.ReasonText}]");
            }
            else if (cr.BasicBlocked)
            {
                Logger.Write($"CHILD NOTE: Basic fish; automation will not touch it.");
            }
        }
        Logger.History(new
        {
            ts = DateTime.Now.ToString("O"),
            action = "breed",
            requestId = reqId,
            parentA = new { id = parentA.id, type = parentA.ty, name = parentA.Name, tier = parentA.Tier, stars = parentA.Grade, bc = parentA.bc, bm = parentA.bm },
            parentB = new { id = parentB.id, type = parentB.ty, name = parentB.Name, tier = parentB.Tier, stars = parentB.Grade, bc = parentB.bc, bm = parentB.bm },
            child = child == null ? null : new { id = child.id, type = child.ty, name = child.Name, tier = child.Tier, stars = child.Grade, bc = child.bc, bm = child.bm },
            heartsBefore,
            heartsAfter,
            resultOk = result.ok,
            errorKind = result.errorKind,
            msg = result.msg,
            verified
        });
        Logger.Event("breed_result", new { cycle = _cycleNumber, ok = verified, reqId, parentA = parentA.ty, parentB = parentB.ty, child = child?.ty });
        return verified;
    }

    private async Task<int> RunBreedPhaseAsync(CancellationToken ct)
    {
        Logger.Write("--- BREED PHASE START ---");
        int okCount = 0, attempts = 0, consecutiveFailures = 0;
        int dryRunHeartsRemaining = -1;
        var usedThisCycle = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int maxAttempts = Math.Max(10, _settings.MaxBreedsPerCycle * 2 + 5);
        const int maxConsecutiveFailures = 5;

        while (!ct.IsCancellationRequested && okCount < _settings.MaxBreedsPerCycle && attempts < maxAttempts && _actionCount < _settings.MaxActionsPerCycle)
        {
            var state = await RefreshStateAsync(ct).ConfigureAwait(false);
            if (state == null || !state.ok)
            {
                Logger.Write("BREED: cannot obtain a valid state; ending breed phase.");
                break;
            }
            int hearts = state.charge;
            _lastCharge = hearts;
            if (hearts <= 0)
            {
                Logger.Write($"BREED: hearts={hearts}; no hearts left -> ending breed phase.");
                break;
            }
            var fish = (state.fish ?? new List<FishDto>()).ToList();
            var groups = fish
                .Where(f => IsBreedEligible(f) && !usedThisCycle.Contains(f.id))
                .GroupBy(f => new { Tier = f.Tier, Stars = f.Grade })
                .Where(g => g.Count() >= 2)
                .OrderByDescending(g => g.Key.Tier)
                .ThenByDescending(g => g.Key.Stars)
                .ToList();

            if (groups.Count == 0)
            {
                Logger.Write("BREED: no eligible same-tier + same-star pair found (excluding protected, cooldown, used, basic) -> ending breed phase.");
                break;
            }

            var group = groups[0];
            var pair = group
                .OrderByDescending(f => f.bm)
                .ThenByDescending(f => f.bc)
                .ThenBy(f => f.id, StringComparer.Ordinal)
                .Take(2).ToList();
            var a = pair[0];
            var b = pair[1];
            string reqId = Guid.NewGuid().ToString("N");

            if (_settings.DryRun)
            {
                if (dryRunHeartsRemaining < 0) dryRunHeartsRemaining = hearts;
                if (dryRunHeartsRemaining <= 0)
                {
                    Logger.Write("BREED DRY-RUN: simulated hearts exhausted -> ending breed phase.");
                    break;
                }
                Logger.Write($"BREED DRY-RUN: would breed same-tier+same-star group tier={group.Key.Tier} ({Catalog.TierName(group.Key.Tier)}) stars={group.Key.Stars}★ | A: {FishLine(a)} | B: {FishLine(b)} | simulatedHearts={dryRunHeartsRemaining}");
                _currentPlan?.Actions.Add(new PlannedAction
                {
                    Kind = "BREED",
                    Group = $"{Catalog.TierName(group.Key.Tier)} (tier {group.Key.Tier}) · {group.Key.Stars}★",
                    Summary = $"Breed {a.Name} + {b.Name}",
                    Details = $"A: {FishLine(a)} | B: {FishLine(b)} | simulated hearts: {dryRunHeartsRemaining} -> {dryRunHeartsRemaining - 1}"
                });
                usedThisCycle.Add(a.id);
                usedThisCycle.Add(b.id);
                dryRunHeartsRemaining--;
                okCount++;
                continue;
            }

            await _worker.WaitForActionSlotAsync(ct).ConfigureAwait(false);
            Logger.Write($"BREED START: req={reqId} | group={Catalog.TierName(group.Key.Tier)} {group.Key.Stars}★ | A={FishLine(a)} | B={FishLine(b)} | hearts={hearts}");
            Logger.Event("breed_start", new { cycle = _cycleNumber, reqId, a = a.id, b = b.id, aType = a.ty, bType = b.ty, tier = a.Tier, stars = a.Grade, hearts });
            var beforeSnapshot = fish.Select(CloneFish).ToList();
            int heartsBefore = hearts;
            attempts++;
            _actionCount++;

            BridgeMessage? res = null;
            try
            {
                res = await _worker.SendBreedAsync(reqId, a.id, b.id, TimeSpan.FromSeconds(95), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Logger.Write($"BREED: send/wait exception for req={reqId}: {ex.Message}");
            }

            usedThisCycle.Add(a.id);
            usedThisCycle.Add(b.id);

            if (res == null)
            {
                Logger.Write($"BREED TIMEOUT: no response for req={reqId} within 95s; reconciling with STATE...");
                var afterState = await RefreshStateAsync(ct).ConfigureAwait(false);
                bool verified = LogOutcomeAndVerify(beforeSnapshot, afterState, a, b, new BridgeMessage { ok = false, errorKind = "timeout", msg = "no response within 95s", id = "" }, heartsBefore, reqId, timedOutOrFailed: true);
                if (verified) { okCount++; consecutiveFailures = 0; }
                else
                {
                    consecutiveFailures++;
                    if (consecutiveFailures >= maxConsecutiveFailures) { Logger.Write($"{maxConsecutiveFailures} consecutive failed breed attempts -> ending breed phase; will retry remaining hearts in a later cycle."); break; }
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _settings.RetryActionDelaySeconds)), ct).ConfigureAwait(false);
                }
                continue;
            }

            if (!res.ok)
            {
                Logger.Write($"BREED FAIL: req={reqId} ok=false errorKind={res.errorKind} msg={res.msg}");
                Logger.Event("breed_fail", new { cycle = _cycleNumber, reqId, errorKind = res.errorKind, msg = res.msg, a = a.id, b = b.id });

                var afterState = await RefreshStateAfterActionLagAsync(ct).ConfigureAwait(false);
                bool verified = LogOutcomeAndVerify(beforeSnapshot, afterState, a, b, res, heartsBefore, reqId, timedOutOrFailed: true);
                if (verified) { okCount++; consecutiveFailures = 0; continue; }
                consecutiveFailures++;
                string ek = (res.errorKind ?? "").ToLowerInvariant();
                bool retryable = ek is "busy" or "not_sent" or "transport" or "timeout";
                if (consecutiveFailures >= maxConsecutiveFailures) { Logger.Write($"{maxConsecutiveFailures} consecutive failed breed attempts -> ending breed phase; will retry remaining hearts in a later cycle."); break; }
                if (retryable) await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _settings.RetryActionDelaySeconds)), ct).ConfigureAwait(false);
                continue;
            }

            consecutiveFailures = 0;
            await Task.Delay(600, ct).ConfigureAwait(false);
            var postState = await RefreshStateAsync(ct).ConfigureAwait(false);
            LogOutcomeAndVerify(beforeSnapshot, postState, a, b, res, heartsBefore, reqId, timedOutOrFailed: false);
            okCount++;
        }

        Logger.Write($"--- BREED PHASE END | breeds={okCount} attempts={attempts} ---");
        return okCount;
    }

    private async Task<BridgeMessage?> RefreshStateAfterActionLagAsync(CancellationToken ct)
    {
        await Task.Delay(1500, ct).ConfigureAwait(false);
        var st = await RefreshStateAsync(ct).ConfigureAwait(false);
        if (st != null) return st;
        await Task.Delay(2000, ct).ConfigureAwait(false);
        return await RefreshStateAsync(ct).ConfigureAwait(false);
    }

    private static FishDto CloneFish(FishDto f) => new()
    {
        id = f.id, sp = f.sp, ty = f.ty, tier = f.tier, stars = f.stars, variant = f.variant, growth = f.growth,
        bc = f.bc, bm = f.bm, serverBc = f.serverBc, pl = f.pl, lk = f.lk, nx = f.nx
    };

    private async Task<int> RunMergePhaseAsync(CancellationToken ct)
    {
        Logger.Write("--- MERGE PHASE START ---");
        int okCount = 0, attempts = 0, consecutiveFailures = 0;
        var excludedThisCycle = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int maxAttempts = Math.Max(10, _settings.MaxMergesPerCycle * 2 + 5);
        const int maxConsecutiveFailures = 5;

        while (!ct.IsCancellationRequested && okCount < _settings.MaxMergesPerCycle && attempts < maxAttempts && _actionCount < _settings.MaxActionsPerCycle)
        {
            var state = await RefreshStateAsync(ct).ConfigureAwait(false);
            if (state == null || !state.ok)
            {
                Logger.Write("MERGE: cannot obtain a valid state; ending merge phase.");
                break;
            }
            var fish = (state.fish ?? new List<FishDto>()).ToList();
            var groups = fish
                .Where(f => IsMergeEligible(f) && !excludedThisCycle.Contains(f.id))
                .GroupBy(f => new { Tier = f.Tier, Stars = f.Grade })
                .Where(g => g.Count() >= 10)
                .OrderByDescending(g => g.Key.Tier)
                .ThenByDescending(g => g.Key.Stars)
                .ToList();

            if (groups.Count == 0)
            {
                Logger.Write("MERGE: no group of 10 eligible same-tier + same-star + BreedCount=0 fish remains -> ending merge phase.");
                break;
            }
            var group = groups[0];
            var chosen = group
                .OrderBy(f => f.bm)
                .ThenBy(f => f.id, StringComparer.Ordinal)
                .Take(10).ToList();

            if (_settings.DryRun)
            {
                Logger.Write($"MERGE DRY-RUN: would merge 10 fish | group={Catalog.TierName(group.Key.Tier)} {group.Key.Stars}★ | ids=[{string.Join(", ", chosen.Select(f => f.id))}] | fish=[{string.Join("; ", chosen.Select(f => $"{f.Name} {f.Grade}★ bc={f.bc}/{f.bm}"))}]");
                _currentPlan?.Actions.Add(new PlannedAction
                {
                    Kind = "MERGE",
                    Group = $"{Catalog.TierName(group.Key.Tier)} (tier {group.Key.Tier}) · {group.Key.Stars}★",
                    Summary = $"Merge 10 fish → 1 result fish ({chosen[0].Name}, {chosen[0].TierName} {group.Key.Stars}★)",
                    Details = string.Join("; ", chosen.Select(f => $"{f.Name} [{f.ty}] {f.Grade}★ bc={f.bc}/{f.bm} id={f.id}"))
                });
                foreach (var f in chosen) excludedThisCycle.Add(f.id);
                okCount++;
                continue;
            }

            await _worker.WaitForActionSlotAsync(ct).ConfigureAwait(false);
            Logger.Write($"MERGE START: group={Catalog.TierName(group.Key.Tier)} (tier {group.Key.Tier}) {group.Key.Stars}★ | count=10 | ids=[{string.Join(", ", chosen.Select(f => f.id))}]");
            foreach (var f in chosen)
                Logger.Write($"  MERGE MATERIAL: {f.id} | {f.Name} [{f.ty}] | {f.TierName} | {f.Grade}★ | bc={f.bc}/{f.bm}");
            Logger.Event("merge_start", new { cycle = _cycleNumber, tier = group.Key.Tier, stars = group.Key.Stars, ids = chosen.Select(f => f.id).ToArray() });
            var beforeSnapshot = fish.Select(CloneFish).ToList();
            attempts++;
            _actionCount++;

            BridgeMessage? res = null;
            try
            {
                res = await _worker.SendMergeAsync(chosen.Select(f => f.id).ToList(), TimeSpan.FromSeconds(95), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Logger.Write("MERGE: send/wait exception: " + ex.Message);
            }

            if (res == null)
            {
                Logger.Write("MERGE TIMEOUT: no response within 95s; reconciling with STATE...");
                var afterSt = await RefreshStateAsync(ct).ConfigureAwait(false);
                if (afterSt?.ok == true && afterSt.fish != null) LogMergeOutcome(beforeSnapshot, afterSt, chosen, new BridgeMessage { ok = false, errorKind = "timeout", msg = "no response within 95s" }, timedOutOrFailed: true);
                foreach (var f in chosen) excludedThisCycle.Add(f.id);
                consecutiveFailures++;
                if (consecutiveFailures >= maxConsecutiveFailures) { Logger.Write($"{maxConsecutiveFailures} consecutive failed merge attempts -> ending merge phase."); break; }
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _settings.RetryActionDelaySeconds)), ct).ConfigureAwait(false);
                continue;
            }

            if (!res.ok)
            {
                Logger.Write($"MERGE FAIL: ok=false errorKind={res.errorKind} msg={res.msg}");
                Logger.Event("merge_fail", new { cycle = _cycleNumber, errorKind = res.errorKind, msg = res.msg, ids = chosen.Select(f => f.id).ToArray() });
                var afterSt = await RefreshStateAfterActionLagAsync(ct).ConfigureAwait(false);
                if (afterSt?.ok == true && afterSt.fish != null)
                {
                    bool verified = LogMergeOutcome(beforeSnapshot, afterSt, chosen, res, timedOutOrFailed: true);
                    if (verified) { okCount++; consecutiveFailures = 0; continue; }
                }
                foreach (var f in chosen) excludedThisCycle.Add(f.id);
                consecutiveFailures++;
                string ek = (res.errorKind ?? "").ToLowerInvariant();
                bool retryable = ek is "busy" or "not_sent" or "transport" or "timeout";
                if (consecutiveFailures >= maxConsecutiveFailures) { Logger.Write($"{maxConsecutiveFailures} consecutive failed merge attempts -> ending merge phase."); break; }
                if (retryable) await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, _settings.RetryActionDelaySeconds)), ct).ConfigureAwait(false);
                continue;
            }

            await Task.Delay(900, ct).ConfigureAwait(false);
            var postState = await RefreshStateAsync(ct).ConfigureAwait(false);
            if (postState == null || !postState.ok) postState = await RefreshStateAfterActionLagAsync(ct).ConfigureAwait(false);
            bool mergeVerified = LogMergeOutcome(beforeSnapshot, postState, chosen, res, timedOutOrFailed: false);
            if (mergeVerified)
            {
                consecutiveFailures = 0;
                okCount++;
            }
            else
            {
                foreach (var f in chosen) excludedThisCycle.Add(f.id);
                consecutiveFailures++;
                Logger.Write("MERGE: server reported ok but state diff did not verify this merge; excluding these 10 fish for this cycle and continuing with remaining groups.");
                if (consecutiveFailures >= maxConsecutiveFailures) { Logger.Write($"{maxConsecutiveFailures} consecutive failed merge attempts -> ending merge phase."); break; }
            }
        }

        Logger.Write($"--- MERGE PHASE END | merges={okCount} attempts={attempts} ---");
        return okCount;
    }

    private bool LogMergeOutcome(List<FishDto> beforeFish, BridgeMessage? afterState, List<FishDto> consumed, BridgeMessage result, bool timedOutOrFailed)
    {
        var after = afterState?.fish;
        if (afterState == null || !afterState.ok || after == null)
        {
            Logger.Write($"MERGE {(timedOutOrFailed ? "UNVERIFIED" : "RESULT")}: 10 fish | result ok={result.ok} errorKind={result.errorKind} msg={result.msg} | no fresh state available");
            return false;
        }
        var beforeIds = new HashSet<string>(beforeFish.Select(f => f.id), StringComparer.OrdinalIgnoreCase);
        var afterIds = new HashSet<string>(after.Select(f => f.id), StringComparer.OrdinalIgnoreCase);
        int removed = consumed.Count(c => !afterIds.Contains(c.id));
        var added = after.Where(f => !beforeIds.Contains(f.id)).ToList();
        var child = added.FirstOrDefault(f => string.Equals(f.id, result.id, StringComparison.OrdinalIgnoreCase)) ?? added.FirstOrDefault();
        bool verified = removed >= 10 || added.Count > 0;
        if (timedOutOrFailed && !verified)
        {
            Logger.Write($"MERGE VERIFY FAILED: errorKind={result.errorKind} msg={result.msg} | 10 materials still present / no new fish");
            return false;
        }
        Logger.Write($"MERGE {(timedOutOrFailed ? "VERIFIED (despite error/timeout)" : "OK")}: consumed {removed}/10 fish | resultOk={result.ok} msg={result.msg}");
        if (child != null)
        {
            Logger.Write($"MERGE RESULT FISH: id={child.id} | {child.Name} [{child.ty}] | {child.TierName} (tier {child.Tier}) | {child.Grade}★ | bc={child.bc}/{child.bm}");
            var cr = Restriction(child);
            if (cr.Restricted) Logger.Write($"MERGE RESULT PROTECTED -> moved to RESTRICTED list: {child.Name} [{child.ty}] {child.TierName} {child.Grade}★ reasons=[{cr.ReasonText}]");
            else if (cr.BasicBlocked) Logger.Write("MERGE RESULT NOTE: Basic fish; automation will not touch it.");
        }
        else
        {
            Logger.Write("MERGE RESULT FISH: no new fish found in state diff.");
        }
        Logger.History(new
        {
            ts = DateTime.Now.ToString("O"),
            action = "merge",
            consumed = consumed.Select(f => new { id = f.id, type = f.ty, name = f.Name, tier = f.Tier, stars = f.Grade, bc = f.bc, bm = f.bm }).ToArray(),
            resultFish = child == null ? null : new { id = child.id, type = child.ty, name = child.Name, tier = child.Tier, stars = child.Grade, bc = child.bc, bm = child.bm },
            resultOk = result.ok,
            errorKind = result.errorKind,
            msg = result.msg,
            verified
        });
        Logger.Event("merge_result", new { cycle = _cycleNumber, ok = verified, resultType = child?.ty, resultTier = child?.Tier, resultStars = child?.Grade });
        return verified;
    }

    public async Task FetchPricesManualAsync()
    {
        if (_disposed) return;
        await FetchPricesInternalAsync("manual button", _lifetimeCts.Token).ConfigureAwait(false);
    }

    private async Task<PriceCache?> FetchPricesInternalAsync(string reason, CancellationToken ct)
    {
        if (!await _priceLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            Logger.Write("PRICE FETCH: already in progress; skipped.");
            return null;
        }
        _isPriceFetching = true;
        _lastPriceFetchAttemptAt = DateTime.Now;
        _lastPriceFetchMessage = "Fetching Steam market prices (USD)...";
        StatusChanged?.Invoke();
        try
        {
            Logger.Write($"PRICE FETCH START ({reason}) | currency=USD (code 1) | appid={PriceFetcher.SteamAppId} | threshold=${_settings.PriceLockUsd:0.00}");
            Logger.Event("price_fetch_start", new { reason });
            var cache = await PriceFetcher.FetchAllAsync(msg => Logger.Write(msg), ct).ConfigureAwait(false);
            try
            {
                await File.WriteAllTextAsync(AppPaths.PriceCacheFile, JsonSerializer.Serialize(cache, PrettyJson), new UTF8Encoding(false), ct).ConfigureAwait(false);
                Logger.Write($"PRICE FETCH SAVED: {cache.Items.Count} quotes from market total {cache.TotalMarketItems} -> {AppPaths.PriceCacheFile}");
            }
            catch (Exception ex)
            {
                Logger.Write("PRICE FETCH: could not save cache file: " + ex.Message);
            }
            Protection.ApplyCache(cache, announceLocks: true);
            var locked = Protection.GetLockedQuotes();
            _lastPriceFetchMessage = $"OK: {cache.Items.Count} quotes saved at {cache.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}; above ${_settings.PriceLockUsd:0.00} = {locked.Count}; price protection={(_settings.ProtectPriceLocked ? "ON" : "OFF")}";
            Logger.Write("PRICE FETCH OK: " + _lastPriceFetchMessage);
            Logger.Event("price_fetch_ok", new { count = cache.Items.Count, locked = locked.Count });
            return cache;
        }
        catch (OperationCanceledException)
        {
            _lastPriceFetchMessage = "Cancelled.";
            Logger.Write("PRICE FETCH CANCELLED.");
            return null;
        }
        catch (Exception ex)
        {
            _lastPriceFetchMessage = "FAILED: " + ex.Message;
            Logger.Write("PRICE FETCH FAILED: " + ex.Message);
            Logger.Event("price_fetch_fail", new { error = ex.Message });
            if (Protection.Cache != null)
                Logger.Write($"PRICE FETCH: keeping existing cache with {Protection.Cache.Items.Count} quotes from {Protection.Cache.FetchedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}.");
            return null;
        }
        finally
        {
            _isPriceFetching = false;
            StatusChanged?.Invoke();
            DataChanged?.Invoke();
            _priceLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _lifetimeCts.Cancel(); } catch { }
        try { _loopCts?.Cancel(); } catch { }
        try { _worker.Dispose(); } catch { }
        _wakeSignal.Dispose();
        _cycleLock.Dispose();
        _priceLock.Dispose();
        _lifetimeCts.Dispose();
    }
}
