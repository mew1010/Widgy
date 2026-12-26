using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

// Spotify hesabı (isteğe bağlı): Windows'un bildirmediği çalma listesi, şarkıları ve sanatçı sayfası buradan gelir.
// Herkes kendi Spotify uygulama kaydını kullanır; Spotify küçük uygulamalara beşten çok kullanıcı vermiyor.

[DataContract]
public class SpotifyAd
{
    [DataMember(Name = "name", EmitDefaultValue = false)] public string Ad;
    [DataMember(Name = "uri")] public string Adres;
}

[DataContract]
public class SpotifyParca
{
    [DataMember(Name = "name")] public string Ad { get; set; }
    [DataMember(Name = "uri")] public string Adres;
    [DataMember(Name = "artists")] public List<SpotifyAd> Sanatcilar;
    public string Kim { get { return Sanatcilar == null ? "" : string.Join(", ", Sanatcilar.Select(s => s.Ad)); } }
    public bool Calan { get; set; }
    public override string ToString() { return Kim == "" ? Ad : Ad + ", " + Kim; } // ekran okuyucu bunu okur
}

[DataContract]
public class SpotifyDurum
{
    [DataMember(Name = "context")] public SpotifyAd Baglam;
    [DataMember(Name = "item")] public SpotifyParca Parca;
}

[DataContract]
public class SpotifySatiri
{
    [DataMember(Name = "item")] public SpotifyParca Yeni;
    [DataMember(Name = "track")] public SpotifyParca Eski; // Beğenilen Şarkılar hâlâ bu adla gelir
}

[DataContract]
public class SpotifySayfasi
{
    [DataMember(Name = "total")] public int Toplam;
    [DataMember(Name = "items")] public List<SpotifySatiri> Satirlar;
}

[DataContract]
public class SpotifyAnahtari
{
    [DataMember(Name = "access_token")] public string Erisim;
    [DataMember(Name = "refresh_token")] public string Yenileme;
    [DataMember(Name = "expires_in")] public int Saniye;
}

[DataContract]
public class SpotifyBaslat
{
    [DataMember(Name = "context_uri")] public string Baglam;
    [DataMember(Name = "offset")] public SpotifyAd Parca;
}

// Kod: Spotify'ın yanıt kodu; 401 yeniden bağlanmak gerek, 0 yanıt yok.
public class SpotifyHatasi : Exception
{
    public readonly int Kod;
    public SpotifyHatasi(int kod) : base("Spotify " + kod) { Kod = kod; }
}

// Ağ işi yapan yöntemler arayüz iş parçacığında çağrılmaz.
public class SpotifyHesabi
{
    public const string Donus = "http://127.0.0.1:43117/widgy";
    public const int SayfaBoyu = 50; // Spotify'ın üst sınırı
    const string izinler = "user-read-playback-state user-modify-playback-state playlist-read-private playlist-read-collaborative user-library-read";

    // Yalnız deneme için: Spotify yerine bu bilgisayardaki sahte sunucu.
    static readonly string deneme = (Environment.GetEnvironmentVariable("WIDGY_SPOTIFY_DENEME") ?? "").StartsWith("http://127.0.0.1:", StringComparison.Ordinal) ? Environment.GetEnvironmentVariable("WIDGY_SPOTIFY_DENEME") : null;
    static readonly string giris = deneme ?? "https://accounts.spotify.com", api = deneme ?? "https://api.spotify.com/v1";

    readonly string dosya;
    readonly object kilit = new object(), dosyaKilidi = new object(); // kilit ağ isteği boyunca tutulur, arayüz onu beklemez
    string yenileme, erisim;
    DateTime biter;
    bool birakildi;
    volatile HttpListener dinleyici;

    public string Kimlik { get; private set; }
    public bool Bagli { get { return yenileme != null; } }

