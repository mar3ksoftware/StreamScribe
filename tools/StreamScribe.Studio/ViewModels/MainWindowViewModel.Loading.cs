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
    /// <summary>Records a successfully opened file at the front of the recent-files list (persisted via settings).</summary>
    private void NoteRecentFile(string path)
    {
        if (_settings.TouchRecent(path))
        {
            RecentFiles.Clear();
            foreach (var recent in _settings.RecentFiles)
            {
                RecentFiles.Add(recent);
            }
        }
    }

    /// <summary>Loads a model assembly and offers its [ScribeSerializable] types.</summary>

    /// <summary>Loads a model assembly and offers its [ScribeSerializable] types.</summary>
    public void LoadAssembly(string path)
    {
        var assembly = AssemblyLoader.Load(path);
        AssemblyPath = path;
        Types.Clear();
        foreach (var type in AssemblyLoader.GetLoadableTypes(assembly))
        {
            if (type.GetCustomAttributes(typeof(ScribeSerializableAttribute), inherit: false).Length > 0)
            {
                Types.Add(type);
            }
        }

        SelectedType = Types.FirstOrDefault();
        NoteRecentFile(path);
        StatusText = Types.Count == 0
            ? $"Loaded {path}: no [ScribeSerializable] types found."
            : $"Loaded {path}: {Types.Count} model type(s). Pick one, then open a capture.";
        DecodeSelected();
    }

    /// <summary>Loads capture bytes from a file and scans them.</summary>

    /// <summary>Loads capture bytes from a file and scans them.</summary>
    public void LoadCapture(string path)
    {
        StopLive();
        ResetCaptureTools();
        SetCapture(File.ReadAllBytes(path));
        _captureIsFileBacked = true;
        CapturePath = path;
        NoteRecentFile(path);
        RescanCore(null, null, false);
    }

    /// <summary>Loads a pcap/pcapng file, extracts TCP/UDP payloads and scans them as frames.</summary>

    /// <summary>Loads a pcap/pcapng file, extracts TCP/UDP payloads and scans them as frames.</summary>
    public void LoadPcap(string path)
    {
        StopLive();
        ResetCaptureTools();
        var result = PcapReader.Read(File.ReadAllBytes(path));
        _pcapSegments = result.Segments;
        NoteRecentFile(path);
        SetCapture(result.Payload);
        _captureIsFileBacked = false;
        CapturePath = $"{path} (pcap: {result.Packets} packets, {result.PayloadPackets} with payload, {result.SkippedPackets} skipped)";
        RescanCore(null, null, false);
        StatusText = $"PCAP loaded: {result.Packets} packet(s), {result.PayloadPackets} payload packet(s), {result.SkippedPackets} skipped, {result.Payload.Length} payload byte(s) — scan with Frames shape.";
    }

    /// <summary>
    /// Builds the built-in demo capture in memory: twenty DemoPacket frames
    /// (one carrying a 20&nbsp;KB blob, so the hex paging kicks in) followed by
    /// six DemoTelemetry frames (switch the Type dropdown to decode those).
    /// Everything is deterministic — no files, no randomness.
    /// </summary>

    /// <summary>
    /// Builds the built-in demo capture in memory: twenty DemoPacket frames
    /// (one carrying a 20&nbsp;KB blob, so the hex paging kicks in) followed by
    /// six DemoTelemetry frames (switch the Type dropdown to decode those).
    /// Everything is deterministic — no files, no randomness.
    /// </summary>
    public void LoadDemo()
    {
        StopLive();
        ResetCaptureTools();
        Types.Clear();
        Types.Add(typeof(DemoPacket));
        Types.Add(typeof(DemoTelemetry));
        Types.Add(typeof(DemoHeader));
        _selectedType = typeof(DemoPacket);
        OnPropertyChanged(nameof(SelectedType));
        AssemblyPath = "(built-in demo models)";

        using var stream = new MemoryStream();

        void WritePacket(DemoPacket packet) =>
            ScribeFraming.WriteMessageAsync(stream, packet).GetAwaiter().GetResult();

        void WriteTelemetry(DemoTelemetry telemetry) =>
            ScribeFraming.WriteMessageAsync(stream, telemetry).GetAwaiter().GetResult();

        string[] names =
        [
            "alpha", "bravo-2", "station-Δ-01", "long-packet-name-for-padding-demo",
            "x", "node-7", "charlie", "delta-link", "echo", "foxtrot-9",
        ];
        Guid[] sessions =
        [
            Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
            Guid.Parse("ffeeddcc-bbaa-9988-7766-554433221100"),
            Guid.Parse("12345678-9abc-def0-1357-9bdf02468ace"),
        ];

        for (int i = 0; i < 20; i++)
        {
            var scores = new List<int>();
            for (int j = 0; j < i % 6; j++)
            {
                scores.Add((i + 1) * 10 + (j % 2 == 0 ? j : -3 * j));
            }

            var samples = new List<int>();
            for (int j = 0; j < i % 5; j++)
            {
                samples.Add(100 * i + j * j - 7);
            }

            var words = new List<string>();
            for (int j = 0; j < i % 3; j++)
            {
                words.Add("w" + j);
            }

            byte[] blob = [];
            if (i == 3)
            {
                // One oversized packet so the hex pane's 16 KiB paging is visible.
                blob = new byte[20_000];
                for (int j = 0; j < blob.Length; j++)
                {
                    blob[j] = (byte)((j * 31 + 7) ^ (j >> 3));
                }
            }
            else if (i == 7)
            {
                blob = [1, 2, 3, 4, 5];
            }

            long timestampMs = 1_700_000_000_000L + i * 1000L;
            WritePacket(new DemoPacket
            {
                Id = 1000 + i,
                Name = names[i % names.Length],
                Header = new DemoHeader { Magic = 0x5C53, Version = 1 },
                Kind = (uint)(i % 4),
                Flags = (uint)(i % 8),
                Severity = (uint)((i * 3) % 8),
                HasTrailer = i % 2 == 0,
                Trailer = -7 - i,
                Scores = scores,
                Sequence = (uint)(1000 + i),
                TimestampMs = timestampMs,
                Temperature = 18.5f + i * 0.25f,
                Ratio = i / 7.0,
                SessionId = sessions[i % sessions.Length],
                CreatedAt = DateTime.UnixEpoch.AddMilliseconds(timestampMs),
                BigCounter = (ushort)(0xB000 + i),
                Ticker = "DM" + i.ToString("D6", CultureInfo.InvariantCulture),
                Tag = [(byte)i, 0xBE, 0xEF, (byte)(255 - i)],
                SampleCount = samples.Count,
                Samples = samples,
                Channel = (DemoChannel)(i % 4),
                DebugNote = "trace-" + i,
                Words = words,
                Blob = blob,
                SyncWord = 0x5C53,
                OptionalLevel = i * 3,
                OptionalNote = i % 3 == 0 ? "note-" + i : "",
            });
        }

        for (int j = 0; j < 6; j++)
        {
            var satellites = new List<byte>();
            for (int k = 0; k < j % 4 + 1; k++)
            {
                satellites.Add((byte)(4 + k * 3));
            }

            DemoSignal signal = j % 2 == 0
                ? new DemoSignalPing { Ticks = 10_000L * j + j }
                : new DemoSignalReading { Value = j * 3.25, Text = "reading-" + j };

            WriteTelemetry(new DemoTelemetry
            {
                DeviceId = (uint)(77 + j),
                Signal = signal,
                Battery = 80f - j * 2.5f,
                Satellites = satellites,
                AltitudeMeters = 512.5 + j * 13.75,
                FixTime = DateTimeOffset.UnixEpoch.AddMinutes(60 * j + 5),
                Grade = (char)('A' + j),
                Station = "STATION-7",
                Enabled = j % 2 == 0,
                Detail = "detail-" + j,
                PacketNote = "telemetry-note-" + j,
            });
        }

        SetCapture(stream.ToArray());
        _captureIsFileBacked = false;
        CapturePath = "(demo capture, generated in memory)";
        SelectedPrefix = "U32";
        SelectedEndian = "Little";
        SelectedCaptureMode = "Frames";
        RescanCore(null, null, false);
        StatusText = "Demo capture loaded: 20 DemoPacket frames, then 6 DemoTelemetry frames "
            + "(switch the Type dropdown to DemoTelemetry to decode them cleanly). "
            + "The fourth packet carries a 20 KB blob — select it to try the hex pane paging.";
    }

    /// <summary>Re-scans the current capture with the selected framing options, keeping the current selection where possible.</summary>

    /// <summary>Re-scans the current capture with the selected framing options, keeping the current selection where possible.</summary>
    public void Rescan()
    {
        RescanCore(_selectedFrame?.Info.Index, _selectedTaggedField?.Info.Index, false);
    }

    /// <summary>Sets the status line (used for dialog/file errors).</summary>

    /// <summary>Sets the status line (used for dialog/file errors).</summary>
    public void SetStatus(string text) => StatusText = text;

    /// <summary>Refreshes the serial port list from the operating system.</summary>

    /// <summary>Refreshes the serial port list from the operating system.</summary>
    public void RefreshSerialPorts()
    {
        try
        {
            SerialPorts.Clear();
            var type = SerialPortType;
            if (type is not null)
            {
                var names = type.GetMethod("GetPortNames")?.Invoke(null, null) as string[]
                    ?? Array.Empty<string>();
                foreach (var name in names.OrderBy(n => n, StringComparer.Ordinal))
                {
                    SerialPorts.Add(name);
                }
            }

            if (SelectedSerialPort is null || !SerialPorts.Contains(SelectedSerialPort))
            {
                SelectedSerialPort = SerialPorts.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Serial port enumeration failed: {ex.Message}");
        }
    }

    /// <summary>Refreshes the network capture device list via libpcap.</summary>

    /// <summary>Refreshes the network capture device list via libpcap.</summary>
    public void RefreshCaptureDevices()
    {
        try
        {
            using var service = new LiveCaptureService();
            var devices = service.GetDevices();
            CaptureDevices.Clear();
            foreach (var device in devices)
            {
                CaptureDevices.Add(device);
            }

            if (SelectedCaptureDevice is null || !CaptureDevices.Contains(SelectedCaptureDevice))
            {
                SelectedCaptureDevice = CaptureDevices.FirstOrDefault();
            }
        }
        catch (DllNotFoundException)
        {
            CaptureDevices.Clear();
            SelectedCaptureDevice = null;
            SetStatus("Network capture needs libpcap (Linux/macOS) or Npcap (Windows) — none found on this machine.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or EntryPointNotFoundException)
        {
            CaptureDevices.Clear();
            SelectedCaptureDevice = null;
            SetStatus($"Network capture device enumeration failed: {ex.Message}");
        }
    }

    /// <summary>Starts or stops the selected live source.</summary>

}
