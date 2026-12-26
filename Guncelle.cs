using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using WF = System.Windows.Forms;

// surum.json: main'deki son sürüm ve yenilikleri. Aynı dosya exe'nin içine de gömülür.
[DataContract]
public class SurumBilgisi
{
    [DataMember(Name = "surum")] public string Surum;
    [DataMember(Name = "yenilikler")] public List<string> Yenilikler;

    public static SurumBilgisi Coz(Stream s) { return (SurumBilgisi)new DataContractJsonSerializer(typeof(SurumBilgisi)).ReadObject(s); }

    public static bool Yeni(string uzak, string eldeki)
    {
        Version u, e;
        return Version.TryParse(uzak, out u) && Version.TryParse(eldeki, out e) && u > e;
    }
}

// Uygulama içi güncelleme: açılıştan 30 saniye sonra, ardından saatte bir sürüme bakar; yenisi varsa bir kez haber verir.
// Kurulumu kurulum/install.ps1 -Sessiz yapar: derler, Widgy'yi kapattırır, yenisini açar.
public partial class Uygulama
{
    const string Kaynak = "https://raw.githubusercontent.com/mew1010/Widgy/main/";
    public enum Guncelleme { Yok, Bakiliyor, Guncel, Var, Kuruluyor, Hata }
    public Guncelleme GuncelDurum;
    public string GuncelYazi = "";
    string yeniSurum, haberVerilen;
    bool balonGuncelleme;
    readonly DispatcherTimer guncelSaat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };

    public static string Surum { get { return typeof(Uygulama).Assembly.GetName().Version.ToString(3); } }
    string VeriKlasoru { get { return Path.GetDirectoryName(Path.GetFullPath(secimYolu)); } }

    // Bütün bildirimler buradan geçer: tıklanınca neyin açılacağını en son gösterilen belirler.
    public void Balon(int sure, string baslik, string yazi, WF.ToolTipIcon simge, bool guncelleme = false)
    {
        balonGuncelleme = guncelleme;
        tepsi.ShowBalloonTip(sure, baslik, string.IsNullOrEmpty(yazi) ? baslik : yazi, simge);
    }

    void GuncellemeyiBaslat(bool guncellendi, bool guncellenemedi)
    {
        guncelSaat.Tick += (s, e) => { guncelSaat.Interval = TimeSpan.FromHours(1); GuncellemeBak(true, false); };
        guncelSaat.Start();
        if (guncellenemedi)
        {
            // Kurucu Widgy'yi kapattıktan sonra takıldı ve eskisini geri açtı; nedeni bu dosyada.
            string dosya = Path.Combine(VeriKlasoru, "guncelleme.txt"), hata = Oku(dosya);
            try { File.Delete(dosya); } catch (Exception) { }
            GuncelDurumu(Guncelleme.Hata, "Güncellenemedi: " + hata);
            GuncelBalonu("Widgy güncellenemedi", hata);
        }
        if (!guncellendi) return;
        using (var s = typeof(Uygulama).Assembly.GetManifestResourceStream("surum.json"))
            // Windows bildirimde en çok 255 harf gösterir.
            GuncelBalonu("Widgy " + Surum + " kuruldu", "• " + string.Join("\n• ", SurumBilgisi.Coz(s).Yenilikler.Take(2)));
    }

    void GuncelBalonu(string baslik, string yazi)
    {
        Balon(10000, baslik, yazi, WF.ToolTipIcon.Info, true);
    }

    void GuncelDurumu(Guncelleme durum, string yazi)
    {
        GuncelDurum = durum;
        GuncelYazi = yazi;
        if (secim != null) secim.Yenile();
        if (limit != null) limit.GuncelYaz();
    }

    // Seçim penceresindeki ve Limitler'in ayarlarındaki güncelleme satırı.
    public void GuncelYaz(TextBlock yazi, Button dugme)
    {
        yazi.Text = "Sürüm " + Surum + (GuncelYazi == "" ? "" : "  ·  " + GuncelYazi);
        yazi.ToolTip = GuncelDurum == Guncelleme.Hata ? GuncelYazi : null;
        dugme.Content = GuncelDurum == Guncelleme.Var ? "Güncelle" : "Güncelleme ara";
        dugme.IsEnabled = GuncelDurum != Guncelleme.Bakiliyor && GuncelDurum != Guncelleme.Kuruluyor;
    }

    public void GuncelBas() { if (GuncelDurum == Guncelleme.Var) Guncelle(); else GuncellemeBak(false, false); }

    // sessiz: kendiliğinden bakıldı, yalnızca yeni sürüm varsa haber verilir. kur: bulunca hemen kurulsun (tepsi menüsü).
    public async void GuncellemeBak(bool sessiz, bool kur)
    {
        if (GuncelDurum == Guncelleme.Bakiliyor || GuncelDurum == Guncelleme.Kuruluyor) return;
        if (!sessiz) GuncelDurumu(Guncelleme.Bakiliyor, "Bakılıyor…");
        SurumBilgisi son = null;
        string hata = null;
        try { son = await Task.Run(() => SonSurum()); }
        catch (Exception h) { hata = h.Message; }
        // Sessiz bakış sürerken kullanıcı kurmaya başlamış olabilir.
        if (Kapaniyor || GuncelDurum == Guncelleme.Kuruluyor || sessiz && GuncelDurum == Guncelleme.Bakiliyor) return;
        if (son == null)
        {
            if (sessiz) return;
            GuncelDurumu(Guncelleme.Hata, "Bakılamadı: " + hata);
            if (kur) GuncelBalonu("Güncelleme denetlenemedi", hata);
            return;
        }
        if (!SurumBilgisi.Yeni(son.Surum, Surum))
        {
            if (sessiz) return;
            GuncelDurumu(Guncelleme.Guncel, "En son sürüm");
            if (kur) GuncelBalonu("Widgy güncel", "Sürüm " + Surum);
            return;
        }
        yeniSurum = son.Surum;
        GuncelDurumu(Guncelleme.Var, yeniSurum + " hazır");
        if (kur) Guncelle();
        else if (sessiz && haberVerilen != yeniSurum)
        {
            haberVerilen = yeniSurum;
            GuncelBalonu("Widgy " + yeniSurum + " hazır", "Güncellemek için buraya tıkla.");
        }
    }

    static SurumBilgisi SonSurum()
    {
        string deneme = Environment.GetEnvironmentVariable("WIDGY_SURUM"); // yalnız deneme için: internet yerine bu dosya
        if (!string.IsNullOrEmpty(deneme)) using (var s = File.OpenRead(deneme)) return SurumBilgisi.Coz(s);
        return SurumBilgisi.Coz(new MemoryStream(Indir("surum.json")));
    }

    static byte[] Indir(string dosya)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        using (var w = new WebClient()) return w.DownloadData(Kaynak + dosya);
    }

    // Betik ayrı süreçtir ve Widgy kapanınca da sürer. Derleyemezse Widgy hiç kapanmaz, nedeni burada görünür.
    public async void Guncelle()
    {
        if (GuncelDurum == Guncelleme.Kuruluyor || GuncelDurum == Guncelleme.Bakiliyor) return;
        GuncelDurumu(Guncelleme.Kuruluyor, "İndiriliyor…");
        string ilerleme = Path.Combine(VeriKlasoru, "guncelleme.txt"), betik = Path.Combine(VeriKlasoru, "widgy-guncelle-" + Guid.NewGuid().ToString("N") + ".ps1");
        string hata = null;
        try
        {
            Directory.CreateDirectory(VeriKlasoru);
            File.Delete(ilerleme);
            string deneme = Environment.GetEnvironmentVariable("WIDGY_INSTALL_PS1");
            await Task.Run(() => File.WriteAllBytes(betik, string.IsNullOrEmpty(deneme) ? Indir("kurulum/install.ps1") : File.ReadAllBytes(deneme)));
            if (Kapaniyor) { File.Delete(betik); return; } // İndirirken Çıkış denmiş.
            using (var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + betik + "\" -Sessiz") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }))
            {
                while (!p.HasExited)
                {
                    await Task.Delay(400);
                    string adim = Oku(ilerleme);
                    if (!Kapaniyor && adim != "") GuncelDurumu(Guncelleme.Kuruluyor, adim);
                }
                hata = Oku(ilerleme);
                if (hata == "") hata = "Kurucu beklenmedik biçimde kapandı (kod " + p.ExitCode + ").";
            }
        }
        catch (Exception h) { hata = h.Message; }
        if (Kapaniyor) return;
        try { File.Delete(betik); File.Delete(ilerleme); } catch (Exception) { }
        GuncelDurumu(Guncelleme.Hata, "Güncellenemedi: " + hata);
        GuncelBalonu("Widgy güncellenemedi", hata);
        // Bu sırada seçim penceresi kapatıldıysa ve başka widget yoksa Widgy görünmez kalmasın.
        if (secim == null && Widgetlar.TrueForAll(w => !w.Acik())) SecimAc();
    }

    static string Oku(string dosya)
    {
        try { return File.ReadAllText(dosya, Encoding.UTF8).Trim(); } catch (Exception) { return ""; } // Yok ya da o an yazılıyor.
    }
}
