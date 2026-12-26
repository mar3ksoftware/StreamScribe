using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Studio.Services;

/// <summary>A capture device reported by libpcap (<c>pcap_findalldevs</c>).</summary>
public sealed class LiveCaptureDevice
{
    /// <summary>Device name passed to <c>pcap_open_live</c> (for example <c>eth0</c> or an Npcap adapter name).</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable device description, when the platform provides one.</summary>
    public string Description { get; init; } = "";

    /// <summary>Combo-box label: <c>Name — Description</c> (or just the name).</summary>
    public override string ToString() => string.IsNullOrEmpty(Description) ? Name : $"{Name} — {Description}";
}

/// <summary>
/// Live packet capture through the system libpcap (or Npcap's <c>wpcap</c> on
/// Windows), loaded at runtime with <see cref="NativeLibrary"/> so Studio still
/// starts on machines without it: every entry point throws
/// <see cref="DllNotFoundException"/> when no library can be loaded, and the
/// caller is expected to degrade with a status hint. Capture works on any
/// interface; <see cref="ExtractPayload"/> pulls the TCP/UDP payload out of
/// Ethernet/IP frames the same way the pcap file reader does.
/// </summary>
public sealed class LiveCaptureService : IDisposable
{
    private delegate IntPtr OpenLiveDelegate(string device, int snaplen, int promiscuous, int timeoutMs, IntPtr errbuf);

    private delegate int FindAllDevsDelegate(out IntPtr alldevs, IntPtr errbuf);

    private delegate void FreeAllDevsDelegate(IntPtr alldevs);

    private delegate int NextExDelegate(IntPtr capture, out IntPtr header, out IntPtr data);

    private delegate int CompileDelegate(IntPtr capture, IntPtr program, string filter, int optimize, uint netmask);

    private delegate int SetFilterDelegate(IntPtr capture, IntPtr program);

    private delegate void FreeCodeDelegate(IntPtr program);

    private delegate void CloseDelegate(IntPtr capture);

    private delegate IntPtr GetErrDelegate(IntPtr capture);

    private IntPtr _library;

    private OpenLiveDelegate? _openLive;
    private FindAllDevsDelegate? _findAllDevs;
    private FreeAllDevsDelegate? _freeAllDevs;
    private NextExDelegate? _nextEx;
    private CompileDelegate? _compile;
    private SetFilterDelegate? _setFilter;
    private FreeCodeDelegate? _freeCode;
    private CloseDelegate? _close;
    private GetErrDelegate? _getErr;

    /// <summary>Loads the first available capture library (<c>pcap</c>, then <c>wpcap</c>); throws when none exists.</summary>
    public LiveCaptureService()
    {
        EnsureLoaded();
    }

    /// <summary>True when a capture library could be loaded on this machine.</summary>
    public static bool IsLibraryAvailable
    {
        get
        {
            foreach (var name in LibraryNames)
            {
                if (NativeLibrary.TryLoad(name, out var handle))
                {
                    NativeLibrary.Free(handle);
                    return true;
                }
            }

            return false;
        }
    }

    private static string[] LibraryNames => new[] { "pcap", "wpcap", "libpcap.so.1", "libpcap.so", "libpcap.dylib" };

    private void EnsureLoaded()
    {
        if (_library != IntPtr.Zero)
        {
            return;
        }

        foreach (var name in LibraryNames)
        {
            if (NativeLibrary.TryLoad(name, out _library))
            {
                break;
            }
        }

        if (_library == IntPtr.Zero)
        {
            throw new DllNotFoundException(
                "No libpcap library found. Install libpcap (Linux/macOS) or Npcap (Windows), then restart Studio.");
        }

        _openLive = Get<OpenLiveDelegate>("pcap_open_live");
        _findAllDevs = Get<FindAllDevsDelegate>("pcap_findalldevs");
        _freeAllDevs = Get<FreeAllDevsDelegate>("pcap_freealldevs");
        _nextEx = Get<NextExDelegate>("pcap_next_ex");
        _compile = Get<CompileDelegate>("pcap_compile");
        _setFilter = Get<SetFilterDelegate>("pcap_setfilter");
        _freeCode = Get<FreeCodeDelegate>("pcap_freecode");
        _close = Get<CloseDelegate>("pcap_close");
        _getErr = Get<GetErrDelegate>("pcap_geterr");
    }

    private T Get<T>(string export) where T : Delegate
    {
        var pointer = NativeLibrary.GetExport(_library, export);
        return Marshal.GetDelegateForFunctionPointer<T>(pointer);
    }

