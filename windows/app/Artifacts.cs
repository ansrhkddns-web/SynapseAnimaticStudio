using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SynapseAnimaticStudio
{
    public class Artifact { public string Url, Title = "", Thumb, Dir; public double Opened; }
    /// Animatics kept as Claude artifacts. Reader.cs reads them; Dir is the project an address was loaded into. Data folder: 프로젝트.json and thumbs
    static class Artifacts
    {
        static readonly Regex path = new Regex(@"^/(artifact|public/artifacts|code/artifact)/([A-Za-z0-9_-]{6,})/?$"); static string File_ => Path.Combine(App.Data, "프로젝트.json"); static string Seed => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "기본_프로젝트.json"); public static List<Artifact> Items = new List<Artifact>();
        /// Only Claude artifacts and pages of this computer
        public static Uri Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length > 2000) return null; s = s.Trim(); var m = Regex.Match(s, @"https?://[^\s<>""')\]]+"); if (m.Success) s = m.Value; else if (s.StartsWith("claude.ai/")) s = "https://" + s;
            if (!Uri.TryCreate(s, UriKind.Absolute, out Uri u) || u.UserInfo != "") return null; return u.Scheme == "https" && u.Host == "claude.ai" && path.IsMatch(u.AbsolutePath) || u.Scheme == "http" && (u.Host == "localhost" || u.Host == "127.0.0.1") ? u : null;
        }
        static string Key(string s) => Parse(s) is Uri u ? (u.Host + ":" + u.Port + u.AbsolutePath).TrimEnd('/') : s;
        public static void Load() { var src = File.Exists(File_) ? File_ : Seed; try { if (File.Exists(src)) Items = J.Parse(File.ReadAllText(src)).Select(x => new Artifact { Url = x["url"].Str(), Title = x["title"].Str(), Thumb = x["thumb"].V as string, Dir = x["dir"].V as string, Opened = double.TryParse(Regex.Match(x["opened"].Str(), @"-?\d+").Value, out var d) ? d : 0 }).Where(a => Parse(a.Url) != null).ToList(); } catch (Exception e) when (e is IOException || e is FormatException || e is IndexOutOfRangeException) { App.Log(e); } }
        static void Save() { try { var t = File_ + ".tmp"; File.WriteAllText(t, J.Arr(Items.Select(a => (object)J.Obj("url", a.Url, "title", a.Title, "opened", "/Date(" + (long)a.Opened + ")/", "thumb", a.Thumb, "dir", a.Dir))).ToString()); if (File.Exists(File_)) File.Replace(t, File_, null); else File.Move(t, File_); } catch (IOException e) { App.Log(e); } }
        public static Artifact Find(Uri u) => Items.FirstOrDefault(x => Key(x.Url) == Key(u.AbsoluteUri));
        /// The address a project was loaded from
        public static Artifact Of(string dir) => Items.Where(a => a.Dir != null && string.Equals(a.Dir, dir, StringComparison.OrdinalIgnoreCase)).OrderByDescending(a => a.Opened).FirstOrDefault();
        public static Artifact Linked(Uri u, string dir, string title) { var a = Find(u); if (a == null) Items.Add(a = new Artifact()); a.Url = u.AbsoluteUri; if (dir != null) a.Dir = dir; if (a.Title == "") a.Title = title ?? ""; a.Opened = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; Save(); return a; }
        public static void Rename(Artifact a, string t) { a.Title = t; Save(); } public static void Remove(Artifact a) { Items.Remove(a); Save(); }
        public static string Picture(Artifact a) { if (a.Thumb == null) return null; var f = Path.Combine(App.Data, "thumbs", Path.GetFileName(a.Thumb)); return File.Exists(f) ? f : null; }
    }
}
