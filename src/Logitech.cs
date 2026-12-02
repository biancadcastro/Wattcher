using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Wattcher
{
    /// <summary>
    /// Lê a bateria de aparelhos Logitech ligados a um receptor (LIGHTSPEED/Unifying/Bolt)
    /// pelo protocolo HID++ 2.0. Convive com o G HUB: só filtramos as respostas que levam
    /// o nosso "software id".
    /// </summary>
    internal sealed class LogitechReceiver : IDisposable
    {
        const byte LONG = 0x11;
        const byte SW_ID = 0x0B;
        const int TIMEOUT_MS = 600;

        readonly string _path;
        readonly SafeFileHandle _handle;
        readonly FileStream _stream;
        readonly int _inLen, _outLen;
        readonly BlockingCollection<byte[]> _inbox = new BlockingCollection<byte[]>();
        readonly Thread _reader;
        volatile bool _closed;

        // índice de cada recurso já descoberto, por aparelho
        readonly Dictionary<int, Dictionary<ushort, byte>> _features = new Dictionary<int, Dictionary<ushort, byte>>();
        readonly Dictionary<int, string> _names = new Dictionary<int, string>();

        public string Path { get { return _path; } }

        LogitechReceiver(string path, SafeFileHandle h, int inLen, int outLen)
        {
            _path = path;
            _handle = h;
            _inLen = inLen;
            _outLen = outLen;
            _stream = new FileStream(h, FileAccess.ReadWrite, Math.Max(inLen, outLen), true);
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "hidpp-reader" };
            _reader.Start();
        }

        /// <summary>Acha a coleção HID++ "longa" (FF00/0002) de cada receptor Logitech presente.</summary>
        public static List<LogitechReceiver> OpenAll()
        {
            var list = new List<LogitechReceiver>();
            foreach (var path in Native.ListHidPaths())
            {
                if (path.IndexOf("vid_046d", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                    Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING,
                    Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                if (h.IsInvalid) continue;
                Native.HIDP_CAPS caps;
                if (Native.TryGetCaps(h, out caps) && caps.UsagePage == 0xFF00 && caps.Usage == 0x0002 && caps.OutputReportByteLength >= 20)
                {
                    list.Add(new LogitechReceiver(path, h, caps.InputReportByteLength, caps.OutputReportByteLength));
                }
                else h.Dispose();
            }
            return list;
        }

        void ReadLoop()
        {
            var buf = new byte[_inLen];
            while (!_closed)
            {
                int n;
                try { n = _stream.Read(buf, 0, buf.Length); }
                catch (Exception ex) { if (_closed) return; Log.Write("hid leitura: " + ex.Message); Thread.Sleep(500); continue; }
                if (n <= 0) { Thread.Sleep(100); continue; }
                var copy = new byte[n];
                Array.Copy(buf, copy, n);
                _inbox.Add(copy);
            }
        }

        /// <summary>Envia uma requisição HID++ 2.0 e devolve os 16 bytes de parâmetros da resposta, ou null.</summary>
        byte[] Request(int dev, byte feature, int fn, params byte[] args)
        {
            byte[] dummy;
            while (_inbox.TryTake(out dummy)) { }

            var msg = new byte[_outLen];
            msg[0] = LONG;
            msg[1] = (byte)dev;
            msg[2] = feature;
            msg[3] = (byte)((fn << 4) | SW_ID);
            if (args != null) Array.Copy(args, 0, msg, 4, Math.Min(args.Length, 16));
            try { _stream.Write(msg, 0, msg.Length); _stream.Flush(); }
            catch (Exception ex) { Log.Write("hid escrita: " + ex.Message); return null; }

            var deadline = DateTime.UtcNow.AddMilliseconds(TIMEOUT_MS);
            while (true)
            {
                int left = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0) return null;
                byte[] r;
                if (!_inbox.TryTake(out r, left)) return null;
                if (r.Length < 7 || r[1] != (byte)dev) continue;
                // erro HID++ 2.0: 11 dev FF feat fn|sw code
                if (r[2] == 0xFF && r[3] == feature && r[4] == msg[3]) return null;
                // erro HID++ 1.0 (aparelho desligado / fora do receptor)
                if (r[2] == 0x8F && r[3] == feature) return null;
                if (r[0] == LONG && r[2] == feature && r[3] == msg[3])
                {
                    var p = new byte[16];
                    Array.Copy(r, 4, p, 0, Math.Min(16, r.Length - 4));
                    return p;
                }
            }
        }

        /// <summary>Índice do recurso no aparelho (0 = não tem). null = aparelho não respondeu.</summary>
        byte? FeatureIndex(int dev, ushort feature)
        {
            Dictionary<ushort, byte> map;
            if (!_features.TryGetValue(dev, out map)) { map = new Dictionary<ushort, byte>(); _features[dev] = map; }
            byte idx;
            if (map.TryGetValue(feature, out idx)) return idx;
            var p = Request(dev, 0x00, 0, (byte)(feature >> 8), (byte)feature);
            if (p == null) return null;
            map[feature] = p[0];
            return p[0];
        }

        string DeviceName(int dev)
        {
            string name;
            if (_names.TryGetValue(dev, out name)) return name;
            var idx = FeatureIndex(dev, 0x0005);
            if (idx == null || idx.Value == 0) return null;
            var p = Request(dev, idx.Value, 0);
            if (p == null) return null;
            int len = p[0];
            var sb = new StringBuilder();
            while (sb.Length < len)
            {
                var chunk = Request(dev, idx.Value, 1, (byte)sb.Length);
                if (chunk == null) return null;
                int before = sb.Length;
                for (int i = 0; i < 16 && sb.Length < len; i++) sb.Append((char)chunk[i]);
                if (sb.Length == before) break;
            }
            name = sb.ToString().TrimEnd('\0', ' ');
            _names[dev] = name;
            return name;
        }

        /// <summary>Canais (1 a 6) onde já respondeu um aparelho; dá para consultar só eles, rápido.</summary>
        public readonly HashSet<int> Known = new HashSet<int>();

        public string IdFor(int dev) { return "logi:" + _path + "#" + dev; }

        /// <summary>Consulta os aparelhos do receptor: todos os canais, ou só os já conhecidos.</summary>
        public List<DeviceReading> Poll(bool onlyKnown = false)
        {
            var list = new List<DeviceReading>();
            for (int dev = 1; dev <= 6; dev++)
            {
                if (onlyKnown && !Known.Contains(dev)) continue;
                var r = ReadBattery(dev);
                if (r != null) { list.Add(r); Known.Add(dev); }
            }
            return list;
        }

        DeviceReading ReadBattery(int dev)
        {
            var unified = FeatureIndex(dev, 0x1004);
            if (unified == null) return null; // nada nesse canal, ou aparelho dormindo
            var reading = new DeviceReading();
            reading.Id = IdFor(dev);
            reading.Name = DeviceName(dev) ?? "Logitech";
            reading.Kind = DeviceKind.Mouse;
            reading.Source = "Logitech HID++";

            if (unified.Value != 0)
            {
                var caps = Request(dev, unified.Value, 0);
                var st = Request(dev, unified.Value, 1);
                if (st == null) return null;
                bool hasPercent = caps != null && (caps[1] & 0x02) != 0;
                int level = st[1];
                reading.Percent = hasPercent ? st[0]
                    : (level & 8) != 0 ? 90 : (level & 4) != 0 ? 50 : (level & 2) != 0 ? 20 : (level & 1) != 0 ? 5 : st[0];
                reading.Approximate = !hasPercent;
                reading.Charging = st[2] == 1 || st[2] == 2;
                reading.Full = st[2] == 3;
                return reading;
            }

            var status = FeatureIndex(dev, 0x1000);
            if (status != null && status.Value != 0)
            {
                var st = Request(dev, status.Value, 0);
                if (st == null) return null;
                reading.Percent = st[0];
                reading.Charging = st[2] >= 1 && st[2] <= 2;
                reading.Full = st[2] == 3;
                return reading;
            }

            var voltage = FeatureIndex(dev, 0x1001);
            if (voltage != null && voltage.Value != 0)
            {
                var st = Request(dev, voltage.Value, 0);
                if (st == null) return null;
                int mv = (st[0] << 8) | st[1];
                reading.Percent = VoltageToPercent(mv);
                reading.Approximate = true;
                reading.Charging = (st[2] & 0x80) != 0;
                reading.Detail = mv + " mV";
                return reading;
            }
            return null;
        }

        static readonly int[,] Curve = {
            {4186,100},{4067,90},{3989,80},{3922,70},{3859,60},{3811,50},
            {3778,40},{3751,30},{3717,20},{3671,10},{3646,5},{3579,2},{3500,0}
        };

        static int VoltageToPercent(int mv)
        {
            if (mv >= Curve[0, 0]) return 100;
            for (int i = 1; i < Curve.GetLength(0); i++)
            {
                if (mv >= Curve[i, 0])
                {
                    double t = (double)(mv - Curve[i, 0]) / (Curve[i - 1, 0] - Curve[i, 0]);
                    return (int)Math.Round(Curve[i, 1] + t * (Curve[i - 1, 1] - Curve[i, 1]));
                }
            }
            return 0;
        }

        public void Dispose()
        {
            _closed = true;
            try { _stream.Dispose(); } catch { }
            try { _handle.Dispose(); } catch { }
        }
    }
}
