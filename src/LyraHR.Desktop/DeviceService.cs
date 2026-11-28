using System.IO.Ports;
using System.Text;
using System.Text.Json;

namespace LyraHR;

public sealed class DeviceService : IDisposable
{
    private SerialPort? _port;
    private readonly StringBuilder _buffer = new();
    private readonly object _gate = new();
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private TaskCompletionSource<bool>? _deviceSeenSignal;
    private TaskCompletionSource<bool>? _readySignal;
    private volatile bool _isReady;
    private long _lastMessageUtcTicks;

    public event EventHandler<DeviceMessage>? MessageReceived;
    public event EventHandler<string>? StatusChanged;
    public bool IsConnected => _port?.IsOpen == true;
    public bool IsReady => _isReady;
    public string? PortName => _port?.PortName;
    public DateTime? LastMessageUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastMessageUtcTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    public static string[] AvailablePorts() =>
        SerialPort.GetPortNames().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

    public void Connect(string portName, int baudRate = 115200)
    {
        Disconnect(notify: false);
        _deviceSeenSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _readySignal = null;
        _isReady = false;
        Interlocked.Exchange(ref _lastMessageUtcTicks, 0);

        var port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            Encoding = Encoding.UTF8,
            NewLine = "\n",
            ReadTimeout = 500,
            WriteTimeout = 1500,
            DtrEnable = true,
            RtsEnable = true
        };
        port.DataReceived += OnDataReceived;
        port.ErrorReceived += OnErrorReceived;
        _port = port;

        try
        {
            port.Open();
            StatusChanged?.Invoke(this, $"درگاه {portName} باز شد؛ در حال شناسایی ESP32...");
        }
        catch
        {
            _port = null;
            port.DataReceived -= OnDataReceived;
            port.ErrorReceived -= OnErrorReceived;
            port.Dispose();
            throw;
        }
    }

    public async Task<bool> ConnectAndIdentifyAsync(
        string portName,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        try
        {
            Connect(portName);
            var signal = _deviceSeenSignal?.Task;
            if (signal is null) return false;
            await signal.WaitAsync(timeout, cancellationToken);
            return IsConnected;
        }
        catch (TimeoutException)
        {
            Disconnect(notify: false);
            return false;
        }
        catch
        {
            Disconnect(notify: false);
            throw;
        }
    }

    private void OnErrorReceived(object sender, SerialErrorReceivedEventArgs e) =>
        StatusChanged?.Invoke(this, "خطای درگاه سریال: " + e.EventType);

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        var port = (SerialPort)sender;
        try
        {
            var chunk = port.ReadExisting();
            List<string> lines = new();
            lock (_gate)
            {
                _buffer.Append(chunk);
                while (true)
                {
                    var all = _buffer.ToString();
                    var index = all.IndexOf('\n');
                    if (index < 0) break;
                    var line = all[..index].Trim('\r', ' ', '\t');
                    _buffer.Remove(0, index + 1);
                    if (line.Length > 0) lines.Add(line);
                }
                if (_buffer.Length > 65536) _buffer.Clear();
            }

            foreach (var line in lines)
            {
                try
                {
                    var message = JsonSerializer.Deserialize<DeviceMessage>(line,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (message is null || string.IsNullOrWhiteSpace(message.Event)) continue;

                    Interlocked.Exchange(ref _lastMessageUtcTicks, DateTime.UtcNow.Ticks);
                    if (message.Event == "boot")
                        _isReady = false;
                    if (message.Event is "boot" or "ready")
                        _deviceSeenSignal?.TrySetResult(true);
                    if (message.Event == "ready")
                    {
                        _isReady = true;
                        _readySignal?.TrySetResult(true);
                    }

                    MessageReceived?.Invoke(this, message);
                }
                catch (JsonException)
                {
                    StatusChanged?.Invoke(this, "پیام نامعتبر از دستگاه دریافت شد: " + line[..Math.Min(100, line.Length)]);
                }
            }
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(this, "خطای دریافت سریال: " + ex.Message);
        }
    }

    public async Task<bool> ProbeAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (_port?.IsOpen != true) return false;

        var signal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _readySignal = signal;
        try
        {
            await PingAsync(cancellationToken);
            await signal.Task.WaitAsync(timeout, cancellationToken);
            return IsConnected;
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ReferenceEquals(_readySignal, signal)) _readySignal = null;
        }
    }

    public async Task SendAsync(object command, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(command) + "\n";
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            var port = _port;
            if (port?.IsOpen != true) throw new InvalidOperationException("دستگاه متصل نیست.");
            await Task.Run(() => port.Write(json), cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public Task PingAsync(CancellationToken cancellationToken = default) =>
        SendAsync(new { cmd = "ping" }, cancellationToken);
    public Task EnrollAsync(int id) => SendAsync(new { cmd = "enroll", id });
    public Task DeleteAsync(int id) => SendAsync(new { cmd = "delete", id });

    public void Disconnect(bool notify = true)
    {
        var port = _port;
        _port = null;
        _isReady = false;
        _deviceSeenSignal?.TrySetCanceled();
        _deviceSeenSignal = null;
        _readySignal?.TrySetCanceled();
        _readySignal = null;

        if (port is not null)
        {
            try
            {
                port.DataReceived -= OnDataReceived;
                port.ErrorReceived -= OnErrorReceived;
                if (port.IsOpen) port.Close();
                port.Dispose();
            }
            catch { }
        }

        if (notify && port is not null)
            StatusChanged?.Invoke(this, "اتصال دستگاه قطع شد.");
    }

    public void Dispose()
    {
        Disconnect(notify: false);
        _writeLock.Dispose();
    }
}