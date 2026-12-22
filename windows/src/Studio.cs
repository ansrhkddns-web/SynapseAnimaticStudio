using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SynapseAnimaticStudio
{
    /// 편집 화면을 내주는 이 PC 안의 서버(plugin\studio\server\main.js). 이미 켜져 있으면 그것을 같이 쓴다.
    static class Studio
    {
        static Process own;
        public static Uri Url;
        static string Base => AppDomain.CurrentDomain.BaseDirectory;
        public static string Home => Environment.GetEnvironmentVariable("SAS_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".synapse-animatic-studio");
        static string Script => new[] { Path.Combine(Base, "plugin"), Path.Combine(Base, "..", "plugin") }.Select(d => Path.GetFullPath(Path.Combine(d, "studio", "server", "main.js"))).FirstOrDefault(File.Exists);
        static string Node()
        {
            string near = Path.Combine(Base, "node.exe"); if (File.Exists(near)) return near;
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs") }))
                try { var f = Path.Combine(d.Trim().Trim('"'), "node.exe"); if (File.Exists(f)) return f; } catch (ArgumentException) { }
            throw new FileNotFoundException("Node.js를 찾지 못했습니다. nodejs.org에서 설치한 뒤 다시 켜 주세요.");
        }
        public static async Task<Uri> Start(string folder)
        {
            string js = Script ?? throw new FileNotFoundException("plugin 폴더가 없습니다. 압축을 모두 풀었는지 확인해 주세요.");
            var p = new Process { StartInfo = new ProcessStartInfo(Node(), $"\"{js}\" --no-open" + (folder == null ? "" : $" \"{folder.TrimEnd('\\')}\"")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Base } };
            var err = new StringBuilder(); p.ErrorDataReceived += (s, e) => { if (e.Data == null) return; if (err.Length < 4000) err.AppendLine(e.Data); Program.Trace("서버 " + e.Data); };
            p.Start(); p.BeginErrorReadLine();
            var line = p.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(line, Task.Delay(20000)) != line || line.Result == null) { try { p.Kill(); } catch (InvalidOperationException) { } throw new Exception("편집 서버를 켜지 못했습니다.\n" + err); }
            var m = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line.Result);
            if (!m.ContainsKey("already")) own = p;
            try { Directory.CreateDirectory(Home); File.WriteAllText(Path.Combine(Home, "app.txt"), System.Windows.Forms.Application.ExecutablePath); } catch (IOException) { }
            return Url = new Uri((string)m["url"]);
        }
        public static bool Mine(string s) => Url != null && Uri.TryCreate(s, UriKind.Absolute, out Uri u) && u.Scheme == "http" && u.Host == Url.Host && u.Port == Url.Port;
        public static void Stop() { try { if (own != null && !own.HasExited) own.Kill(); if (own != null) File.Delete(Path.Combine(Home, "server.json")); } catch (Exception e) { Program.Log(e); } }
    }
}