    private string ErrorText(IntPtr errbufPinned, byte[] errbuf, IntPtr capture)
    {
        if (capture != IntPtr.Zero && _getErr is not null)
        {
            var text = Marshal.PtrToStringAnsi(_getErr(capture));
            if (!string.IsNullOrEmpty(text))
            {
                return text;
            }
        }

        var length = Array.IndexOf(errbuf, (byte)0);
        if (length < 0)
        {
            length = errbuf.Length;
        }

        var decoded = Encoding.ASCII.GetString(errbuf, 0, length).Trim('\0', ' ');
        return string.IsNullOrEmpty(decoded) ? "libpcap error (no detail)." : decoded;
    }

    /// <summary>Lists the capture devices visible to libpcap on this machine.</summary>
    /// <returns>The devices, in the order libpcap reported them.</returns>
    /// <exception cref="DllNotFoundException">No capture library is installed.</exception>
    /// <exception cref="InvalidOperationException"><c>pcap_findalldevs</c> failed.</exception>
    public IReadOnlyList<LiveCaptureDevice> GetDevices()
    {
        EnsureLoaded();
        var errbuf = new byte[256];
        var errHandle = GCHandle.Alloc(errbuf, GCHandleType.Pinned);
        try
        {
            if (_findAllDevs!(out var list, errHandle.AddrOfPinnedObject()) != 0)
            {
                throw new InvalidOperationException(
                    $"pcap_findalldevs failed: {ErrorText(errHandle.AddrOfPinnedObject(), errbuf, IntPtr.Zero)}");
            }

            try
            {
                var devices = new List<LiveCaptureDevice>();
                var ptrSize = IntPtr.Size;
                for (var current = list; current != IntPtr.Zero; current = Marshal.ReadIntPtr(current, 0))
                {
                    var namePtr = Marshal.ReadIntPtr(current, ptrSize);
                    var descPtr = Marshal.ReadIntPtr(current, 2 * ptrSize);
                    var name = namePtr == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(namePtr) ?? "";
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    var description = descPtr == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(descPtr) ?? "";
                    devices.Add(new LiveCaptureDevice { Name = name, Description = description });
                }

                return devices;
            }
            finally
            {
                _freeAllDevs!(list);
            }
        }
        finally
        {
            errHandle.Free();
        }
    }

    /// <summary>
    /// Captures packets on <paramref name="device"/> until <paramref name="cancellationToken"/>
    /// fires, invoking <paramref name="onFrame"/> with each packet's TCP/UDP payload
    /// (packets without one are skipped). The call blocks a thread-pool thread for its
    /// duration; the 200 ms <c>pcap_open_live</c> timeout keeps cancellation responsive.
    /// </summary>
    /// <param name="device">Device name from <see cref="GetDevices"/>.</param>
    /// <param name="filter">Optional BPF filter (for example <c>tcp port 9000</c>); empty means no filter.</param>
    /// <param name="cancellationToken">Stops the capture loop.</param>
    /// <param name="onFrame">Called (on a thread-pool thread) with each extracted payload.</param>
    /// <exception cref="InvalidOperationException">The device could not be opened, the filter did not compile, or capture failed.</exception>
    public Task RunAsync(string device, string? filter, CancellationToken cancellationToken, Action<byte[]> onFrame)
    {
        EnsureLoaded();
        return Task.Run(() => RunLoop(device, filter, cancellationToken, onFrame), cancellationToken);
    }

