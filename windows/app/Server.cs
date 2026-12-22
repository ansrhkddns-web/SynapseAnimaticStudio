using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SynapseAnimaticStudio
{
    public class ServerError : Exception { public ServerError(string m) : base(m) { } }
    /// The project server (plugin/studio/server/main.js). Claude's tools talk to the same one. When one is already running it is shared.
    public static class Server
    {
        static Process own; static volatile bool stopped; class Spot { public string Root, Token; } static volatile Spot spot; static (string Root, string Token) at { set => spot = new Spot { Root = value.Root, Token = value.Token }; } static readonly HttpClient http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        static string Base => AppDomain.CurrentDomain.BaseDirectory;
        public static string Home => Environment.GetEnvironmentVariable("SAS_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".synapse-animatic-studio");
        public static string Plugin => new[] { Environment.GetEnvironmentVariable("SAS_PLUGIN") ?? Path.Combine(Base, "plugin"), Path.Combine(Base, "..", "plugin") }.Select(Path.GetFullPath).FirstOrDefault(d => File.Exists(Path.Combine(d, "studio", "server", "main.js")));
        static string Node()
        {
            string near = Path.Combine(Base, "node.exe"); if (File.Exists(near)) return near;
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Concat(new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs") })) try { var f = Path.Combine(d.Trim().Trim('"'), "node.exe"); if (File.Exists(f)) return f; } catch (ArgumentException) { }
            throw new FileNotFoundException(L.T("Node.js를 찾지 못했습니다. nodejs.org에서 설치한 뒤 다시 켜 주세요."));
        }
        public static async Task Start()
        {
            var plugin = Plugin ?? throw new FileNotFoundException(L.T("plugin 폴더가 없습니다. 압축을 모두 풀었는지 확인해 주세요."));
            var p = new Process { StartInfo = new ProcessStartInfo(Node(), $"\"{Path.Combine(plugin, "studio", "server", "main.js")}\" --no-open") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Base } };
            var err = new StringBuilder(); p.ErrorDataReceived += (s, e) => { if (e.Data != null && err.Length < 4000) err.AppendLine(e.Data); }; p.Start(); p.BeginErrorReadLine(); var line = p.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(line, Task.Delay(20000)) != line || line.Result == null) { try { p.Kill(); } catch (InvalidOperationException) { } throw new Exception(L.T("편집 서버를 켜지 못했습니다.") + "\n" + err); }
            var m = J.Parse(line.Result); if (!m["already"].True) { own = p; _ = p.StandardOutput.ReadToEndAsync(); } var u = new Uri(m["url"].Str()); at = ($"http://127.0.0.1:{u.Port}/api/", u.Query.TrimStart('?').Split('&').Select(x => x.Split('=')).First(x => x[0] == "token")[1]);
            try { Directory.CreateDirectory(Home); File.WriteAllText(Path.Combine(Home, "app.txt"), Process.GetCurrentProcess().MainModule.FileName); } catch (IOException) { }
        }
        public static void Stop() { stopped = true; try { if (own == null) return; if (!own.HasExited) own.Kill(); var f = Path.Combine(Home, "server.json"); if (File.Exists(f) && J.Parse(File.ReadAllText(f))["pid"].Int() == own.Id) File.Delete(f); } catch (Exception e) { App.Log(e); } }
        static readonly SemaphoreSlim one = new SemaphoreSlim(1);
        /// The server is gone, for example because the window it belonged to was closed: start another. Projects keep their keys.
        static async Task<bool> Revive(Spot gone) { if (stopped) return false; await one.WaitAsync().ConfigureAwait(false); try { if (spot != gone) return true; await Task.Run(Start).ConfigureAwait(false); return true; } catch (Exception e) { App.Log(e); return false; } finally { one.Release(); } }
        static bool Refused(Exception e) => e.InnerException is System.Net.WebException w && w.Status == System.Net.WebExceptionStatus.ConnectFailure; // nothing was sent, so sending again is safe
        static HttpRequestMessage Ask(Spot s, string name, HttpContent body) { var q = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, s.Root + name) { Content = body }; q.Headers.Add("x-token", s.Token); return q; }
        static async Task<HttpResponseMessage> Send(string name, Func<HttpContent> body)
        {
            HttpResponseMessage r = null; for (int turn = 0; r == null; turn++) { var s = spot; try { r = await http.SendAsync(Ask(s, name, body?.Invoke())).ConfigureAwait(false); } catch (HttpRequestException e) { if (turn > 0 || !(body == null || Refused(e)) || !await Revive(s).ConfigureAwait(false)) throw new ServerError("The local server does not answer"); } }
            if (!r.IsSuccessStatusCode) { var t = await r.Content.ReadAsStringAsync().ConfigureAwait(false); string m; try { m = J.Parse(t)["error"].Str(r.ReasonPhrase); } catch (FormatException) { m = r.ReasonPhrase; } throw new ServerError(m); }
            return r;
        }
        public static async Task<J> Get(string name) { using (var r = await Send(name, null).ConfigureAwait(false)) return J.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)); }
        public static async Task<J> Post(string name, J body) { using (var r = await Send(name, () => new StringContent(body.ToString(), Encoding.UTF8, "application/json")).ConfigureAwait(false)) return J.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false)); }
        public static async Task<byte[]> Bytes(string name) { using (var r = await Send(name, null).ConfigureAwait(false)) return await r.Content.ReadAsByteArrayAsync().ConfigureAwait(false); }
        public static async Task Upload(string name, byte[] data) { using (await Send(name, () => new ByteArrayContent(data)).ConfigureAwait(false)) { } }
        /// Messages from the server until cancelled. When the line breaks a new server is started, unless the old one still answers.
        public static async Task Events(string key, Action<string, J> on, Action<bool> online, CancellationToken stop)
        {
            while (!stop.IsCancellationRequested)
            {
                var at = spot; try { using (var r = await http.SendAsync(Ask(at, "p/" + key + "/events", null), HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false)) using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false)) using (stop.Register(s.Dispose)) using (var t = new StreamReader(s)) { online(true); string ev = "", line; while ((line = await t.ReadLineAsync().ConfigureAwait(false)) != null) if (line.StartsWith("event: ")) ev = line.Substring(7); else if (line.StartsWith("data: ") && ev != "") { on(ev, J.Parse(line.Substring(6))); ev = ""; } } }
                catch (Exception) when (stop.IsCancellationRequested) { return; }
                catch (Exception e) { if (!(e is IOException || e is HttpRequestException || e is ObjectDisposedException)) App.Log(e); }
                if (at == spot) online(false); if (!stop.IsCancellationRequested) await Revive(at).ConfigureAwait(false); try { await Task.Delay(100, stop).ConfigureAwait(false); } catch (TaskCanceledException) { return; }
            }
        }
    }
}
