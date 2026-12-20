using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PCFishAutoFarmer;

public sealed class WorkerClient : IDisposable
{
    private readonly AppSettings _settings;
    private readonly string _host = "127.0.0.1";
    private readonly int _port;
    private static readonly JsonSerializerOptions JsonOpt = new() { PropertyNameCaseInsensitive = true };

    private Process? _workerProcess;
    private TcpClient? _tcp;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private TaskCompletionSource<BridgeMessage>? _helloTcs;
    private TaskCompletionSource<BridgeMessage?>? _stateTcs;
    private TaskCompletionSource<BridgeMessage?>? _breedTcs;
    private TaskCompletionSource<BridgeMessage?>? _mergeTcs;
    private string _expectedBreedRequestId = "";
    private DateTime _connectedAtUtc = DateTime.MinValue;
    private DateTime _lastActionSentUtc = DateTime.MinValue;

    public bool IsConnected => _tcp != null && _tcp.Connected && _readTask != null && !_readTask.IsCompleted;
    public BridgeMessage? Hello { get; private set; }
    public BridgeMessage? LastTick { get; private set; }
    public DateTime LastTickAtUtc { get; private set; }
    public DateTime ConnectedAtUtc => _connectedAtUtc;
    public string WorkerPath { get; private set; } = "";
    public int MinIntervalSeconds => Math.Max(60, Hello?.minInterval ?? 60);

    public event Action<string>? Log;
    public event Action<BridgeMessage>? TickReceived;
    public event Action<bool>? ConnectionChanged;

    public WorkerClient(AppSettings settings)
    {
        _settings = settings;
        _port = settings.WorkerPort;
    }

    private void WriteLog(string msg) => Log?.Invoke(msg);

    public async Task EnsureWorkerStartedAsync(CancellationToken ct)
    {
        if (_workerProcess != null && !_workerProcess.HasExited) return;
        string workerPath = AppPaths.ResolveWorkerPath(_settings.WorkerPath);
        if (string.IsNullOrWhiteSpace(workerPath) || !File.Exists(workerPath))
            throw new FileNotFoundException("PCFishFrida.exe not found. Set WorkerPath in Settings.", workerPath ?? "");
        WorkerPath = workerPath;

        try
        {
            var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
            if (listeners.Any(ep => ep.Port == _port && IPAddress.IsLoopback(ep.Address)))
            {
                WriteLog($"BRIDGE: port {_port} is already listening (another worker may be active). Will try to connect to it.");
                return;
            }
        }
        catch { }

        var psi = new ProcessStartInfo(workerPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(workerPath) ?? AppContext.BaseDirectory
        };
        psi.ArgumentList.Add("wait");
        psi.ArgumentList.Add("--port");
        psi.ArgumentList.Add(_port.ToString());
        psi.ArgumentList.Add("--owner");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        _workerProcess = Process.Start(psi);
        WriteLog($"BRIDGE: spawned Frida worker PID={_workerProcess?.Id} port={_port} path={workerPath}");
        await Task.Delay(500, ct).ConfigureAwait(false);
    }

