using System;
using System.Linq;
using System.Threading;
using Windows.Devices.Bluetooth.Advertisement;

namespace Wattcher
{
    /// <summary>Programa de console para conferir as leituras sem a interface.</summary>
    internal static class Teste
    {
        static void Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.WriteLine("== Bluetooth LE ==");
            try
            {
                foreach (var r in BleBattery.PollAsync().Result) Print(r);
            }
            catch (Exception ex) { Console.WriteLine("erro: " + ex.Message); }

            Console.WriteLine("== Logitech ==");
            foreach (var rx in LogitechReceiver.OpenAll())
            {
                Console.WriteLine("receptor: " + rx.Path);
                foreach (var r in rx.Poll()) Print(r);
                rx.Dispose();
            }

            Console.WriteLine("== Bluetooth (Windows: clássico e LE) ==");
            try { foreach (var r in BluetoothPnp.Poll()) Print(r); }
            catch (Exception ex) { Console.WriteLine("erro: " + ex.Message); }

            Console.WriteLine("== Controles de jogo ==");
            try { Gamepads.Start(); Thread.Sleep(1500); foreach (var r in Gamepads.Poll()) Print(r); }
            catch (Exception ex) { Console.WriteLine("erro: " + ex.Message); }

            Console.WriteLine("== HID (padrão, PlayStation, Razer) ==");
            try { foreach (var r in HidBattery.Poll()) Print(r); }
            catch (Exception ex) { Console.WriteLine("erro: " + ex.Message); }

            Console.WriteLine("== AirPods (15 s) ==");
            string name;
            var models = ApplePaired.Models(out name);
            Console.WriteLine("pareados: " + string.Join(", ", models.Select(m => m.ToString("X4"))) + " (" + name + ")");

            var raw = new BluetoothLEAdvertisementWatcher();
            raw.ScanningMode = BluetoothLEScanningMode.Passive;
            raw.Received += (w, e) =>
            {
                foreach (var md in e.Advertisement.ManufacturerData)
                {
                    if (md.CompanyId != 0x004C) continue;
                    var d = md.Data.Bytes();
                    if (d.Length > 1 && d[0] == 0x07)
                        Console.WriteLine("  bruto rssi=" + e.RawSignalStrengthInDBm + " " + BitConverter.ToString(d));
                }
            };
            raw.Start();

            var ap = new AirPodsListener(models, name);
            ap.Reading += Print;
            ap.Start();
            Thread.Sleep(15000);
            ap.Dispose();
            raw.Stop();
        }

        static void Print(DeviceReading r)
        {
            Console.WriteLine(string.Format("  {0} [{1}] {2}%{3}{4}{5}  ({6})",
                r.Name, r.Kind, r.Percent, r.Approximate ? " aprox." : "", r.Charging ? " carregando" : "",
                r.Left.HasValue || r.Right.HasValue ? string.Format("  E={0} D={1} estojo={2} chg={3}{4}{5}", r.Left, r.Right, r.Case,
                    r.LeftCharging ? "E" : "-", r.RightCharging ? "D" : "-", r.CaseCharging ? "C" : "-") : "",
                r.Source + (r.Detail != null ? ", " + r.Detail : "")));
        }
    }
}
