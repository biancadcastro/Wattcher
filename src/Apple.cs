using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Text.RegularExpressions;

namespace Wattcher
{
    /// <summary>Descobre quais fones da Apple (AirPods e Beats: modelo e nome) estão pareados neste PC.</summary>
    internal static class ApplePaired
    {
        public static HashSet<ushort> Models(out string name)
        {
            var models = new HashSet<ushort>();
            name = null;
            var re = new Regex(@"VID&0001004C_PID&([0-9A-F]{4})", RegexOptions.IgnoreCase);
            using (var q = new ManagementObjectSearcher("SELECT DeviceID, Name FROM Win32_PnPEntity WHERE DeviceID LIKE 'BTHENUM%'"))
            {
                foreach (ManagementObject o in q.Get())
                {
                    var id = (string)o["DeviceID"] ?? "";
                    var m = re.Match(id);
                    if (m.Success) models.Add(ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber));
                    if (name == null && id.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase))
                    {
                        var n = (string)o["Name"];
                        if (n != null && Regex.IsMatch(n, "AirPods|Beats|Powerbeats", RegexOptions.IgnoreCase)) name = n;
                    }
                }
            }
            if (name == null) name = "AirPods";
            return models;
        }
    }
}
