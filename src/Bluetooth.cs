using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace Wattcher
{
    internal enum DeviceKind { Mouse, Teclado, Fone, Controle, Caixa, Outro }

    internal sealed class DeviceReading
    {
        public string Id;
        public string Name;
        public DeviceKind Kind;
        public string Source;
        public int? Percent;
        public bool Approximate;
        public bool Charging;
        public bool Full;
        public string Detail;
        // só AirPods
        public int? Left, Right, Case;
        public bool LeftCharging, RightCharging, CaseCharging;
        public DateTime Updated = DateTime.Now;
    }

    /// <summary>Aparelhos Bluetooth LE pareados que têm o serviço padrão de bateria (0x180F).</summary>
    internal static class BleBattery
    {
        public static async Task<List<DeviceReading>> PollAsync()
        {
            var list = new List<DeviceReading>();
            var selector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
            var infos = await DeviceInformation.FindAllAsync(selector).AsTask();
            foreach (var info in infos)
            {
                try
                {
                    var r = await ReadOne(info.Id);
                    if (r != null) list.Add(r);
                }
                catch { }
            }
            return list;
        }

        static async Task<DeviceReading> ReadOne(string id)
        {
            using (var dev = await BluetoothLEDevice.FromIdAsync(id).AsTask())
            {
                if (dev == null || dev.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;
                var services = await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached).AsTask();
                if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0) return null;
                try
                {
                    var svc = services.Services[0];
                    var chars = await svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached).AsTask();
                    if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) return null;
                    var val = await chars.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask();
                    if (val.Status != GattCommunicationStatus.Success) return null;
                    var bytes = val.Value.Bytes();
                    if (bytes.Length == 0) return null;
                    var r = new DeviceReading();
                    r.Id = "bt:" + dev.BluetoothAddress.ToString("X12");
                    r.Name = string.IsNullOrEmpty(dev.Name) ? "Bluetooth" : dev.Name;
                    r.Kind = KindFromAppearance(dev.Appearance, r.Name);
                    r.Source = "Bluetooth (serviço de bateria)";
                    r.Percent = bytes[0];
                    return r;
                }
                finally
                {
                    foreach (var s in services.Services) s.Dispose();
                }
            }
        }

        static DeviceKind KindFromAppearance(BluetoothLEAppearance a, string name)
        {
            var guess = Kinds.FromName(name);
            if (guess != DeviceKind.Outro) return guess;
            if (a != null && a.Category == BluetoothLEAppearanceCategories.HumanInterfaceDevice)
            {
                if (a.SubCategory == BluetoothLEAppearanceSubcategories.Mouse) return DeviceKind.Mouse;
                if (a.SubCategory == BluetoothLEAppearanceSubcategories.Gamepad || a.SubCategory == BluetoothLEAppearanceSubcategories.Joystick) return DeviceKind.Controle;
                // teclados (Attack Shark incluso) costumam anunciar HID genérico
                return DeviceKind.Teclado;
            }
            return DeviceKind.Outro;
        }
    }

    /// <summary>
    /// AirPods: escuta os anúncios "proximity pairing" da Apple (o mesmo que o iPhone usa
    /// para mostrar a bateria ao abrir o estojo). Só aceita o modelo que está pareado no PC.
    /// </summary>
    internal sealed class AirPodsListener : IDisposable
    {
        const int MIN_RSSI = -85;
        readonly BluetoothLEAdvertisementWatcher _watcher;
        readonly HashSet<ushort> _models;
        readonly string _name;
        public event Action<DeviceReading> Reading;

        public AirPodsListener(HashSet<ushort> pairedModels, string name)
        {
            _models = pairedModels;
            _name = name;
            _watcher = new BluetoothLEAdvertisementWatcher();
            _watcher.ScanningMode = BluetoothLEScanningMode.Passive;
            _watcher.Received += OnReceived;
        }

        public void Start() { _watcher.Start(); }

        void OnReceived(BluetoothLEAdvertisementWatcher w, BluetoothLEAdvertisementReceivedEventArgs e)
        {
            if (e.RawSignalStrengthInDBm < MIN_RSSI) return;
            foreach (var md in e.Advertisement.ManufacturerData)
            {
                if (md.CompanyId != 0x004C) continue;
                var d = md.Data.Bytes();
                var r = Parse(d);
                if (r == null) continue;
                var h = Reading;
                if (h != null) h(r);
            }
        }

        DeviceReading Parse(byte[] d)
        {
            if (d.Length < 9 || d[0] != 0x07 || d[1] != 0x19) return null;
            ushort model = (ushort)(d[3] | (d[4] << 8));
            if (_models.Count > 0 && !_models.Contains(model)) return null;

            bool flip = (d[5] & 0x20) == 0;
            int a = d[6] >> 4, b = d[6] & 0x0F;
            int left = flip ? a : b, right = flip ? b : a;
            int box = d[7] & 0x0F;
            int chg = d[7] >> 4;

            var r = new DeviceReading();
            r.Id = "airpods";
            r.Name = _name;
            r.Kind = DeviceKind.Fone;
            r.Source = "Anúncio Bluetooth da Apple";
            r.Approximate = true;
            r.Left = Level(left);
            r.Right = Level(right);
            r.Case = Level(box);
            r.LeftCharging = (chg & (flip ? 0x2 : 0x1)) != 0;
            r.RightCharging = (chg & (flip ? 0x1 : 0x2)) != 0;
            r.CaseCharging = (chg & 0x4) != 0;

            // número principal: o fone mais descarregado que estiver fora do estojo/carregando ou não
            var buds = new List<int>();
            if (r.Left.HasValue) buds.Add(r.Left.Value);
            if (r.Right.HasValue) buds.Add(r.Right.Value);
            if (buds.Count == 0) return null;
            r.Percent = buds.Min();
            r.Charging = (r.Left == null || r.LeftCharging) && (r.Right == null || r.RightCharging);
            return r;
        }

        static int? Level(int nibble)
        {
            if (nibble <= 10) return Math.Min(100, nibble * 10 == 0 ? 5 : nibble * 10);
            return null; // 15 = sem leitura
        }

        public void Dispose()
        {
            try { _watcher.Stop(); } catch { }
        }
    }
}
