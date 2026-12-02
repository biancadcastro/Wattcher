using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Wattcher
{
    /// <summary>Adivinha o tipo do aparelho pelo nome, quando o protocolo não diz.</summary>
    internal static class Kinds
    {
        static readonly string[][] Words = {
            new[] { "Controle", "controller", "gamepad", "joystick", "xbox", "dualsense", "dualshock", "wireless controller", "8bitdo", "joy-con", "pro controller" },
            new[] { "Mouse", "mouse", "mx master", "mx anywhere", "deathadder", "viper", "basilisk", "g502", "g305", "g703", "pro x superlight", "orochi", "naga" },
            new[] { "Teclado", "keyboard", "teclado", "keys", "mx keys", "k380", "k780", "blackwidow", "huntsman" },
            new[] { "Fone", "headset", "headphone", "earbud", "buds", "pods", "fone", "airpods", "beats", "wh-", "wf-", "jabra", "arctis", "cloud", "kraken", "barracuda", "nari", "virtuoso", "void", "g733", "g435", "g535", "g935", "qc", "quietcomfort", "soundcore", "jbl tune", "jbl live" },
            new[] { "Caixa", "speaker", "caixa", "soundlink", "boombox", "flip", "charge", "go 3", "xtreme", "partybox", "wonderboom", "srs-" },
        };

        public static DeviceKind FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return DeviceKind.Outro;
            string n = name.ToLowerInvariant();
            foreach (var group in Words)
                for (int i = 1; i < group.Length; i++)
                    if (n.Contains(group[i]))
                        return (DeviceKind)Enum.Parse(typeof(DeviceKind), group[0]);
            return DeviceKind.Outro;
        }

        /// <summary>Classe de dispositivo do Bluetooth clássico (Class of Device).</summary>
        public static DeviceKind FromClassOfDevice(uint cod)
        {
            uint major = (cod >> 8) & 0x1F, minor = (cod >> 2) & 0x3F;
            if (major == 0x04) // áudio e vídeo
                return minor == 0x05 ? DeviceKind.Caixa : DeviceKind.Fone;
            if (major == 0x05) // periféricos
            {
                uint kbms = (minor >> 4) & 0x3, low = minor & 0xF;
                if (low == 0x1 || low == 0x2) return DeviceKind.Controle;
                if (kbms == 0x2) return DeviceKind.Mouse;
                if (kbms == 0x1 || kbms == 0x3) return DeviceKind.Teclado;
            }
            return DeviceKind.Outro;
        }
    }

    // =====================================================================
    //  Propriedades de dispositivos do Windows (SetupAPI)
    // =====================================================================
    internal static class DevProps
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY { public Guid fmtid; public uint pid; public DEVPROPKEY(string g, uint p) { fmtid = new Guid(g); pid = p; } }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string enumerator, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA data, StringBuilder id, int size, out int required);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key, out uint type, byte[] buffer, int size, out int required, int flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        const int DIGCF_PRESENT = 0x2, DIGCF_ALLCLASSES = 0x4;

        public static readonly DEVPROPKEY Battery = new DEVPROPKEY("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        public static readonly DEVPROPKEY Connected = new DEVPROPKEY("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        public static readonly DEVPROPKEY FriendlyName = new DEVPROPKEY("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
        public static readonly DEVPROPKEY DeviceDesc = new DEVPROPKEY("A45C254E-DF1C-4EFD-8020-67D146A850E0", 2);
        public static readonly DEVPROPKEY ClassOfDevice = new DEVPROPKEY("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A", 10);

        public sealed class Node
        {
            public string InstanceId;
            readonly IntPtr _set; SP_DEVINFO_DATA _data;
            public Node(IntPtr set, SP_DEVINFO_DATA data, string id) { _set = set; _data = data; InstanceId = id; }

            public byte[] Raw(DEVPROPKEY key)
            {
                uint type; int req;
                var buf = new byte[512];
                return SetupDiGetDevicePropertyW(_set, ref _data, ref key, out type, buf, buf.Length, out req, 0) ? buf.Take(req).ToArray() : null;
            }
            public int? Byte(DEVPROPKEY k) { var b = Raw(k); return b != null && b.Length >= 1 ? (int?)b[0] : null; }
            public uint? UInt(DEVPROPKEY k) { var b = Raw(k); return b != null && b.Length >= 4 ? (uint?)BitConverter.ToUInt32(b, 0) : null; }
            public bool? Bool(DEVPROPKEY k) { var b = Raw(k); return b != null && b.Length >= 1 ? (bool?)(b[0] != 0) : null; }
            public string Text(DEVPROPKEY k) { var b = Raw(k); return b != null && b.Length >= 2 ? Encoding.Unicode.GetString(b).TrimEnd('\0') : null; }
        }

        /// <summary>Percorre todos os dispositivos presentes cujo id começa com um dos prefixos.</summary>
        public static void ForEach(string[] prefixes, Action<Node> action)
        {
            IntPtr set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return;
            try
            {
                for (int i = 0; ; i++)
                {
                    var data = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                    if (!SetupDiEnumDeviceInfo(set, i, ref data)) break;
                    var sb = new StringBuilder(512); int req;
                    if (!SetupDiGetDeviceInstanceId(set, ref data, sb, sb.Capacity, out req)) continue;
                    string id = sb.ToString();
                    if (!prefixes.Any(p => id.StartsWith(p, StringComparison.OrdinalIgnoreCase))) continue;
                    try { action(new Node(set, data, id)); } catch { }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
    }

    /// <summary>
    /// Qualquer aparelho Bluetooth (clássico ou LE) cuja bateria o próprio Windows já conhece:
    /// fones, headsets, caixas de som, controles, canetas, mouses e teclados.
    /// </summary>
    internal static class BluetoothPnp
    {
        static readonly Regex Addr = new Regex(@"DEV_([0-9A-F]{12})", RegexOptions.IgnoreCase);

        public static List<DeviceReading> Poll()
        {
            var list = new List<DeviceReading>();
            var seen = new HashSet<string>();
            DevProps.ForEach(new[] { @"BTHENUM\DEV_", @"BTHLE\DEV_" }, n =>
            {
                int? pct = n.Byte(DevProps.Battery);
                if (!pct.HasValue || pct.Value > 100) return;
                if (n.Bool(DevProps.Connected) == false) return; // valor antigo de um aparelho desligado
                var m = Addr.Match(n.InstanceId);
                if (!m.Success) return;
                string id = "bt:" + m.Groups[1].Value.ToUpperInvariant();
                if (!seen.Add(id)) return;
                string name = n.Text(DevProps.FriendlyName) ?? n.Text(DevProps.DeviceDesc) ?? "Bluetooth";
                // AirPods e Beats têm leitura própria e mais detalhada
                if (name.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Beats", StringComparison.OrdinalIgnoreCase) >= 0) return;
                var kind = Kinds.FromName(name);
                if (kind == DeviceKind.Outro)
                {
                    uint? cod = n.UInt(DevProps.ClassOfDevice);
                    if (cod.HasValue) kind = Kinds.FromClassOfDevice(cod.Value);
                }
                list.Add(new DeviceReading { Id = id, Name = name, Kind = kind, Percent = pct, Source = "Bluetooth (Windows)" });
            });
            return list;
        }
    }

    // =====================================================================
    //  Controles de jogo (Xbox e compatíveis) pela API de jogos do Windows
    // =====================================================================
    internal static class Gamepads
    {
        static bool _started;

        /// <summary>A lista de controles só se preenche depois que alguém assina o evento.</summary>
        public static void Start()
        {
            if (_started) return;
            _started = true;
            try { Windows.Gaming.Input.RawGameController.RawGameControllerAdded += (s, e) => { }; } catch { }
        }

        public static List<DeviceReading> Poll()
        {
            Start();
            var list = new List<DeviceReading>();
            foreach (var c in Windows.Gaming.Input.RawGameController.RawGameControllers)
            {
                try
                {
                    if (c.IsWireless == false && c.HardwareVendorId == 0) continue;
                    var report = c.TryGetBatteryReport();
                    if (report == null) continue;
                    var remaining = report.RemainingCapacityInMilliwattHours;
                    var full = report.FullChargeCapacityInMilliwattHours;
                    if (!remaining.HasValue || !full.HasValue || full.Value <= 0) continue;
                    int pct = (int)Math.Round(100.0 * remaining.Value / full.Value);
                    var status = report.Status;
                    list.Add(new DeviceReading
                    {
                        Id = "pad:" + c.NonRoamableId,
                        Name = string.IsNullOrEmpty(c.DisplayName) ? "Controle" : c.DisplayName,
                        Kind = DeviceKind.Controle,
                        Percent = Math.Max(0, Math.Min(100, pct)),
                        Charging = status == Windows.System.Power.BatteryStatus.Charging,
                        Full = status == Windows.System.Power.BatteryStatus.Idle && pct >= 99,
                        Source = "Controle de jogo (Windows)",
                    });
                }
                catch { }
            }
            return list;
        }
    }

    // =====================================================================
    //  HID: padrão de bateria do HID, PlayStation e Razer
    // =====================================================================
    internal static class HidBattery
    {
        #region Win32
        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage; public byte ReportID; public byte IsAlias;
            public ushort BitField, LinkCollection, LinkUsage, LinkUsagePage;
            public byte IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull, Reserved;
            public ushort BitSize, ReportCount;
            public ushort R1, R2, R3, R4, R5;
            public uint UnitsExp, Units;
            public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
            public ushort Usage, UsageMax, StringMin, StringMax, DesignatorMin, DesignatorMax, DataIndexMin, DataIndexMax;
        }

        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetProductString(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, [Out] HIDP_VALUE_CAPS[] caps, ref ushort len, IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr data, byte[] report, uint len);

        const int HIDP_INPUT = 0, HIDP_FEATURE = 2, HIDP_OK = 0x00110000;
        #endregion

        static readonly Regex VidPid = new Regex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase);

        sealed class Coll { public string Path; public Native.HIDP_CAPS Caps; }

        sealed class Dev
        {
            public string Key; public ushort Vid, Pid; public string Name;
            public List<Coll> Colls = new List<Coll>();
        }

        static SafeFileHandle Open(string path, bool rw)
        {
            uint access = rw ? (Native.GENERIC_READ | Native.GENERIC_WRITE) : 0;
            return Native.CreateFile(path, access, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
        }

        /// <summary>Agrupa as coleções HID por aparelho físico (o mesmo aparelho expõe várias).</summary>
        static List<Dev> Enumerate()
        {
            var devs = new Dictionary<string, Dev>();
            foreach (var path in Native.ListHidPaths())
            {
                string lower = path.ToLowerInvariant();
                // Bluetooth já é coberto pelo Windows; Logitech tem leitura própria (HID++)
                if (lower.Contains("{0000") || lower.Contains("vid_046d")) continue;
                var m = VidPid.Match(lower);
                if (!m.Success) continue;
                // chave do aparelho: caminho sem a parte da interface/coleção
                string key = Regex.Replace(lower, @"(&mi_[0-9a-f]{2})?(&col[0-9a-f]{2})?#.*$", "");
                Dev d;
                if (!devs.TryGetValue(key, out d))
                {
                    d = new Dev { Key = key, Vid = Convert.ToUInt16(m.Groups[1].Value, 16), Pid = Convert.ToUInt16(m.Groups[2].Value, 16) };
                    devs[key] = d;
                }
                using (var h = Open(path, false))
                {
                    if (h.IsInvalid) continue;
                    Native.HIDP_CAPS caps;
                    if (!Native.TryGetCaps(h, out caps)) continue;
                    d.Colls.Add(new Coll { Path = path, Caps = caps });
                    if (d.Name == null)
                    {
                        var buf = new byte[256];
                        if (HidD_GetProductString(h, buf, buf.Length)) d.Name = Encoding.Unicode.GetString(buf).TrimEnd('\0');
                    }
                }
            }
            return devs.Values.ToList();
        }

        static DeviceKind KindOf(Dev d)
        {
            var byName = Kinds.FromName(d.Name);
            if (byName != DeviceKind.Outro) return byName;
            foreach (var c in d.Colls)
            {
                if (c.Caps.UsagePage != 0x01) continue;
                if (c.Caps.Usage == 0x04 || c.Caps.Usage == 0x05) return DeviceKind.Controle;
                if (c.Caps.Usage == 0x02) return DeviceKind.Mouse;
            }
            foreach (var c in d.Colls)
                if (c.Caps.UsagePage == 0x01 && c.Caps.Usage == 0x06) return DeviceKind.Teclado;
            if (d.Colls.Any(c => c.Caps.UsagePage == 0x0C)) return DeviceKind.Fone; // só controles de mídia: costuma ser headset
            return DeviceKind.Outro;
        }

        public static List<DeviceReading> Poll()
        {
            var list = new List<DeviceReading>();
            foreach (var d in Enumerate())
            {
                DeviceReading r = null;
                try
                {
                    if (d.Vid == 0x054C) r = Sony(d);
                    else if (d.Vid == 0x1532) r = Razer(d);
                    if (r == null) r = Standard(d);
                }
                catch { r = null; }
                if (r == null) continue;
                r.Name = string.IsNullOrEmpty(r.Name) ? (string.IsNullOrEmpty(d.Name) ? "Aparelho USB sem fio" : d.Name) : r.Name;
                if (r.Kind == DeviceKind.Outro) r.Kind = KindOf(d);
                list.Add(r);
            }
            return list;
        }

        // ---------- padrão HID: "Battery Strength" (0x06/0x20) ou "Remaining Capacity" (0x85/0x66) ----------
        static DeviceReading Standard(Dev d)
        {
            foreach (var c in d.Colls)
            {
                foreach (int type in new[] { HIDP_FEATURE, HIDP_INPUT })
                {
                    int count = type == HIDP_FEATURE ? c.Caps.NumberFeatureValueCaps : c.Caps.NumberInputValueCaps;
                    int len = type == HIDP_FEATURE ? c.Caps.FeatureReportByteLength : c.Caps.InputReportByteLength;
                    if (count == 0 || len == 0) continue;
                    using (var h = Open(c.Path, true))
                    using (var h0 = h.IsInvalid ? Open(c.Path, false) : null)
                    {
                        var handle = h.IsInvalid ? h0 : h;
                        if (handle == null || handle.IsInvalid) continue;
                        IntPtr pd;
                        if (!HidD_GetPreparsedData(handle, out pd)) continue;
                        try
                        {
                            var vc = new HIDP_VALUE_CAPS[count];
                            ushort n = (ushort)count;
                            if (HidP_GetValueCaps(type, vc, ref n, pd) != HIDP_OK) continue;
                            for (int i = 0; i < n; i++)
                            {
                                var v = vc[i];
                                bool battery = (v.UsagePage == 0x06 && v.Usage == 0x20) || (v.UsagePage == 0x85 && v.Usage == 0x66);
                                if (!battery || v.IsRange != 0) continue;
                                var buf = new byte[len];
                                buf[0] = v.ReportID;
                                bool ok = type == HIDP_FEATURE ? HidD_GetFeature(handle, buf, len) : HidD_GetInputReport(handle, buf, len);
                                if (!ok) continue;
                                uint value;
                                if (HidP_GetUsageValue(type, v.UsagePage, v.LinkCollection, v.Usage, out value, pd, buf, (uint)len) != HIDP_OK) continue;
                                int min = v.LogicalMin, max = v.LogicalMax > v.LogicalMin ? v.LogicalMax : 100;
                                int pct = (int)Math.Round(100.0 * ((int)value - min) / (max - min));
                                if (pct < 0 || pct > 100) continue;
                                return new DeviceReading { Id = "hid:" + d.Vid.ToString("X4") + d.Pid.ToString("X4"), Percent = pct, Source = "HID (padrão de bateria)" };
                            }
                        }
                        finally { HidD_FreePreparsedData(pd); }
                    }
                }
            }
            return null;
        }

        // ---------- PlayStation (USB): DualShock 4 e DualSense ----------
        static readonly HashSet<ushort> Ds4 = new HashSet<ushort> { 0x05C4, 0x09CC, 0x0BA0 };
        static readonly HashSet<ushort> DualSense = new HashSet<ushort> { 0x0CE6, 0x0DF2 };

        static DeviceReading Sony(Dev d)
        {
            bool ds4 = Ds4.Contains(d.Pid), ds = DualSense.Contains(d.Pid);
            if (!ds4 && !ds) return null;
            var c = d.Colls.FirstOrDefault(x => x.Caps.UsagePage == 0x01 && x.Caps.Usage == 0x05);
            if (c == null) return null;
            byte[] rep = ReadInput(c.Path, c.Caps.InputReportByteLength, 0x01);
            if (rep == null) return null;
            int level; bool charging, full = false;
            if (ds4)
            {
                if (rep.Length < 31) return null;
                byte b = rep[30];
                charging = (b & 0x10) != 0;
                level = Math.Min(100, (b & 0x0F) * (charging ? 9 : 10));
                if (charging && (b & 0x0F) >= 11) { level = 100; full = true; }
            }
            else
            {
                if (rep.Length < 54) return null;
                byte b = rep[53];
                int status = b >> 4;
                charging = status == 1;
                full = status == 2;
                level = full ? 100 : Math.Min(100, (b & 0x0F) * 10 + 5);
            }
            return new DeviceReading
            {
                Id = "sony:" + d.Pid.ToString("X4"),
                Name = ds ? "DualSense" : "DualShock 4",
                Kind = DeviceKind.Controle,
                Percent = level, Charging = charging, Full = full, Approximate = true,
                Source = "PlayStation (USB)",
            };
        }

        /// <summary>Lê um relatório de entrada (tenta direto; senão espera o próximo, por até 500 ms).</summary>
        static byte[] ReadInput(string path, int len, byte reportId)
        {
            using (var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var buf = new byte[len];
                buf[0] = reportId;
                if (HidD_GetInputReport(h, buf, len)) return buf;
                using (var fs = new FileStream(h, FileAccess.Read, len, true))
                {
                    var ar = fs.BeginRead(buf, 0, len, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(500)) return null;
                    int n = fs.EndRead(ar);
                    return n > 0 && buf[0] == reportId ? buf : null;
                }
            }
        }

        // ---------- Razer: relatório de 90 bytes, comando 0x07/0x80 (bateria) e 0x07/0x84 (carregando) ----------
        static DeviceReading Razer(Dev d)
        {
            foreach (var c in d.Colls.Where(x => x.Caps.FeatureReportByteLength == 91))
            {
                using (var h = Open(c.Path, true))
                {
                    if (h.IsInvalid) continue;
                    foreach (byte tid in new byte[] { 0x1F, 0x3F, 0xFF })
                    {
                        var bat = RazerQuery(h, tid, 0x80);
                        if (bat == null) continue;
                        var chg = RazerQuery(h, tid, 0x84);
                        int pct = (int)Math.Round(bat[9] * 100.0 / 255.0);
                        return new DeviceReading
                        {
                            Id = "razer:" + d.Pid.ToString("X4"),
                            Percent = pct,
                            Charging = chg != null && chg[9] == 1,
                            Source = "Razer (protocolo do fabricante)",
                        };
                    }
                }
            }
            return null;
        }

        /// <summary>Envia um pedido de leitura Razer e devolve a resposta (90 bytes) se for "sucesso".</summary>
        static byte[] RazerQuery(SafeFileHandle h, byte tid, byte cmd)
        {
            var rep = new byte[91]; // [0] = id do relatório (0), depois os 90 bytes
            rep[2] = tid;           // transaction id
            rep[6] = 0x02;          // tamanho dos dados
            rep[7] = 0x07;          // classe: energia
            rep[8] = cmd;           // 0x80 bateria, 0x84 carregando
            byte crc = 0;
            for (int i = 3; i < 89; i++) crc ^= rep[i];
            rep[89] = crc;
            if (!HidD_SetFeature(h, rep, rep.Length)) return null;
            Thread.Sleep(60);
            var resp = new byte[91];
            if (!HidD_GetFeature(h, resp, resp.Length)) return null;
            var payload = resp.Skip(1).ToArray();
            // status 0x02 = sucesso; precisa ecoar a mesma classe/comando
            if (payload[0] != 0x02 || payload[6] != 0x07 || payload[7] != cmd) return null;
            return payload;
        }
    }
}