    private void RunLoop(string device, string? filter, CancellationToken cancellationToken, Action<byte[]> onFrame)
    {
        var errbuf = new byte[256];
        var errHandle = GCHandle.Alloc(errbuf, GCHandleType.Pinned);
        IntPtr capture = IntPtr.Zero;
        IntPtr program = IntPtr.Zero;
        try
        {
            capture = _openLive!(device, 65535, 1, 200, errHandle.AddrOfPinnedObject());
            if (capture == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"pcap_open_live('{device}') failed: {ErrorText(errHandle.AddrOfPinnedObject(), errbuf, IntPtr.Zero)}");
            }

            if (!string.IsNullOrWhiteSpace(filter))
            {
                program = Marshal.AllocHGlobal(16);
                for (var i = 0; i < 16; i++)
                {
                    Marshal.WriteByte(program, i, 0);
                }

                if (_compile!(capture, program, filter.Trim(), 0, 0xFFFFFFFF) != 0)
                {
                    throw new InvalidOperationException(
                        $"pcap_compile('{filter.Trim()}') failed: {ErrorText(errHandle.AddrOfPinnedObject(), errbuf, capture)}");
                }

                if (_setFilter!(capture, program) != 0)
                {
                    throw new InvalidOperationException(
                        $"pcap_setfilter failed: {ErrorText(errHandle.AddrOfPinnedObject(), errbuf, capture)}");
                }
            }

            while (!cancellationToken.IsCancellationRequested)
            {
                var result = _nextEx!(capture, out var header, out var data);
                if (result == 1)
                {
                    if (header == IntPtr.Zero || data == IntPtr.Zero)
                    {
                        continue;
                    }

                    // struct pcap_pkthdr { struct timeval ts; u_int caplen; u_int len; }
                    // timeval is two longs (sec/usec) on Linux/macOS and two 32-bit
                    // values on Windows; caplen sits after it either way only when
                    // the sizes agree — read it at the size-consistent offset.
                    var caplenOffset = IntPtr.Size == 8 ? 16 : 8;
                    var caplen = Marshal.ReadInt32(header, caplenOffset);
                    if (caplen <= 0)
                    {
                        continue;
                    }

                    var frame = new byte[caplen];
                    Marshal.Copy(data, frame, 0, caplen);
                    var payload = ExtractPayload(frame);
                    if (payload.Length > 0)
                    {
                        onFrame(payload);
                    }
                }
                else if (result == 0)
                {
                    // Timeout: loop around and re-check cancellation.
                }
                else if (result == -2)
                {
                    break; // EOF (not expected for a live capture).
                }
                else
                {
                    throw new InvalidOperationException(
                        $"pcap_next_ex failed: {ErrorText(errHandle.AddrOfPinnedObject(), errbuf, capture)}");
                }
            }
        }
        finally
        {
            if (program != IntPtr.Zero)
            {
                try
                {
                    _freeCode!(program);
                }
                finally
                {
                    Marshal.FreeHGlobal(program);
                }
            }

            if (capture != IntPtr.Zero)
            {
                _close!(capture);
            }

            errHandle.Free();
        }
    }

    /// <summary>
    /// Extracts the TCP/UDP payload from one captured frame (Ethernet incl. one
    /// VLAN tag, IPv4/IPv6; fragments and non-TCP/UDP packets yield an empty
    /// array). No extension-header walking for IPv6.
    /// </summary>
    /// <param name="frame">One link-layer frame as delivered by libpcap.</param>
    /// <returns>The transport payload, or an empty array when the frame carries none.</returns>
    public static byte[] ExtractPayload(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 14)
        {
            return Array.Empty<byte>();
        }

        var ethertype = (frame[12] << 8) | frame[13];
        var offset = 14;
        if (ethertype == 0x8100)
        {
            if (frame.Length < 18)
            {
                return Array.Empty<byte>();
            }

            ethertype = (frame[16] << 8) | frame[17];
            offset = 18;
        }

        if (ethertype == 0x0800)
        {
            return ExtractIpv4Payload(frame, offset);
        }

        if (ethertype == 0x86DD)
        {
            return ExtractIpv6Payload(frame, offset);
        }

        return Array.Empty<byte>();
    }

    private static byte[] ExtractIpv4Payload(ReadOnlySpan<byte> frame, int offset)
    {
        if (frame.Length < offset + 20)
        {
            return Array.Empty<byte>();
        }

        var ihl = (frame[offset] & 0x0F) * 4;
        if (ihl < 20 || frame.Length < offset + ihl)
        {
            return Array.Empty<byte>();
        }

        var flagsOffset = (frame[offset + 6] << 8) | frame[offset + 7];
        if ((flagsOffset & 0x1FFF) != 0)
        {
            return Array.Empty<byte>(); // Non-first fragment: no transport header.
        }

        var protocol = frame[offset + 9];
        var transport = offset + ihl;
        if (protocol == 6)
        {
            if (frame.Length < transport + 20)
            {
                return Array.Empty<byte>();
            }

            var dataOffset = (frame[transport + 12] >> 4) * 4;
            if (dataOffset < 20 || frame.Length < transport + dataOffset)
            {
                return Array.Empty<byte>();
            }

            return frame.Slice(transport + dataOffset).ToArray();
        }

        if (protocol == 17)
        {
            if (frame.Length < transport + 8)
            {
                return Array.Empty<byte>();
            }

            return frame.Slice(transport + 8).ToArray();
        }

        return Array.Empty<byte>();
    }

    private static byte[] ExtractIpv6Payload(ReadOnlySpan<byte> frame, int offset)
    {
        if (frame.Length < offset + 40)
        {
            return Array.Empty<byte>();
        }

        var nextHeader = frame[offset + 6];
        var transport = offset + 40;
        if (nextHeader == 6)
        {
            if (frame.Length < transport + 20)
            {
                return Array.Empty<byte>();
            }

            var dataOffset = (frame[transport + 12] >> 4) * 4;
            if (dataOffset < 20 || frame.Length < transport + dataOffset)
            {
                return Array.Empty<byte>();
            }

            return frame.Slice(transport + dataOffset).ToArray();
        }

        if (nextHeader == 17)
        {
            if (frame.Length < transport + 8)
            {
                return Array.Empty<byte>();
            }

            return frame.Slice(transport + 8).ToArray();
        }

        return Array.Empty<byte>();
    }

    /// <summary>Releases the loaded capture library handle.</summary>
    public void Dispose()
    {
        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }
}
