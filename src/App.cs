using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Wattcher
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            TrayApp.TestWarning = args.Contains("--testar-aviso");
            bool first;
            using (var mutex = new Mutex(true, @"Local\Wattcher", out first))
            {
                if (!first) return;
                AppInfo.MigrateOldData();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp());
            }
        }
    }

    /// <summary>Wattcher: bateria dos periféricos na barra de tarefas, atualizada a cada minuto.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = AppInfo.Name;
        const string OldRunName = "RedHorn Baterias";
        static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(60);
        static readonly TimeSpan AirPodsStale = TimeSpan.FromMinutes(3);
        static readonly TimeSpan QuickEvery = TimeSpan.FromSeconds(15); // enquanto o mouse dorme

        sealed class Entry
        {
            public NotifyIcon Icon;
            public DeviceReading Reading;
            public DateTime LastSeen;
            public bool Stale;
            public string Drawn; // assinatura do que está desenhado, para não redesenhar à toa
            public int Warned = 100; // menor faixa já avisada (20 ou 10); 100 = nada avisado
        }

        // avisos de bateria baixa: um em 20% e outro em 10%; volta a avisar depois de carregar
        static readonly int[] WarnAt = { 20, 10 };
        const int WarnReset = 30;

        public static bool TestWarning;
        readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        readonly List<string> _order = new List<string>();
        readonly SynchronizationContext _ui;
        readonly System.Windows.Forms.Timer _timer;
        readonly Painel _painel;
        readonly ContextMenuStrip _menu;
        readonly ToolStripMenuItem _autostart, _devicesMenu, _widgetItem, _trayItem;
        readonly Config _cfg = Config.Load();
        TaskbarWidget _widget;
        List<LogitechReceiver> _receivers;
        AirPodsListener _airpods;
        int _polling;
        bool _loadingCache;
        readonly System.Windows.Forms.Timer _quick;

        public TrayApp()
        {
            _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            MigrateAutostart();
            _painel = new Painel(PanelItems, PollNow);

            _menu = FluentMenu.Create();
            _menu.Items.Add(FluentMenu.Item("Abrir painel", "\uE8A7", (s, e) => ShowPanel()));
            _menu.Items.Add(FluentMenu.Item("Atualizar agora", "\uE72C", (s, e) => PollNow()));
            _menu.Items.Add(new ToolStripSeparator());
            _devicesMenu = FluentMenu.Item("Aparelhos visíveis", "\uE7F4", null);
            _devicesMenu.DropDownItems.Add(new ToolStripMenuItem("(procurando…)") { Enabled = false });
            _menu.Items.Add(_devicesMenu);
            _widgetItem = FluentMenu.Item("Mostrar na barra de tarefas", "\uE75B", (s, e) => { _cfg.Widget = !_cfg.Widget; _cfg.Save(); ApplyLayout(); });
            _trayItem = FluentMenu.Item("Mostrar pilhas na bandeja", "\uE83F", (s, e) => { _cfg.Tray = !_cfg.Tray; _cfg.Save(); ApplyLayout(); });
            _menu.Items.Add(_widgetItem);
            _menu.Items.Add(_trayItem);
            _menu.Items.Add(new ToolStripSeparator());
            _autostart = FluentMenu.Item("Iniciar com o Windows", "\uE7E8", (s, e) => ToggleAutostart());
            _autostart.Checked = AutostartEnabled();
            _menu.Items.Add(_autostart);
            _menu.Items.Add(FluentMenu.Item("Sair", "\uE711", (s, e) => ExitThread()));
            _menu.Opening += (s, e) => FillMenu();

            SystemEvents.UserPreferenceChanged += OnThemeChanged;
            SystemEvents.PowerModeChanged += OnPowerChanged;

            LoadCache();
            ApplyLayout();
            StartAirPods();
            try { Gamepads.Start(); } catch { }
            _timer = new System.Windows.Forms.Timer { Interval = (int)PollEvery.TotalMilliseconds };
            _timer.Tick += (s, e) => PollNow();
            _timer.Start();
            _quick = new System.Windows.Forms.Timer { Interval = (int)QuickEvery.TotalMilliseconds };
            _quick.Tick += (s, e) => QuickLogitech();
            _quick.Start();
            PollNow();
        }

        // ---------- leitura ----------

        void PollNow()
        {
            if (Interlocked.Exchange(ref _polling, 1) == 1) return;
            Task.Factory.StartNew(() =>
            {
                var found = new List<DeviceReading>();
                // fontes que responderam nesta rodada (as outras não marcam aparelhos como "sem sinal")
                var ok = new HashSet<string>();
                Action<string, Func<IEnumerable<DeviceReading>>> source = (prefix, read) =>
                {
                    try
                    {
                        foreach (var r in read())
                            if (!found.Any(f => f.Id == r.Id)) found.Add(r); // a primeira fonte vence (a mais precisa vem antes)
                        ok.Add(prefix);
                    }
                    catch (Exception ex) { Log.Write(prefix + " " + ex.GetBaseException().Message); }
                };
                source("logi:", () => { try { return PollLogitech(); } catch { ResetReceivers(); throw; } });
                source("bt:", () => BleBattery.PollAsync().Result);      // GATT: leitura ao vivo
                source("bt:", BluetoothPnp.Poll);                         // o que o Windows já sabe (clássico e LE)
                source("pad:", Gamepads.Poll);
                source("hid:", HidBattery.Poll);
                ok.Add("sony:"); ok.Add("razer:");
                Log.Write("leitura: " + string.Join(", ", found.Select(r => r.Name + " " + r.Percent + "%")) + " | receptores: " + (_receivers == null ? 0 : _receivers.Count));
                _ui.Post(_ => { ApplyPoll(found, ok); Interlocked.Exchange(ref _polling, 0); }, null);
            }, TaskCreationOptions.LongRunning);
        }

        List<DeviceReading> PollLogitech(bool onlyKnown = false)
        {
            if (_receivers == null || _receivers.Count == 0)
            {
                _receivers = LogitechReceiver.OpenAll();
                // canais lembrados da última vez (o mouse pode estar dormindo agora)
                foreach (var rx in _receivers)
                    for (int d = 1; d <= 6; d++)
                        if (_entries.ContainsKey(rx.IdFor(d))) rx.Known.Add(d);
            }
            var list = new List<DeviceReading>();
            foreach (var rx in _receivers) list.AddRange(rx.Poll(onlyKnown));
            return list;
        }

        /// <summary>Consulta rápida só dos canais conhecidos, enquanto algum Logitech está sem resposta.</summary>
        void QuickLogitech()
        {
            bool waiting = _entries.Any(kv => kv.Key.StartsWith("logi:") && kv.Value.Stale);
            if (!waiting || Interlocked.Exchange(ref _polling, 1) == 1) return;
            Task.Factory.StartNew(() =>
            {
                var found = new List<DeviceReading>();
                try { found.AddRange(PollLogitech(true)); } catch { ResetReceivers(); }
                _ui.Post(_ => { foreach (var r in found) Update(r); SaveCache(); Interlocked.Exchange(ref _polling, 0); }, null);
            }, TaskCreationOptions.LongRunning);
        }

        // ---------- últimas leituras (para abrir já mostrando algo) ----------

        static string CachePath
        {
            get { return System.IO.Path.Combine(AppInfo.DataDir, "ultimas.txt"); }
        }

        void SaveCache()
        {
            try
            {
                var lines = _order.Select(id => _entries[id]).Select(e => string.Join("\t", new[] {
                    e.Reading.Id, e.Reading.Name, ((int)e.Reading.Kind).ToString(), e.Reading.Percent.HasValue ? e.Reading.Percent.Value.ToString() : "",
                    e.LastSeen.ToString("o"), N(e.Reading.Left), N(e.Reading.Right), N(e.Reading.Case) }));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CachePath));
                System.IO.File.WriteAllLines(CachePath, lines.ToArray());
            }
            catch { }
        }

        static string N(int? v) { return v.HasValue ? v.Value.ToString() : ""; }
        static int? P2(string s) { int v; return int.TryParse(s, out v) ? (int?)v : null; }

        void LoadCache()
        {
            try
            {
                if (!System.IO.File.Exists(CachePath)) return;
                _loadingCache = true;
                foreach (var line in System.IO.File.ReadAllLines(CachePath))
                {
                    var f = line.Split('\t');
                    if (f.Length < 8 || f[0].StartsWith("ble:")) continue;
                    var r = new DeviceReading { Id = f[0], Name = f[1], Kind = (DeviceKind)int.Parse(f[2]), Percent = P2(f[3]),
                        Left = P2(f[5]), Right = P2(f[6]), Case = P2(f[7]), Source = "última leitura salva", Approximate = f[0] == "airpods" };
                    Update(r);
                    var en = _entries[r.Id];
                    en.LastSeen = DateTime.Parse(f[4], null, System.Globalization.DateTimeStyles.RoundtripKind);
                    en.Stale = true;
                    // não repetir o aviso que já foi dado antes de fechar; o de 10% ainda vale se estava em 20%
                    int lv = r.Percent ?? 100;
                    en.Warned = lv <= 10 ? 10 : lv <= 20 ? 20 : 100;
                    Redraw(en);
                }
            }
            catch { }
            finally { _loadingCache = false; }
        }

        void ResetReceivers()
        {
            if (_receivers != null) foreach (var r in _receivers) r.Dispose();
            _receivers = null;
        }

        void StartAirPods()
        {
            try
            {
                string name;
                var models = ApplePaired.Models(out name);
                if (models.Count == 0) return; // nenhum AirPods pareado
                _airpods = new AirPodsListener(models, name);
                _airpods.Reading += r => _ui.Post(_ => Update(r), null);
                _airpods.Start();
            }
            catch { _airpods = null; }
        }

        void ApplyPoll(List<DeviceReading> found, HashSet<string> ok)
        {
            var seen = new HashSet<string>();
            foreach (var r in found) { Update(r); seen.Add(r.Id); }
            foreach (var kv in _entries)
            {
                var id = kv.Key;
                var en = kv.Value;
                int colon = id.IndexOf(':');
                bool polled = colon > 0 && ok.Contains(id.Substring(0, colon + 1)) && (ok.Contains("hid:") || !(id.StartsWith("sony:") || id.StartsWith("razer:")));
                if (id == "airpods") en.Stale = DateTime.Now - en.LastSeen > AirPodsStale;
                else if (!polled && !seen.Contains(id) && en.Reading.Source == "última leitura salva") en.Stale = true;
                else if (polled && !seen.Contains(id)) en.Stale = true;
                Redraw(en);
            }
            RefreshWidget();
            if (!_loadingCache) SaveCache();
            if (_painel.Visible) _painel.Invalidate();
        }

        void Update(DeviceReading r)
        {
            Entry en;
            if (!_entries.TryGetValue(r.Id, out en))
            {
                en = new Entry();
                en.Icon = new NotifyIcon { ContextMenuStrip = _menu };
                en.Icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowPanel(); };
                _entries[r.Id] = en;
                _order.Add(r.Id);
            }
            en.Reading = r;
            en.LastSeen = DateTime.Now;
            en.Stale = false;
            Redraw(en);
            ApplyVisibility(en);
            RefreshWidget();
            if (!_loadingCache) CheckLow(en);
            if (TestWarning)
            {
                TestWarning = false;
                Notify(en, "Bateria baixa", r.Name + " está com 18%. Hora de carregar. (teste)");
            }
            if (_painel.Visible) _painel.Invalidate();
        }

        // ---------- aviso de bateria baixa ----------

        /// <summary>Carga que conta para o aviso: ignora o que está carregando (no AirPods, cada fone separado).</summary>
        static int? LowLevel(DeviceReading r)
        {
            if (r.Kind == DeviceKind.Fone && (r.Left.HasValue || r.Right.HasValue))
            {
                int? min = null;
                if (r.Left.HasValue && !r.LeftCharging) min = r.Left;
                if (r.Right.HasValue && !r.RightCharging && (min == null || r.Right < min)) min = r.Right;
                return min;
            }
            if (r.Charging || r.Full) return null;
            return r.Percent;
        }

        void CheckLow(Entry en)
        {
            var r = en.Reading;
            int? level = LowLevel(r);
            if (level == null || level.Value >= WarnReset) { en.Warned = 100; return; }
            foreach (var t in WarnAt.OrderBy(x => x))
            {
                if (level.Value <= t && t < en.Warned)
                {
                    en.Warned = t;
                    string title = t <= 10 ? "Bateria acabando" : "Bateria baixa";
                    string text = string.Format("{0} está com {1}%. Hora de carregar.", r.Name, level.Value);
                    Notify(en, title, text);
                    return;
                }
            }
        }

        // ---------- onde aparece: widget na barra e/ou pilhas na bandeja ----------

        bool WidgetOn { get { return _widget != null && _widget.Attached; } }

        void ApplyLayout()
        {
            if (_cfg.Widget && _widget == null)
            {
                _widget = new TaskbarWidget(WidgetItems, ShowPanel, ShowMenuAbove);
                if (!_widget.Start()) { _widget.Dispose(); _widget = null; }
            }
            else if (!_cfg.Widget && _widget != null)
            {
                _widget.Dispose();
                _widget = null;
            }
            foreach (var en in _entries.Values) ApplyVisibility(en);
            RefreshWidget();
        }

        /// <summary>Pilha na bandeja: quando foi pedido, ou quando o widget não conseguiu entrar na barra.</summary>
        void ApplyVisibility(Entry en)
        {
            bool tray = (_cfg.Tray || !WidgetOn) && !_cfg.Hidden.Contains(en.Reading.Name);
            if (en.Icon.Visible != tray) en.Icon.Visible = tray;
        }

        void RefreshWidget()
        {
            if (_widget != null) _widget.Refresh(false);
        }

        List<PanelItem> WidgetItems()
        {
            return PanelItems().Where(i => !_cfg.Hidden.Contains(i.Reading.Name)).ToList();
        }

        void FillMenu()
        {
            _widgetItem.Checked = _cfg.Widget;
            _trayItem.Checked = _cfg.Tray;
            _autostart.Checked = AutostartEnabled();
            _devicesMenu.DropDownItems.Clear();
            var readings = _order.Select(id => _entries[id].Reading).OrderBy(r => (int)r.Kind).ToList();
            if (readings.Count == 0)
                _devicesMenu.DropDownItems.Add(new ToolStripMenuItem("(procurando…)") { Enabled = false });
            foreach (var r in readings)
            {
                var name = r.Name;
                var it = FluentMenu.Item(name, Theme.Glyph(r.Kind), (s, e) =>
                {
                    if (!_cfg.Hidden.Remove(name)) _cfg.Hidden.Add(name);
                    _cfg.Save();
                    ApplyLayout();
                });
                it.Checked = !_cfg.Hidden.Contains(name);
                _devicesMenu.DropDownItems.Add(it);
            }
        }

        /// <summary>Notificação do Windows. Se a pilha está escondida, ela aparece só enquanto dura o aviso.</summary>
        void Notify(Entry en, string title, string text)
        {
            bool wasVisible = en.Icon.Visible;
            en.Icon.Visible = true;
            en.Icon.ShowBalloonTip(10000, title, text, ToolTipIcon.Warning);
            if (!wasVisible)
            {
                var t = new System.Windows.Forms.Timer { Interval = 15000 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); ApplyVisibility(en); };
                t.Start();
            }
        }

        // ---------- desenho ----------

        void Redraw(Entry en)
        {
            var r = en.Reading;
            bool light = Theme.LightTaskbar();
            int size = SystemInformation.SmallIconSize.Width;
            string sig = string.Format("{0}|{1}|{2}|{3}|{4}", r.Percent, r.Charging, en.Stale, light, size);
            if (sig != en.Drawn)
            {
                var old = en.Icon.Icon;
                en.Icon.Icon = TrayIcons.Make(size, r.Kind, r.Percent, r.Charging, en.Stale, light);
                if (old != null) old.Dispose();
                en.Drawn = sig;
            }
            en.Icon.Text = Tooltip(en);
        }

        static string Tooltip(Entry en)
        {
            var r = en.Reading;
            string t;
            if (r.Kind == DeviceKind.Fone && (r.Left.HasValue || r.Right.HasValue))
                t = string.Format("{0}: E {1} · D {2}{3}", r.Name, P(r.Left), P(r.Right), r.Case.HasValue ? " · Estojo " + P(r.Case) : "");
            else
                t = string.Format("{0}: {1}{2}", r.Name, P(r.Percent), r.Charging ? " (carregando)" : "");
            if (en.Stale) t += " · sem sinal";
            return t.Length > 63 ? t.Substring(0, 62) + "…" : t;
        }

        static string P(int? v) { return v.HasValue ? v.Value + "%" : "—"; }

        List<PanelItem> PanelItems()
        {
            return _order.Select(id => _entries[id])
                .OrderBy(e => (int)e.Reading.Kind)
                .Select(e => new PanelItem { Reading = e.Reading, LastSeen = e.LastSeen, Stale = e.Stale })
                .ToList();
        }

        /// <summary>Menu do widget: sempre para cima, acima da barra de tarefas.</summary>
        void ShowMenuAbove(Point p)
        {
            int top = Painel.TaskbarTop(p);
            _menu.Show(new Point(p.X, Math.Min(p.Y, top - 4)), ToolStripDropDownDirection.AboveLeft);
        }

        void ShowPanel()
        {
            if (_painel.Visible) { _painel.Hide(); return; }
            _painel.ShowNear(Cursor.Position);
        }

        void OnThemeChanged(object s, UserPreferenceChangedEventArgs e)
        {
            _ui.Post(_ => { foreach (var en in _entries.Values) Redraw(en); RefreshWidget(); }, null);
        }

        void OnPowerChanged(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            _ui.Post(_ =>
            {
                ResetReceivers();
                if (_airpods != null) { _airpods.Dispose(); _airpods = null; }
                StartAirPods();
                PollNow();
            }, null);
        }

        // ---------- iniciar com o Windows ----------

        /// <summary>Se o app antigo ("RedHorn Baterias") iniciava com o Windows, passa a iniciar o Wattcher.</summary>
        static void MigrateAutostart()
        {
            if (AppInfo.IsPackaged) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k.GetValue(OldRunName) == null) return;
                    k.DeleteValue(OldRunName, false);
                    k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                }
            }
            catch { }
        }

        // Instalado pela Microsoft Store (MSIX), o Windows ignora a chave Run: o pacote usa a
        // "tarefa de inicialização" declarada no AppxManifest (id WattcherStartup).
        const string StartupTaskId = "WattcherStartup";

        static bool AutostartEnabled()
        {
            if (AppInfo.IsPackaged)
            {
                try
                {
                    var task = Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId).AsTask().Result;
                    var st = task.State;
                    return st == Windows.ApplicationModel.StartupTaskState.Enabled || st == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
                }
                catch { return false; }
            }
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(RunName) != null;
        }

        void ToggleAutostart()
        {
            if (AppInfo.IsPackaged)
            {
                try
                {
                    var task = Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId).AsTask().Result;
                    if (AutostartEnabled()) task.Disable();
                    else
                    {
                        var st = task.RequestEnableAsync().AsTask().Result;
                        if (st == Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                            MessageBox.Show("O início automático do Wattcher foi desligado nas Configurações do Windows (Aplicativos > Inicialização). Ligue por lá para ativar.",
                                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
                catch (Exception ex) { Log.Write("startup task: " + ex.GetBaseException().Message); }
                _autostart.Checked = AutostartEnabled();
                return;
            }
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (AutostartEnabled()) k.DeleteValue(RunName, false);
                else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
            }
            _autostart.Checked = AutostartEnabled();
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.UserPreferenceChanged -= OnThemeChanged;
            SystemEvents.PowerModeChanged -= OnPowerChanged;
            _timer.Stop();
            _quick.Stop();
            SaveCache();
            if (_widget != null) _widget.Dispose();
            foreach (var en in _entries.Values) { en.Icon.Visible = false; en.Icon.Dispose(); }
            if (_airpods != null) _airpods.Dispose();
            ResetReceivers();
            base.ExitThreadCore();
        }
    }
}
