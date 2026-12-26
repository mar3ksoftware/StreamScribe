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
    /// <summary>Toggles the send/craft strip, prefilled with the selected payload as hex.</summary>
    public void ToggleSendEditor()
    {
        if (IsSendOpen)
        {
            IsSendOpen = false;
            return;
        }

        SendHexText = ToHexString(SelectedPayload().ToArray());
        IsSendOpen = true;
        StatusText = IsSendTcp
            ? "Send/craft: edit the hex, set host:port, then Send. Your bytes go out verbatim — frame them yourself if your peer expects framing."
            : "Send/craft: edit the hex, pick the serial port/baud, then Send. Your bytes go out verbatim.";
    }

    /// <summary>Closes the send/craft strip.</summary>

    /// <summary>Closes the send/craft strip.</summary>
    public void CloseSendEditor() => IsSendOpen = false;

    /// <summary>Sends the crafted hex bytes over TCP (connect) or serial (reflection; see the serial note below).</summary>

    /// <summary>Sends the crafted hex bytes over TCP (connect) or serial (reflection; see the serial note below).</summary>
    public async Task SendFrameAsync()
    {
        try
        {
            byte[] bytes;
            try
            {
                bytes = ParseHexBytes(SendHexText);
            }
            catch (FormatException ex)
            {
                StatusText = ex.Message;
                return;
            }

            if (IsSendSerial)
            {
                SendSerial(bytes);
                StatusText = $"Sent {bytes.Length} byte(s) to {SelectedSerialPort} @ {SelectedBaudRate} baud.";
                return;
            }

            var target = SendTarget.Trim();
            var colon = target.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(target[(colon + 1)..], out var port) || port is < 1 or > 65535)
            {
                StatusText = "Enter a TCP send target as host:port (e.g. 127.0.0.1:9000).";
                return;
            }

            var host = target[..colon];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            var stream = client.GetStream();
            await stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
            StatusText = $"Sent {bytes.Length} byte(s) to {host}:{port}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Send failed: {ex.Message}";
        }
    }

    private void SendSerial(byte[] bytes)
    {
        var type = SerialPortType
            ?? throw new InvalidOperationException("The System.IO.Ports runtime assembly could not be loaded.");
        if (string.IsNullOrWhiteSpace(SelectedSerialPort))
        {
            throw new InvalidOperationException("No serial port selected (none found, or pick one).");
        }

        object? port = null;
        try
        {
            port = Activator.CreateInstance(type, SelectedSerialPort, SelectedBaudRate)
                ?? throw new InvalidOperationException("Could not create the serial port.");
            type.GetProperty("WriteTimeout")?.SetValue(port, 1000);
            type.GetMethod("Open")?.Invoke(port, null);
            var write = type.GetMethod("Write", new[] { typeof(byte[]), typeof(int), typeof(int) })
                ?? throw new InvalidOperationException("SerialPort.Write(byte[], int, int) not found via reflection.");
            write.Invoke(port, new object[] { bytes, 0, bytes.Length });
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
        finally
        {
            if (port is not null)
            {
                try
                {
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
    }

}
