using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace SCMJF.Telefonia.App.Services;

public sealed class WindowsAudioDuckingController(
    ILogger<WindowsAudioDuckingController> logger) : ICallAudioDuckingController, IDisposable
{
    private static readonly Guid VolumeChangeContext = new("974E7387-9F35-4896-9AB8-405A1D7076E7");
    private readonly Lock _sync = new();
    private readonly Dictionary<string, DuckedAudioSession> _duckedSessions = [];
    private Timer? _maintenanceTimer;
    private WasapiCommunicationStream? _communicationStream;
    private bool _disposed;

    public bool IsActive { get; private set; }

    public void SetActive(bool active)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (active == IsActive)
            {
                return;
            }

            IsActive = active;
            if (active)
            {
                StartCommunicationActivity();
            }
            else
            {
                StopCommunicationActivity();
            }
        }
    }

    private void StartCommunicationActivity()
    {
        try
        {
            _communicationStream = new WasapiCommunicationStream();
            _communicationStream.Start();
        }
        catch (Exception exception)
        {
            _communicationStream?.Dispose();
            _communicationStream = null;
            logger.LogWarning(
                "A sessão de comunicação do Windows não pôde ser iniciada: {ExceptionType}",
                exception.GetType().Name);
        }

        try
        {
            DuckOtherAudioSessions();
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "As outras sessões de áudio ainda não puderam ser reduzidas: {ExceptionType}",
                exception.GetType().Name);
        }
        _maintenanceTimer = new Timer(
            _ => MaintainCommunicationActivity(),
            null,
            TimeSpan.FromMilliseconds(350),
            TimeSpan.FromMilliseconds(350));
    }

    private void MaintainCommunicationActivity()
    {
        lock (_sync)
        {
            if (!IsActive || _disposed)
            {
                return;
            }

            try
            {
                _communicationStream?.WriteSilence();
                DuckOtherAudioSessions();
            }
            catch (Exception exception) when (exception is COMException or InvalidOperationException)
            {
                logger.LogDebug(
                    "Não foi possível atualizar uma sessão de áudio durante a chamada: {ExceptionType}",
                    exception.GetType().Name);
            }
        }
    }

    private void DuckOtherAudioSessions()
    {
        var manager = CoreAudioInterop.CreateSessionManager();
        CoreAudioInterop.ThrowIfFailed(manager.GetSessionEnumerator(out var enumerator));
        CoreAudioInterop.ThrowIfFailed(enumerator.GetCount(out var count));
        var currentProcessId = (uint)Environment.ProcessId;

        for (var index = 0; index < count; index++)
        {
            if (enumerator.GetSession(index, out var sessionObject) < 0 ||
                sessionObject is not IAudioSessionControl2 sessionControl ||
                sessionObject is not ISimpleAudioVolume volume ||
                sessionControl.GetProcessId(out var processId) < 0 ||
                processId == currentProcessId)
            {
                continue;
            }

            if (sessionControl.GetSessionInstanceIdentifier(out var sessionId) < 0 ||
                string.IsNullOrWhiteSpace(sessionId) ||
                _duckedSessions.ContainsKey(sessionId) ||
                volume.GetMasterVolume(out var originalVolume) < 0)
            {
                continue;
            }

            var context = VolumeChangeContext;
            if (volume.SetMasterVolume(
                    CallAudioDuckingPolicy.CalculateReducedVolume(originalVolume),
                    ref context) >= 0)
            {
                _duckedSessions.Add(sessionId, new DuckedAudioSession(volume, originalVolume));
            }
        }
    }

    private void StopCommunicationActivity()
    {
        _maintenanceTimer?.Dispose();
        _maintenanceTimer = null;

        foreach (var session in _duckedSessions.Values)
        {
            try
            {
                var context = VolumeChangeContext;
                _ = session.Volume.SetMasterVolume(session.OriginalVolume, ref context);
            }
            catch (Exception exception) when (exception is COMException or InvalidComObjectException)
            {
                // A aplicação de áudio pode ter sido encerrada durante a chamada.
            }
        }

        _duckedSessions.Clear();
        _communicationStream?.Dispose();
        _communicationStream = null;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            if (IsActive)
            {
                IsActive = false;
                StopCommunicationActivity();
            }

            _disposed = true;
        }
    }

    private sealed record DuckedAudioSession(ISimpleAudioVolume Volume, float OriginalVolume);
}

