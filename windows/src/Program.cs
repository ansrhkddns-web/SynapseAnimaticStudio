using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SynapseAnimaticStudio
{
    static class Program
    {
        public const string Name = "시냅스 애니메틱 스튜디오";
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        /// 다시 켰을 때 먼저 켜진 창을 부르는 신호
        public static EventWaitHandle Call;

        /// 로그인 정보·프로젝트 목록을 두는 곳. 시험할 때는 --data 로 바꾼다.
        public static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SynapseAnimaticStudio");

        public static bool Hidden;

        /// 프로젝트 폴더(project.json이 있는 곳)면 그 경로
        public static string Folder(string s) { try { if (string.IsNullOrWhiteSpace(s) || s.Contains("://")) return null; s = Path.GetFullPath(s.Trim()); if (Path.GetFileName(s) == "project.json") s = Path.GetDirectoryName(s); return File.Exists(Path.Combine(s, "project.json")) ? s : null; } catch (Exception) { return null; } }

        [STAThread]
        static void Main(string[] args)
        {
            string open = null; bool test = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--data" && i + 1 < args.Length) { DataDir = Path.GetFullPath(args[++i]); test = true; }
                else if (args[i] == "--hidden") Hidden = true;
                else if (open == null) open = args[i];
            }
            using (var mutex = new Mutex(true, test ? "SynapseAnimaticStudio.Test" : "SynapseAnimaticStudio", out bool first))
            using (Call = new EventWaitHandle(false, EventResetMode.AutoReset, (test ? "SynapseAnimaticStudio.Test" : "SynapseAnimaticStudio") + ".Call"))
            {
                if (!first)
                {
                    // 이미 켜져 있으면 그 창을 앞으로. 주소를 받았으면 그 창에서 열게 남겨 둔다.
                    try { if (ArtifactUrl.Parse(open) != null || Folder(open) != null) File.WriteAllText(Path.Combine(DataDir, "열기.txt"), open); } catch { }
                    AllowSetForegroundWindow(-1); Call.Set();
                    return;
                }
                SetCurrentProcessExplicitAppUserModelID("SynapseEnt.AnimaticStudio");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Directory.CreateDirectory(DataDir);
                Application.ThreadException += (s, e) => Log(e.Exception);
                Application.Run(new MainForm(open));
            }
        }

        /// 검수(--hidden) 때만 남기는 기록
        public static void Trace(string t) { if (Hidden) try { File.AppendAllText(Path.Combine(DataDir, "검수.log"), DateTime.Now.ToString("HH:mm:ss.fff ") + t + Environment.NewLine); } catch { } }

        public static void Log(Exception e)
        {
            try { File.AppendAllText(Path.Combine(DataDir, "오류.log"), DateTime.Now + " " + e + Environment.NewLine); } catch { }
        }
    }
}
