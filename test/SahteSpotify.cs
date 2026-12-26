using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

// Spotify'ın yerine geçen deneme sunucusu: giriş, anahtar yenileme, çalma listesi. İstekler ekrana (dosyaya) yazılır.
class SahteSpotify
{
    static void Main()
    {
        var d = new HttpListener();
        d.Prefixes.Add("http://127.0.0.1:43118/");
        d.Start();
        string ozet = null;
        while (true)
        {
            var b = d.GetContext();
            var q = b.Request.QueryString;
            string yol = b.Request.Url.AbsolutePath, govde = new StreamReader(b.Request.InputStream).ReadToEnd(), yanit = "";
            int kod = 200;
            Console.WriteLine(b.Request.HttpMethod + " " + b.Request.Url.PathAndQuery + " " + govde);
            if (yol == "/authorize")
            {
                ozet = q["code_challenge"];
                kod = 302;
                b.Response.RedirectLocation = q["redirect_uri"] + "?code=kod1&state=" + q["state"];
            }
            else if (yol == "/api/token" && govde.Contains("code=kod1"))
            {
                string gizli = govde.Split('&').First(x => x.StartsWith("code_verifier=")).Substring(14);
                string h = Convert.ToBase64String(SHA256.Create().ComputeHash(Encoding.ASCII.GetBytes(gizli))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                if (h != ozet) kod = 400;
                else yanit = "{\"access_token\":\"bayat\",\"refresh_token\":\"y1\",\"expires_in\":3600}"; // hemen reddedilir, yenileme denensin
            }
            else if (yol == "/api/token" && (govde.Contains("refresh_token=y1&") || govde.Contains("refresh_token=y2&"))) yanit = "{\"access_token\":\"taze\",\"refresh_token\":\"y2\",\"expires_in\":3600}";
            else if (yol == "/api/token") kod = 400;
            else if (b.Request.Headers["Authorization"] != "Bearer taze") kod = 401;
            else if (yol == "/me/player") yanit = "{\"context\":{\"type\":\"playlist\",\"uri\":\"spotify:playlist:L1\"},\"item\":{\"name\":\"Deneme parçası 1\",\"uri\":\"spotify:track:p1\",\"artists\":[{\"name\":\"Örnek Sanatçı\",\"uri\":\"spotify:artist:s1\"}]}}";
            else if (yol == "/playlists/L1") yanit = "{\"name\":\"Gece sürüşü\"}";
            else if (yol == "/playlists/L1/items")
            {
                int bas = int.Parse(q["offset"]);
                yanit = "{\"total\":120,\"items\":[" + string.Join(",", Enumerable.Range(bas + 1, Math.Min(50, 120 - bas)).Select(i => i == 3 ? "{\"item\":null}" :
                    "{\"item\":{\"name\":\"Liste şarkısı " + i + "\",\"uri\":\"spotify:track:p" + i + "\",\"artists\":[{\"name\":\"Örnek Sanatçı\",\"uri\":\"spotify:artist:s1\"}]}}")) + "]}";
            }
            else if (yol == "/me/player/play") kod = 204;
            else kod = 404;
            b.Response.StatusCode = kod;
            b.Response.Close(Encoding.UTF8.GetBytes(yanit), true);
        }
    }
}
