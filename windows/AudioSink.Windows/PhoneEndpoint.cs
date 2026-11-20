using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;

namespace AudioSink;

/// <summary>Owns only ROOT\JDTAUDIOSINK devices; never alters the installed Steam device or driver package.</summary>
internal sealed class PhoneEndpoint : IDisposable
{
    const string Prefix = "ROOT\\JDTAUDIOSINK\\";
    static readonly Guid MediaClass = new("4d36e96c-e325-11ce-bfc1-08002be10318");
    static readonly PropertyKey InstanceKey = new(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"),2);
    static readonly SemaphoreSlim CreationLock=new(1,1);
    IntPtr set;
    Info info;
    bool registered;
    public string Id { get; private set; } = "";
    public string Name { get; }
    PhoneEndpoint(string name) { Name=name; }

    public static async Task<PhoneEndpoint> Create(Guid phone,string name,CancellationToken cancel)
    {
        await CreationLock.WaitAsync(cancel);
        var endpoint=new PhoneEndpoint("Audio Sink - "+name);
        var defaults=new List<(DataFlow Flow,Role Role,string Id)>();
        try {
            using(var enumerator=new MMDeviceEnumerator())
                foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture})foreach(var role in new[]{Role.Console,Role.Multimedia,Role.Communications})
                    try {using var device=enumerator.GetDefaultAudioEndpoint(flow,role);defaults.Add((flow,role,device.ID));}catch(COMException){}
            var cls=MediaClass;
            endpoint.set=SetupDiCreateDeviceInfoList(ref cls,IntPtr.Zero);
            if(endpoint.set==new IntPtr(-1)) throw new Win32Exception();
            endpoint.info=new Info { Size=(uint)Marshal.SizeOf<Info>() };
            string instance=Prefix+phone.ToString("N");
            Check(SetupDiCreateDeviceInfo(endpoint.set,instance,ref cls,endpoint.Name,IntPtr.Zero,0,ref endpoint.info));
            byte[] hardware=Encoding.Unicode.GetBytes("ROOT\\SteamStreamingSpeakers\0\0");
            Check(SetupDiSetDeviceRegistryProperty(endpoint.set,ref endpoint.info,1,hardware,(uint)hardware.Length));
            Check(SetupDiCallClassInstaller(0x19,endpoint.set,ref endpoint.info)); endpoint.registered=true;
            Check(SetupDiBuildDriverInfoList(endpoint.set,ref endpoint.info,2));
            if(!SetupDiCallClassInstaller(0x17,endpoint.set,ref endpoint.info))
                throw new InvalidOperationException("The compatible Steam Streaming Speakers driver is not installed. No output was created. See Windows setup in the README.");
            Check(SetupDiCallClassInstaller(2,endpoint.set,ref endpoint.info));
            for(int attempt=0;attempt<60;attempt++) {
                cancel.ThrowIfCancellationRequested();
                using var enumerator=new MMDeviceEnumerator();
                foreach(var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active)) using(device) {
                    if(device.Properties.Contains(InstanceKey) && (device.Properties[InstanceKey].Value as string)?.Equals("{1}."+instance,StringComparison.OrdinalIgnoreCase)==true) {
                        endpoint.Id=device.ID;
                        await Task.Delay(200,cancel); // Allow EndpointBuilder's initial default-device selection to settle.
                        RestoreDefaults(defaults,instance);
                        Rename(endpoint.Id,endpoint.Name); return endpoint;
                    }
                }
                await Task.Delay(250,cancel);
            }
            throw new TimeoutException(SystemInformation.TerminalServerSession
                ? "Windows did not activate the phone output. In Remote Desktop, select 'Play on remote computer' for remote audio and reconnect, or run Audio Sink at the PC's local console."
                : "Windows did not activate the phone's audio output within 15 seconds.");
        } catch { endpoint.Dispose(); throw; }
        finally {CreationLock.Release();}
    }

    static void RestoreDefaults(List<(DataFlow Flow,Role Role,string Id)> defaults,string instance)
    {
        using var enumerator=new MMDeviceEnumerator();
        var policy=(IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new("870af99c-171d-4f9e-af0d-e63df40c2bc9"))!)!;
        try {
            foreach(var saved in defaults) {
                using var current=enumerator.GetDefaultAudioEndpoint(saved.Flow,saved.Role);
                // Restore only if Windows selected THIS newly-created device. Preserve unrelated user changes.
                if(current.ID==saved.Id || !current.Properties.Contains(InstanceKey) ||
                   (current.Properties[InstanceKey].Value as string)?.Equals("{1}."+instance,StringComparison.OrdinalIgnoreCase)!=true)continue;
                try {using var previous=enumerator.GetDevice(saved.Id);if(previous.State==DeviceState.Active)
                    Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(saved.Id,(int)saved.Role));}catch(COMException){}
            }
        } finally {Marshal.ReleaseComObject(policy);}
    }

    // Called on startup and by the crash watchdog. Exact, application-owned instance IDs only.
    public static void CleanupOrphans()
    {
        var cls=MediaClass; IntPtr list=SetupDiGetClassDevs(ref cls,null,IntPtr.Zero,0);
        if(list==new IntPtr(-1)) throw new Win32Exception();
        try {
            var owned=new List<Info>();
            for(uint index=0;;index++) {
                var item=new Info{Size=(uint)Marshal.SizeOf<Info>()};
                if(!SetupDiEnumDeviceInfo(list,index,ref item)) { if(Marshal.GetLastWin32Error()!=259) throw new Win32Exception(); break; }
                var id=new StringBuilder(512);
                Check(SetupDiGetDeviceInstanceId(list,ref item,id,id.Capacity,out _));
                string value=id.ToString();
                if(value.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(value[Prefix.Length..],"N",out _)) owned.Add(item);
            }
            foreach(var item in owned) { var copy=item; Check(SetupDiCallClassInstaller(5,list,ref copy)); }
        } finally {SetupDiDestroyDeviceInfoList(list);}
    }
    public void Dispose()
    {
        if(set==IntPtr.Zero || set==new IntPtr(-1)) return;
        try { if(registered) Check(SetupDiCallClassInstaller(5,set,ref info)); }
        finally { SetupDiDestroyDeviceInfoList(set);set=IntPtr.Zero;registered=false; }
    }
    static void Check(bool success) {if(!success) throw new Win32Exception(Marshal.GetLastWin32Error());}

    static void Rename(string id,string name)
    {
        // MMDevice.OpenPropertyStore is read-only for endpoint friendly names, even elevated.
        // Windows' policy client supports the same rename performed by Sound settings.
        var policy=(IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(new("870af99c-171d-4f9e-af0d-e63df40c2bc9"))!)!;
        IntPtr value=Marshal.StringToCoTaskMemUni(name);
        try {
            var key=new PropertyKey(new("a45c254e-df1c-4efd-8020-67d146a850e0"),2);
            var variant=new Variant {Type=31,Pointer=value};
            Marshal.ThrowExceptionForHR(policy.SetPropertyValue(id,0,ref key,ref variant));
        } finally {Marshal.FreeCoTaskMem(value);Marshal.ReleaseComObject(policy);}
    }
    [StructLayout(LayoutKind.Sequential)] struct Info {public uint Size; public Guid Class; public uint Dev; public UIntPtr Reserved;}
    [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant {[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public IntPtr Pointer;}
    [ComImport,Guid("f8679f50-850a-41cf-9c72-430f290290c8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicy {
        [PreserveSig]int GetMixFormat(IntPtr id,out IntPtr format);
        [PreserveSig]int GetDeviceFormat(IntPtr id,int value,out IntPtr format);
        [PreserveSig]int ResetDeviceFormat(IntPtr id);
        [PreserveSig]int SetDeviceFormat(IntPtr id,IntPtr endpoint,IntPtr mix);
        [PreserveSig]int GetProcessingPeriod(IntPtr id,int value,IntPtr a,IntPtr b);
        [PreserveSig]int SetProcessingPeriod(IntPtr id,IntPtr value);
        [PreserveSig]int GetShareMode(IntPtr id,IntPtr mode);
        [PreserveSig]int SetShareMode(IntPtr id,IntPtr mode);
        [PreserveSig]int GetPropertyValue(IntPtr id,int fxStore,ref PropertyKey key,out Variant value);
        [PreserveSig]int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)]string id,int fxStore,ref PropertyKey key,ref Variant value);
        [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
    }
    [DllImport("setupapi.dll",SetLastError=true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid cls,IntPtr hwnd);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiCreateDeviceInfo(IntPtr set,string name,ref Guid cls,string description,IntPtr hwnd,uint flags,ref Info info);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiCallClassInstaller(uint operation,IntPtr set,ref Info info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiSetDeviceRegistryProperty(IntPtr set,ref Info info,uint property,byte[] data,uint bytes);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set,ref Info info,uint type);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr SetupDiGetClassDevs(ref Guid cls,string? enumerator,IntPtr hwnd,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set,uint index,ref Info info);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInstanceId(IntPtr set,ref Info info,StringBuilder id,int size,out int needed);
}
