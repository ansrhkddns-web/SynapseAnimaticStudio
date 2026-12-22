using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace SynapseAnimaticStudio
{
    public class App : Application
    {
        public const string Name = "시냅스 애니메틱 스튜디오"; public static MainWindow Win; public static FontFamily Font = new FontFamily("Segoe UI, Malgun Gothic"), Brand;
        /// Off-screen checks (windows/tools/test.ps1): no window on the screen, no sound, no real menus
        public static readonly bool Test = Environment.GetEnvironmentVariable("SAS_TEST") == "1";
        public static string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SynapseAnimaticStudio"); public static string Title => L.Lang == "ko" ? Name : "Synapse Animatic Studio";
        public static string Version => typeof(App).Assembly.GetName().Version.ToString(3);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);

        [STAThread]
        static void Main(string[] args)
        {
            string open = null; for (int i = 0; i < args.Length; i++) if (args[i] == "--data" && i + 1 < args.Length) Data = Path.GetFullPath(args[++i]); else if (open == null) open = args[i];
            string id = "SynapseAnimaticStudio" + (Test ? ".Test" : ""); using (var mutex = new Mutex(true, id, out bool first)) using (var call = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".Call"))
            {
                string note = Path.Combine(Data, "열기.txt"); Directory.CreateDirectory(Data);
                if (!first) { try { if (open != null) File.WriteAllText(note, open); } catch (IOException) { } AllowSetForegroundWindow(-1); call.Set(); return; }
                SetCurrentProcessExplicitAppUserModelID("SynapseEnt.AnimaticStudio"); AppDomain.CurrentDomain.UnhandledException += (s, e) => Log(e.ExceptionObject as Exception); Prefs.Load();
                var app = new App { ShutdownMode = ShutdownMode.OnMainWindowClose }; app.DispatcherUnhandledException += (s, e) => { Log(e.Exception); e.Handled = true; Win?.Toast(L.Err(e.Exception.Message), "bad"); };
                System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Log(e.Exception); e.SetObserved(); };
                var ui = Path.Combine(Server.Plugin ?? "", "studio", "ui"); L.Load(Path.Combine(ui, "i18n.js"), Prefs.Get("lang").Str(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? "ko" : "en")); Brand = File.Exists(Path.Combine(ui, "WantedSansVariable.otf")) ? new FontFamily(new Uri(ui + "\\").AbsoluteUri + "#Wanted Sans Variable") : Font;
                app.Resources.MergedDictionaries.Add((ResourceDictionary)LoadComponent(new Uri("/SynapseAnimaticStudio;component/Theme.xaml", UriKind.Relative)));
                Win = new MainWindow(); app.MainWindow = Win; var waiter = new Thread(() => { while (call.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => { string s = null; try { if (File.Exists(note)) { s = File.ReadAllText(note); File.Delete(note); } } catch (IOException) { } Win.Front(); if (s != null) Win.OpenAny(s); })); }) { IsBackground = true }; waiter.Start();
                Win.Show(); app.Dispatcher.BeginInvoke(new Action(() => Win.Begin(open))); app.Run(); Prefs.Save(); Server.Stop();
            }
        }
        public static void Log(Exception e) { if (e == null) return; try { lock (Name) File.AppendAllText(Path.Combine(Data, "오류.log"), DateTime.Now + " " + e + Environment.NewLine); } catch (IOException) { } }
        /// Work off the screen thread, ready for the engine
        public static System.Threading.Tasks.Task<T> Work<T>(Func<T> f) => System.Threading.Tasks.Task.Factory.StartNew(() => { Native.CoInit(); return f(); }, CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.LongRunning, System.Threading.Tasks.TaskScheduler.Default);
    }

    /// What this person likes: window place, panel sizes, language. HOME/window.json
    public static class Prefs
    {
        static J d = J.Obj(); static string File_ => Path.Combine(Server.Home, "window.json"); static DispatcherTimer t;
        public static void Load() { try { if (File.Exists(File_)) d = J.Parse(File.ReadAllText(File_)); if (d.Map == null) d = J.Obj(); } catch (Exception e) { App.Log(e); d = J.Obj(); } }
        public static J Get(string k) => d[k];
        public static void Set(string k, object v) { d = d.With(k, v); if (t == null) { t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (s, e) => { t.Stop(); Save(); }; } t.Stop(); t.Start(); }
        public static void Save() { try { Directory.CreateDirectory(Server.Home); File.WriteAllText(File_, d.ToString()); } catch (IOException e) { App.Log(e); } }
    }
}
