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
    public event EventHandler<DeviceMessage>? MessageReceived;
    public event EventHandler<string>? StatusChanged;
    public bool IsConnected => _port?.IsOpen == true;
    public string? PortName => _port?.PortName;
    public static string[] AvailablePorts() => SerialPort.GetPortNames().OrderBy(x => x).ToArray();

    public void Connect(string portName, int baudRate = 115200)
    {
        Disconnect();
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
        port.ErrorReceived += (_, e) => StatusChanged?.Invoke(this, "خطای سریال: " + e.EventType);
        port.Open();
        _port = port;
        StatusChanged?.Invoke(this, $"درگاه {portName} باز شد؛ در انتظار پیام ESP32...");
    }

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
                    if (message is not null && !string.IsNullOrWhiteSpace(message.Event))
                        MessageReceived?.Invoke(this, message);
                }
                catch (JsonException)
                {
                    StatusChanged?.Invoke(this, "پیام نامعتبر از دستگاه دریافت شد: " + line[..Math.Min(100, line.Length)]);
                }
            }
        }
        catch (Exception ex) { StatusChanged?.Invoke(this, "خطای دریافت سریال: " + ex.Message); }
    }

    public async Task SendAsync(object command, CancellationToken cancellationToken = default)
    {
        var port = _port;
        if (port?.IsOpen != true) throw new InvalidOperationException("دستگاه متصل نیست.");
        var json = JsonSerializer.Serialize(command) + "\n";
        await _writeLock.WaitAsync(cancellationToken);
        try { await Task.Run(() => port.Write(json), cancellationToken); }
        finally { _writeLock.Release(); }
    }

    public Task PingAsync() => SendAsync(new { cmd = "ping" });
    public Task EnrollAsync(int id) => SendAsync(new { cmd = "enroll", id });
    public Task DeleteAsync(int id) => SendAsync(new { cmd = "delete", id });

    public void Disconnect()
    {
        var port = _port;
        _port = null;
        if (port is null) return;
        try { port.DataReceived -= OnDataReceived; if (port.IsOpen) port.Close(); port.Dispose(); }
        catch { }
        StatusChanged?.Invoke(this, "دستگاه قطع شد.");
    }

    public void Dispose() { Disconnect(); _writeLock.Dispose(); }
}