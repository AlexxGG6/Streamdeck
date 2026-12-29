using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DockBuddy.Server.Audio;

/// <param name="Id">"" = the device's master volume, "$system" = system sounds, else the program name.</param>
public record OutputChannel(string Id, string Name, int Volume, bool Muted);

public record OutputState(string Device, List<OutputChannel> Channels);

public record OutputRequest(string? Device, string? Id, int? Level, bool? Mute);

/// <summary>Volume of one playback device (by name) and of everything playing on it.</summary>
public interface IAudioOutputs
{
    List<string> Devices();
    /// <summary>An empty device name means the Windows default. Null if the device is not connected.</summary>
    OutputState? Read(string device);
    bool Set(string device, string id, int? level, bool? mute);
}

public sealed class WindowsAudioOutputs : IAudioOutputs
{
    private const string SystemId = "$system";

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        int GetCount(out uint count);
        int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(int access, out IPropertyStore store);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        int GetCount(out uint count);
        int GetAt(uint index, out PropertyKey key);
        int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Value, Extra; }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float levelDb, ref Guid ctx);
        int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        int GetMasterVolumeLevel(out float levelDb);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid ctx);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);
        int GetChannelVolumeLevel(uint channel, out float levelDb);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr groupId, uint flags, out IntPtr session);
        int GetSimpleAudioVolume(IntPtr groupId, uint flags, out IntPtr volume);
        int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        int GetCount(out int count);
        int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        int GetState(out int state);
        int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        int GetGroupingParam(out Guid param);
        int SetGroupingParam(ref Guid param, ref Guid ctx);
        int RegisterAudioSessionNotification(IntPtr notify);
        int UnregisterAudioSessionNotification(IntPtr notify);
        int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        int SetMasterVolume(float level, ref Guid ctx);
        int GetMasterVolume(out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    private static Guid _ctx = Guid.Empty;

    private static IMMDeviceEnumerator Enumerator()
        => (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;

    private static string FriendlyName(IMMDevice device)
    {
        Marshal.ThrowExceptionForHR(device.OpenPropertyStore(0 /*read*/, out var store));
        var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
        Marshal.ThrowExceptionForHR(store.GetValue(ref key, out var value));
        try { return value.Type == 31 /*LPWSTR*/ ? Marshal.PtrToStringUni(value.Value) ?? "" : ""; }
        finally { PropVariantClear(ref value); }
    }

    private static List<(string Name, IMMDevice Device)> Active()
    {
        var list = new List<(string, IMMDevice)>();
        Marshal.ThrowExceptionForHR(Enumerator().EnumAudioEndpoints(0 /*render*/, 1 /*active*/, out var all));
        Marshal.ThrowExceptionForHR(all.GetCount(out var count));
        for (uint i = 0; i < count; i++)
        {
            try
            {
                if (all.Item(i, out var device) != 0) continue;
                list.Add((FriendlyName(device), device));
            }
            catch (COMException) { /* device unplugged while listing */ }
        }
        return list;
    }

    private static IMMDevice? Find(string name)
    {
        if (name.Length == 0)
            return Enumerator().GetDefaultAudioEndpoint(0, 1, out var def) == 0 ? def : null;
        return Active().FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Device;
    }

    private static T Activate<T>(IMMDevice device)
    {
        var iid = typeof(T).GUID;
        Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out var obj));
        return (T)obj;
    }

    private static List<(string Id, ISimpleAudioVolume Volume)> Sessions(IMMDevice device)
    {
        var list = new List<(string, ISimpleAudioVolume)>();
        Marshal.ThrowExceptionForHR(Activate<IAudioSessionManager2>(device).GetSessionEnumerator(out var sessions));
        Marshal.ThrowExceptionForHR(sessions.GetCount(out var count));
        for (var i = 0; i < count; i++)
        {
            try
            {
                if (sessions.GetSession(i, out var control) != 0) continue;
                if (control is not IAudioSessionControl2 info || control is not ISimpleAudioVolume volume) continue;
                info.GetState(out var state);
                if (state == 2) continue; // expired
                if (info.IsSystemSoundsSession() == 0) { list.Add((SystemId, volume)); continue; }
                info.GetProcessId(out var pid);
                using var process = Process.GetProcessById((int)pid);
                list.Add((process.ProcessName, volume));
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or InvalidOperationException)
            {
                // A closing program must not hide the others.
            }
        }
        return list;
    }

    private static int Percent(float level) => (int)Math.Round(level * 100);

    public List<string> Devices() => AudioThread.Run(() => Active().Select(d => d.Name).ToList());

    public OutputState? Read(string name) => AudioThread.Run(() =>
    {
        var device = Find(name);
        if (device == null) return null;
        var master = Activate<IAudioEndpointVolume>(device);
        Marshal.ThrowExceptionForHR(master.GetMasterVolumeLevelScalar(out var level));
        Marshal.ThrowExceptionForHR(master.GetMute(out var mute));
        var channels = new List<OutputChannel> { new("", "General", Percent(level), mute) };

        // System sounds first, then programs by name, so faders don't jump around between polls.
        foreach (var group in Sessions(device)
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key == SystemId ? 0 : 1).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            float max = 0;
            var muted = true;
            foreach (var s in group)
            {
                s.Volume.GetMasterVolume(out var v);
                s.Volume.GetMute(out var m);
                max = Math.Max(max, v);
                muted &= m;
            }
            channels.Add(new(group.Key, group.Key == SystemId ? "Sistema" : group.Key, Percent(max), muted));
        }
        return new OutputState(FriendlyName(device), channels);
    });

    public bool Set(string name, string id, int? level, bool? mute) => AudioThread.Run(() =>
    {
        var device = Find(name);
        if (device == null) return false;
        float? scalar = level.HasValue ? Math.Clamp(level.Value, 0, 100) / 100f : null;
        if (id.Length == 0)
        {
            var master = Activate<IAudioEndpointVolume>(device);
            if (scalar.HasValue) Marshal.ThrowExceptionForHR(master.SetMasterVolumeLevelScalar(scalar.Value, ref _ctx));
            if (mute.HasValue) Marshal.ThrowExceptionForHR(master.SetMute(mute.Value, ref _ctx));
            return true;
        }
        var found = false;
        foreach (var s in Sessions(device).Where(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
        {
            found = true;
            if (scalar.HasValue) s.Volume.SetMasterVolume(scalar.Value, ref _ctx);
            if (mute.HasValue) s.Volume.SetMute(mute.Value, ref _ctx);
        }
        return found;
    });
}

/// <summary>Pretend devices for --dev mode.</summary>
public sealed class FakeAudioOutputs : IAudioOutputs
{
    private readonly Dictionary<string, List<OutputChannel>> _devices = new[] { "Altavoces", "Headphones" }
        .ToDictionary(d => d, _ => new List<OutputChannel> { new("", "General", 80, false), new("$system", "Sistema", 100, false), new("chrome", "chrome", 60, false) });

    public List<string> Devices() => _devices.Keys.ToList();

    public OutputState? Read(string device)
    {
        if (device.Length == 0) device = "Altavoces";
        return _devices.TryGetValue(device, out var c) ? new(device, c.ToList()) : null;
    }

    public bool Set(string device, string id, int? level, bool? mute)
    {
        if (device.Length == 0) device = "Altavoces";
        if (!_devices.TryGetValue(device, out var c)) return false;
        var i = c.FindIndex(x => x.Id == id);
        if (i < 0) return false;
        c[i] = c[i] with { Volume = level ?? c[i].Volume, Muted = mute ?? c[i].Muted };
        return true;
    }
}
