using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.System.Power;

namespace MacWin.Dock
{
    /// <summary>
    /// What the Windows quick settings panel has: Wi‑Fi, Bluetooth, airplane mode, energy saver,
    /// live captions, brightness and volume. Everything is read on demand (when the panel is open).
    /// </summary>
    public class QuickSettings
    {
        readonly Dispatcher ui;
        public event Action Changed;

        public QuickSettings(Dispatcher ui)
        {
            this.ui = ui;
            try { NetworkInformation.NetworkStatusChanged += s => Post(() => { ReadNetwork(); Changed?.Invoke(); }); } catch { }
            try { PowerManager.EnergySaverStatusChanged += (s, e) => Post(() => Changed?.Invoke()); } catch { }
            ReadNetwork();
            _ = LoadRadiosAsync();
            brightnessWorker = new Thread(BrightnessLoop) { IsBackground = true, Name = "Brillo" };
            brightnessWorker.Start();
        }

        void Post(Action a) => ui.BeginInvoke(a);

        // ================================================================ radios (Wi‑Fi, Bluetooth, airplane)

        Radio wifi, bluetooth;
        List<Radio> radios = new List<Radio>();
        readonly Dictionary<RadioKind, RadioState> beforeAirplane = new Dictionary<RadioKind, RadioState>();

        public bool HasWifi => wifi != null;
        public bool HasBluetooth => bluetooth != null;
        public bool WifiOn => wifi != null && wifi.State == RadioState.On;
        public bool BluetoothOn => bluetooth != null && bluetooth.State == RadioState.On;
        /// <summary>Every radio off (what airplane mode does).</summary>
        public bool AirplaneOn => radios.Count > 0 && radios.All(r => r.State != RadioState.On);

        async Task LoadRadiosAsync()
        {
            try
            {
                await Radio.RequestAccessAsync();
                var list = await Radio.GetRadiosAsync();
                Post(() =>
                {
                    radios = list.Where(r => r.State != RadioState.Unknown).ToList();
                    wifi = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
                    bluetooth = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
                    foreach (var r in radios) r.StateChanged += (s, e) => Post(() => { ReadNetwork(); Changed?.Invoke(); });
                    Changed?.Invoke();
                });
            }
            catch { }
        }

        static async Task Set(Radio r, bool on)
        {
            if (r == null) return;
            try { await r.SetStateAsync(on ? RadioState.On : RadioState.Off); } catch { }
        }

        public void ToggleWifi() => _ = Set(wifi, !WifiOn);
        public void ToggleBluetooth() => _ = Set(bluetooth, !BluetoothOn);

        public async void ToggleAirplane()
        {
            if (radios.Count == 0) return;
            if (!AirplaneOn)
            {
                beforeAirplane.Clear();
                foreach (var r in radios) beforeAirplane[r.Kind] = r.State;
                foreach (var r in radios) await Set(r, false);
            }
            else
            {
                // put back what was on before; if we don't know, at least the Wi‑Fi
                bool any = false;
                foreach (var r in radios)
                    if (beforeAirplane.TryGetValue(r.Kind, out var st) && st == RadioState.On) { await Set(r, true); any = true; }
                if (!any) await Set(wifi ?? radios[0], true);
            }
        }

        // ================================================================ network & Bluetooth names

        /// <summary>Wi‑Fi network name, "Ethernet", or null when there is no connection.</summary>
        public string Network { get; private set; }
        public bool NetworkIsWifi { get; private set; }

        void ReadNetwork()
        {
            try
            {
                var p = NetworkInformation.GetInternetConnectionProfile();
                if (p == null) { Network = null; NetworkIsWifi = false; return; }
                if (p.IsWlanConnectionProfile)
                {
                    NetworkIsWifi = true;
                    Network = p.WlanConnectionProfileDetails?.GetConnectedSsid();
                    if (string.IsNullOrEmpty(Network)) Network = p.ProfileName;
                }
                else { NetworkIsWifi = false; Network = p.IsWwanConnectionProfile ? "Datos móviles" : "Ethernet"; }
            }
            catch { Network = null; }
        }

        /// <summary>Name of a connected Bluetooth device (headphones, mouse...), if any.</summary>
        public string BluetoothDevice { get; private set; }

