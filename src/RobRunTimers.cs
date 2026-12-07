// Rob Run Timers - tiny voice-started timers for games.
// Free to use and share. No network, no installs, no admin rights.
// Speech is recognized on this PC by the recognizer built into Windows. Nothing is recorded or sent anywhere.
// Build: see build.ps1 (uses the C# compiler that ships with Windows).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Rob Run Timers")]
[assembly: AssemblyDescription("Voice-started game timers. Offline. Free.")]
[assembly: AssemblyProduct("Rob Run Timers")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace RobRunTimers
{
    class TimerDef
    {
        public string Name = "Timer";
        public double Minutes = 30;
        public Color Color = Color.FromArgb(74, 222, 128);
        public string Say = "";
        public string Hotkey = "";
        public List<string> Phrases = new List<string>();

        // runtime
        public bool Running;
        public bool Ready;
        public DateTime EndsUtc;
        public DateTime NextRemindUtc;
        public DateTime LastStartUtc = DateTime.MinValue;

        public int TotalSeconds { get { return Math.Max(1, (int)Math.Round(Minutes * 60.0)); } }

        public string DurationLabel
        {
            get
            {
                if (Minutes >= 60 && Math.Abs(Minutes % 60) < 0.001)
                {
                    int h = (int)(Minutes / 60);
                    return h == 1 ? "1 hour" : h + " hours";
                }
                if (Minutes < 1) return TotalSeconds + " seconds";
                return Minutes.ToString("0.##", CultureInfo.InvariantCulture) + " minutes";
            }
        }
    }

    class Config
    {
        public bool Voice = true;
        public double Confidence = 0.75;
        public string Strict = "lite";
        public bool Speak = true;
        public bool ConfirmVoice = true;
        public int Volume = 100;
        public int RemindSeconds = 120;
        public int Opacity = 92;
        public bool TopMost = true;
        public List<TimerDef> Timers = new List<TimerDef>();
        public string Path;

        public const string DefaultText =
@"; Rob Run Timers settings
; Edit, save, then right-click the timer box and pick Reload settings.
; Lines starting with ; are notes.

[settings]
voice=on                 ; listen for the phrases below
confidence=0.75          ; 0.50 to 0.95. Raise it if timers start by accident. Lower it if it misses you.
strict=lite              ; talk filter. lite = light and recommended. off = lightest. full = heaviest (uses more CPU)
speak=on                 ; say the alert out loud when a timer finishes
confirm=on               ; say ""Weed timer set"" when it hears you
volume=100               ; 0 to 100
remind_every_seconds=120 ; repeat the alert while a timer sits finished. 0 = alert once
opacity=92               ; 30 to 100
always_on_top=on

; Add as many [timer] blocks as you want. Each phrase= line is something you can say to start it.
; You can also say: start NAME timer, stop NAME timer, timer check.

[timer]
name=Weed
minutes=30
color=#4ADE80
say=Weed is ready. Time to harvest.
hotkey=Ctrl+Alt+1
phrase=harvested the weed
phrase=harvested weed
phrase=harvesting the weed
phrase=harvesting weed
phrase=weed is harvested
phrase=weed is harvesting
phrase=weed harvested
phrase=got the weed
phrase=picked the weed
phrase=picked up the weed
phrase=grabbed the weed

[timer]
name=Tax
minutes=60
color=#FBBF24
say=Taxes are ready. Go collect.
hotkey=Ctrl+Alt+2
phrase=took the tax
phrase=took the taxes
phrase=collected the tax
phrase=collected the taxes
phrase=collected tax
phrase=collected taxes
phrase=got the tax
phrase=got the taxes
phrase=grabbed the tax
phrase=grabbed the taxes
phrase=tax collected
phrase=taxes collected
phrase=tax is collected
phrase=taxes are collected
";

        static bool On(string v)
        {
            v = v.Trim().ToLowerInvariant();
            return v == "on" || v == "yes" || v == "true" || v == "1";
        }

        static string StripNote(string v)
        {
            int i = v.IndexOf(" ;", StringComparison.Ordinal);
            if (i >= 0) v = v.Substring(0, i);
            i = v.IndexOf("\t;", StringComparison.Ordinal);
            if (i >= 0) v = v.Substring(0, i);
            return v.Trim();
        }

        public static string FindPath()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string local = System.IO.Path.Combine(exeDir, "RobRunTimers.ini");
            if (File.Exists(local)) return local;
            try
            {
                string probe = System.IO.Path.Combine(exeDir, "rrt_write_test.tmp");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return local;
            }
            catch
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RobRunTimers");
                Directory.CreateDirectory(dir);
                return System.IO.Path.Combine(dir, "RobRunTimers.ini");
            }
        }

        public static Config Load(string path)
        {
            if (!File.Exists(path))
            {
                try { File.WriteAllText(path, DefaultText, Encoding.UTF8); } catch { }
            }
            string text;
            try { text = File.ReadAllText(path); } catch { text = DefaultText; }
            Config c = Parse(text);
            if (c.Timers.Count == 0) c = Parse(DefaultText);
            c.Path = path;
            return c;
        }

        public static Config Parse(string text)
        {
            Config c = new Config();
            TimerDef cur = null;
            bool inSettings = false;
            string[] lines = text.Replace("\r", "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';') continue;
                if (line[0] == '[')
                {
                    string sec = line.Trim('[', ']', ' ').ToLowerInvariant();
                    if (sec == "timer") { cur = new TimerDef(); c.Timers.Add(cur); inSettings = false; }
                    else { cur = null; inSettings = (sec == "settings"); }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = StripNote(line.Substring(eq + 1));
                try
                {
                    if (cur != null)
                    {
                        if (key == "name" && val.Length > 0) cur.Name = val;
                        else if (key == "minutes") cur.Minutes = Math.Max(0.05, double.Parse(val, CultureInfo.InvariantCulture));
                        else if (key == "color") cur.Color = ColorTranslator.FromHtml(val);
                        else if (key == "say") cur.Say = val;
                        else if (key == "hotkey") cur.Hotkey = val;
                        else if (key == "phrase" && val.Length > 0) cur.Phrases.Add(val);
                    }
                    else if (inSettings)
                    {
                        if (key == "voice") c.Voice = On(val);
                        else if (key == "confidence") c.Confidence = Math.Min(0.99, Math.Max(0.1, double.Parse(val, CultureInfo.InvariantCulture)));
                        else if (key == "strict")
                        {
                            string sv = val.ToLowerInvariant();
                            c.Strict = sv == "full" ? "full" : (sv == "off" || sv == "no" || sv == "false" || sv == "0") ? "off" : "lite";
                        }
                        else if (key == "speak") c.Speak = On(val);
                        else if (key == "confirm") c.ConfirmVoice = On(val);
                        else if (key == "volume") c.Volume = Math.Min(100, Math.Max(0, int.Parse(val)));
                        else if (key == "remind_every_seconds") c.RemindSeconds = Math.Max(0, int.Parse(val));
                        else if (key == "opacity") c.Opacity = Math.Min(100, Math.Max(30, int.Parse(val)));
                        else if (key == "always_on_top") c.TopMost = On(val);
                    }
                }
                catch { }
            }
            return c;
        }
    }

    // Wraps the Windows speech recognizer. Uses close to zero CPU while nobody is talking.
    class VoiceListener : IDisposable
    {
        SpeechRecognitionEngine eng;
        bool disposing;
        public bool Listening;
        public string Status = "voice off";
        public Action<string, float, string> Heard;   // key, confidence, text
        public Action Lost;

        static readonly string[] LeadIns = new string[] {
            "I", "we", "I just", "we just", "just", "okay", "okay I", "all right", "all right I", "oh", "oh I"
        };

        public static RecognizerInfo PickRecognizer()
        {
            RecognizerInfo any = null, en = null;
            foreach (RecognizerInfo r in SpeechRecognitionEngine.InstalledRecognizers())
            {
                if (any == null) any = r;
                if (r.Culture.Name == "en-US") return r;
                if (en == null && r.Culture.TwoLetterISOLanguageName == "en") en = r;
            }
            return en ?? any;
        }

        static string Clean(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch) || ch == '\'' || ch == ' ') sb.Append(ch);
                else sb.Append(' ');
            }
            string t = sb.ToString().Trim();
            while (t.Contains("  ")) t = t.Replace("  ", " ");
            return t;
        }

        // Everyday words for the light talk filter. Normal chatter matches these instead of a timer phrase.
        const string DecoyWords = "the a to of and in is it you that he was for on are with as his they be at one have this from or had by not but what all were we when your can said there an each which she do how their if will up other about out many then them these so some her would make like him into time has look two more go see no way could people my than first been call who its now find long down day did get come made may part over need want going right left behind here guy guys yeah okay wait run car money gun shoot door room ready almost think know just got let's me I don't I'm it's that's where why back good bad oh man bro dude really little big buy sell cops police house bank store later full minutes thirty hate love still again already after before next much pay";

        public void Build(List<TimerDef> timers, string strict, bool useMic)
        {
            Dictionary<string, bool> used = new Dictionary<string, bool>();
            foreach (string w in new string[] { "start", "restart", "stop", "cancel", "timer", "timers", "check" }) used[w] = true;
            RecognizerInfo info = PickRecognizer();
            if (info == null) throw new Exception("no Windows speech recognizer installed");
            eng = new SpeechRecognitionEngine(info);
            CultureInfo culture = info.Culture;

            for (int i = 0; i < timers.Count; i++)
            {
                TimerDef t = timers[i];
                string nm = Clean(t.Name);
                List<string> phrases = new List<string>();
                foreach (string p in t.Phrases)
                {
                    string cp = Clean(p);
                    if (cp.Length > 0 && !phrases.Contains(cp)) phrases.Add(cp);
                }
                if (nm.Length > 0)
                {
                    phrases.Add("start " + nm + " timer");
                    phrases.Add("start the " + nm + " timer");
                    phrases.Add("restart " + nm + " timer");
                    phrases.Add("restart the " + nm + " timer");
                }
                foreach (string p in phrases)
                    foreach (string w in p.ToLowerInvariant().Split(' ')) used[w] = true;
                if (phrases.Count > 0)
                {
                    GrammarBuilder gb = new GrammarBuilder();
                    gb.Culture = culture;
                    gb.Append(new GrammarBuilder(new Choices(LeadIns)), 0, 1);
                    gb.Append(new Choices(phrases.ToArray()));
                    Grammar g = new Grammar(gb);
                    g.Name = "start:" + i;
                    eng.LoadGrammar(g);
                }
                if (nm.Length > 0)
                {
                    GrammarBuilder sb = new GrammarBuilder();
                    sb.Culture = culture;
                    sb.Append(new Choices(new string[] {
                        "stop " + nm + " timer", "stop the " + nm + " timer",
                        "cancel " + nm + " timer", "cancel the " + nm + " timer" }));
                    Grammar sg = new Grammar(sb);
                    sg.Name = "stop:" + i;
                    eng.LoadGrammar(sg);
                }
            }

            GrammarBuilder cb = new GrammarBuilder();
            cb.Culture = culture;
            cb.Append(new Choices(new string[] { "timer check", "check timers", "check the timers", "check my timers" }));
            Grammar cg = new Grammar(cb);
            cg.Name = "check";
            eng.LoadGrammar(cg);

            if (strict == "lite" && culture.TwoLetterISOLanguageName == "en")
            {
                // Light filter: a loop of everyday words, minus any word used in a timer phrase.
                List<string> decoys = new List<string>();
                foreach (string w in DecoyWords.Split(' '))
                    if (!used.ContainsKey(w.ToLowerInvariant()) && !decoys.Contains(w)) decoys.Add(w);
                try
                {
                    GrammarBuilder db = new GrammarBuilder();
                    db.Culture = culture;
                    db.Append(new GrammarBuilder(new Choices(decoys.ToArray())), 1, 12);
                    Grammar dgr = new Grammar(db);
                    dgr.Name = "dictation";
                    eng.LoadGrammar(dgr);
                }
                catch { }
            }
            else if (strict == "full")
            {
                // Heavy filter: full Windows dictation absorbs normal conversation. Costs more CPU.
                try
                {
                    DictationGrammar dg = new DictationGrammar();
                    dg.Name = "dictation";
                    eng.LoadGrammar(dg);
                }
                catch { }
            }

            eng.SpeechRecognized += delegate(object s, SpeechRecognizedEventArgs e)
            {
                if (e.Result == null || e.Result.Grammar == null) return;
                string key = e.Result.Grammar.Name;
                if (key == "dictation") return;
                if (Heard != null) Heard(key, e.Result.Confidence, e.Result.Text);
            };
            eng.RecognizeCompleted += delegate(object s, RecognizeCompletedEventArgs e)
            {
                if (disposing) return;
                Listening = false;
                Status = "mic lost, retrying";
                if (Lost != null) Lost();
            };

            if (useMic)
            {
                try { eng.SetInputToDefaultAudioDevice(); }
                catch { throw new Exception("no microphone found"); }
                eng.RecognizeAsync(RecognizeMode.Multiple);
                Listening = true;
                Status = "listening";
            }
            else
            {
                eng.SetInputToNull();
            }
        }

        // Used by the self-test: feeds text through the same grammars without a microphone.
        public string Emulate(string text)
        {
            RecognitionResult r = eng.EmulateRecognize(text);
            if (r == null || r.Grammar == null) return "(none)";
            return r.Grammar.Name;
        }

        public void Dispose()
        {
            disposing = true;
            Listening = false;
            if (eng != null)
            {
                try { eng.RecognizeAsyncCancel(); } catch { }
                try { eng.Dispose(); } catch { }
                eng = null;
            }
        }
    }

    // Chimes are generated in memory so the app stays a single file.
    static class Sounds
    {
        static byte[] Tone(double[] freqs, double noteSec, double volume)
        {
            const int rate = 22050;
            int per = (int)(rate * noteSec);
            int total = per * freqs.Length + rate / 10;
            short[] data = new short[total];
            for (int n = 0; n < freqs.Length; n++)
            {
                for (int i = 0; i < per; i++)
                {
                    double t = (double)i / rate;
                    double env = Math.Min(1.0, i / (rate * 0.008)) * Math.Exp(-3.2 * t / noteSec);
                    double v = Math.Sin(2 * Math.PI * freqs[n] * t) * 0.75 + Math.Sin(4 * Math.PI * freqs[n] * t) * 0.2;
                    data[n * per + i] = (short)(v * env * volume * 14000);
                }
            }
            MemoryStream ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            int bytes = total * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (short s in data) w.Write(s);
            w.Flush();
            return ms.ToArray();
        }

        public static byte[] Alert(int index, double volume)
        {
            double[][] sets = new double[][] {
                new double[] { 659.25, 783.99, 1046.5, 1318.5 },
                new double[] { 1318.5, 987.77, 1318.5, 1567.98 },
                new double[] { 523.25, 659.25, 783.99, 1046.5 },
                new double[] { 880, 1108.73, 1318.5, 1760 }
            };
            return Tone(sets[index % sets.Length], 0.16, volume);
        }

        public static byte[] Blip(double volume)
        {
            return Tone(new double[] { 880, 1174.66 }, 0.07, volume * 0.6);
        }
    }

    class OverlayForm : Form
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        Config cfg;
        VoiceListener voice;
        SpeechSynthesizer synth;
        readonly object audioLock = new object();
        volatile bool audioBusy;
        DateTime audioQuietUntilUtc = DateTime.MinValue;

        System.Windows.Forms.Timer tick;
        NotifyIcon tray;
        ContextMenuStrip menu;
        Icon appIcon;
        float s = 1f;
        Font fName, fTime, fSub, fStatus, fIcon, fIconSmall, fPill;
        int hoverBtn = -2; // -2 none, -1 mic toggle, 0+ a timer's button
        string statePath;
        string heardText = "";
        DateTime heardUntilUtc = DateTime.MinValue;
        DateTime nextVoiceRetryUtc = DateTime.MaxValue;
        bool blink;
        string lastPaintKey = "";
        int hotkeyCount;
        List<string> hotkeyProblems = new List<string>();

        // drag / click
        bool mouseDown, dragged;
        int downClicks;
        Point downScreen, downLocation;

        const int W = 292, PAD = 10, ROW = 52, STATUS = 24, BTN = 30;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(17, 19, 24);
            Text = "Rob Run Timers";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f;
            fName = new Font("Segoe UI Semibold", 10.5f);
            fTime = new Font("Segoe UI Semibold", 18f);
            fSub = new Font("Segoe UI", 8f);
            fStatus = new Font("Segoe UI", 8f);
            fIcon = new Font("Segoe MDL2 Assets", 11f);
            fIconSmall = new Font("Segoe MDL2 Assets", 8f);
            fPill = new Font("Segoe UI Semibold", 7.5f);

            appIcon = LoadIcon(32);
            Icon = appIcon;

            string cfgPath = Config.FindPath();
            statePath = Path.Combine(Path.GetDirectoryName(cfgPath), "RobRunTimers.state");
            cfg = Config.Load(cfgPath);

            menu = new ContextMenuStrip();
            menu.Opening += delegate(object o, System.ComponentModel.CancelEventArgs e) { BuildMenu(); e.Cancel = false; };
            menu.Items.Add("x"); // placeholder so Opening fires

            tray = new NotifyIcon();
            tray.Icon = LoadIcon(16);
            tray.Text = "Rob Run Timers";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseClick += delegate(object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { Visible = !Visible; }
            };

            tick = new System.Windows.Forms.Timer();
            tick.Interval = 500;
            tick.Tick += delegate { OnTick(); };

            ApplyConfig(true);
            LoadState();
            tick.Start();
        }

        public static Icon LoadIcon(int size)
        {
            try
            {
                Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
                if (st != null) return new Icon(st, size, size);
            }
            catch { }
            return SystemIcons.Application;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE: clicking the box never steals focus from the game
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: keep it out of Alt+Tab
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
            RegisterHotkeys();
            if (hotkeyProblems.Count > 0) Flash("hotkey in use: " + string.Join(", ", hotkeyProblems.ToArray()));
        }

        int Px(float v) { return (int)Math.Round(v * s); }

        void ApplyConfig(bool first)
        {
            Size = new Size(Px(W), Px(PAD + cfg.Timers.Count * ROW + STATUS + 4));
            Opacity = cfg.Opacity / 100.0;
            TopMost = cfg.TopMost;
            if (first)
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - Px(16), wa.Bottom - Height - Px(16));
            }
            if (synth == null)
            {
                try { synth = new SpeechSynthesizer(); synth.SetOutputToDefaultAudioDevice(); }
                catch { synth = null; }
            }
            if (synth != null) { try { synth.Volume = cfg.Volume; } catch { } }
            StartVoice();
            if (IsHandleCreated) RegisterHotkeys();
            lastPaintKey = "";
            Invalidate();
        }

        void StartVoice()
        {
            if (voice != null) { voice.Dispose(); voice = null; }
            nextVoiceRetryUtc = DateTime.MaxValue;
            if (!cfg.Voice) return;
            VoiceListener v = new VoiceListener();
            v.Heard = OnHeard;
            v.Lost = delegate { nextVoiceRetryUtc = DateTime.UtcNow.AddSeconds(10); };
            try
            {
                v.Build(cfg.Timers, cfg.Strict, true);
                voice = v;
            }
            catch (FileNotFoundException) { v.Dispose(); voice = v; v.Status = "voice unavailable"; }
            catch (Exception ex)
            {
                v.Dispose();
                voice = v; // keeps the status text
                v.Status = ex.Message.Length <= 44 ? ex.Message : "voice unavailable";
                nextVoiceRetryUtc = DateTime.UtcNow.AddSeconds(15);
            }
        }

        // ---------- hotkeys ----------

        void RegisterHotkeys()
        {
            if (cfg == null) return;
            for (int i = 0; i < hotkeyCount; i++) UnregisterHotKey(Handle, 100 + i);
            hotkeyCount = cfg.Timers.Count;
            hotkeyProblems.Clear();
            for (int i = 0; i < cfg.Timers.Count; i++)
            {
                string hk = cfg.Timers[i].Hotkey;
                if (hk == null || hk.Trim().Length == 0) continue;
                uint mods = 0x4000; // no auto repeat
                uint vk = 0;
                bool ok = true;
                foreach (string partRaw in hk.Split('+'))
                {
                    string part = partRaw.Trim();
                    string low = part.ToLowerInvariant();
                    if (low == "ctrl" || low == "control") mods |= 2;
                    else if (low == "alt") mods |= 1;
                    else if (low == "shift") mods |= 4;
                    else if (low == "win") mods |= 8;
                    else
                    {
                        try
                        {
                            if (part.Length == 1 && char.IsDigit(part[0])) part = "D" + part;
                            vk = (uint)(Keys)Enum.Parse(typeof(Keys), part, true);
                        }
                        catch { ok = false; }
                    }
                }
                if (!ok || vk == 0 || !RegisterHotKey(Handle, 100 + i, mods, vk))
                    hotkeyProblems.Add(hk);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)
            {
                int idx = m.WParam.ToInt32() - 100;
                if (idx >= 0 && idx < cfg.Timers.Count) StartTimer(idx, "hotkey");
            }
            base.WndProc(ref m);
        }

        // ---------- timers ----------

        void StartTimer(int idx, string source)
        {
            TimerDef t = cfg.Timers[idx];
            DateTime now = DateTime.UtcNow;
            if (source == "voice" && (now - t.LastStartUtc).TotalSeconds < 4) return;
            t.LastStartUtc = now;
            t.Running = true;
            t.Ready = false;
            t.EndsUtc = now.AddSeconds(t.TotalSeconds);
            SaveState();
            Flash(t.Name + " timer set, " + t.DurationLabel);
            string say = (cfg.ConfirmVoice && cfg.Speak) ? t.Name + " timer set." : null;
            PlayAsync(Sounds.Blip(cfg.Volume / 100.0), say);
            lastPaintKey = "";
            Invalidate();
        }

        void StopTimer(int idx)
        {
            TimerDef t = cfg.Timers[idx];
            t.Running = false;
            t.Ready = false;
            SaveState();
            Flash(t.Name + " timer stopped");
            lastPaintKey = "";
            Invalidate();
        }

        void FireAlert(int idx, bool first)
        {
            TimerDef t = cfg.Timers[idx];
            string say = t.Say != null && t.Say.Length > 0 ? t.Say : t.Name + " is ready.";
            PlayAsync(Sounds.Alert(idx, cfg.Volume / 100.0), cfg.Speak ? say : null);
            if (first)
            {
                try { tray.ShowBalloonTip(8000, t.Name + " is ready", say, ToolTipIcon.None); } catch { }
            }
        }

        void OnTick()
        {
            DateTime now = DateTime.UtcNow;
            blink = !blink;
            for (int i = 0; i < cfg.Timers.Count; i++)
            {
                TimerDef t = cfg.Timers[i];
                if (t.Running && now >= t.EndsUtc)
                {
                    t.Running = false;
                    t.Ready = true;
                    t.NextRemindUtc = cfg.RemindSeconds > 0 ? now.AddSeconds(cfg.RemindSeconds) : DateTime.MaxValue;
                    SaveState();
                    FireAlert(i, true);
                }
                else if (t.Ready && now >= t.NextRemindUtc)
                {
                    t.NextRemindUtc = now.AddSeconds(Math.Max(15, cfg.RemindSeconds));
                    FireAlert(i, false);
                }
            }
            if (now >= nextVoiceRetryUtc) StartVoice();

            string key = PaintKey(now);
            if (key != lastPaintKey) { lastPaintKey = key; Invalidate(); }
        }

        static string Fmt(double seconds)
        {
            int sec = (int)Math.Ceiling(Math.Max(0, seconds));
            int h = sec / 3600, m = (sec % 3600) / 60, ss = sec % 60;
            if (h > 0) return h + ":" + m.ToString("00") + ":" + ss.ToString("00");
            return m + ":" + ss.ToString("00");
        }

        string PaintKey(DateTime now)
        {
            StringBuilder sb = new StringBuilder();
            foreach (TimerDef t in cfg.Timers)
            {
                if (t.Running) sb.Append(Fmt((t.EndsUtc - now).TotalSeconds));
                else if (t.Ready) sb.Append("R").Append(blink ? "1" : "0").Append(Fmt((now - t.EndsUtc).TotalSeconds));
                else sb.Append("-");
                sb.Append('|');
            }
            sb.Append(StatusText(now));
            return sb.ToString();
        }

        string StatusText(DateTime now)
        {
            if (now < heardUntilUtc) return heardText;
            if (!cfg.Voice) return "voice off  ·  use the buttons";
            if (voice == null) return "voice off";
            if (voice.Listening) return "listening  ·  right-click for more";
            return voice.Status;
        }

        void Flash(string text)
        {
            heardText = text;
            heardUntilUtc = DateTime.UtcNow.AddSeconds(5);
            lastPaintKey = "";
            Invalidate();
        }

        // ---------- voice ----------

        void OnHeard(string key, float conf, string text)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string, float, string>(OnHeard), key, conf, text); return; }
            // Ignore our own alert voice coming back through the mic.
            if (audioBusy || DateTime.UtcNow < audioQuietUntilUtc) return;
            int pct = (int)Math.Round(conf * 100);
            if (conf < cfg.Confidence)
            {
                Flash("not sure: \"" + text + "\" " + pct + "%");
                return;
            }
            if (key == "check") { SpeakStatus(); return; }
            int colon = key.IndexOf(':');
            if (colon < 0) return;
            int idx;
            if (!int.TryParse(key.Substring(colon + 1), out idx) || idx < 0 || idx >= cfg.Timers.Count) return;
            if (key.StartsWith("start")) StartTimer(idx, "voice");
            else if (key.StartsWith("stop")) StopTimer(idx);
        }

        static string Spoken(double seconds)
        {
            int sec = (int)Math.Ceiling(Math.Max(0, seconds));
            int m = sec / 60;
            if (m >= 1) return m + (m == 1 ? " minute" : " minutes");
            return sec + " seconds";
        }

        void SpeakStatus()
        {
            DateTime now = DateTime.UtcNow;
            StringBuilder sb = new StringBuilder();
            foreach (TimerDef t in cfg.Timers)
            {
                if (t.Running) sb.Append(t.Name + ", " + Spoken((t.EndsUtc - now).TotalSeconds) + " left. ");
                else if (t.Ready) sb.Append(t.Name + " is ready now. ");
                else sb.Append(t.Name + " is not running. ");
            }
            Flash("timer check");
            PlayAsync(null, sb.ToString());
        }

        void PlayAsync(byte[] wav, string say)
        {
            if (cfg.Volume <= 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (audioLock)
                {
                    audioBusy = true;
                    try
                    {
                        if (wav != null)
                        {
                            using (MemoryStream ms = new MemoryStream(wav))
                            using (SoundPlayer sp = new SoundPlayer(ms)) sp.PlaySync();
                        }
                        if (say != null && synth != null) synth.Speak(say);
                    }
                    catch { }
                    audioQuietUntilUtc = DateTime.UtcNow.AddMilliseconds(900);
                    audioBusy = false;
                }
            });
        }

        // ---------- state ----------

        void SaveState()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("pos=" + Location.X + "," + Location.Y);
                foreach (TimerDef t in cfg.Timers)
                {
                    if (t.Running || t.Ready) sb.AppendLine("end." + t.Name + "=" + t.EndsUtc.Ticks);
                }
                File.WriteAllText(statePath, sb.ToString());
            }
            catch { }
        }

        void LoadState()
        {
            try
            {
                if (!File.Exists(statePath)) return;
                DateTime now = DateTime.UtcNow;
                foreach (string line in File.ReadAllLines(statePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                    if (k == "pos")
                    {
                        string[] xy = v.Split(',');
                        Point p = new Point(int.Parse(xy[0]), int.Parse(xy[1]));
                        Rectangle r = new Rectangle(p, Size);
                        foreach (Screen sc in Screen.AllScreens)
                        {
                            if (sc.WorkingArea.IntersectsWith(r)) { Location = p; break; }
                        }
                    }
                    else if (k.StartsWith("end."))
                    {
                        string nm = k.Substring(4);
                        foreach (TimerDef t in cfg.Timers)
                        {
                            if (t.Name != nm) continue;
                            t.EndsUtc = new DateTime(long.Parse(v), DateTimeKind.Utc);
                            if (t.EndsUtc > now) t.Running = true;
                            else if ((now - t.EndsUtc).TotalHours < 6) { t.Ready = true; t.NextRemindUtc = DateTime.MaxValue; }
                        }
                    }
                }
            }
            catch { }
        }

        // ---------- menu ----------

        void BuildMenu()
        {
            menu.Items.Clear();
            for (int i = 0; i < cfg.Timers.Count; i++)
            {
                int idx = i;
                TimerDef t = cfg.Timers[i];
                string hk = (t.Hotkey != null && t.Hotkey.Length > 0) ? "   " + t.Hotkey : "";
                menu.Items.Add((t.Running ? "Restart " : "Start ") + t.Name + " (" + t.DurationLabel + ")" + hk, null, delegate { StartTimer(idx, "menu"); });
                if (t.Running || t.Ready)
                    menu.Items.Add("Stop " + t.Name, null, delegate { StopTimer(idx); });
            }
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem v = new ToolStripMenuItem("Voice listening");
            v.Checked = cfg.Voice;
            v.Click += delegate { ToggleVoice(); };
            menu.Items.Add(v);
            menu.Items.Add("What can I say?", null, delegate { ShowPhrases(); });
            menu.Items.Add("Test alert sound", null, delegate { FireAlert(0, false); });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem top = new ToolStripMenuItem("Always on top");
            top.Checked = TopMost;
            top.Click += delegate { TopMost = !TopMost; cfg.TopMost = TopMost; SaveSetting("always_on_top", TopMost ? "on" : "off"); };
            menu.Items.Add(top);
            ToolStripMenuItem run = new ToolStripMenuItem("Start with Windows");
            run.Checked = GetAutoStart();
            run.Click += delegate { SetAutoStart(!GetAutoStart()); };
            menu.Items.Add(run);
            menu.Items.Add("Edit settings and phrases", null, delegate
            {
                try { System.Diagnostics.Process.Start("notepad.exe", "\"" + cfg.Path + "\""); } catch { }
            });
            menu.Items.Add("Reload settings", null, delegate { Reload(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Visible ? "Hide timer box" : "Show timer box", null, delegate { Visible = !Visible; });
            menu.Items.Add("Exit", null, delegate { Close(); });
        }

        // Turning voice off releases the microphone and the recognizer completely.
        void ToggleVoice()
        {
            cfg.Voice = !cfg.Voice;
            SaveSetting("voice", cfg.Voice ? "on" : "off");
            StartVoice();
            Flash(cfg.Voice ? (voice != null && voice.Listening ? "listening on" : voice.Status) : "listening off  ·  use the buttons");
        }

        // Rewrites one key in the [settings] block of the ini and keeps the note after it.
        void SaveSetting(string key, string value)
        {
            try
            {
                string[] lines = File.ReadAllLines(cfg.Path);
                bool inSettings = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string tr = lines[i].Trim();
                    if (tr.StartsWith("[")) { inSettings = tr.ToLowerInvariant().StartsWith("[settings"); continue; }
                    if (!inSettings || !tr.ToLowerInvariant().StartsWith(key + "=")) continue;
                    int note = lines[i].IndexOf(" ;", StringComparison.Ordinal);
                    string head = key + "=" + value;
                    lines[i] = note >= 0 ? head.PadRight(Math.Max(head.Length + 1, note + 1)) + lines[i].Substring(note + 1) : head;
                    File.WriteAllLines(cfg.Path, lines);
                    return;
                }
            }
            catch { }
        }

        void Reload()
        {
            Dictionary<string, TimerDef> old = new Dictionary<string, TimerDef>();
            foreach (TimerDef t in cfg.Timers) old[t.Name] = t;
            Config n = Config.Load(cfg.Path);
            foreach (TimerDef t in n.Timers)
            {
                TimerDef o;
                if (old.TryGetValue(t.Name, out o)) { t.Running = o.Running; t.Ready = o.Ready; t.EndsUtc = o.EndsUtc; t.NextRemindUtc = o.NextRemindUtc; }
            }
            cfg = n;
            ApplyConfig(false);
            Flash(hotkeyProblems.Count > 0 ? "hotkey in use: " + string.Join(", ", hotkeyProblems.ToArray()) : "settings reloaded");
        }

        void ShowPhrases()
        {
            StringBuilder sb = new StringBuilder();
            foreach (TimerDef t in cfg.Timers)
            {
                sb.AppendLine(t.Name.ToUpperInvariant() + "  (" + t.DurationLabel + ")");
                foreach (string p in t.Phrases) sb.AppendLine("   \"" + p + "\"");
                sb.AppendLine("   \"start " + t.Name.ToLowerInvariant() + " timer\"   \"stop " + t.Name.ToLowerInvariant() + " timer\"");
                sb.AppendLine();
            }
            sb.AppendLine("ANY TIME");
            sb.AppendLine("   \"timer check\"  reads out what is left");
            sb.AppendLine();
            sb.AppendLine("You can start with I, we, I just or okay. Change any of this in Edit settings and phrases.");
            SetForegroundWindow(Handle);
            MessageBox.Show(this, sb.ToString(), "Rob Run Timers  -  what you can say", MessageBoxButtons.OK, MessageBoxIcon.None);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        bool GetAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue("RobRunTimers") != null;
            }
            catch { return false; }
        }

        void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (on) k.SetValue("RobRunTimers", "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue("RobRunTimers", false);
                }
            }
            catch { }
        }

        // ---------- mouse ----------

        int RowAt(Point p)
        {
            int y = p.Y - Px(PAD);
            if (y < 0) return -1;
            int idx = y / Px(ROW);
            return idx < cfg.Timers.Count ? idx : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                mouseDown = true; dragged = false; downClicks = e.Clicks;
                downScreen = Cursor.Position; downLocation = Location;
            }
        }

        RectangleF BtnRect(int i)
        {
            float top = Px(PAD) + i * Px(ROW);
            return new RectangleF(Width - Px(13) - Px(BTN), top + Px(6), Px(BTN), Px(BTN));
        }

        RectangleF MicRect()
        {
            float sy = Px(PAD) + cfg.Timers.Count * Px(ROW);
            return new RectangleF(Width - Px(8) - Px(62), sy - Px(1), Px(62), Px(20));
        }

        int HitButton(Point p)
        {
            for (int i = 0; i < cfg.Timers.Count; i++)
            {
                RectangleF r = BtnRect(i);
                r.Inflate(Px(3), Px(3));
                if (r.Contains(p)) return i;
            }
            RectangleF m = MicRect();
            m.Inflate(Px(3), Px(2));
            return m.Contains(p) ? -1 : -2;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverBtn != -2) { hoverBtn = -2; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!mouseDown)
            {
                int hb = HitButton(e.Location);
                if (hb != hoverBtn) { hoverBtn = hb; Cursor = hb == -2 ? Cursors.Default : Cursors.Hand; Invalidate(); }
                return;
            }
            Point c = Cursor.Position;
            int dx = c.X - downScreen.X, dy = c.Y - downScreen.Y;
            if (!dragged && Math.Abs(dx) + Math.Abs(dy) < Px(5)) return;
            dragged = true;
            Location = new Point(downLocation.X + dx, downLocation.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && mouseDown)
            {
                mouseDown = false;
                if (dragged) { SaveState(); return; }
                int hb = HitButton(e.Location);
                if (hb >= 0) { StartTimer(hb, "button"); return; }   // the row button always starts or restarts in one click
                if (hb == -1) { ToggleVoice(); return; }
                int idx = RowAt(e.Location);
                if (idx < 0) return;
                TimerDef t = cfg.Timers[idx];
                // One click starts an idle or finished timer. A running one needs a double-click so a stray click cannot reset it.
                if (!t.Running || downClicks >= 2) StartTimer(idx, "click");
                else Flash("double-click to restart " + t.Name);
            }
            else if (e.Button == MouseButtons.Right)
            {
                SetForegroundWindow(Handle);
                menu.Show(Cursor.Position);
            }
        }

        // ---------- paint ----------

        static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Render(e.Graphics, DateTime.UtcNow);
        }

        public void Render(Graphics g, DateTime now)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            Color textCol = Color.FromArgb(242, 244, 247);
            Color dim = Color.FromArgb(138, 145, 158);
            Color track = Color.FromArgb(40, 44, 52);

            using (Pen border = new Pen(Color.FromArgb(46, 50, 60), 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            StringFormat right = new StringFormat();
            right.Alignment = StringAlignment.Far;
            right.LineAlignment = StringAlignment.Center;
            StringFormat left = new StringFormat(StringFormatFlags.NoWrap);
            left.Trimming = StringTrimming.EllipsisCharacter;
            StringFormat center = new StringFormat();
            center.Alignment = StringAlignment.Center;
            center.LineAlignment = StringAlignment.Center;

            for (int i = 0; i < cfg.Timers.Count; i++)
            {
                TimerDef t = cfg.Timers[i];
                float top = Px(PAD) + i * Px(ROW);
                RectangleF row = new RectangleF(Px(6), top, Width - Px(12), Px(ROW) - Px(6));

                string timeText, sub;
                float frac = 0f;
                Color timeCol = textCol;
                if (t.Running)
                {
                    double rem = (t.EndsUtc - now).TotalSeconds;
                    timeText = Fmt(rem);
                    frac = (float)Math.Max(0, Math.Min(1, rem / t.TotalSeconds));
                    sub = "ready at " + t.EndsUtc.ToLocalTime().ToString("h:mm tt", CultureInfo.InvariantCulture);
                }
                else if (t.Ready)
                {
                    timeText = "READY";
                    sub = "waiting " + Fmt((now - t.EndsUtc).TotalSeconds);
                    using (GraphicsPath p = Round(row, Px(7)))
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(blink ? 235 : 150, t.Color)))
                        g.FillPath(b, p);
                    timeCol = Color.FromArgb(12, 14, 18);
                }
                else
                {
                    timeText = "--:--";
                    timeCol = Color.FromArgb(90, 96, 108);
                    sub = t.Phrases.Count > 0 ? "say \"" + t.Phrases[0] + "\"" : "click to start";
                }

                Color nameCol = t.Ready ? Color.FromArgb(12, 14, 18) : t.Color;
                Color subCol = t.Ready ? Color.FromArgb(30, 34, 40) : dim;

                RectangleF btn = BtnRect(i);
                float timeW = g.MeasureString("0:00:00", fTime).Width;
                float textW = btn.Left - Px(4) - timeW - row.X - Px(8);
                RectangleF nameRect = new RectangleF(row.X + Px(8), top + Px(3), textW, Px(20));
                RectangleF subRect = new RectangleF(row.X + Px(9), top + Px(22), textW, Px(16));
                using (SolidBrush b = new SolidBrush(nameCol)) g.DrawString(t.Name.ToUpperInvariant(), fName, b, nameRect, left);
                using (SolidBrush b = new SolidBrush(subCol)) g.DrawString(sub, fSub, b, subRect, left);
                RectangleF timeRect = new RectangleF(btn.Left - Px(4) - timeW, top, timeW, Px(ROW) - Px(12));
                using (SolidBrush b = new SolidBrush(timeCol)) g.DrawString(timeText, fTime, b, timeRect, right);

                // start / restart button
                bool hot = hoverBtn == i;
                Color bf = t.Ready ? Color.FromArgb(hot ? 95 : 55, 0, 0, 0) : (hot ? Color.FromArgb(62, 68, 82) : Color.FromArgb(36, 40, 49));
                using (GraphicsPath p = Round(btn, Px(7)))
                using (SolidBrush b = new SolidBrush(bf)) g.FillPath(b, p);
                using (SolidBrush b = new SolidBrush(t.Ready ? Color.FromArgb(12, 14, 18) : t.Color))
                    g.DrawString((t.Running || t.Ready) ? "" : "", fIcon, b, btn, center);

                if (!t.Ready)
                {
                    RectangleF bar = new RectangleF(row.X + Px(8), top + Px(ROW) - Px(11), row.Width - Px(16), Px(3));
                    using (SolidBrush b = new SolidBrush(track)) g.FillRectangle(b, bar);
                    if (frac > 0)
                        using (SolidBrush b = new SolidBrush(t.Color)) g.FillRectangle(b, bar.X, bar.Y, bar.Width * frac, bar.Height);
                }
            }

            float sy = Px(PAD) + cfg.Timers.Count * Px(ROW);
            bool live = cfg.Voice && voice != null && voice.Listening;
            using (SolidBrush b = new SolidBrush(live ? Color.FromArgb(74, 222, 128) : Color.FromArgb(110, 116, 128)))
                g.FillEllipse(b, Px(14), sy + Px(5), Px(7), Px(7));
            RectangleF mic = MicRect();
            using (SolidBrush b = new SolidBrush(dim))
                g.DrawString(StatusText(now), fStatus, b, new RectangleF(Px(26), sy, mic.Left - Px(30), Px(STATUS)), left);

            // mic on/off pill
            bool micHot = hoverBtn == -1;
            using (GraphicsPath p = Round(mic, Px(9)))
            using (SolidBrush b = new SolidBrush(micHot ? Color.FromArgb(62, 68, 82) : Color.FromArgb(36, 40, 49))) g.FillPath(b, p);
            Color micCol = cfg.Voice ? Color.FromArgb(74, 222, 128) : Color.FromArgb(150, 156, 168);
            using (SolidBrush b = new SolidBrush(micCol))
            {
                g.DrawString("", fIconSmall, b, new RectangleF(mic.X + Px(4), mic.Y + Px(1), Px(20), mic.Height), center);
                g.DrawString(cfg.Voice ? "MIC ON" : "MIC OFF", fPill, b, new RectangleF(mic.X + Px(19), mic.Y, mic.Width - Px(21), mic.Height), center);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveState();
            if (voice != null) voice.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            for (int i = 0; i < hotkeyCount; i++) UnregisterHotKey(Handle, 100 + i);
            base.OnFormClosed(e);
        }

        // ---------- self-test (RobRunTimers.exe --selftest <folder>) ----------

        public void SelfTest(string outDir)
        {
            StringBuilder log = new StringBuilder();
            DateTime now = DateTime.UtcNow;
            log.AppendLine("timers: " + cfg.Timers.Count + "  mic status: " + (voice != null ? voice.Status : "off") + "  talk filter: " + cfg.Strict);
            log.AppendLine("hotkey problems: " + (hotkeyProblems.Count == 0 ? "none" : string.Join(", ", hotkeyProblems.ToArray())));

            VoiceListener test = new VoiceListener();
            try
            {
                test.Build(cfg.Timers, cfg.Strict, false);
                string[] samples = new string[] {
                    "I harvested the weed", "weed is harvesting", "oh I harvested the weed", "we just got the weed",
                    "I took the tax", "taxes collected", "okay I collected the taxes", "start tax timer",
                    "stop weed timer", "timer check",
                    "what are we doing after this", "that guy is right behind you", "I need to buy more ammo"
                };
                foreach (string smp in samples) log.AppendLine("  \"" + smp + "\"  ->  " + test.Emulate(smp));
            }
            catch (Exception ex) { log.AppendLine("voice build failed: " + ex.Message); }
            test.Dispose();

            cfg.Timers[0].Running = true; cfg.Timers[0].EndsUtc = now.AddSeconds(17 * 60 + 42);
            if (cfg.Timers.Count > 1) { cfg.Timers[1].Ready = true; cfg.Timers[1].EndsUtc = now.AddSeconds(-75); }
            blink = true;
            Shot(Path.Combine(outDir, "overlay_running_ready.png"), now);
            cfg.Timers[0].Running = false;
            if (cfg.Timers.Count > 1) { cfg.Timers[1].Ready = false; cfg.Timers[1].Running = true; cfg.Timers[1].EndsUtc = now.AddSeconds(3599); }
            Shot(Path.Combine(outDir, "overlay_idle_running.png"), now);
            File.WriteAllText(Path.Combine(outDir, "selftest.txt"), log.ToString());
        }

        void Shot(string path, DateTime now)
        {
            using (Bitmap bmp = new Bitmap(Width, Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) Render(g, now);
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2 && args[0] == "--selftest")
            {
                using (OverlayForm f = new OverlayForm())
                {
                    IntPtr h = f.Handle;
                    f.SelfTest(args[1]);
                    f.Close();
                }
                return;
            }

            bool isNew;
            using (Mutex mx = new Mutex(true, "RobRunTimers_SingleInstance", out isNew))
            {
                if (!isNew) return; // already running
                Application.Run(new OverlayForm());
            }
        }
    }
}