internal sealed class WasapiCommunicationStream : IDisposable
{
    private static readonly Guid AudioClient2Id = typeof(IAudioClient2).GUID;
    private static readonly Guid RenderClientId = typeof(IAudioRenderClient).GUID;
    private static readonly Guid SessionControlId = new("F4B1A599-7266-4319-A8CA-E70ACB11E8CD");
    private static readonly Guid SessionId = new("68AC791B-5A4B-4EB2-9B96-EB2E596FC56B");
    private IAudioClient2? _audioClient;
    private IAudioRenderClient? _renderClient;
    private uint _bufferFrames;
    private bool _started;

    public void Start()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        CoreAudioInterop.ThrowIfFailed(enumerator.GetDefaultAudioEndpoint(
            AudioDataFlow.Render,
            AudioRole.Communications,
            out var device));
        var audioClientId = AudioClient2Id;
        CoreAudioInterop.ThrowIfFailed(device.Activate(
            ref audioClientId,
            CoreAudioInterop.AllContexts,
            IntPtr.Zero,
            out var audioClientObject));
        _audioClient = (IAudioClient2)audioClientObject;

        var properties = new AudioClientProperties
        {
            Size = (uint)Marshal.SizeOf<AudioClientProperties>(),
            IsOffload = 0,
            Category = AudioStreamCategory.Communications,
            Options = AudioClientStreamOptions.None
        };
        CoreAudioInterop.ThrowIfFailed(_audioClient.SetClientProperties(ref properties));
        CoreAudioInterop.ThrowIfFailed(_audioClient.GetMixFormat(out var mixFormat));
        try
        {
            var sessionId = SessionId;
            CoreAudioInterop.ThrowIfFailed(_audioClient.Initialize(
                AudioClientShareMode.Shared,
                AudioClientStreamFlags.NoPersist,
                10_000_000,
                0,
                mixFormat,
                ref sessionId));
        }
        finally
        {
            Marshal.FreeCoTaskMem(mixFormat);
        }

        CoreAudioInterop.ThrowIfFailed(_audioClient.GetBufferSize(out _bufferFrames));
        var renderClientId = RenderClientId;
        CoreAudioInterop.ThrowIfFailed(_audioClient.GetService(ref renderClientId, out var renderClientObject));
        _renderClient = (IAudioRenderClient)renderClientObject;

        var sessionControlId = SessionControlId;
        if (_audioClient.GetService(ref sessionControlId, out var sessionControlObject) >= 0 &&
            sessionControlObject is IAudioSessionControl2 sessionControl)
        {
            var context = Guid.Empty;
            _ = sessionControl.SetDisplayName("SCMJF Telefonia — chamada", ref context);
            var executablePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                _ = sessionControl.SetIconPath(executablePath, ref context);
            }

            // O aplicativo aplica exatamente 50%; evita que a política global do Windows
            // reduza o áudio uma segunda vez.
            _ = sessionControl.SetDuckingPreference(true);
        }

        WriteSilence();
        CoreAudioInterop.ThrowIfFailed(_audioClient.Start());
        _started = true;
    }

    public void WriteSilence()
    {
        if (_audioClient is null || _renderClient is null || _bufferFrames == 0)
        {
            return;
        }

        CoreAudioInterop.ThrowIfFailed(_audioClient.GetCurrentPadding(out var padding));
        var availableFrames = _bufferFrames > padding ? _bufferFrames - padding : 0;
        if (availableFrames == 0)
        {
            return;
        }

        CoreAudioInterop.ThrowIfFailed(_renderClient.GetBuffer(availableFrames, out _));
        CoreAudioInterop.ThrowIfFailed(_renderClient.ReleaseBuffer(
            availableFrames,
            AudioClientBufferFlags.Silent));
    }

    public void Dispose()
    {
        if (_started && _audioClient is not null)
        {
            _ = _audioClient.Stop();
        }

        _started = false;
        _renderClient = null;
        _audioClient = null;
    }
}

internal static class CoreAudioInterop
{
    internal const uint AllContexts = 0x17;

    internal static IAudioSessionManager2 CreateSessionManager()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        ThrowIfFailed(enumerator.GetDefaultAudioEndpoint(
            AudioDataFlow.Render,
            AudioRole.Multimedia,
            out var device));
        var managerId = typeof(IAudioSessionManager2).GUID;
        ThrowIfFailed(device.Activate(
            ref managerId,
            AllContexts,
            IntPtr.Zero,
            out var managerObject));
        return (IAudioSessionManager2)managerObject;
    }

    internal static void ThrowIfFailed(int result)
    {
        if (result < 0)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }
}

internal enum AudioDataFlow
{
    Render,
    Capture,
    All
}

internal enum AudioRole
{
    Console,
    Multimedia,
    Communications
}