        public async void RefreshBluetoothDevice()
        {
            string name = null;
            try
            {
                if (BluetoothOn)
                {
                    foreach (var sel in new[] {
                        Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected),
                        BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) })
                    {
                        var found = await DeviceInformation.FindAllAsync(sel);
                        var d = found.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Name));
                        if (d != null) { name = d.Name; break; }
                    }
                }
            }
            catch { }
            if (name != BluetoothDevice) { BluetoothDevice = name; Changed?.Invoke(); }
        }

        // ================================================================ energy saver & live captions

        public bool HasEnergySaver
        {
            get { try { return PowerManager.EnergySaverStatus != EnergySaverStatus.Disabled; } catch { return false; } }
        }

        public bool EnergySaverOn
        {
            get { try { return PowerManager.EnergySaverStatus == EnergySaverStatus.On; } catch { return false; } }
        }

        static readonly string LiveCaptionsExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "LiveCaptions.exe");
        public bool HasLiveCaptions => File.Exists(LiveCaptionsExe);
        public bool LiveCaptionsOn => Process.GetProcessesByName("LiveCaptions").Length > 0;

        public void ToggleLiveCaptions()
        {
            try
            {
                var running = Process.GetProcessesByName("LiveCaptions");
                if (running.Length == 0) { Process.Start(LiveCaptionsExe); return; }
                foreach (var p in running)
                {
                    if (!p.CloseMainWindow() || !p.WaitForExit(1500)) p.Kill();
                }
            }
            catch { }
        }

        public static void OpenSettings(string page)
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true }); } catch { }
        }

        // ================================================================ volume (Core Audio)

        static IAudioEndpointVolume Endpoint(out string name)
        {
            name = null;
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.GetDefaultAudioEndpoint(0 /*render*/, 1 /*multimedia*/, out var dev) != 0 || dev == null) return null;
                name = DeviceName(dev);
                var iid = typeof(IAudioEndpointVolume).GUID;
                dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out object o);
                return o as IAudioEndpointVolume;
            }
            catch { return null; }
        }

        /// <summary>The friendly name of an audio device ("Altavoces (Realtek…)").</summary>
        static string DeviceName(IMMDevice dev)
        {
            try
            {
                if (dev.OpenPropertyStore(0, out var store) == 0 && store != null)
                {
                    var key = new PROPERTYKEY(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
                    if (store.GetValue(ref key, out var pv) == 0)
                    {
                        string name = pv.vt == 31 /*LPWSTR*/ ? Marshal.PtrToStringUni(pv.p) : null;
                        Native.PropVariantClear(ref pv);
                        return name;
                    }
                }
            }
            catch { }
            return null;
        }

        static string DeviceId(IMMDevice dev)
        {
            try
            {
                if (dev.GetId(out IntPtr p) != 0 || p == IntPtr.Zero) return null;
                string id = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
                return id;
            }
            catch { return null; }
        }

        public class AudioDeviceInfo { public string Id, Name; public bool IsDefault; }

        /// <summary>The audio devices that are plugged in and enabled. output: speakers and headphones; otherwise microphones.</summary>
        public static List<AudioDeviceInfo> AudioDevices(bool output)
        {
            var list = new List<AudioDeviceInfo>();
            try
            {
                int flow = output ? 0 /*render*/ : 1 /*capture*/;
                var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                string def = null;
                if (en.GetDefaultAudioEndpoint(flow, 1 /*multimedia*/, out var d) == 0 && d != null) def = DeviceId(d);
                if (en.EnumAudioEndpoints(flow, 1 /*DEVICE_STATE_ACTIVE*/, out var col) != 0 || col == null) return list;
                col.GetCount(out uint n);
                for (uint i = 0; i < n; i++)
                {
                    if (col.Item(i, out var dev) != 0 || dev == null) continue;
                    string id = DeviceId(dev);
                    if (id == null) continue;
                    list.Add(new AudioDeviceInfo { Id = id, Name = DeviceName(dev) ?? "Dispositivo de audio", IsDefault = id == def });
                }
            }
            catch { }
            return list.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Makes a device the one Windows uses for everything (like choosing it in the sound flyout).</summary>
        public static bool SetDefaultAudioDevice(string id)
        {
            try
            {
                var pc = (IPolicyConfig)new PolicyConfigCom();
                bool ok = true;
                for (int role = 0; role < 3; role++)   // console, multimedia, communications
                    ok &= pc.SetDefaultEndpoint(id, role) == 0;
                Marshal.ReleaseComObject(pc);
                return ok;
            }
            catch { return false; }
        }

        public bool HasVolume { get; private set; }
        public double Volume { get; private set; }
        public bool Muted { get; private set; }
        public string AudioDevice { get; private set; }

        public void ReadVolume()
        {
            var ep = Endpoint(out string name);
            HasVolume = ep != null;
            if (ep == null) return;
            try
            {
                ep.GetMasterVolumeLevelScalar(out float v);
                ep.GetMute(out bool m);
                Volume = v; Muted = m; AudioDevice = name;
            }
            catch { HasVolume = false; }
            finally { Marshal.ReleaseComObject(ep); }
        }

        public void SetVolume(double v)
        {
            var ep = Endpoint(out _);
            if (ep == null) return;
            try
            {
                var ctx = Guid.Empty;
                v = Math.Max(0, Math.Min(1, v));
                ep.SetMasterVolumeLevelScalar((float)v, ref ctx);
                if (Muted && v > 0) ep.SetMute(false, ref ctx);
                Volume = v; Muted = Muted && v <= 0;
            }
            catch { }
            finally { Marshal.ReleaseComObject(ep); }
        }

        public void ToggleMute()
        {
            var ep = Endpoint(out _);
            if (ep == null) return;
            try { var ctx = Guid.Empty; ep.GetMute(out bool m); ep.SetMute(!m, ref ctx); Muted = !m; }
            catch { }
            finally { Marshal.ReleaseComObject(ep); }
        }

        // ================================================================ brightness
        // Laptop screens through WMI; external monitors through DDC/CI (like Twinkle Tray).
        // Monitors are slow to answer, so reads and writes happen on their own thread.

        public bool HasBrightness { get; private set; }
        public double Brightness { get; private set; }

        readonly Thread brightnessWorker;
        readonly AutoResetEvent brightnessWake = new AutoResetEvent(true);
        int pendingBrightness = -1;     // 0..100, or -1
        volatile bool readBrightness = true;

        public void ReadBrightness() { readBrightness = true; brightnessWake.Set(); }

        public void SetBrightness(double v)
        {
            Brightness = Math.Max(0, Math.Min(1, v));
            Interlocked.Exchange(ref pendingBrightness, (int)Math.Round(Brightness * 100));
            brightnessWake.Set();
        }

        void BrightnessLoop()
        {
            while (true)
            {
                brightnessWake.WaitOne();
                int want = Interlocked.Exchange(ref pendingBrightness, -1);
                if (want >= 0) { WriteBrightness(want); continue; }
                if (!readBrightness) continue;
                readBrightness = false;
                int cur = ReadBrightnessNow();
                Post(() =>
                {
                    bool had = HasBrightness;
                    HasBrightness = cur >= 0;
                    if (cur >= 0 && pendingBrightness < 0) Brightness = cur / 100.0;
                    if (had != HasBrightness || cur >= 0) Changed?.Invoke();
                });
            }
        }

        static int ReadBrightnessNow()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorBrightness")))
                    foreach (ManagementObject o in s.Get())
                        return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            int v = -1;
            Ddc((h) => { if (GetMonitorBrightness(h, out uint min, out uint cur, out uint max) && max > min) { v = (int)Math.Round(100.0 * (cur - min) / (max - min)); return true; } return false; });
            return v;
        }

        static void WriteBrightness(int pct)
        {
            try
            {
                bool done = false;
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorBrightnessMethods")))
                    foreach (ManagementObject o in s.Get()) { o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)pct }); done = true; }
                if (done) return;
            }
            catch { }
            // every external monitor that answers DDC/CI
            Ddc((h) =>
            {
                if (GetMonitorBrightness(h, out uint min, out uint cur, out uint max) && max > min)
                    SetMonitorBrightness(h, (uint)(min + (max - min) * pct / 100.0));
                return false;
            });
        }

        /// <summary>Runs f on each physical monitor until it returns true.</summary>
        static void Ddc(Func<IntPtr, bool> f)
        {
            var monitors = new List<IntPtr>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data) => { monitors.Add(hMon); return true; }, IntPtr.Zero);
            foreach (var hMon in monitors)
            {
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint n) || n == 0) continue;
                var arr = new PHYSICAL_MONITOR[n];
                if (!GetPhysicalMonitorsFromHMONITOR(hMon, n, arr)) continue;
                try { foreach (var m in arr) if (f(m.hPhysicalMonitor)) return; }
                finally { DestroyPhysicalMonitors(n, arr); }
            }
        }

        delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR { public IntPtr hPhysicalMonitor; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string desc; }
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMon, out uint n);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMon, uint n, [Out] PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, PHYSICAL_MONITOR[] arr);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
    }

    // ---- Core Audio interfaces (only the methods we call, in vtable order) ----

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int mask, out IMMDeviceCollection devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        int GetCount(out uint n);
        int Item(uint i, out IMMDevice device);
    }

    // Undocumented, but it is what Windows' own sound flyout uses to change the default device (Windows 7 to 11).
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigCom { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        int GetMixFormat(IntPtr a, IntPtr b);
        int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        int ResetDeviceFormat(IntPtr a);
        int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        int SetProcessingPeriod(IntPtr a, IntPtr b);
        int GetShareMode(IntPtr a, IntPtr b);
        int SetShareMode(IntPtr a, IntPtr b);
        int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        int SetEndpointVisibility(IntPtr a, int b);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        int OpenPropertyStore(int access, out IPropertyStore store);
        int GetId(out IntPtr id);
        int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p);
        int UnregisterControlChangeNotify(IntPtr p);
        int GetChannelCount(out uint c);
        int SetMasterVolumeLevel(float db, ref Guid ctx);
        int SetMasterVolumeLevelScalar(float v, ref Guid ctx);
        int GetMasterVolumeLevel(out float db);
        int GetMasterVolumeLevelScalar(out float v);
        int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        int SetChannelVolumeLevelScalar(uint ch, float v, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float db);
        int GetChannelVolumeLevelScalar(uint ch, out float v);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
