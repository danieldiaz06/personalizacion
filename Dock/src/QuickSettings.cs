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
            // asked every second: what Windows gives is returned at once, not left for the garbage collector
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.GetDefaultAudioEndpoint(0 /*render*/, 1 /*multimedia*/, out dev) != 0 || dev == null) return null;
                name = DeviceName(dev);
                var iid = typeof(IAudioEndpointVolume).GUID;
                dev.Activate(ref iid, 23 /*CLSCTX_ALL*/, IntPtr.Zero, out object o);
                return o as IAudioEndpointVolume;
            }
            catch { return null; }
            finally
            {
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
        }

        /// <summary>The friendly name of an audio device ("Altavoces (Realtek…)").</summary>
        static string DeviceName(IMMDevice dev)
        {
            try
            {
                if (dev.OpenPropertyStore(0, out var store) == 0 && store != null)
                {
                    try
                    {
                        var key = new PROPERTYKEY(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
                        if (store.GetValue(ref key, out var pv) == 0)
                        {
                            string name = pv.vt == 31 /*LPWSTR*/ ? Marshal.PtrToStringUni(pv.p) : null;
                            Native.PropVariantClear(ref pv);
                            return name;
                        }
                    }
                    finally { Marshal.ReleaseComObject(store); }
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
        // One slider per screen: the laptop's through WMI, external monitors through DDC/CI
        // (like Twinkle Tray). The laptop only counts while its screen is on (not with the lid
        // closed). Monitors are slow to answer, so reads and writes happen on their own thread.

        public class Screen
        {
            public string Key, Name;
            public bool Laptop;
            public double Value;
        }

        /// <summary>The screens whose brightness can be changed, laptop first.</summary>
        public IReadOnlyList<Screen> Screens { get; private set; } = new Screen[0];
        public bool HasBrightness => Screens.Count > 0;

        readonly Thread brightnessWorker;
        readonly AutoResetEvent brightnessWake = new AutoResetEvent(true);
        readonly Dictionary<string, int> pendingBrightness = new Dictionary<string, int>();   // key -> 0..100
        // what the slider set, and when: monitors take a few seconds to report a new value,
        // so for a while a read gives this back instead of the old one (or the slider jumps)
        readonly Dictionary<string, (double Value, DateTime At)> lastSet = new Dictionary<string, (double, DateTime)>();
        static readonly TimeSpan TrustSlider = TimeSpan.FromSeconds(4);
        volatile bool readBrightness = true;

        public void ReadBrightness() { readBrightness = true; brightnessWake.Set(); }

        /// <summary>Called on the UI thread. key: the screen's Key (Screens is replaced on every read).</summary>
        public void SetBrightness(string key, double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            foreach (var s in Screens) if (s.Key == key) s.Value = v;
            lastSet[key] = (v, DateTime.Now);
            lock (pendingBrightness) pendingBrightness[key] = (int)Math.Round(v * 100);
            brightnessWake.Set();
        }

        void BrightnessLoop()
        {
            while (true)
            {
                brightnessWake.WaitOne();
                Dictionary<string, int> want = null;
                lock (pendingBrightness)
                    if (pendingBrightness.Count > 0) { want = new Dictionary<string, int>(pendingBrightness); pendingBrightness.Clear(); }
                if (want != null) { try { WriteBrightness(want); } catch { } continue; }
                if (!readBrightness) continue;
                readBrightness = false;
                List<Screen> now;
                try { now = ReadScreens(); } catch { now = new List<Screen>(); }
                Post(() =>
                {
                    // a screen just moved keeps the value it was given
                    foreach (var s in now)
                        if (lastSet.TryGetValue(s.Key, out var set) && DateTime.Now - set.At < TrustSlider) s.Value = set.Value;
                    Screens = now;
                    Changed?.Invoke();
                });
            }
        }

        static List<Screen> ReadScreens()
        {
            var list = new List<Screen>();
            var active = ActiveMonitors();            // instance -> \\.\DISPLAYn, only screens that are on
            var names = MonitorNames();
            string laptop = null;

            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorBrightness")))
                    foreach (ManagementObject o in s.Get())
                    {
                        string inst = Instance((string)o["InstanceName"]);
                        // lid closed (or "second screen only"): the panel is not on the desktop
                        if (active.Count > 0 && !active.ContainsKey(inst)) continue;
                        laptop = inst;
                        list.Add(new Screen { Key = "wmi:" + inst, Name = "Portátil", Laptop = true, Value = Convert.ToInt32(o["CurrentBrightness"]) / 100.0 });
                        break;
                    }
            }
            catch { }

            Ddc((h, inst, n) =>
            {
                if (inst != null && inst == laptop) return;
                if (GetMonitorBrightness(h, out uint min, out uint cur, out uint max) && max > min)
                {
                    string name = inst != null && names.TryGetValue(inst, out var nm) ? nm : "Monitor";
                    list.Add(new Screen { Key = "ddc:" + (inst ?? n.ToString()), Name = name, Value = (cur - min) / (double)(max - min) });
                }
            });

            // two monitors of the same model: number them
            foreach (var g in list.GroupBy(x => x.Name).Where(g => g.Count() > 1))
            {
                int i = 1;
                foreach (var x in g) x.Name += " " + i++;
            }
            return list;
        }

        static void WriteBrightness(Dictionary<string, int> want)
        {
            if (want.Keys.Any(k => k.StartsWith("wmi:")))
                try
                {
                    using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorBrightnessMethods")))
                        foreach (ManagementObject o in s.Get())
                            if (want.TryGetValue("wmi:" + Instance((string)o["InstanceName"]), out int pct))
                                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)pct });
                }
                catch { }

            if (want.Keys.Any(k => k.StartsWith("ddc:")))
                Ddc((h, inst, n) =>
                {
                    if (want.TryGetValue("ddc:" + (inst ?? n.ToString()), out int pct)
                        && GetMonitorBrightness(h, out uint min, out uint cur, out uint max) && max > min)
                        SetMonitorBrightness(h, (uint)Math.Round(min + (max - min) * pct / 100.0));
                });
        }

        /// <summary>"DISPLAY\BOE0A1B\4&amp;2a5b&amp;0&amp;UID8388688_0" (WMI) or
        /// "\\?\DISPLAY#BOE0A1B#4&amp;2a5b&amp;0&amp;UID8388688#{guid}" (device interface) to one form.</summary>
        static string Instance(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id.StartsWith(@"\\?\")) id = id.Substring(4);
            var parts = id.Replace('#', '\\').Split('\\');
            if (parts.Length < 3) return id.ToUpperInvariant();
            string last = parts[2];
            int u = last.LastIndexOf('_');
            if (u > 0 && last.Substring(u + 1).All(char.IsDigit)) last = last.Substring(0, u);
            return (parts[0] + "\\" + parts[1] + "\\" + last).ToUpperInvariant();
        }

        /// <summary>Monitors that are on and part of the desktop: instance -> adapter (\\.\DISPLAYn).</summary>
        static Dictionary<string, string> ActiveMonitors()
        {
            var r = new Dictionary<string, string>();
            var ad = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
            for (uint i = 0; EnumDisplayDevices(null, i, ref ad, 0); i++, ad.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)))
            {
                if ((ad.StateFlags & DD_ATTACHED_TO_DESKTOP) == 0) continue;
                var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                for (uint j = 0; EnumDisplayDevices(ad.DeviceName, j, ref mon, EDD_GET_DEVICE_INTERFACE_NAME); j++, mon.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)))
                {
                    if ((mon.StateFlags & DD_ACTIVE) == 0) continue;
                    var inst = Instance(mon.DeviceID);
                    if (inst != null && !r.ContainsKey(inst)) r[inst] = ad.DeviceName;
                }
            }
            return r;
        }

        /// <summary>The names the monitors give themselves (EDID), by instance.</summary>
        static Dictionary<string, string> MonitorNames()
        {
            var r = new Dictionary<string, string>();
            try
            {
                using (var s = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new SelectQuery("WmiMonitorID")))
                    foreach (ManagementObject o in s.Get())
                    {
                        var codes = o["UserFriendlyName"] as ushort[];
                        if (codes == null) continue;
                        var name = new string(codes.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                        if (name.Length > 0) r[Instance((string)o["InstanceName"])] = name;
                    }
            }
            catch { }
            return r;
        }

        /// <summary>Runs f on each physical monitor with its instance (null if unknown) and its position.</summary>
        static void Ddc(Action<IntPtr, string, int> f)
        {
            var monitors = new List<IntPtr>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data) => { monitors.Add(hMon); return true; }, IntPtr.Zero);
            int n = 0;
            foreach (var hMon in monitors)
            {
                // the instances of the screens this HMONITOR shows (more than one when duplicating)
                var insts = new List<string>();
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (GetMonitorInfo(hMon, ref mi))
                {
                    var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                    for (uint j = 0; EnumDisplayDevices(mi.szDevice, j, ref mon, EDD_GET_DEVICE_INTERFACE_NAME); j++, mon.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)))
                        if ((mon.StateFlags & DD_ACTIVE) != 0) insts.Add(Instance(mon.DeviceID));
                }

                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint count) || count == 0) continue;
                var arr = new PHYSICAL_MONITOR[count];
                if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) continue;
                try
                {
                    for (int k = 0; k < arr.Length; k++)
                        f(arr[k].hPhysicalMonitor, k < insts.Count && insts.Count == arr.Length ? insts[k] : null, n++);
                }
                finally { DestroyPhysicalMonitors(count, arr); }
            }
        }

        delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, IntPtr rc, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);

        const int DD_ATTACHED_TO_DESKTOP = 0x1, DD_ACTIVE = 0x1;
        const uint EDD_GET_DEVICE_INTERFACE_NAME = 0x1;
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DISPLAY_DEVICE dd, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cbSize;
            public int l, t, r, b, wl, wt, wr, wb;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);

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
