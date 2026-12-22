using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace SynapseAnimaticStudio
{
    public class Project { public string url; public string title; public DateTime opened; public string thumb; }

    /// 최근 프로젝트 목록(프로젝트.json)과 미리보기 그림(그림\*.jpg)
    class Projects
    {
        readonly string file = Path.Combine(Program.DataDir, "프로젝트.json");
        public readonly string ThumbDir = Path.Combine(Program.DataDir, "thumbs");
        public List<Project> Items = new List<Project>();

        public Projects()
        {
            Directory.CreateDirectory(ThumbDir);
            string seed = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "기본_프로젝트.json");
            string src = File.Exists(file) ? file : seed;
            try { if (File.Exists(src)) Items = new JavaScriptSerializer().Deserialize<List<Project>>(File.ReadAllText(src)) ?? Items; }
            catch (Exception e) { Program.Log(e); try { if (src == file) File.Copy(file, file + ".깨짐", true); } catch { } }
            Items = Items.Where(p => ArtifactUrl.Parse(p.url) != null).ToList();
        }
        public Project Touch(Uri u)
        {
            var p = Items.FirstOrDefault(x => ArtifactUrl.Same(x.url, u));
            if (p == null) { p = new Project { title = "" }; Items.Add(p); }
            p.url = u.AbsoluteUri; p.opened = DateTime.UtcNow; Save(); return p;
        }
        public void Remove(string url)
        {
            var u = ArtifactUrl.Parse(url); if (u == null) return;
            foreach (var p in Items.Where(x => ArtifactUrl.Same(x.url, u)).ToList())
            {
                Items.Remove(p);
                try { if (p.thumb != null) File.Delete(Path.Combine(ThumbDir, Path.GetFileName(p.thumb))); } catch { }
            }
            Save();
        }
        public string ThumbPath(Project p)
        {
            using (var h = SHA1.Create()) p.thumb = BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(ArtifactUrl.Key(new Uri(p.url)))), 0, 8).Replace("-", "").ToLowerInvariant() + ".jpg";
            return Path.Combine(ThumbDir, p.thumb);
        }
        public void Save()
        {
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(Items));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
    }
}
