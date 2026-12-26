using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;
using StreamScribe.Studio.Models;
using StreamScribe.Studio.Services;

namespace StreamScribe.Studio.ViewModels;

public sealed partial class MainWindowViewModel
{
    /// <summary>Starts or stops the selected live source.</summary>
    public void ToggleLive()
    {
        if (IsLive)
        {
            StopLive();
            StatusText = "Live source stopped.";
        }
        else
        {
            StartLive();
        }
    }

    /// <summary>Starts the selected live source (file tail, TCP listener, serial port, or network capture).</summary>

    /// <summary>Starts the selected live source (file tail, TCP listener, serial port, or network capture).</summary>
    public void StartLive()
    {
        StopLive();
        try
        {
            string kind;
            int tcpPort = 0;
            switch (SelectedLiveKind)
            {
                case "TCP listener":
                    if (!int.TryParse(LiveTarget, out tcpPort) || tcpPort is < 1 or > 65535)
                    {
                        StatusText = "Enter a TCP port number (1-65535) for the listener, then Start live.";
                        return;
                    }

                    kind = "TCP";
                    break;
                case "Serial port":
                    RefreshSerialPorts();
                    if (string.IsNullOrWhiteSpace(SelectedSerialPort))
                    {
                        StatusText = "No serial port selected (none found, or pick one from the list).";
                        return;
                    }

                    kind = "Serial";
                    break;
                case "Network capture":
                    RefreshCaptureDevices();
                    if (SelectedCaptureDevice is null)
                    {
                        StatusText = "No capture device selected (libpcap/Npcap missing, or no devices found).";
                        return;
                    }

                    kind = "Capture";
                    break;
                default:
                    if (string.IsNullOrWhiteSpace(LiveTarget))
                    {
                        StatusText = "Enter (or browse to) a capture file path to tail, then Start live.";
                        return;
                    }

                    kind = "File";
                    break;
            }

            _liveCts = new CancellationTokenSource();
            var ct = _liveCts.Token;
            IsLive = true;

            if (kind == "Serial")
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = $"{SelectedSerialPort} @ {SelectedBaudRate} baud";
                OpenSerialPort(ct);
                StatusText = $"Serial live: {CapturePath}. Received bytes are scanned as they arrive.";
            }
            else if (kind == "Capture")
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = $"live capture: {SelectedCaptureDevice!.Name}";
                StatusText = $"Capturing on {SelectedCaptureDevice.Name}…";
                _ = RunLiveCaptureAsync(SelectedCaptureDevice.Name, CaptureFilter, ct);
            }
            else if (kind == "TCP")
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = $"tcp://0.0.0.0:{tcpPort}";
                StatusText = $"Listening for a TCP connection on port {tcpPort}…";
                _ = RunTcpListenerAsync(tcpPort, ct);
            }
            else
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = LiveTarget.Trim();
                StatusText = $"Tailing {CapturePath}…";
                _ = RunFileTailAsync(CapturePath, ct);
            }
        }
        catch (Exception ex)
        {
            StopLive();
            StatusText = ex.Message;
        }
    }

    /// <summary>Stops the running live source, if any.</summary>

    /// <summary>Stops the running live source, if any.</summary>
    public void StopLive()
    {
        _liveCts?.Cancel();
        _liveCts = null;
        CloseSerialPort();
        if (_isLive)
        {
            IsLive = false;
        }
    }

    /// <summary>Verifies a baseline file against the selected model type; problems land in the decoded pane.</summary>

    /// <summary>Starts tailing a growing pcap/pcapng file (e.g. written by dumpcap/tshark); the capture refreshes as packets arrive.</summary>
    public void StartPcapTail(string path)
    {
        StopLive();
        ResetCaptureTools();
        _liveCts = new CancellationTokenSource();
        IsLive = true;
        CapturePath = $"pcap tail: {path}";
        NoteRecentFile(path);
        _ = RunPcapTailAsync(path, _liveCts.Token);
        StatusText = $"Tailing pcap file {path} — stop with the Live toggle button.";
    }

    private async Task RunPcapTailAsync(string path, CancellationToken ct)
    {
        byte[]? lastBytes = null;
        string? lastError = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    if (lastBytes is null || !bytes.AsSpan().SequenceEqual(lastBytes))
                    {
                        lastBytes = bytes;
                        var result = PcapReader.Read(bytes);
                        _pcapSegments = result.Segments;
                        SetCapture(result.Payload);
                        _captureIsFileBacked = false;
                        PostRescan();
                        lastError = null;
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    if (lastError != ex.Message)
                    {
                        lastError = ex.Message;
                        PostStatus($"PCAP tail: {ex.Message}");
                    }
                }

                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        finally
        {
            SafePost(() => IsLive = false);
        }
    }

    private void AppendLiveBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        lock (_captureLock)
        {
            _captureBytes.AddRange(bytes.ToArray());
            _capture = _captureBytes.ToArray();
        }

        PostRescan();
    }

    private async Task RunLiveCaptureAsync(string deviceName, string filter, CancellationToken ct)
    {
        LiveCaptureService? service = null;
        try
        {
            service = new LiveCaptureService();
            await service.RunAsync(
                deviceName,
                filter,
                ct,
                payload =>
                {
                    if (payload.Length > 0)
                    {
                        AppendLiveBytes(payload);
                    }
                }).ConfigureAwait(false);
        }
        catch (DllNotFoundException)
        {
            PostStatus("Network capture needs libpcap (Linux/macOS) or Npcap (Windows) — none found on this machine.");
        }
        catch (InvalidOperationException ex)
        {
            PostStatus($"Network capture stopped: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (Exception ex)
        {
            PostStatus($"Network capture stopped: {ex.Message}");
        }
        finally
        {
            service?.Dispose();
            SafePost(() => IsLive = false);
        }
    }

    private void PostRescan()
    {
        if (Interlocked.Exchange(ref _rescanQueued, 1) != 0)
        {
            return;
        }

        SafePost(() =>
        {
            _rescanQueued = 0;
            try
            {
                RescanLive();
            }
            catch (Exception ex)
            {
                StatusText = ex.Message;
            }
        });
    }

    private async Task RunFileTailAsync(string path, CancellationToken ct)
    {
        long offset = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    if (stream.Length < offset)
                    {
                        offset = 0;
                        ClearCapture();
                    }

                    if (stream.Length > offset)
                    {
                        stream.Seek(offset, SeekOrigin.Begin);
                        var buffer = new byte[8192];
                        int read;
                        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                        {
                            AppendLiveBytes(buffer.AsSpan(0, read));
                            offset += read;
                            if (read < buffer.Length)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (FileNotFoundException)
                {
                    PostStatus($"Waiting for {path} to appear…");
                }
                catch (DirectoryNotFoundException)
                {
                    PostStatus($"Waiting for {path} to appear…");
                }
                catch (IOException ex)
                {
                    PostStatus($"File tail: {ex.Message}");
                }

                await Task.Delay(250, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (Exception ex)
        {
            PostStatus($"File tail stopped: {ex.Message}");
        }
        finally
        {
            SafePost(() => IsLive = false);
        }
    }

    private async Task RunTcpListenerAsync(int port, CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        try
        {
            listener.Start();
            PostStatus($"Listening on port {port}… connect a sender to any local address.");
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = PumpTcpClientAsync(client, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (Exception ex)
        {
            PostStatus($"TCP listener stopped: {ex.Message}");
        }
        finally
        {
            listener.Stop();
            SafePost(() => IsLive = false);
        }
    }

    private async Task PumpTcpClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                PostStatus($"TCP client connected from {client.Client.RemoteEndPoint}.");
                var stream = client.GetStream();
                var buffer = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    AppendLiveBytes(buffer.AsSpan(0, read));
                }

                PostStatus("TCP client disconnected.");
            }
            catch (OperationCanceledException)
            {
                // Stopped by the user.
            }
            catch (Exception ex)
            {
                PostStatus($"TCP client ended: {ex.Message}");
            }
        }
    }

    // Serial access goes through reflection on purpose: the System.IO.Ports
    // package's compile asset is a forward-only reference assembly (the real
    // SerialPort lives in its RID-specific runtime assets), so direct use fails
    // portable builds with CS1069 unless a RuntimeIdentifier is specified.
    // The package reference stays for the runtime asset; a poll pump replaces
    // the DataReceived event, which would need the uncompilable event type.

    private static Type? SerialPortType => _serialPortType ??= ResolveSerialPortType();

    private static Type? ResolveSerialPortType()
    {
        try
        {
            return Assembly.Load("System.IO.Ports").GetType("System.IO.Ports.SerialPort");
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OpenSerialPort(CancellationToken ct)
    {
        CloseSerialPort();
        var type = SerialPortType
            ?? throw new InvalidOperationException("The System.IO.Ports runtime assembly could not be loaded.");
        object port;
        try
        {
            port = Activator.CreateInstance(type, SelectedSerialPort, SelectedBaudRate)
                ?? throw new InvalidOperationException("Could not create the serial port.");
            type.GetProperty("ReadTimeout")?.SetValue(port, 250);
            type.GetProperty("WriteTimeout")?.SetValue(port, 250);
            type.GetMethod("Open")?.Invoke(port, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }

        _serialPort = port;
        _serialCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = PumpSerialPort(port, type, _serialCts.Token);
    }

    private async Task PumpSerialPort(object port, Type type, CancellationToken ct)
    {
        var bytesToRead = type.GetProperty("BytesToRead");
        var readMethod = type.GetMethod("Read", new[] { typeof(byte[]), typeof(int), typeof(int) });
        if (bytesToRead is null || readMethod is null)
        {
            return;
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var available = (int)(bytesToRead.GetValue(port) ?? 0);
                if (available > 0)
                {
                    var buffer = new byte[Math.Min(available, 8192)];
                    var read = (int)(readMethod.Invoke(port, new object[] { buffer, 0, buffer.Length }) ?? 0);
                    if (read > 0)
                    {
                        AppendLiveBytes(buffer.AsSpan(0, read));
                    }
                }

                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (ObjectDisposedException)
        {
            // The port is being closed (Stop live); ignore the race.
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                PostStatus($"Serial port stopped: {ex.Message}");
            }
        }
    }

    private void CloseSerialPort()
    {
        _serialCts?.Cancel();
        _serialCts = null;
        var port = _serialPort;
        _serialPort = null;
        if (port is null)
        {
            return;
        }

        try
        {
            var type = port.GetType();
            type.GetMethod("Close")?.Invoke(port, null);
            if (port is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
        catch (Exception)
        {
            // Already gone; nothing to clean up.
        }
    }

}