    // Satırlar: uygulama kimliği, bu Windows hesabına şifrelenmiş yenileme anahtarı.
    public SpotifyHesabi(string dosya)
    {
        this.dosya = dosya;
        try
        {
            var satir = File.ReadAllLines(dosya);
            if (satir.Length < 2 || !KimlikMi(satir[0])) return;
            Kimlik = satir[0];
            if (satir[1] != "") yenileme = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(satir[1]), null, DataProtectionScope.CurrentUser));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (FormatException) { }
        catch (CryptographicException) { } // Başka bilgisayardan kopyalanmış dosya; yeniden bağlanılır.
    }

    public static bool KimlikMi(string s) { return Regex.IsMatch(s, "^[0-9a-fA-F]{32}$"); }

    void Kaydet()
    {
        try { lock (dosyaKilidi) if (!birakildi) File.WriteAllLines(dosya, new[] { Kimlik, yenileme == null ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(yenileme), null, DataProtectionScope.CurrentUser)) }); }
        catch (IOException) { } // Yazılamazsa bağlantı bu açılışta yine geçerlidir.
        catch (UnauthorizedAccessException) { }
    }

    // Silinemezse hata verir. Bu nesne artık kullanılmaz.
    public void Birak()
    {
        Vazgec();
        lock (dosyaKilidi) { birakildi = true; File.Delete(dosya); }
    }

    // ---- Giriş (PKCE: gizli anahtar gerekmez) ----

    public void Vazgec()
    {
        var d = dinleyici;
        if (d != null) d.Abort();
    }

    // Tarayıcıda Spotify'ın onay sayfası açılır, yanıt bu bilgisayara döner. Onaya ya da Vazgec'e kadar bekler.
    public void Baglan(string kimlik)
    {
        string gizli = Rastgele(), durum = Rastgele(), kod = null;
        using (var d = new HttpListener())
        {
            d.Prefixes.Add(new Uri(Donus).GetLeftPart(UriPartial.Authority) + "/");
            d.Start();
            dinleyici = d;
            using (Process.Start(giris + "/authorize?response_type=code&code_challenge_method=S256&client_id=" + kimlik + "&scope=" + Uri.EscapeDataString(izinler) +
                "&redirect_uri=" + Uri.EscapeDataString(Donus) + "&state=" + durum + "&code_challenge=" + Ozet(gizli))) { }
            while (kod == null)
            {
                var b = d.GetContext();
                var q = b.Request.QueryString;
                bool bizim = b.Request.Url.AbsolutePath == "/widgy" && q["state"] == durum; // başka sayfaların istekleri sayılmaz
                kod = bizim ? q["code"] : null;
                b.Response.StatusCode = bizim ? 200 : 404;
                b.Response.ContentType = "text/html; charset=utf-8";
                b.Response.Close(Encoding.UTF8.GetBytes(!bizim ? "" : "<title>Widgy</title><p style='font:18px Segoe UI;margin:40px'>" + (kod == null ? "Spotify bağlanmadı." : "Widgy'ye dönebilirsin.") + " Bu sekmeyi kapat."), true);
                if (bizim && kod == null) throw new SpotifyHatasi(403);
            }
        }
        lock (kilit) AnahtarAl(kimlik, "grant_type=authorization_code&code=" + Uri.EscapeDataString(kod) + "&redirect_uri=" + Uri.EscapeDataString(Donus) + "&code_verifier=" + gizli);
    }

    static string Rastgele()
    {
        var b = new byte[48];
        using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
        return Duz(b);
    }

    public static string Ozet(string gizli) { using (var s = SHA256.Create()) return Duz(s.ComputeHash(Encoding.ASCII.GetBytes(gizli))); }
    static string Duz(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

    void AnahtarAl(string kimlik, string govde)
    {
        var a = Coz<SpotifyAnahtari>(Gonder("POST", giris + "/api/token", Encoding.ASCII.GetBytes(govde + "&client_id=" + kimlik), "application/x-www-form-urlencoded", null));
        Kimlik = kimlik;
        erisim = a.Erisim;
        biter = DateTime.UtcNow.AddSeconds(a.Saniye - 60);
        yenileme = a.Yenileme ?? yenileme; // Spotify her seferinde yenisini vermez
        Kaydet();
    }

    // eski: az önce reddedilen anahtar.
    string Anahtar(string eski)
    {
        lock (kilit)
        {
            if (erisim != null && erisim != eski && DateTime.UtcNow < biter) return erisim;
            if (yenileme == null) throw new SpotifyHatasi(401);
            try { AnahtarAl(Kimlik, "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(yenileme)); }
            catch (SpotifyHatasi h)
            {
                if (h.Kod != 400 && h.Kod != 401) throw;
                yenileme = null; // izin kaldırılmış ya da süresi dolmuş
                Kaydet();
                throw new SpotifyHatasi(401);
            }
            return erisim;
        }
    }

    // ---- İstekler ----

    byte[] Istek(string yontem, string yol, byte[] govde)
    {
        string a = Anahtar(null);
        try { return Gonder(yontem, api + yol, govde, "application/json", a); }
        catch (SpotifyHatasi h) { if (h.Kod != 401) throw; }
        return Gonder(yontem, api + yol, govde, "application/json", Anahtar(a));
    }

    static byte[] Gonder(string yontem, string adres, byte[] govde, string tur, string anahtar)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        var r = (HttpWebRequest)WebRequest.Create(adres);
        r.Method = yontem;
        r.Timeout = r.ReadWriteTimeout = 10000;
        if (anahtar != null) r.Headers["Authorization"] = "Bearer " + anahtar;
        try
        {
            if (govde != null)
            {
                r.ContentType = tur;
                using (var g = r.GetRequestStream()) g.Write(govde, 0, govde.Length);
            }
            using (var y = r.GetResponse())
            using (var s = y.GetResponseStream())
            {
                var m = new MemoryStream();
                s.CopyTo(m);
                return m.ToArray();
            }
        }
        catch (WebException h)
        {
            using (var y = h.Response as HttpWebResponse) throw new SpotifyHatasi(y == null ? 0 : (int)y.StatusCode);
        }
    }

    public static T Coz<T>(byte[] json) where T : class
    {
        if (json.Length == 0) return null;
        using (var s = new MemoryStream(json)) return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(s);
    }

    // Hiçbir yerde çalmıyorsa null.
    public SpotifyDurum Durum() { return Coz<SpotifyDurum>(Istek("GET", "/me/player", null)); }

    public static bool Begenilen(string baglam) { return Regex.IsMatch(baglam ?? "", "^spotify:(user:[^:]+:)?collection$"); }

    // Çalma listesi değilse (albüm, sanatçı sayfası) null.
    public static string ListeNo(string baglam)
    {
        var m = Regex.Match(baglam ?? "", "^spotify:(?:user:[^:]+:)?playlist:([A-Za-z0-9]+)$");
        return m.Success ? m.Groups[1].Value : null;
    }

    public string ListeAdi(string baglam)
    {
        if (Begenilen(baglam)) return "Beğenilen Şarkılar";
        string no = ListeNo(baglam);
        if (no == null) return null;
        try { return Coz<SpotifyAd>(Istek("GET", "/playlists/" + no + "?fields=name", null)).Ad; }
        catch (SpotifyHatasi h) { if (h.Kod != 403 && h.Kod != 404) throw; }
        return "Spotify listesi"; // Spotify kendi hazırladığı listeleri vermiyor
    }

    public SpotifySayfasi Sarkilar(string baglam, int bas)
    {
        return Coz<SpotifySayfasi>(Istek("GET", (Begenilen(baglam) ? "/me/tracks" : "/playlists/" + ListeNo(baglam) + "/items") + "?limit=" + SayfaBoyu + "&offset=" + bas, null));
    }

    public void Cal(string baglam, string parca)
    {
        var m = new MemoryStream();
        new DataContractJsonSerializer(typeof(SpotifyBaslat)).WriteObject(m, new SpotifyBaslat { Baglam = baglam, Parca = new SpotifyAd { Adres = parca } });
        Istek("PUT", "/me/player/play", m.ToArray());
    }
}

// Bağlama penceresi: Spotify'da uygulama kaydı açmanın adımları ve kimlik kutusu.
public class SpotifyPenceresi : Window
{
    readonly SpotifyHesabi hesap;
    readonly TextBox kimlik;
    readonly TextBlock durum;
    readonly Button baglan;
    readonly Action bitti;
    bool kapandi;

    public SpotifyPenceresi(SpotifyHesabi hesap, Action bitti)
    {
        this.hesap = hesap;
        this.bitti = bitti;
        Title = "Spotify hesabını bağla";
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var kok = (FrameworkElement)XamlReader.Parse(govde);
        kimlik = (TextBox)kok.FindName("kimlik");
        durum = (TextBlock)kok.FindName("durum");
        baglan = (Button)kok.FindName("baglan");
        ((TextBox)kok.FindName("adres")).Text = SpotifyHesabi.Donus;
        kimlik.Text = hesap.Kimlik ?? "";
        ((Button)kok.FindName("sayfa")).Click += (s, e) => { try { using (Process.Start("https://developer.spotify.com/dashboard")) { } } catch (Exception) { durum.Text = "Tarayıcı açılamadı: developer.spotify.com/dashboard"; } };
        ((Button)kok.FindName("kopyala")).Click += (s, e) => { try { Clipboard.SetText(SpotifyHesabi.Donus); durum.Text = "Adres kopyalandı"; } catch (Exception) { durum.Text = "Kopyalanamadı; adresi elle seç"; } };
        baglan.Click += (s, e) => Baglan();
        Closed += (s, e) => { kapandi = true; hesap.Vazgec(); };
        Content = kok;
    }

    async void Baglan()
    {
        string k = kimlik.Text.Trim(), hata = null;
        if (!SpotifyHesabi.KimlikMi(k)) { durum.Text = "Client ID 32 harf ve rakamdan oluşur"; return; }
        baglan.IsEnabled = false;
        durum.Text = "Tarayıcıda Spotify'ın sorusunu onayla…";
        try { await Task.Run(() => hesap.Baglan(k)); }
        catch (SpotifyHatasi h) { hata = h.Kod == 403 ? "Spotify'da onay verilmedi" : h.Kod == 0 ? "Spotify'a ulaşılamadı" : "Spotify kabul etmedi; Client ID'yi ve adresi denetle"; }
        catch (Exception) { hata = "Bağlanamadı; yeniden dene"; }
        if (hata == null) { if (!kapandi) Close(); bitti(); return; }
        if (kapandi) return;
        baglan.IsEnabled = true;
        durum.Text = hata;
    }

    const string govde = @"
<StackPanel xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Width='400' Background='#1E1F23' TextElement.Foreground='White' TextElement.FontSize='13' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI'>
  <StackPanel.Resources>
    <Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style>
    <Style TargetType='TextBox'>
      <Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='White'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Border CornerRadius='8' Background='#24FFFFFF' Padding='7,6'><ScrollViewer x:Name='PART_ContentHost'/></Border></ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='Button'>
      <Setter Property='Foreground' Value='White'/><Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='k' CornerRadius='8' Background='#30FFFFFF' BorderThickness='1' BorderBrush='Transparent' Padding='12,6'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='k' Property='Background' Value='#48FFFFFF'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='k' Property='BorderBrush' Value='White'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='k' Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </StackPanel.Resources>
  <StackPanel Margin='18'>
    <TextBlock Text='Çalma listesini görmek ve listeden şarkı seçmek için Spotify Premium ve bir kez yapılacak bu kayıt gerekir.'/>
    <TextBlock Margin='0,14,0,6' Text='1. Spotify geliştirici sayfasında hesabınla giriş yap, Create app düğmesine bas. Ad ve açıklamaya istediğini yaz, Web API kutusunu işaretle.'/>
    <Button x:Name='sayfa' Content='Geliştirici sayfasını aç'/>
    <TextBlock Margin='0,14,0,6' Text='2. Redirect URIs kutusuna bu adresi ekle, sonra kaydet:'/>
    <DockPanel>
      <Button x:Name='kopyala' DockPanel.Dock='Right' Margin='8,0,0,0' Content='Kopyala'/>
      <TextBox x:Name='adres' IsReadOnly='True' AutomationProperties.Name='Dönüş adresi'/>
    </DockPanel>
    <TextBlock Margin='0,14,0,6' Text='3. Açılan sayfadaki Client ID değerini buraya yapıştır. Client secret gerekmez, kimseye verme.'/>
    <TextBox x:Name='kimlik' MaxLength='64' AutomationProperties.Name='Client ID'/>
    <Button x:Name='baglan' Margin='0,14,0,0' IsDefault='True' Content='Bağlan'/>
    <TextBlock x:Name='durum' Margin='0,10,0,0' MinHeight='18' Foreground='#D6D6DB'/>
  </StackPanel>
</StackPanel>";
}
