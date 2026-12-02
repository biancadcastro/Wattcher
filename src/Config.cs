using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wattcher
{
    /// <summary>Opções escolhidas no menu, guardadas em %APPDATA%\Wattcher\config.txt.</summary>
    internal sealed class Config
    {
        public bool Widget = true;   // mostrar o widget dentro da barra de tarefas
        public bool Tray = false;    // mostrar também as pilhas na bandeja
        public HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // nomes de aparelhos escondidos

        static string FilePath
        {
            get
            {
                return Path.Combine(AppInfo.DataDir, "config.txt");
            }
        }

        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    var k = line.Substring(0, eq).Trim();
                    var v = line.Substring(eq + 1).Trim();
                    if (k == "widget") c.Widget = v == "1";
                    else if (k == "bandeja") c.Tray = v == "1";
                    else if (k == "escondidos")
                        foreach (var n in v.Split('|').Where(n => n.Length > 0)) c.Hidden.Add(n);
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new[] {
                    "widget=" + (Widget ? "1" : "0"),
                    "bandeja=" + (Tray ? "1" : "0"),
                    "escondidos=" + string.Join("|", Hidden),
                });
            }
            catch { }
        }
    }
}