internal enum AudioClientShareMode
{
    Shared,
    Exclusive
}

[Flags]
internal enum AudioClientStreamFlags : uint
{
    None = 0,
    NoPersist = 0x00080000
}

[Flags]
internal enum AudioClientBufferFlags : uint
{
    None = 0,
    Silent = 0x00000002
}

internal enum AudioStreamCategory
{
    Other,
    ForegroundOnlyMedia,
    BackgroundCapableMedia,
    Communications,
    Alerts,
    SoundEffects,
    GameEffects,
    GameMedia,
    GameChat,
    Speech,
    Movie,
    Media
}

[Flags]
internal enum AudioClientStreamOptions
{
    None = 0,
    Raw = 1,
    MatchFormat = 2,
    Ambisonics = 4
}

[StructLayout(LayoutKind.Sequential)]
internal struct AudioClientProperties
{
    internal uint Size;
    internal int IsOffload;
    internal AudioStreamCategory Category;
    internal AudioClientStreamOptions Options;
}

[ComImport]
[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorCom;

[ComImport]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(AudioDataFlow dataFlow, uint stateMask, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(AudioDataFlow dataFlow, AudioRole role, out IMMDevice endpoint);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig]
    int Activate(
        ref Guid interfaceId,
        uint classContext,
        IntPtr activationParameters,
        [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    [PreserveSig] int OpenPropertyStore(uint accessMode, out IntPtr properties);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}

[ComImport]
[Guid("726778CD-F60A-4EDA-82DE-E47610CD78AA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient2
{
    [PreserveSig]
    int Initialize(
        AudioClientShareMode shareMode,
        AudioClientStreamFlags streamFlags,
        long bufferDuration,
        long periodicity,
        IntPtr format,
        ref Guid audioSessionGuid);
    [PreserveSig] int GetBufferSize(out uint bufferFrames);
    [PreserveSig] int GetStreamLatency(out long latency);
    [PreserveSig] int GetCurrentPadding(out uint paddingFrames);
    [PreserveSig] int IsFormatSupported(AudioClientShareMode shareMode, IntPtr format, out IntPtr closestMatch);
    [PreserveSig] int GetMixFormat(out IntPtr deviceFormat);
    [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr eventHandle);
    [PreserveSig] int GetService(ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    [PreserveSig] int IsOffloadCapable(AudioStreamCategory category, [MarshalAs(UnmanagedType.Bool)] out bool capable);
    [PreserveSig] int SetClientProperties(ref AudioClientProperties properties);
    [PreserveSig]
    int GetBufferSizeLimits(
        IntPtr format,
        [MarshalAs(UnmanagedType.Bool)] bool eventDriven,
        out long minimumBufferDuration,
        out long maximumBufferDuration);
}

[ComImport]
[Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioRenderClient
{
    [PreserveSig] int GetBuffer(uint requestedFrames, out IntPtr data);
    [PreserveSig] int ReleaseBuffer(uint writtenFrames, AudioClientBufferFlags flags);
}

[ComImport]
[Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    [PreserveSig] int GetAudioSessionControl(ref Guid sessionGuid, uint streamFlags, out IntPtr sessionControl);
    [PreserveSig] int GetSimpleAudioVolume(ref Guid sessionGuid, uint streamFlags, out IntPtr audioVolume);
    [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnumerator);
    [PreserveSig] int RegisterSessionNotification(IntPtr sessionNotification);
    [PreserveSig] int UnregisterSessionNotification(IntPtr sessionNotification);
    [PreserveSig] int RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)] string sessionId, IntPtr duckNotification);
    [PreserveSig] int UnregisterDuckNotification(IntPtr duckNotification);
}

[ComImport]
[Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    [PreserveSig] int GetCount(out int sessionCount);
    [PreserveSig] int GetSession(int sessionIndex, [MarshalAs(UnmanagedType.IUnknown)] out object session);
}

[ComImport]
[Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    [PreserveSig] int GetState(out int state);
    [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
    [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string displayName, ref Guid eventContext);
    [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string iconPath);
    [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string iconPath, ref Guid eventContext);
    [PreserveSig] int GetGroupingParam(out Guid groupingId);
    [PreserveSig] int SetGroupingParam(ref Guid groupingId, ref Guid eventContext);
    [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
    [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
    [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionId);
    [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string sessionInstanceId);
    [PreserveSig] int GetProcessId(out uint processId);
    [PreserveSig] int IsSystemSoundsSession();
    [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
}

[ComImport]
[Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
    [PreserveSig] int GetMasterVolume(out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid eventContext);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
}
