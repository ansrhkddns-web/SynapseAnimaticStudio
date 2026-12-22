using System;
using System.Text.RegularExpressions;

namespace SynapseAnimaticStudio
{
    /// 열 수 있는 주소: 클로드 아티팩트와 이 PC의 미리보기(localhost)뿐이다.
    static class ArtifactUrl
    {
        static readonly Regex Path = new Regex(@"^/(artifact|public/artifacts|code/artifact)/([A-Za-z0-9_-]{6,})/?$");
        public static Uri Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length > 2000) return null;
            s = s.Trim();
            var m = Regex.Match(s, @"https?://[^\s<>""')\]]+");
            if (m.Success) s = m.Value; else if (s.StartsWith("claude.ai/")) s = "https://" + s;
            if (!Uri.TryCreate(s, UriKind.Absolute, out Uri u) || u.UserInfo != "") return null;
            if (u.Scheme == "https" && u.Host == "claude.ai" && Path.IsMatch(u.AbsolutePath)) return u;
            if (u.Scheme == "http" && (u.Host == "localhost" || u.Host == "127.0.0.1")) return u;
            return null;
        }
        /// 같은 아티팩트인지 가리는 열쇠. 뒤에 붙는 ?·# 는 빼고 본다.
        public static string Key(Uri u) => (u.Host + ":" + u.Port + u.AbsolutePath).TrimEnd('/');
        public static bool Same(string a, Uri b) => Uri.TryCreate(a, UriKind.Absolute, out Uri u) && Key(u) == Key(b);
        /// 로그인이 끝나고 떨어지는 클로드 첫 화면들. 여기로 오면 열려던 아티팩트로 돌려보낸다.
        public static bool IsClaudeHome(string s) => Uri.TryCreate(s, UriKind.Absolute, out Uri u) && u.Host == "claude.ai" && Regex.IsMatch(u.AbsolutePath, "^/(new|chats|recents|home)?/?$");
        public static bool IsLogin(string s) => Uri.TryCreate(s, UriKind.Absolute, out Uri u) && (u.Host != "claude.ai" && u.Host != "localhost" && u.Host != "127.0.0.1" || u.AbsolutePath.StartsWith("/login") || u.AbsolutePath.StartsWith("/magic-link"));
        /// 로그인 창처럼 프로그램 안에서 떠야 하는 새 창
        public static bool KeepInside(string s)
        {
            if (!Uri.TryCreate(s, UriKind.Absolute, out Uri u)) return true;
            if (u.Scheme != "https" && u.Scheme != "http") return true;
            string h = u.Host;
            return h == "claude.ai" && !Path.IsMatch(u.AbsolutePath) || h == "accounts.google.com" || h == "appleid.apple.com" || h == "login.microsoftonline.com";
        }
    }
}