    public async Task ConnectAsync(TimeSpan timeout, CancellationToken ct)
    {
        Disconnect();
        var deadline = DateTime.UtcNow + timeout;
        Exception? lastEx = null;
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            TcpClient? tcp = null;
            try
            {
                tcp = new TcpClient { NoDelay = true };
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(TimeSpan.FromSeconds(3));
                    await tcp.ConnectAsync(_host, _port, connectCts.Token).ConfigureAwait(false);
                }
                _tcp = tcp;
                var stream = tcp.GetStream();
                _reader = new StreamReader(stream, new UTF8Encoding(false), false, 8192, leaveOpen: true);
                _writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                _connectedAtUtc = DateTime.UtcNow;
                LastTick = null;
                LastTickAtUtc = DateTime.MinValue;
                Hello = null;
                _helloTcs = new TaskCompletionSource<BridgeMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
                _readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token));
                var helloTask = _helloTcs.Task;
                var finished = await Task.WhenAny(helloTask, Task.Delay(TimeSpan.FromSeconds(20), ct)).ConfigureAwait(false);
                if (finished != helloTask)
                    throw new TimeoutException("Worker did not send hello within 20s (Frida attach/script load not ready)");
                var hello = await helloTask.ConfigureAwait(false);
                WriteLog($"BRIDGE: connected to worker at {_host}:{_port} | protocolVer={hello.ver} | mode={hello.mode} | minInterval={hello.minInterval}s");
                ConnectionChanged?.Invoke(true);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                lastEx = ex;
                try { tcp?.Close(); } catch { }
                Disconnect();
                await Task.Delay(700, ct).ConfigureAwait(false);
            }
        }
        throw new TimeoutException($"Could not connect to Frida worker at {_host}:{_port} within {timeout.TotalSeconds:0}s: {lastEx?.Message}");
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _reader != null)
            {
                string? line = await _reader.ReadLineAsync().ConfigureAwait(false);
                if (line == null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line[0] != '{')
                {

                    WriteLog("BRIDGE RAW: " + line);
                    continue;
                }
                BridgeMessage? msg;
                try { msg = JsonSerializer.Deserialize<BridgeMessage>(line, JsonOpt); }
                catch (Exception ex) { WriteLog("BRIDGE: JSON parse error: " + ex.Message); continue; }
                if (msg?.type == null) continue;
                switch (msg.type)
                {
                    case "hello":
                        Hello = msg;
                        _helloTcs?.TrySetResult(msg);
                        break;
                    case "tick":
                        LastTick = msg;
                        LastTickAtUtc = DateTime.UtcNow;
                        try { TickReceived?.Invoke(msg); } catch { }
                        break;
                    case "state":
                        _stateTcs?.TrySetResult(msg);
                        break;
                    case "result":
                        if (string.Equals(msg.cmd, "breed", StringComparison.OrdinalIgnoreCase))
                        {
                            string expected = _expectedBreedRequestId;
                            if (!string.IsNullOrEmpty(expected) && !string.IsNullOrEmpty(msg.requestId) &&
                                !string.Equals(expected, msg.requestId, StringComparison.OrdinalIgnoreCase))
                            {
                                WriteLog($"BRIDGE: ignoring breed result for other requestId {msg.requestId}");
                                break;
                            }
                            _breedTcs?.TrySetResult(msg);
                        }
                        else if (string.Equals(msg.cmd, "merge", StringComparison.OrdinalIgnoreCase))
                        {
                            _mergeTcs?.TrySetResult(msg);
                        }
                        else
                        {
                            WriteLog($"BRIDGE: result cmd={msg.cmd} ok={msg.ok} msg={msg.msg}");
                        }
                        break;
                    default:
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) WriteLog("BRIDGE: read loop ended: " + ex.Message);
        }
        finally
        {
            _stateTcs?.TrySetResult(null);
            _breedTcs?.TrySetResult(null);
            _mergeTcs?.TrySetResult(null);
            if (!ct.IsCancellationRequested)
            {
                _helloTcs?.TrySetException(new IOException("Connection closed by worker"));
                ConnectionChanged?.Invoke(false);
            }
        }
    }

    public async Task SendLineAsync(string line, CancellationToken ct)
    {
        var writer = _writer;
        if (writer == null) throw new InvalidOperationException("Not connected to worker");
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await writer.WriteLineAsync(line).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
        }
        finally { _writeLock.Release(); }
    }

    public async Task<BridgeMessage?> RequestStateAsync(TimeSpan timeout, CancellationToken ct)
    {
        if (!IsConnected) return null;
        var tcs = new TaskCompletionSource<BridgeMessage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _stateTcs = tcs;
        try
        {
            await SendLineAsync("STATE", ct).ConfigureAwait(false);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            var delayTask = Task.Delay(Timeout.Infinite, timeoutCts.Token);
            var done = await Task.WhenAny(tcs.Task, delayTask).ConfigureAwait(false);
            if (done == tcs.Task) return await tcs.Task.ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
        finally { if (ReferenceEquals(_stateTcs, tcs)) _stateTcs = null; }
    }

    public async Task<BridgeMessage?> SendBreedAsync(string requestId, string parentA, string parentB, TimeSpan timeout, CancellationToken ct)
    {
        if (!IsConnected) return null;
        var tcs = new TaskCompletionSource<BridgeMessage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _expectedBreedRequestId = requestId;
        _breedTcs = tcs;
        _lastActionSentUtc = DateTime.UtcNow;
        try
        {
            await SendLineAsync($"BREED {requestId} {parentA} {parentB}", ct).ConfigureAwait(false);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            var delayTask = Task.Delay(Timeout.Infinite, timeoutCts.Token);
            var done = await Task.WhenAny(tcs.Task, delayTask).ConfigureAwait(false);
            if (done == tcs.Task) return await tcs.Task.ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
        finally
        {
            if (ReferenceEquals(_breedTcs, tcs)) { _breedTcs = null; _expectedBreedRequestId = ""; }
        }
    }

    public async Task<BridgeMessage?> SendMergeAsync(IReadOnlyList<string> ids, TimeSpan timeout, CancellationToken ct)
    {
        if (!IsConnected) return null;
        if (ids.Count != 10) return null;
        var tcs = new TaskCompletionSource<BridgeMessage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _mergeTcs = tcs;
        _lastActionSentUtc = DateTime.UtcNow;
        try
        {
            await SendLineAsync("MERGE " + string.Join(" ", ids), ct).ConfigureAwait(false);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            var delayTask = Task.Delay(Timeout.Infinite, timeoutCts.Token);
            var done = await Task.WhenAny(tcs.Task, delayTask).ConfigureAwait(false);
            if (done == tcs.Task) return await tcs.Task.ConfigureAwait(false);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
        finally { if (ReferenceEquals(_mergeTcs, tcs)) _mergeTcs = null; }
    }

    public async Task WaitForActionSlotAsync(CancellationToken ct)
    {
        int interval = MinIntervalSeconds;
        double sinceLocal = _lastActionSentUtc == DateTime.MinValue ? interval : (DateTime.UtcNow - _lastActionSentUtc).TotalSeconds;
        double remaining = Math.Max(0, interval - sinceLocal);

        if (LastTick != null && LastTick.actionWaitSeconds > 0)
            remaining = Math.Max(remaining, LastTick.actionWaitSeconds);
        if (remaining > 0.2)
        {
            WriteLog($"ACTION SLOT: waiting {remaining:0.0}s before next action (minInterval={interval}s)");
            await Task.Delay(TimeSpan.FromSeconds(remaining + 0.4), ct).ConfigureAwait(false);
        }
    }

    public void Disconnect()
    {
        try { _readCts?.Cancel(); } catch { }
        try { _writer?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        try { _tcp?.Close(); _tcp?.Dispose(); } catch { }
        _writer = null; _reader = null; _tcp = null; _readTask = null; _readCts = null;
        _stateTcs?.TrySetResult(null);
        _breedTcs?.TrySetResult(null);
        _mergeTcs?.TrySetResult(null);
        _helloTcs?.TrySetCanceled();
        LastTick = null;
        LastTickAtUtc = DateTime.MinValue;
    }

    public void StopOwnWorker()
    {
        try
        {
            if (_workerProcess != null && !_workerProcess.HasExited)
            {
                try { _workerProcess.Kill(entireProcessTree: true); } catch { }
            }
        }
        catch { }
        _workerProcess = null;
    }

    public void KillAllHelperProcesses()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("PCFishFrida"))
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
            }
        }
        catch { }
        _workerProcess = null;
    }

    public void Dispose()
    {
        Disconnect();
        StopOwnWorker();
        _writeLock.Dispose();
    }
}
