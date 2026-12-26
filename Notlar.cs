using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Widgy")]
[assembly: System.Reflection.AssemblyProduct("Widgy")]
[assembly: System.Reflection.AssemblyVersion("0.11.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.11.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.11.0")]

[DataContract]
public class Sayfa
{
    [DataMember] public string Metin = "";
    // Metnin her harfi için bir işaret (Yazi.Isaret); hiç biçim yoksa null.
    [DataMember] public string Bicim;
    // Liste görünümünde biten satır "☑ " ile başlar; metin her iki görünümde de aynıdır.
    [DataMember] public bool Liste;
    // Resimler klasöründeki dosya adları; resim yoksa null.
    [DataMember] public List<string> Resimler;
    // Yoksa null.
    [DataMember] public List<Cikartma> Cikartmalar;
    // Kağıda basılı numara; sayfa yırtılsa da değişmez.
    [DataMember] public int Numara = 1;
    // Sayfanın solundaki renkli ayraç: null ise yoktur, "" ise başlıksızdır.
    [DataMember] public string Ayrac;
    [DataMember] public int AyracRenk;
    // Sayfayı Claude eklediyse sunucudaki sıra numarası; aynı not ikinci kez eklenmesin diye saklanır.
    [DataMember] public string GelenId;

    public bool BosSayfa { get { return Ayrac == null && string.IsNullOrWhiteSpace(Metin) && (Resimler == null || Resimler.Count == 0) && (Cikartmalar == null || Cikartmalar.Count == 0); } }

    // İçindekilerde görünen ad: ayracın başlığı, yoksa ilk dolu satır.
    public string SayfaAdi()
    {
        if (!string.IsNullOrWhiteSpace(Ayrac)) return Ayrac.Trim();
        return (Metin ?? "").Split('\n').Select(x => (x.StartsWith("☑ ") ? x.Substring(2) : x).Trim()).FirstOrDefault(x => x != "")
            ?? (Resimler != null && Resimler.Count > 0 ? "(resim)" : Cikartmalar != null && Cikartmalar.Count > 0 ? "(çıkartma)" : "(boş sayfa)");
    }

    public void Al(Sayfa s) { Metin = s.Metin; Bicim = s.Bicim; Liste = s.Liste; Resimler = s.Resimler; Cikartmalar = s.Cikartmalar; Numara = s.Numara; Ayrac = s.Ayrac; AyracRenk = s.AyracRenk; GelenId = s.GelenId; }

    // Türkçe küçük harf; ı ile i aynı sayılır, ö/ş gibi işaretleri IgnoreNonSpace eler.
    static string Sade(string s) { return s.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Replace('ı', 'i'); }

    // Aranan sözün metindeki ilk yeri, yoksa -1.
    public static int Yeri(string metin, string aranan)
    {
        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(Sade(metin ?? ""), Sade(aranan), CompareOptions.IgnoreNonSpace);
    }

    public static bool Gecer(string metin, string aranan) { return Yeri(metin, aranan) >= 0; }
}

// Defterin tamamı. Kendi Metin, Liste ve Resimler alanları açık olan sayfadır; ötekiler iki listede durur.
[DataContract]
public class Not : Sayfa
{
    [DataMember] public List<Sayfa> Onceki, Sonraki;
    // Yırtılıp geri takılmamış sayfaların izleri: telde kalan parçalar bunlardan çizilir.
    [DataMember] public List<int> Artiklar;
    // Iz 0 değilse bu bir defter değil, izi aynı olan defterden yırtılmış sayfadır.
    // Yer yalnızca numarasız eski kayıtlarda kullanılır: yırtıldığı andaki sırası.
    [DataMember] public int Iz, Yer;
    // Defterde verilmiş en büyük sayfa numarası, yırtılanlar dahil.
    [DataMember] public int SonNumara = 1;
    [DataMember] public string Baslik = "";
    [DataMember] public double X, Y, En = OlaganEn, Boy = OlaganBoy;
    public const double OlaganEn = 444, OlaganBoy = 560;
    [DataMember] public int Renk;
    // Yazı tipinin sırası ve punto; 0 punto, seçilmemiş demektir.
    [DataMember] public int YaziTipi, Punto;
    // Kagit: NotPenceresi.kagitAdlari sırası. Kenarda: yapışık olduğu ekran kenarı (0 yok, 1 sol, 2 sağ, 3 üst, 4 alt).
    [DataMember] public int Kagit, Kenarda;
    [DataMember] public bool Ustte;
    [DataMember] public string SonTarih, Silindi, Hatirlatma;
    [DataMember] public bool Hatirlatildi, Katli;
    // Tekrar kaç günde bir olduğudur (0: yok). Ertelendi, tekrarın asıl saatini bozmadan bir sonraki uyarıyı kaydırır.
    [DataMember] public int Tekrar;
    [DataMember] public string Ertelendi;
    // Yırtık kağıt kapak cebinde: penceresi yoktur.
    [DataMember] public bool Cepte;
    // Çarpıyla kapatıldı: program yeniden açılınca da kapalı kalır.
    [DataMember] public bool Kapali;

    // Açık sayfanın defterde kalanlar arasındaki sırası, 0'dan başlar.
    public int Sira { get { return Onceki == null ? 0 : Onceki.Count; } }

    // Eski kayıtlara numara verir: yırtılanlar, yırtılışın tersi sırayla yerine konarak ilk sıra bulunur.
    public static void Numarala(List<Not> notlar)
    {
        foreach (var n in notlar.Where(n => n.Iz == 0 && n.Numara == 0))
        {
            var t = (n.Onceki ?? new List<Sayfa>()).Concat(new Sayfa[] { n }).Concat(n.Sonraki ?? new List<Sayfa>()).ToList();
            foreach (int iz in Enumerable.Reverse(n.Artiklar ?? new List<int>()))
            {
                var k = notlar.FirstOrDefault(x => x.Iz == iz);
                if (k != null) t.Insert(Math.Min(k.Yer, t.Count), k);
            }
            for (int i = 0; i < t.Count; i++) t[i].Numara = i + 1;
            n.SonNumara = t.Count;
        }
        // Defteri silinmiş sayfalar.
        foreach (var k in notlar.Where(k => k.Numara == 0)) k.Numara = k.Yer + 1;
    }

    public List<Sayfa> Tumu()
    {
        var acik = new Sayfa();
        acik.Al(this);
        return (Onceki ?? new List<Sayfa>()).Concat(new[] { acik }).Concat(Sonraki ?? new List<Sayfa>()).ToList();
    }

    // i. sayfayı açar. Sondaki boş sayfalar açık değilse atılır; ileri çevirince yenisi gelir.
    void Yerlestir(List<Sayfa> t, int i)
    {
        while (t.Count > i + 1 && t[t.Count - 1].BosSayfa)
        {
            if (t[t.Count - 1].Numara == SonNumara) SonNumara--;
            t.RemoveAt(t.Count - 1);
        }
        Al(t[i]);
        Onceki = t.Take(i).ToList();
        Sonraki = t.Skip(i + 1).ToList();
    }

    public void Git(int i)
    {
        var t = Tumu();
        if (i == t.Count) t.Add(new Sayfa { Numara = ++SonNumara });
        Yerlestir(t, i);
    }

    // Açık sayfadan bir öncekini defterden ayırır.
    public Not Kopar(int iz)
    {
        var t = Tumu();
        int i = Sira - 1;
        var k = new Not { Iz = iz, Renk = Renk, Ustte = Ustte, YaziTipi = YaziTipi, Punto = Punto, Kagit = Kagit };
        k.Al(t[i]);
        t.RemoveAt(i);
        Yerlestir(t, i);
        if (Artiklar == null) Artiklar = new List<int>();
        Artiklar.Add(iz);
        return k;
    }

    public void Tak(Not k)
    {
        var t = Tumu();
        int i = t.Count(x => x.Numara < k.Numara);
        var s = new Sayfa();
        s.Al(k);
        t.Insert(i, s);
        Yerlestir(t, i);
        Artiklar.Remove(k.Iz);
    }

    // Başka defterden gelen kağıdı yeni numarayla sona takar ve o sayfayı açar.
    public void SonaTak(Not k)
    {
        var t = Tumu();
        for (; t.Count > 0 && t[t.Count - 1].BosSayfa; t.RemoveAt(t.Count - 1)) if (t[t.Count - 1].Numara == SonNumara) SonNumara--;
        var s = new Sayfa();
        s.Al(k);
        s.Numara = ++SonNumara;
        t.Add(s);
        Yerlestir(t, t.Count - 1);
    }

    // Açık sayfa değişmeden defterin sonuna sayfa ekler.
    public void SonaEkle(string metin, string gelenId = null)
    {
        if (Sonraki == null) Sonraki = new List<Sayfa>();
        Sonraki.Add(new Sayfa { Numara = ++SonNumara, Metin = metin, GelenId = gelenId });
    }

    public string Ozet() { return Ozet(Metin); }

    // Sayfa çevrilince değişmeyen ad: başlık yoksa ilk dolu satırı bütün sayfalarda arar.
    public string Ad() { return Ozet(string.Join("\n", Tumu().Select(s => s.Metin))); }

    string Ozet(string metin)
    {
        string s = !string.IsNullOrWhiteSpace(Baslik) ? Baslik.Trim() : (metin ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x != "") ?? "(yazısız not)";
        return s.Length > 40 ? s.Substring(0, char.IsHighSurrogate(s[39]) ? 39 : 40) + "…" : s;
    }

    public bool Eslesir(string aranan) { return Gecer(Baslik, aranan) || Tumu().Any(s => Gecer(s.Metin, aranan)); }
}

// Ay yaprağında bir güne düşen kayıt. Son: son tarih, değilse hatırlatıcı.
public class Olay { public Not Not; public DateTime An; public bool Son; }

public static class Gun
{
    public const int CopSuresi = 30;

    public static string Yaz(DateTime t) { return t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

    public static DateTime? Oku(string s)
    {
        DateTime t;
        return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)
            ? t : (DateTime?)null;
    }

    const string SaatliBicim = "yyyy-MM-dd HH:mm";

    public static string SaatliYaz(DateTime t) { return t.ToString(SaatliBicim, CultureInfo.InvariantCulture); }

    public static DateTime? SaatliOku(string s)
    {
        DateTime t;
        return DateTime.TryParseExact(s, SaatliBicim, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)
            ? t : (DateTime?)null;
    }

    // Uyarının verileceği an.
    public static DateTime? Uyari(Not n) { return SaatliOku(n.Ertelendi) ?? SaatliOku(n.Hatirlatma); }

    // Tekrarlayan hatırlatıcının şimdiden sonraki ilk zamanı.
    public static DateTime Sonraki(Not n)
    {
        var h = SaatliOku(n.Hatirlatma).Value;
        if (h > DateTime.Now) return h;
        return h.AddDays(((int)((DateTime.Now - h).TotalDays / n.Tekrar) + 1) * n.Tekrar);
    }

    // Kapatılmamış olsa bile tekrarın yeni zamanı gelince yeniden uyarır; kaçan günler için tek uyarı verir.
    public static bool HatirlatmaGeldi(Not n)
    {
        var h = SaatliOku(n.Hatirlatma);
        if (n.Silindi != null || h == null) return false;
        if (n.Tekrar > 0 && h.Value.AddDays(n.Tekrar) <= DateTime.Now)
        {
            n.Hatirlatma = SaatliYaz(Sonraki(n).AddDays(-n.Tekrar));
            n.Ertelendi = null;
            n.Hatirlatildi = false;
        }
        return !n.Hatirlatildi && Uyari(n) <= DateTime.Now;
    }

    // O güne düşen son tarihler, sonra saat sırasıyla hatırlatıcılar. Tekrarlayan, kurulduğu günden sonraki her gününde görünür.
    public static List<Olay> Olaylar(IEnumerable<Not> notlar, DateTime gun)
    {
        var bulunan = new List<Olay>();
        foreach (var n in notlar.Where(n => n.Silindi == null && n.Iz == 0))
        {
            if (Oku(n.SonTarih) == gun) bulunan.Add(new Olay { Not = n, An = gun, Son = true });
            var h = SaatliOku(n.Hatirlatma);
            if (h == null) continue;
            var u = n.Tekrar > 0 ? h.Value : Uyari(n).Value;
            int fark = (gun - u.Date).Days;
            if (fark == 0 || n.Tekrar > 0 && fark > 0 && fark % n.Tekrar == 0) bulunan.Add(new Olay { Not = n, An = gun + u.TimeOfDay });
        }
        return bulunan.OrderBy(o => !o.Son).ThenBy(o => o.An).ToList();
    }

    public static string Kalan(int gun)
    {
        return gun == 0 ? "Bugün" : gun == 1 ? "Yarın" : gun > 0 ? gun + " gün kaldı" : -gun + " gün geçti";
    }

    public static bool CopSuresiDoldu(Not n)
    {
        var t = Oku(n.Silindi);
        return t != null && (DateTime.Today - t.Value).Days >= CopSuresi;
    }
}

public static class Depo
{
    static readonly DataContractJsonSerializer json = new DataContractJsonSerializer(typeof(List<Not>));

    public static string BozukDosya;

    public static List<Not> Oku(string yol)
    {
        if (!File.Exists(yol) && File.Exists(yol + ".tmp")) File.Move(yol + ".tmp", yol);
        if (!File.Exists(yol)) return new List<Not>();
        byte[] veri = Al(yol);
        try
        {
            var notlar = (List<Not>)json.ReadObject(new MemoryStream(veri));
            if (notlar == null || notlar.Contains(null)) throw new SerializationException();
            Not.Numarala(notlar);
            return notlar;
        }
        catch (Exception)
        {
            // Bozuk dosyanın üstüne yazma: içindeki notlar elle kurtarılabilir.
            BozukDosya = yol + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bozuk";
            File.Move(yol, BozukDosya);
            return new List<Not>();
        }
    }

    // Açılışta yedekleme programı ya da virüs tarayıcısı dosyayı kısa süre tutabilir.
    static byte[] Al(string yol)
    {
        for (int i = 0; ; i++)
            try { return File.ReadAllBytes(yol); }
            catch (IOException) { if (i == 15) throw; Thread.Sleep(200); }
    }

    public static void Yaz(string yol, List<Not> notlar)
    {
        // Önce geçici dosya: yazma yarıda kesilirse eski kayıt sağlam kalır.
        string gecici = yol + ".tmp";
        using (var f = File.Create(gecici)) { json.WriteObject(f, notlar); f.Flush(true); }
        if (File.Exists(yol)) File.Replace(gecici, yol, null);
        else File.Move(gecici, yol);
    }
}

// Kutudaki bağlantıların altını çizer, tıklanınca tarayıcıda açar. Tarihleri noktalı çizer, tıklanınca hatırlatıcı kurdurur.
// "=" ile biten hesabın sonucunu satırın ucuna yazar; sonuç metne girmez.
public class Baglantilar : Adorner
{
    // Sondaki noktalama bağlantıya girmez; kapanan ayraç yalnızca bağlantı içinde açılmışsa girer.
    static readonly Regex desen = new Regex(
        @"\b(?:https?://|www\.)(?:[^\s<>""()]|\([^\s<>""()]*\))*(?:\([^\s<>""()]*\)|[^\s<>""'.,;:!?()\[\]…])", RegexOptions.IgnoreCase);
    static readonly Pen cizgi = new Pen(Brushes.MediumBlue, 1);
    static readonly Brush kursun = new SolidColorBrush(Color.FromRgb(96, 92, 108));
    static readonly Pen noktali = new Pen(new SolidColorBrush(Color.FromRgb(190, 60, 110)), 1.6) { DashStyle = new DashStyle(new double[] { 1.2, 2.2 }, 0), DashCap = PenLineCap.Round };
    readonly Yazi kutu;
    readonly Action<DateTime> kur;
    readonly ToolTip ipucu;
    // "Yarın" gibi sözler yalnızca yazıldığı gün anlamlıdır; eski sayfada işaretlenmez.
    DateTime yazildi;
    string basilan;

    public static IEnumerable<Match> Bul(string s) { return desen.Matches(s).Cast<Match>(); }

    // kur null ise tarihlere bakılmaz.
    public static void Ekle(Yazi kutu, Action<DateTime> kur)
    {
        RoutedEventHandler ekle = null;
        ekle = (s, e) =>
        {
            kutu.Loaded -= ekle;
            var katman = AdornerLayer.GetAdornerLayer(kutu);
            if (katman != null) katman.Add(new Baglantilar(kutu, kur));
        };
        kutu.Loaded += ekle;
    }

    Baglantilar(Yazi k, Action<DateTime> kur) : base(k)
    {
        kutu = k;
        this.kur = kur;
        ipucu = new ToolTip { PlacementTarget = k, Placement = PlacementMode.Mouse };
        IsHitTestVisible = false;
        // Harf yerleri ancak yerleşimden sonra bellidir.
        Action ciz = () => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(InvalidateVisual));
        k.TextChanged += (s, e) => { yazildi = DateTime.Today; ipucu.IsOpen = false; ciz(); };
        k.SizeChanged += (s, e) => ciz();
        k.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => ciz()));
        k.PreviewMouseMove += (s, e) =>
        {
            var t = TarihUstunde(e);
            if (t != null) ipucu.Content = "Hatırlatıcı kur: " + t.An.ToString("d MMMM yyyy dddd HH:mm", CultureInfo.GetCultureInfo("tr-TR"));
            ipucu.IsOpen = t != null;
            if (t != null || Uzerinde(e) != null) k.Cursor = Cursors.Hand; else k.ClearValue(CursorProperty);
        };
        k.MouseLeave += (s, e) => ipucu.IsOpen = false;
        k.Unloaded += (s, e) => ipucu.IsOpen = false;
        TarihIzi basilanTarih = null;
        k.PreviewMouseLeftButtonDown += (s, e) => { basilan = Uzerinde(e); basilanTarih = TarihUstunde(e); };
        k.PreviewMouseLeftButtonUp += (s, e) =>
        {
            string b = basilan;
            basilan = null;
            var t = basilanTarih;
            basilanTarih = null;
            if (b != null && k.Selection.IsEmpty && Uzerinde(e) == b) Ac(b);
            var u = t == null || !k.Selection.IsEmpty ? null : TarihUstunde(e);
            if (u == null || u.Bas != t.Bas) return;
            ipucu.IsOpen = false;
            kur(u.An);
        };
        ciz();
    }

    string Uzerinde(MouseEventArgs e)
    {
        int i = kutu.HarfNo(e.GetPosition(kutu));
        return i < 0 ? null : Bul(kutu.Text).Where(m => i >= m.Index && i < m.Index + m.Length).Select(m => m.Value).FirstOrDefault();
    }

    IEnumerable<TarihIzi> Tarihler()
    {
        return kur == null ? Enumerable.Empty<TarihIzi>() : Tarih.Bul(kutu.Text, DateTime.Now).Where(t => !t.Goreli || yazildi == DateTime.Today);
    }

    TarihIzi TarihUstunde(MouseEventArgs e)
    {
        if (kur == null) return null;
        int i = kutu.HarfNo(e.GetPosition(kutu));
        return i < 0 ? null : Tarihler().FirstOrDefault(t => i >= t.Bas && i < t.Bas + t.Boy);
    }

    static void Ac(string b)
    {
        try { Process.Start(b.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + b : b); }
        catch (Exception h) { MessageBox.Show(h.Message, "Bağlantı açılamadı", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(new Rect(kutu.RenderSize)));
        foreach (var m in Bul(kutu.Text)) if (!AltiniCiz(dc, cizgi, m.Index, m.Length)) break;
        foreach (var t in Tarihler()) if (!AltiniCiz(dc, noktali, t.Bas, t.Boy)) break;
        foreach (var x in Hesap.Bul(kutu.Text))
        {
            var r = kutu.Yer(x.Yer).GetCharacterRect(LogicalDirection.Backward);
            if (r.Top > kutu.ActualHeight) break;
            var y = new FormattedText(x.Yazi, CultureInfo.GetCultureInfo("tr-TR"), FlowDirection.LeftToRight,
                new Typeface(kutu.FontFamily, FontStyles.Italic, FontWeights.SemiBold, FontStretches.Normal), kutu.FontSize, kursun);
            // Satırın ucunda yer yoksa sonuç sağ kenara dayanır, altındaki yazıyı örter.
            var p = new Point(Math.Max(0, Math.Min(r.Right + 6, kutu.ActualWidth - y.Width - 6)), r.Top + (r.Height - y.Height) / 2);
            if (p.X < r.Right) dc.DrawRoundedRectangle(Brushes.White, null, new Rect(p.X - 3, p.Y, y.Width + 6, y.Height), 4, 4);
            dc.DrawText(y, p);
        }
        dc.Pop();
    }

    // Harf harf değil satır satır çizilir. Ekranın altına geçildiyse false döner, kalanlara bakılmaz.
    bool AltiniCiz(DrawingContext dc, Pen kalem, int bas, int boy)
    {
        var son = kutu.Yer(bas + boy);
        for (var a = kutu.Yer(bas); a != null && a.CompareTo(son) < 0; )
        {
            var h = a.GetCharacterRect(LogicalDirection.Forward);
            if (h.Top > kutu.ActualHeight) return false;
            var alt = a.GetLineStartPosition(1);
            var b = (alt == null || alt.CompareTo(son) > 0 ? son : alt).GetCharacterRect(LogicalDirection.Backward);
            if (h.Bottom > 0 && b.X > h.X) dc.DrawLine(kalem, new Point(h.X, h.Bottom - 5), new Point(b.X, h.Bottom - 5));
            a = alt;
        }
        return true;
    }
}

public static class Gorunum
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr p, int ozellik, ref int deger, int boy);

    // Köşeyi ve gölgeyi Windows 11 çizer. Eski Windows bu isteği yok sayar, köşe düz kalır.
    public static void Yuvarlat(Window p)
    {
        int yuvarlak = 2;
        DwmSetWindowAttribute(new WindowInteropHelper(p).EnsureHandle(), 33, ref yuvarlak, 4);
    }

    public static ResourceDictionary Bicimler() { return (ResourceDictionary)XamlReader.Parse(xaml); }

    const string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Background' Value='#12000000'/>
    <Setter Property='Foreground' Value='#FF222222'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border Background='{TemplateBinding Background}' CornerRadius='6'>
          <Border x:Name='ust' CornerRadius='6' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='ust' Property='Background' Value='#18000000'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='ust' Property='Background' Value='#30000000'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='karo' TargetType='Button'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Grid Background='Transparent'>
          <ContentPresenter x:Name='simge' HorizontalAlignment='Center' VerticalAlignment='Center' RenderTransformOrigin='0.5,0.5'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='simge' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='1.18' ScaleY='1.18'/></Setter.Value></Setter></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='simge' Property='RenderTransform'><Setter.Value><ScaleTransform ScaleX='0.92' ScaleY='0.92'/></Setter.Value></Setter></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='simge' Property='Opacity' Value='0.35'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Vertical'>
        <Setter Property='Width' Value='8'/>
        <Setter Property='MinWidth' Value='0'/>
        <Setter Property='Margin' Value='0,2,6,16'/>
        <Setter Property='Template'><Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.Thumb><Thumb><Thumb.Template>
                  <ControlTemplate TargetType='Thumb'><Border Background='#60000000' CornerRadius='3' Margin='1,0'/></ControlTemplate>
                </Thumb.Template></Thumb></Track.Thumb>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value></Setter>
      </Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType='ContextMenu'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ContextMenu'>
        <Border Background='#FFFDFDFD' BorderBrush='#30000000' BorderThickness='1' CornerRadius='8' Padding='0,4'>
          <ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer>
        </Border>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='MenuItem'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Foreground' Value='#FF222222'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='MenuItem'>
        <Grid>
          <Border Background='{TemplateBinding Background}' CornerRadius='5' Margin='4,1'>
            <Border x:Name='ust' CornerRadius='5' Padding='6,6,10,6'>
              <DockPanel>
                <TextBlock x:Name='secili' Text='✓' Width='20' Visibility='Hidden'/>
                <TextBlock x:Name='ok' DockPanel.Dock='Right' Text='›' Margin='16,0,0,0' Visibility='Collapsed'/>
                <TextBlock DockPanel.Dock='Right' Text='{TemplateBinding InputGestureText}' Opacity='0.55' Margin='20,0,0,0'/>
                <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>
              </DockPanel>
            </Border>
          </Border>
          <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='-2' AllowsTransparency='True' Focusable='False'
                 IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}'>
            <Border Background='#FFFDFDFD' BorderBrush='#30000000' BorderThickness='1' CornerRadius='8' Padding='0,4'>
              <ScrollViewer MaxHeight='420' VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='secili' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='HasItems' Value='True'><Setter TargetName='ok' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='ust' Property='Background' Value='#14000000'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Separator'><Border Height='1' Background='#1C000000' Margin='10,4'/></ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='gun' TargetType='CalendarDayButton'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='CalendarDayButton'>
        <Grid Width='32' Height='28' Background='Transparent'>
          <Border x:Name='daire' Width='24' Height='24' CornerRadius='12' BorderThickness='1.5'/>
          <ContentPresenter x:Name='yazi' HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='#FF222222'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsInactive' Value='True'><Setter TargetName='yazi' Property='Opacity' Value='0.4'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='daire' Property='Background' Value='#18000000'/></Trigger>
          <Trigger Property='IsToday' Value='True'><Setter TargetName='daire' Property='BorderBrush' Value='#FFD6283E'/></Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='daire' Property='Background' Value='#FFD6283E'/>
            <Setter TargetName='yazi' Property='TextElement.Foreground' Value='White'/>
            <Setter TargetName='yazi' Property='Opacity' Value='1'/>
          </Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='daire' Property='BorderBrush' Value='#FF222222'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='ay' TargetType='CalendarButton'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='CalendarButton'>
        <Border x:Name='kutu' CornerRadius='6' Margin='2' Background='Transparent' BorderThickness='1.5'>
          <ContentPresenter x:Name='yazi' HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.Foreground='#FF222222'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsInactive' Value='True'><Setter TargetName='yazi' Property='Opacity' Value='0.4'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='kutu' Property='Background' Value='#18000000'/></Trigger>
          <Trigger Property='HasSelectedDays' Value='True'>
            <Setter TargetName='kutu' Property='Background' Value='#FFD6283E'/>
            <Setter TargetName='yazi' Property='TextElement.Foreground' Value='White'/>
          </Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='kutu' Property='BorderBrush' Value='#FF222222'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style x:Key='sayfa' TargetType='CalendarItem'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='CalendarItem'>
        <ControlTemplate.Resources>
          <DataTemplate x:Key='{x:Static CalendarItem.DayTitleTemplateResourceKey}'>
            <TextBlock Text='{Binding}' FontWeight='SemiBold' FontSize='12' Opacity='0.65' Foreground='#FF222222' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </DataTemplate>
        </ControlTemplate.Resources>
        <StackPanel x:Name='PART_Root' Width='224'>
          <DockPanel Height='32'>
            <Button x:Name='PART_PreviousButton' DockPanel.Dock='Left' Width='32' FontSize='20' Padding='0,0,0,4' Background='Transparent' Content='‹' AutomationProperties.Name='Önceki' Focusable='False'/>
            <Button x:Name='PART_NextButton' DockPanel.Dock='Right' Width='32' FontSize='20' Padding='0,0,0,4' Background='Transparent' Content='›' AutomationProperties.Name='Sonraki' Focusable='False'/>
            <Button x:Name='PART_HeaderButton' FontSize='15' FontWeight='SemiBold' Background='Transparent' Focusable='False'/>
          </DockPanel>
          <Border Height='1.5' Background='#FFD6283E'/>
          <Grid Height='196'>
            <Grid x:Name='PART_MonthView'>
              <Grid.Background>
                <DrawingBrush TileMode='Tile' Viewport='0,0,10,28' ViewportUnits='Absolute' Viewbox='0,0,10,28' ViewboxUnits='Absolute'>
                  <DrawingBrush.Drawing><GeometryDrawing Brush='#5F46507D' Geometry='M0,27 H10 V28 H0 Z'/></DrawingBrush.Drawing>
                </DrawingBrush>
              </Grid.Background>
              <Grid.RowDefinitions>
                <RowDefinition Height='28'/><RowDefinition Height='28'/><RowDefinition Height='28'/><RowDefinition Height='28'/>
                <RowDefinition Height='28'/><RowDefinition Height='28'/><RowDefinition Height='28'/>
              </Grid.RowDefinitions>
              <Grid.ColumnDefinitions>
                <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
              </Grid.ColumnDefinitions>
            </Grid>
            <Grid x:Name='PART_YearView' Visibility='Hidden'>
              <Grid.RowDefinitions><RowDefinition/><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
              <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
            </Grid>
          </Grid>
        </StackPanel>
        <ControlTemplate.Triggers>
          <DataTrigger Binding='{Binding DisplayMode, RelativeSource={RelativeSource AncestorType={x:Type Calendar}}}' Value='Year'>
            <Setter TargetName='PART_MonthView' Property='Visibility' Value='Hidden'/>
            <Setter TargetName='PART_YearView' Property='Visibility' Value='Visible'/>
          </DataTrigger>
          <DataTrigger Binding='{Binding DisplayMode, RelativeSource={RelativeSource AncestorType={x:Type Calendar}}}' Value='Decade'>
            <Setter TargetName='PART_MonthView' Property='Visibility' Value='Hidden'/>
            <Setter TargetName='PART_YearView' Property='Visibility' Value='Visible'/>
          </DataTrigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
  <Style TargetType='Calendar'>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='CalendarDayButtonStyle' Value='{StaticResource gun}'/>
    <Setter Property='CalendarButtonStyle' Value='{StaticResource ay}'/>
    <Setter Property='CalendarItemStyle' Value='{StaticResource sayfa}'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Calendar'>
        <StackPanel x:Name='PART_Root' Margin='6,2,6,8'>
          <CalendarItem x:Name='PART_CalendarItem' Style='{TemplateBinding CalendarItemStyle}'/>
        </StackPanel>
      </ControlTemplate>
    </Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
}

// Sayfanın üst kenarındaki tel halkalar ve delikleri.
public class Spiral : FrameworkElement
{
    // Halkanın sayfadan taşan kısmı ve sayfadaki deliğin alt sınırı.
    public const double Tasma = 9, Delik = 13;
    const double Ara = 22;
    static readonly Brush delik = new SolidColorBrush(Color.FromRgb(58, 58, 64));
    static readonly Pen golge = new Pen(new SolidColorBrush(Color.FromRgb(84, 58, 20)), 2.1);
    static readonly Pen tel = new Pen(new SolidColorBrush(Color.FromRgb(186, 142, 70)), 1.3);
    static readonly Pen parilti = new Pen(new SolidColorBrush(Color.FromArgb(210, 255, 238, 190)), 0.6);

    // Halkaların sayfa genişliğine göre orta noktaları.
    public static List<double> Halkalar(double en)
    {
        int sayi = Math.Max(1, (int)((en - 24) / Ara));
        return Enumerable.Range(0, sayi).Select(i => (en - (sayi - 1) * Ara) / 2 + i * Ara).ToList();
    }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (double x in Halkalar(ActualWidth))
        {
            dc.DrawRoundedRectangle(delik, null, new Rect(x - 4.5, Tasma + Delik - 7, 9, 7), 1.5, 1.5);
            foreach (double kay in new[] { -3.6, 0.6 })
            {
                foreach (var kalem in new[] { golge, tel })
                    dc.DrawRoundedRectangle(null, kalem, new Rect(x + kay, 1, 3, Tasma + Delik - 4), 1.5, 2.5);
                dc.DrawLine(parilti, new Point(x + kay, 5), new Point(x + kay, Tasma + 2));
            }
        }
    }
}

public partial class NotPenceresi : Window, IMiknatisli
{
    static readonly Color[] renkler = {
        Color.FromRgb(249, 234, 172), Color.FromRgb(209, 228, 210),
        Color.FromRgb(178, 208, 239), Color.FromRgb(243, 210, 231)
    };
    static readonly string[] renkAdlari = { "Sarı", "Yeşil", "Mavi", "Pembe" };
    const int Pembe = 3;

    // Hem son açılan nottan hem de yanında açıldığı nottan farklı renk.
    public static int YeniRenk(Not son, Not yanindaki)
    {
        if (son == null) return Pembe;
        int renk = (son.Renk + 1) % renkler.Length;
        return yanindaki != null && yanindaki.Renk == renk ? (renk + 1) % renkler.Length : renk;
    }

    static readonly CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");
    public const string Bitti = "☑ ";
    public readonly Not not;
    readonly Uygulama app;
    readonly Border alan = new Border();
    readonly StackPanel satirlar = new StackPanel();
    readonly ScrollViewer kaydirma = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly Button disli;
    readonly Silgi silgi;
    Border sutun;
    Action sutunYaz;
    Yazi sonYazi;
    readonly Button hatirlat = new Button
    {
        Margin = new Thickness(6, 3, 6, 3), Padding = new Thickness(4, 0, 4, 0), FontSize = 13,
        HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.Transparent, BorderThickness = new Thickness(0)
    };
    readonly WrapPanel ertele = new WrapPanel { Margin = new Thickness(8, 0, 6, 3) };
    readonly StackPanel resimler = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
    readonly ScrollViewer resimAlani = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    // Kenar: gölge ve alttaki sayfa için pencerenin saydam payı. SeritBoyu: katlı notun tüm boyu.
    const double Kenar = 8, BaslikBoyu = 44, SeritBoyu = Spiral.Tasma + Spiral.Delik + BaslikBoyu + Kenar;
    const double EnAzBoy = 150, SatirBoyu = 24, Pay = 8, Kose = 7;
    readonly Border kagit = new Border { Margin = new Thickness(Kenar, Spiral.Tasma, Kenar, Kenar), CornerRadius = new CornerRadius(Kose) };
    // Alttan görünen ikinci sayfa.
    readonly Border altSayfa = new Border { Margin = new Thickness(Kenar + 1, Spiral.Tasma + 2, Kenar - 2, Kenar - 2), CornerRadius = new CornerRadius(Kose) };
    // En alttaki katman (defterde arkaya geçmiş kapak, yırtık sayfada kağıdın kendisi); gölgeyi o düşürür ki yazı bulanıklaşmasın.
    readonly Border enAlt = new Border
    {
        Margin = new Thickness(Kenar + 2, Spiral.Tasma + 3, Kenar - 4, Kenar - 4), CornerRadius = new CornerRadius(Kose),
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.4 }
    };
    readonly System.Windows.Shapes.Path kagitBicimi = new System.Windows.Shapes.Path();
    readonly System.Windows.Shapes.Path koseAlti = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 0,0 L 17,17 L 7,17 A 7,7 0 0 1 0,10 Z") };
    readonly System.Windows.Shapes.Path koseKati = new System.Windows.Shapes.Path
    {
        Data = Geometry.Parse("M 0,0 Q 8,3 17,1 Q 14,9 17,17 Z"), Stroke = new SolidColorBrush(Color.FromArgb(110, 40, 30, 40)), StrokeThickness = 0.7,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 45, Opacity = 0.35 }
    };
    // Sol alttaki kıvrık köşe: yukarı çekince sayfa döner, yana ya da aşağı zorlayınca yırtılır.
    readonly Grid sayfaKosesi = new Grid
    {
        Width = 26, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(Kenar, 0, 0, Kenar),
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
        ToolTip = "Yukarı çek: sayfa döner. Dışarı doğru zorla: sayfa yırtılır."
    };
    readonly TextBlock sayfaNo = new TextBlock { FontFamily = yaziTipi, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = koyu, MinWidth = 44, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly Parcalar parcalar;
    Button oncekiSayfa;
    UIElement baslikYeri;
    Sahne sahne;
    const double AltBoyu = 28, Yakin = 70;
    bool YirtikSayfa { get { return not.Iz != 0; } }
    static readonly Brush koyu = new SolidColorBrush(Color.FromRgb(45, 36, 51)), kirmiziCarpi = new SolidColorBrush(Color.FromRgb(214, 40, 62)),
        secili = new SolidColorBrush(Color.FromRgb(29, 78, 216));
    static readonly FontFamily yaziTipi = new FontFamily("Segoe UI Variable Text, Segoe UI");
    // Kağıdın deseni; yazıyla birlikte kayar.
    readonly DrawingBrush cizgiler = new DrawingBrush
    {
        TileMode = TileMode.Tile, ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.Absolute,
        Viewbox = new Rect(0, 0, SatirBoyu, SatirBoyu), Viewport = new Rect(0, Pay, SatirBoyu, SatirBoyu)
    };
    readonly WindowChrome kenar = new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0) };
    readonly Border tutamak = new Border
    {
        Width = 20, Height = 20, Background = Brushes.Transparent, Margin = new Thickness(0, 0, Kenar, Kenar),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
        Child = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 15,4 L 4,15 M 15,10 L 10,15"), Stroke = Brushes.Black, StrokeThickness = 1.8, Opacity = 0.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        }
    };
    readonly TextBox aranan = Kutu("", "Notlarda ara");
    readonly ListBox sonuc = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, MaxHeight = 200, Focusable = false };
    Border aramaCubugu;
    Popup sonucKutusu;
    Action ipucuYaz;
    readonly TextBlock kalan = new TextBlock { Margin = new Thickness(10, 3, 10, 3), FontSize = 13 };

    public NotPenceresi(Not n, Uygulama app)
    {
        not = n;
        this.app = app;
        Title = "Pinkie";
        WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(this, kenar);
        WindowChrome.SetResizeGripDirection(tutamak, ResizeGripDirection.BottomRight);
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        MinWidth = EnAzEn; MinHeight = EnAzBoy;
        Payla();
        Width = Math.Max(MinWidth, n.En); Height = Math.Max(MinHeight, n.Boy);
        // Çıkarılmış bir monitörde kalan notu görünür alana geri al.
        Left = Sinirla(n.X, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth - Width);
        Top = Sinirla(n.Y, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight - (n.Katli ? SeritBoyu : Height));

        // Üstteki boşluk halkaların deliklerine kalır; oradan da sürüklenir.
        var baslik = new DockPanel { Height = BaslikBoyu, Margin = new Thickness(2, Spiral.Delik, 2, 0) };
        var ust = new Border { Child = baslik, Background = Brushes.Transparent };
        MouseButtonEventHandler tasi = (s, e) => { if (e.ClickCount == 2) Katla(); else Surukle(); };
        ust.MouseLeftButtonDown += tasi;
        // Tel bölgesi baştan başa tutma yeridir. Tümüyle saydam yer tıklamayı arkadaki programa geçirir, o yüzden 1/255 dolgu.
        var serit = new Border
        {
            Height = Spiral.Tasma + Spiral.Delik, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.SizeAll,
            Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255))
        };
        serit.MouseLeftButtonDown += tasi;
        WindowChrome.SetIsHitTestVisibleInChrome(serit, true);
        if (!YirtikSayfa) baslik.Children.Add(Karo(Simge.Arti(25.333), "Yeni not (Ctrl+N)", Dock.Left, koyu, () => app.YeniNot(this)));
        var sil = Karo(Simge.Carpi(25.333), YirtikSayfa ? "Kapat: sayfa defterine döner" : "Kapat: sayfalar toplanır, kapak kapanır", Dock.Right, kirmiziCarpi, () => app.Kapat(this));
        baslik.Children.Add(sil);
        disli = Karo(Simge.Cark(23.333), "Ayarlar", Dock.Right, koyu, MenuyuAc);
        baslik.Children.Add(disli);
        // Menü açıkken düğmesine basmak onu kapatır, yeniden açmaz.
        disli.PreviewMouseLeftButtonDown += (s, e) => e.Handled = acikMenu != null;
        aktar = Karo(Simge.Aktar(24.667), "Dışa aktar", Dock.Right, koyu, AktarMenusu);
        baslik.Children.Add(aktar);
        aktar.PreviewMouseLeftButtonDown += (s, e) => e.Handled = acikMenu != null;
        silgi = new Silgi(p => Kutular().FirstOrDefault(k => new Rect(k.RenderSize).Contains(silgi.TranslatePoint(p, k))), () => kagit.Background, cizgiler);
        var silgiDugmesi = Karo(Simge.Silgi(25.333), "Silgi: yazıya sürt, sil. Bırakmak için Esc ya da sağ tık.", Dock.Right, koyu, () => { if (not.Katli) Katla(); silgi.Acik = !silgi.Acik; });
        silgi.Degisti += () => Isaretle(silgiDugmesi, silgi.Acik);
        baslik.Children.Add(silgiDugmesi);
        baslikYeri = BaslikKutusu();
        baslik.Children.Add(baslikYeri);

        var govde = new DockPanel();
        DockPanel.SetDock(ust, Dock.Top);
        govde.Children.Add(ust);
        var kirmizi = new Border { Height = 1.5, Background = new SolidColorBrush(Color.FromRgb(214, 40, 62)) };
        DockPanel.SetDock(kirmizi, Dock.Top);
        govde.Children.Add(kirmizi);
        AramaKur();
        DockPanel.SetDock(aramaCubugu, Dock.Top);
        govde.Children.Add(aramaCubugu);
        DockPanel.SetDock(kalan, Dock.Top);
        kalan.MouseLeftButtonDown += (s, e) => Surukle();
        govde.Children.Add(kalan);
        DockPanel.SetDock(hatirlat, Dock.Top);
        hatirlat.Click += (s, e) => { if (not.Hatirlatildi) HatirlatmaKapat(); else HatirlatmaSec(null); };
        govde.Children.Add(hatirlat);
        DockPanel.SetDock(ertele, Dock.Top);
        ErteleDugmesi("10 dk sonra", () => DateTime.Now.AddMinutes(10));
        ErteleDugmesi("1 saat sonra", () => DateTime.Now.AddHours(1));
        ErteleDugmesi("Yarın", () => DateTime.Today.AddDays(1) + Gun.SaatliOku(not.Hatirlatma).Value.TimeOfDay);
        govde.Children.Add(ertele);
        var alt = new StackPanel { Orientation = Orientation.Horizontal, Height = AltBoyu, HorizontalAlignment = HorizontalAlignment.Center };
        alt.Children.Add(sayfaNo);
        if (!YirtikSayfa)
        {
            sayfaNo.Background = Brushes.Transparent;
            sayfaNo.Cursor = Cursors.Hand;
            sayfaNo.ToolTip = "İçindekiler";
            sayfaNo.MouseLeftButtonDown += (s, e) => e.Handled = true;
            sayfaNo.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (acikYaprak == Yaprak.Yok) YaprakAc(Yaprak.Icindekiler); else SayfaCevir(true, true); };
            oncekiSayfa = SayfaKarosu(Simge.Sol(), "Önceki sayfa (Ctrl+Page Up)", () => SayfaCevir(false));
            alt.Children.Insert(0, oncekiSayfa);
            alt.Children.Add(SayfaKarosu(Simge.Sag(), "Sonraki sayfa (Ctrl+Page Down)", () => SayfaCevir(true)));
        }
        DockPanel.SetDock(alt, Dock.Bottom);
        govde.Children.Add(alt);
        DockPanel.SetDock(resimAlani, Dock.Bottom);
        resimAlani.Content = resimler;
        sayfaYuzu.Children.Add(resimAlani);
        alan.Background = Brushes.Transparent;
        alan.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
        {
            // Madde kutularının kendi içindeki kaydırma çizgileri oynatmasın.
            if (not.Liste && e.OriginalSource != kaydirma) return;
            cizgiler.Viewport = new Rect(0, Pay - e.VerticalOffset, SatirBoyu, SatirBoyu);
            CikartmaYerlestir();
        }));
        var yuzey = new Grid();
        yuzey.Children.Add(new AdornerDecorator { Child = alan });
        yuzey.Children.Add(cikartmalar);
        yuzey.Children.Add(silgi);
        CikartmaKur();
        SutunKur();
        // Desen ayarların altından da geçsin.
        var yaziYeri = new DockPanel { Background = cizgiler };
        DockPanel.SetDock(sutun, Dock.Right);
        yaziYeri.Children.Add(sutun);
        yaziYeri.Children.Add(yuzey);
        sayfaYuzu.Children.Add(yaziYeri);
        govde.Children.Add(new Grid { Children = { sayfaYuzu, yaprak } });
        WindowChrome.SetIsHitTestVisibleInChrome(yaprak, true);
        // Çizgiler ve resimler yuvarlak köşeden taşmasın.
        govde.SizeChanged += (s, e) => govde.Clip = new RectangleGeometry(new Rect(e.NewSize), Kose, Kose);
        kagit.Child = govde;
        if (!YirtikSayfa) hepsi.Children.Add(AyracKur());
        hepsi.Children.Add(enAlt);
        parcalar = new Parcalar(not, () => renkler[not.Renk]) { Margin = new Thickness(Sol, 0, Kenar, 0) };
        if (YirtikSayfa)
        {
            var lif = new System.Windows.Shapes.Path { Fill = Yirtik.LifRengi, Margin = kagit.Margin, IsHitTestVisible = false };
            enAlt.Margin = kagit.Margin;
            enAlt.Child = kagitBicimi;
            hepsi.Children.Add(kagit);
            hepsi.Children.Add(lif);
            kagit.SizeChanged += (s, e) =>
            {
                kagit.Clip = kagitBicimi.Data = Yirtik.Kagit(e.NewSize, not.Iz);
                lif.Data = Yirtik.Lif(e.NewSize.Width, not.Iz);
            };
        }
        else
        {
            enAlt.Background = new SolidColorBrush(Color.FromRgb(27, 28, 31));
            hepsi.Children.Add(altSayfa);
            hepsi.Children.Add(kagit);
            hepsi.Children.Add(parcalar);
            hepsi.Children.Add(new Spiral
            {
                Margin = new Thickness(Sol, 0, Kenar, 0), Height = Spiral.Tasma + Spiral.Delik,
                VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
            });
            KoseKur();
            hepsi.Children.Add(sayfaKosesi);
        }
        hepsi.Children.Add(serit);
        hepsi.Children.Add(tutamak);
        SeritKur();
        Content = new Grid { Children = { hepsi, kenarSeridi } };
        KagitYaz();
        Boya();
        UstteYaz();
        TarihYaz();
        // Boş yere tıklayınca da yazılsın: o hizadaki, yoksa son maddenin sonuna gider.
        var zemin = new Border { Child = satirlar, Padding = new Thickness(Pay), Background = Brushes.Transparent, Cursor = Cursors.IBeam };
        zemin.SetBinding(MinHeightProperty, new System.Windows.Data.Binding("ViewportHeight") { Source = kaydirma });
        zemin.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            double y = e.GetPosition(satirlar).Y;
            var satir = satirlar.Children.Cast<DockPanel>().FirstOrDefault(d => d.TranslatePoint(new Point(0, d.ActualHeight), satirlar).Y > y);
            YaziyaGit(satir == null ? satirlar.Children.Count - 1 : satirlar.Children.IndexOf(satir));
        };
        kaydirma.Content = zemin;
        Icerik();
        ResimleriYaz();
        CikartmalariYaz();
        SayfaNoYaz();
        KatlamayiUygula();

        SourceInitialized += (s, e) => { if (not.Kenarda != 0) KenarUygula(); };
        LocationChanged += (s, e) => { if (WindowState == WindowState.Normal && not.Kenarda == 0) { not.X = Left; not.Y = Top; app.Degisti(); } };
        SizeChanged += (s, e) => { if (WindowState == WindowState.Normal && not.Kenarda == 0) { not.En = ActualWidth; if (!not.Katli) not.Boy = ActualHeight; ResimSiniri(); app.Degisti(); } };
        // Küçültülünce ya da büyütülünce Left ve Top gerçek yeri göstermez. Defter tam ekran olmaz.
        StateChanged += (s, e) =>
        {
            if (WindowState == WindowState.Normal) return;
            if (not.Kenarda == 0) { not.X = RestoreBounds.Left; not.Y = RestoreBounds.Top; app.Degisti(); }
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        };
        // Kapak açılırken asıl defter görünmez; tıklama ya da tuş hareketi bitirir, tıklama görünmeyen düğmeye basmaz.
        PreviewMouseDown += (s, e) => { if (Opacity < 1) { SahneKapat(); e.Handled = true; } };
        PreviewKeyDown += (s, e) =>
        {
            if (Opacity < 1) SahneKapat();
            if (e.Key == Key.Escape && silgi.Acik) { e.Handled = true; silgi.Acik = false; }
            if (e.Key == Key.Escape && yaprak.IsKeyboardFocusWithin) { e.Handled = true; SayfaCevir(true, true); }
            if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; app.YeniNot(this); }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; AramaAc(); }
            else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && PanodaResimVar()) { e.Handled = true; ResimYapistir(); }
            else if ((e.Key == Key.PageDown || e.Key == Key.PageUp) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; SayfaCevir(e.Key == Key.PageDown); }
        };
        Deactivated += (s, e) => { AramaKapat(); SutunGoster(); };
        Activated += (s, e) => SutunGoster();
        // Tag doluysa pencere kapatılmadı, yok ediliyor (Pinkie seçimden çıktı, not silindi).
        IsVisibleChanged += (s, e) => { if (app.Kapaniyor || Tag != null) return; not.Kapali = !IsVisible; app.Degisti(); };
        // Alt+F4 de çarpı gibi toplayıp gizler; tepsi menüsündeki "Notları göster" geri getirir.
        Closing += (s, e) => { AramaKapat(); SahneKapat(); if (!app.Kapaniyor && Tag == null) { e.Cancel = true; Sonra(() => app.Kapat(this)); } };
    }

    static readonly FontFamily[] tipler = { yaziTipi, new FontFamily("Georgia"), new FontFamily("Segoe Print"), new FontFamily("Consolas") };
    static readonly string[] tipAdlari = { "Modern", "Klasik", "El yazısı", "Daktilo" };
    static readonly string[] kalemAdlari = { "Siyah kalem", "Mavi kalem", "Kırmızı kalem", "Yeşil kalem" };
    // Satır aralığı 24 (18 punto); 12 puntonun üstü çizgilere sığmaz.
    const int EnAzPunto = 8, EnCokPunto = 12, OlaganPunto = 11;
    int Punto { get { return not.Punto == 0 ? OlaganPunto : Math.Max(EnAzPunto, Math.Min(EnCokPunto, not.Punto)); } }

    void TipiUygula(Yazi k)
    {
        k.FontFamily = tipler[(not.YaziTipi & int.MaxValue) % tipler.Length];
        k.FontSize = Punto * 96 / 72.0;
    }

    void SutunKur()
    {
        var kutu = new StackPanel();
        sutun = new Border
        {
            Width = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6.5, 4, 4), Opacity = Soluk, Background = Brushes.Transparent,
            // Kısa notta sığmayan ayarlar tekerlekle kayar.
            Child = new ScrollViewer { Content = kutu, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }
        };
        WindowChrome.SetIsHitTestVisibleInChrome(sutun, true);
        Belirginles(sutun);
        StackPanel ada = null;
        Action yeniAda = () =>
        {
            ada = new StackPanel();
            var b = new Border
            {
                Child = ada, CornerRadius = new CornerRadius(10), Padding = new Thickness(0, 2, 0, 2),
                Margin = new Thickness(0, kutu.Children.Count == 0 ? 0 : 6, 0, 0)
            };
            adalar.Add(b);
            kutu.Children.Add(b);
        };
        var yenile = new List<Action>();
        Func<object, string, double, Action, Button> ekle = (icerik, ad, boy, is_) =>
        {
            var d = Dugme(icerik, ad, Dock.Top, is_);
            d.Width = 26;
            d.Height = boy;
            // Tıklayınca yazıdaki seçim ve imleç yerinde kalsın.
            d.Focusable = false;
            ada.Children.Add(d);
            return d;
        };

        yeniAda();
        for (int i = 0; i < tipler.Length; i++)
        {
            int no = i;
            var d = ekle("Aa", tipAdlari[i], 26, () => { not.YaziTipi = no; TipDegisti(); });
            d.FontFamily = tipler[i];
            if (i != 1) d.FontWeight = FontWeights.SemiBold;
            yenile.Add(() => Isaretle(d, not.YaziTipi == no));
        }
        yeniAda();
        var buyut = ekle(Simge.Buyut(), "Yazıyı büyüt", 24, () => { not.Punto = Punto + 1; TipDegisti(); });
        var punto = new TextBlock
        {
            FontFamily = yaziTipi, FontSize = 12, FontWeight = FontWeights.SemiBold, Height = 16, Foreground = koyu,
            HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Yazı boyutu (8-12 punto)"
        };
        ada.Children.Add(punto);
        var kucult = ekle(Simge.Kucult(), "Yazıyı küçült", 24, () => { not.Punto = Punto - 1; TipDegisti(); });
        yenile.Add(() => { punto.Text = Punto.ToString(); buyut.IsEnabled = Punto < EnCokPunto; kucult.IsEnabled = Punto > EnAzPunto; });
        yeniAda();
        var bicimler = new[] {
            new { Cizim = Simge.KalinYazi(), Ad = "Kalın (Ctrl+B)", Bit = Yazi.Kalin }, new { Cizim = Simge.Egik(), Ad = "Eğik (Ctrl+I)", Bit = Yazi.Egik },
            new { Cizim = Simge.Alti(), Ad = "Altı çizili (Ctrl+U)", Bit = Yazi.Alti }, new { Cizim = Simge.Fosfor(), Ad = "Fosforlu kalem", Bit = Yazi.Fosfor } };
        foreach (var x in bicimler)
        {
            var b = x;
            var d = ekle(b.Cizim, b.Ad, 26, () => Bicimle(k => k.Degistir(b.Bit)));
            yenile.Add(() => Isaretle(d, sonYazi != null && sonYazi.Var(b.Bit)));
        }
        yeniAda();
        for (int i = 0; i < Yazi.Murekkepler.Length; i++)
        {
            int no = i;
            var nokta = new System.Windows.Shapes.Ellipse { Fill = Yazi.Murekkepler[i] };
            var halka = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Stroke = koyu, StrokeThickness = 2 };
            var renk = new Grid();
            renk.Children.Add(halka);
            renk.Children.Add(nokta);
            ekle(renk, kalemAdlari[i], 22, () => Bicimle(k => k.MurekkepNo = no));
            yenile.Add(() =>
            {
                bool bu = (sonYazi == null ? 0 : sonYazi.MurekkepNo) == no;
                halka.Visibility = bu ? Visibility.Visible : Visibility.Hidden;
                nokta.Width = nokta.Height = bu ? 12 : 14;
            });
        }
        sutunYaz = () => yenile.ForEach(y => y());
        sutunYaz();
    }

    void TipDegisti()
    {
        foreach (var k in Kutular()) TipiUygula(k);
        sutunYaz();
        app.Degisti();
    }

    void Bicimle(Action<Yazi> is_)
    {
        var k = Kutular().Contains(sonYazi) ? sonYazi : Kutular().First();
        k.Focus();
        is_(k);
        sutunYaz();
    }

    // Masaüstündeki yırtık sayfa sade dursun: ayarları yalnızca seçiliyken görünür.
    void SutunGoster()
    {
        sutun.Visibility = not.Katli ? Visibility.Collapsed : YirtikSayfa && !IsActive ? Visibility.Hidden : Visibility.Visible;
    }

    public void SayfaNoYaz()
    {
        sayfaNo.Text = YirtikSayfa ? not.Numara.ToString() : not.Numara + " / " + not.Tumu().Last().Numara;
        if (acikYaprak != Yaprak.Yok) sayfaNo.Text = yaprakAdlari[(int)acikYaprak];
        // İlk sayfanın önünde içindekiler vardır.
        if (oncekiSayfa != null) oncekiSayfa.IsEnabled = acikYaprak != Yaprak.Icindekiler;
        AyraclariYaz();
        if (YirtikSayfa) return;
        // Açık sayfanın ayracı (yoksa "+") sığmayan sütunda görünür kalsın.
        int i = not.Ayrac == null ? ayraclar.Children.Count - 1 : not.Tumu().Where(s => s.Ayrac != null).ToList().FindIndex(s => s.Numara == not.Numara);
        var t = (FrameworkElement)ayraclar.Children[i];
        Sonra(() => t.BringIntoView());
    }

    void SayfaYenile()
    {
        Icerik();
        ResimleriYaz();
        CikartmalariYaz();
        SayfaNoYaz();
        ipucuYaz();
        parcalar.InvalidateVisual();
        app.Degisti();
    }

    public double Olcek() { return PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; }

    public BitmapSource Fotograf() { return Fotograf(kagit); }

    BitmapSource Fotograf(UIElement e)
    {
        UpdateLayout();
        var r = new Rect(e.RenderSize);
        return Sahne.Resim(r.Width, r.Height, Olcek(), dc => dc.DrawRectangle(
            new VisualBrush(e) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(e), r.Size) }, null, r));
    }

    void SahneKapat()
    {
        var s = sahne;
        sahne = null;
        if (s != null) s.Kapat();
    }

    // Sahne ilk karesini çizene kadar eski sayfanın resmi kağıdın üstünde durur; yeni sayfa bir an görünmesin.
    void SahneGoster(BitmapSource eski)
    {
        var o = new Image { Source = eski, Margin = kagit.Margin, Stretch = Stretch.Fill, IsHitTestVisible = false };
        hepsi.Children.Insert(hepsi.Children.IndexOf(kagit) + 1, o);
        sahne.ContentRendered += (s, e) => hepsi.Children.Remove(o);
        sahne.Closed += (s, e) => hepsi.Children.Remove(o);
        sahne.Show();
    }

    // iz 0 ise sayfa yırtılamaz.
    void SahneAc(BitmapSource sayfa, BitmapSource alttaki, int iz)
    {
        sahne = new Sahne(this, Left + Sol, Top + Spiral.Tasma, kagit.ActualWidth, kagit.ActualHeight, Olcek(), sayfa,
            Koyu(renkler[not.Renk], 0.95f), 0.13, alttaki, iz, renkler[not.Renk]);
    }

    // don: açık yapraktan, bırakılan sayfaya döner. Ay yaprağı ile cep iki yöne de oraya, içindekiler ilk sayfaya çevrilir.
    void SayfaCevir(bool ileri, bool don = false)
    {
        if (cekiliyor) return;
        // Önce sahne kapanır: yarım kalan vazgeçme sayfa numarasını değiştirir.
        SahneKapat();
        if (don || acikYaprak == Yaprak.Ay || acikYaprak == Yaprak.Cep) SayfayaGit(not.Sira);
        else if (acikYaprak == Yaprak.Icindekiler) { if (ileri) SayfayaGit(0); }
        else if (!ileri && not.Sira == 0) YaprakAc(Yaprak.Icindekiler);
        else SayfayaGit(not.Sira + (ileri ? 1 : -1));
    }

    void SayfayaGit(int i)
    {
        if (YirtikSayfa || not.Katli || i < 0 || i == not.Sira && acikYaprak == Yaprak.Yok) return;
        Cevir(i > not.Sira || acikYaprak != Yaprak.Yok, () => not.Git(i));
    }

    void Cevir(bool ileri, Action degistir)
    {
        AramaKapat();
        var eski = Fotograf();
        degistir();
        SayfaYenile();
        Ses.Cal(Ses.Tur.Cevir);
        if (!Sahne.Acik) return;
        if (ileri) { SahneAc(eski, null, 0); sahne.Cevir(sahne.Kose); }
        else { SahneAc(Fotograf(), eski, 0); sahne.GeriGetir(); }
        SahneGoster(eski);
    }

    public void SayfayiBul(string aranan)
    {
        SahneKapat(); // yarım kalan vazgeçme sayfa numarasını değiştirir
        YaprakKaldir();
        int i = Sayfa.Gecer(not.Metin, aranan) ? -1 : not.Tumu().FindIndex(s => Sayfa.Gecer(s.Metin, aranan));
        if (i >= 0)
        {
            not.Git(i);
            SayfaYenile();
        }
        var k = Kutular().FirstOrDefault(x => Sayfa.Gecer(x.Text, aranan)) ?? Kutular().First();
        Odakla(k, Math.Max(0, Sayfa.Yeri(k.Text, aranan)));
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            k.ScrollToVerticalOffset(k.VerticalOffset + k.CaretPosition.GetCharacterRect(LogicalDirection.Forward).Top - k.ActualHeight / 2)));
    }

    void KoseKur()
    {
        sayfaKosesi.Children.Add(koseAlti);
        sayfaKosesi.Children.Add(koseKati);
        foreach (FrameworkElement x in sayfaKosesi.Children)
        {
            x.HorizontalAlignment = HorizontalAlignment.Left;
            x.VerticalAlignment = VerticalAlignment.Bottom;
        }
        AutomationProperties.SetName(sayfaKosesi, "Sayfa köşesi");
        WindowChrome.SetIsHitTestVisibleInChrome(sayfaKosesi, true);
        var bas = new Point();
        var son = new Vector();
        // Fare iletisi kare kaçırabilir; yaprak elden kaymasın diye imleç her karede okunur.
        EventHandler izle = (s, e) =>
        {
            var kay = Imlec() - bas;
            if (kay == son || !(cekiliyor || kay.Length >= 4)) return;
            son = kay;
            KoseCek(kay);
        };
        sayfaKosesi.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            SahneKapat();
            bas = e.GetPosition(kagit);
            cekiliyor = false;
            kopan = null;
            if (sayfaKosesi.CaptureMouse()) CompositionTarget.Rendering += izle;
        };
        sayfaKosesi.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (!sayfaKosesi.IsMouseCaptured) return;
            bool tik = !cekiliyor;
            sayfaKosesi.ReleaseMouseCapture();
            if (tik) SayfaCevir(true);
        };
        sayfaKosesi.LostMouseCapture += (s, e) => { CompositionTarget.Rendering -= izle; if (cekiliyor) KoseBirak(); };
    }

    bool cekiliyor;
    int cekilenIz;
    Not kopan;

    // kay: köşenin fareyle gittiği yol.
    void KoseCek(Vector kay)
    {
        if (!cekiliyor)
        {
            cekiliyor = true;
            AramaKapat();
            cekilenIz = new Random().Next(1, int.MaxValue);
            // Kalkan sayfanın altında gerçek sonraki sayfa görünür; vazgeçilirse geri dönülür.
            var sayfa = Fotograf();
            not.Git(not.Sira + 1);
            SayfaYenile();
            SahneAc(sayfa, null, cekilenIz);
            sahne.Cek(sahne.Kose);
            SahneGoster(sayfa);
        }
        if (sahne == null) return;
        var p = sahne.Kose + kay;
        if (kopan != null) sahne.Tasi(p);
        else if (sahne.Cek(p))
        {
            Ses.Cal(Ses.Tur.Yirt);
            kopan = not.Kopar(cekilenIz);
            kopan.En = ActualWidth - (Sol - Kenar);
            kopan.Boy = ActualHeight;
            app.KagitEkle(kopan);
            SayfaNoYaz();
            parcalar.InvalidateVisual();
        }
        if (kopan == null) return;
        kopan.X = Left + Sol - Kenar + kay.X;
        kopan.Y = Top + kay.Y;
    }

    void KoseBirak()
    {
        cekiliyor = false;
        if (kopan != null)
        {
            var k = kopan;
            kopan = null;
            // Açık bir cebin üstüne bırakılan kağıt pencere açmadan cebe girer.
            if (app.CepUstunde(this)) k.Cepte = true;
            Action koy = () =>
            {
                if (app.Kapaniyor || !app.PinkieAcik) return;
                if (k.Cepte) { app.Degisti(); app.YapraklariYenile(); } else app.KagitAc(k);
            };
            if (sahne == null) koy(); else sahne.Birak(koy);
        }
        else if (sahne == null) { not.Git(Math.Max(0, not.Sira - 1)); SayfaYenile(); }
        else if (sahne.Son.Y < sahne.Kose.Y * 0.55) { Ses.Cal(Ses.Tur.Cevir); sahne.Cevir(sahne.Son); }
        else sahne.Vazgec(() => { not.Git(not.Sira - 1); SayfaYenile(); });
    }

    // Yırtık sayfa kendi defterinin üstüne bırakıldıysa yerine kayar ve yeniden takılır.
    public void Birles()
    {
        var d = YirtikSayfa ? app.Defteri(not) : null;
        if (d == null || !d.IsVisible || d.not.Katli || not.Katli || d.not.Kenarda != 0 || Math.Abs(d.Left + d.Sol - Kenar - Left) > Yakin || Math.Abs(d.Top - Top) > Yakin) return;
        IsEnabled = false;
        double x = Left, y = Top;
        Sahne.Oynat(Sahne.Acik ? 0.18 : 0.001, t => { Left = x + (d.Left + d.Sol - Kenar - x) * t; Top = y + (d.Top - y) * t; }, () =>
        {
            if (!app.KagitTak(this, d)) { IsEnabled = true; return; }
            d.Takildi();
            // Defter takılan sayfayı çizmeden kağıt kapanırsa göz kırpar.
            Sahne.Oynat(0.05, t => { }, () => { Close(); d.Activate(); });
        });
    }

    // Öne getirir. Defter kapalı görünür, öne gelip büyürken kapağı yukarı açılır ve arkasına geçer.
    public void KapakliAc(int sira)
    {
        bool kapak = KapakOynar;
        // Kapağı zaten açılıyor: baştan başlatma.
        if (kapak && IsVisible && Opacity < 1) { OneAl(); return; }
        if (kapak) SahneKapat();
        if (kapak && !IsVisible) Opacity = gizli;
        OneAl();
        if (kapak) KapakOynat(0.3 + 0.15 * sira, false, () => Opacity = 1);
    }

    bool KapakOynar { get { return !YirtikSayfa && !not.Katli && not.Kenarda == 0 && Sahne.Acik && !cekiliyor; } }

    // Kapağı kapatıp gizler.
    public void KapakliKapat(Action bitince)
    {
        Action gizle = () => { Hide(); Opacity = 1; bitince(); };
        if (!IsVisible || !KapakOynar) { gizle(); return; }
        SahneKapat();
        AramaKapat();
        KapakOynat(0, true, gizle);
    }

    // Hareket boyunca defterin resmi oynar, kendisi görünmez. Tam 0 olsaydı tıklama arkadaki programa giderdi.
    const double gizli = 0.005;

    void KapakOynat(double bekle, bool kapan, Action sonra)
    {
        const double tas = 2;
        double en = kagit.ActualWidth + 2 * tas, boy = kagit.ActualHeight + tas;
        sahne = new Sahne(this, Left + Sol - tas, Top + Spiral.Tasma, en, boy, Olcek(), Kapak.Ciz(en, boy, Olcek()), Kapak.Ic, 0, null, 0);
        var bu = sahne;
        // Sahne ilk karesinden önce kapanırsa geç gelen ContentRendered defteri gizlemesin.
        bool acildi = false;
        bu.ContentRendered += (s, e) => { if (!acildi && sahne == bu) Opacity = gizli; };
        bu.KapagiAc(bekle, Fotograf((UIElement)Content), new Rect(tas - Sol, -Spiral.Tasma, ActualWidth, ActualHeight), tas, kapan, () =>
        {
            acildi = true;
            if (kapan) Ses.Cal(Ses.Tur.Kapak);
            sonra();
        });
        bu.Show();
    }

    void YaziyaGit(int madde)
    {
        var k = not.Liste ? SatirKutusu(madde) : (Yazi)alan.Child;
        k.Focus();
        if (not.Liste) k.CaretIndex = k.Text.Length;
    }

    void AramaKur()
    {
        aranan.TextWrapping = TextWrapping.NoWrap;
        aranan.VerticalContentAlignment = VerticalAlignment.Center;
        var ipucu = new TextBlock { Text = "Tüm notlarda ara", FontFamily = yaziTipi, FontSize = 14, Opacity = 0.5, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var yazi = new Grid();
        yazi.Children.Add(ipucu);
        yazi.Children.Add(aranan);
        var satir = new DockPanel();
        satir.Children.Add(Dugme(Simge.Carpi(), "Aramayı kapat (Esc)", Dock.Right, () => { AramaKapat(); YaziyaGit(0); }));
        satir.Children.Add(yazi);
        aramaCubugu = new Border
        {
            Child = satir, Height = 30, Margin = new Thickness(8, 6, 8, 2), Padding = new Thickness(6, 0, 0, 0), CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(sonuc, "Sonuçlar");
        ScrollViewer.SetHorizontalScrollBarVisibility(sonuc, ScrollBarVisibility.Disabled);
        sonucKutusu = new Popup
        {
            PlacementTarget = aramaCubugu, Placement = PlacementMode.Bottom, VerticalOffset = 2, AllowsTransparency = true,
            Child = new Border
            {
                Child = sonuc, Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromArgb(48, 0, 0, 0)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4)
            }
        };
        LocationChanged += (s, e) => sonucKutusu.IsOpen = false;

        Action<object> sec = o =>
        {
            var i = o as ListBoxItem;
            if (i == null || i.Tag == null) return;
            string q = aranan.Text.Trim();
            AramaKapat();
            app.NotuAc((Not)i.Tag, q);
        };
        aranan.TextChanged += (s, e) =>
        {
            string q = aranan.Text.Trim();
            ipucu.Visibility = aranan.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            sonuc.Items.Clear();
            foreach (var n in q == "" ? new List<Not>() : app.Bul(q))
            {
                // Kutu odağı bırakmasın diye satırlar odak almaz.
                var i = new ListBoxItem { Content = new TextBlock { Text = n.Ozet(), TextTrimming = TextTrimming.CharacterEllipsis }, Tag = n, Padding = new Thickness(8, 5, 8, 5), Focusable = false };
                AutomationProperties.SetName(i, n.Ozet());
                i.MouseLeftButtonUp += (o, a) => sec(o);
                sonuc.Items.Add(i);
            }
            if (sonuc.Items.Count == 0) sonuc.Items.Add(new ListBoxItem { Content = "Bulunamadı", IsEnabled = false });
            else sonuc.SelectedIndex = 0;
            ((Border)sonucKutusu.Child).Width = Math.Max(200, aramaCubugu.ActualWidth);
            sonucKutusu.IsOpen = q != "";
        };
        aranan.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) { AramaKapat(); YaziyaGit(0); }
            else if (e.Key == Key.Enter) sec(sonuc.SelectedItem);
            else if (e.Key == Key.Down || e.Key == Key.Up)
            {
                sonuc.SelectedIndex = Math.Max(0, Math.Min(sonuc.Items.Count - 1, sonuc.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                if (sonuc.SelectedItem != null) sonuc.ScrollIntoView(sonuc.SelectedItem);
            }
            else return;
            e.Handled = true;
        };
    }

    public void AramaAc()
    {
        if (not.Katli) Katla();
        aramaCubugu.Visibility = Visibility.Visible;
        // Menüden açılınca odak, menü kapandıktan sonra verilmeli.
        Sonra(() => { aranan.Focus(); aranan.SelectAll(); });
    }

    void AramaKapat()
    {
        sonucKutusu.IsOpen = false;
        aramaCubugu.Visibility = Visibility.Collapsed;
        aranan.Text = "";
    }

    static TextBox Kutu(string yazi, string ad)    {
        var k = new TextBox
        {
            Text = yazi, TextWrapping = TextWrapping.Wrap, Background = Brushes.Transparent, Foreground = Brushes.Black,
            BorderThickness = new Thickness(0), FontFamily = yaziTipi, FontSize = 15
        };
        AutomationProperties.SetName(k, ad);
        return k;
    }

    UIElement BaslikKutusu()
    {
        var kutu = Kutu(not.Baslik ?? "", "Not başlığı");
        kutu.TextWrapping = TextWrapping.NoWrap;
        kutu.FontWeight = FontWeights.Bold;
        kutu.FontSize = BaslikPunto;
        kutu.VerticalContentAlignment = VerticalAlignment.Center;
        var ipucu = new TextBlock
        {
            Text = "Başlık", FontFamily = kutu.FontFamily, FontSize = BaslikPunto, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.Black, Opacity = 0.45,
            Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
        };
        // Katlı ve başlıksız notta metnin ilk satırı görünür.
        ipucuYaz = () =>
        {
            ipucu.Text = not.Katli ? not.Ozet() : "Başlık";
            ipucu.Visibility = kutu.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        };
        ipucuYaz();
        kutu.TextChanged += (s, e) => { not.Baslik = kutu.Text; ipucuYaz(); app.Degisti(); };
        // Başlık, şeridin sürükleme alanını kaplar: sürüklenirse not taşınır, yalnızca tıklanırsa yazılır.
        kutu.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2) { e.Handled = true; Katla(); return; }
            if (kutu.IsKeyboardFocused) return;
            e.Handled = true;
            double x = Left, y = Top;
            if (Surukle()) return;
            if (Math.Abs(Left - x) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(Top - y) > SystemParameters.MinimumVerticalDragDistance) return;
            kutu.Focus();
            kutu.CaretIndex = kutu.Text.Length;
        };
        kutu.PreviewKeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (not.Katli) Katla();
            (not.Liste ? SatirKutusu(0) : (Yazi)alan.Child).Focus();
        };
        // Sağdaki boşluk, başlık yazılırken de notu sürükleme yeridir.
        var g = new Grid { Margin = new Thickness(0, 0, 12, 0) };
        g.Children.Add(ipucu);
        g.Children.Add(kutu);
        return g;
    }

    public void Katla()
    {
        not.Katli = !not.Katli;
        KatlamayiUygula();
        // Ekranın altında açılan şerit dışarı taşmasın.
        if (!not.Katli && PresentationSource.FromVisual(this) != null) { var a = CalismaAlani(); Top = Sinirla(Top, a.Top, a.Height - Height); }
        app.Degisti();
    }

    void KatlamayiUygula()
    {
        double boy = Math.Max(EnAzBoy, not.Boy);
        MinHeight = not.Katli ? SeritBoyu : EnAzBoy;
        Height = not.Katli ? SeritBoyu : boy;
        ResizeMode = not.Katli ? ResizeMode.NoResize : ResizeMode.CanResize;
        kenar.ResizeBorderThickness = not.Katli ? new Thickness(0) : new Thickness(Sol + 5, 0, Kenar + 5, Kenar + 5);
        tutamak.Visibility = sayfaKosesi.Visibility = not.Katli ? Visibility.Collapsed : Visibility.Visible;
        if (acikYaprak != Yaprak.Yok) sayfaKosesi.Visibility = Visibility.Hidden;
        yaprak.IsEnabled = !not.Katli;
        // Yırtık sayfanın başlığı yoktur; şeridi yalnızca katlıyken ne olduğunu söyler.
        if (YirtikSayfa) { baslikYeri.IsEnabled = baslikYeri.IsHitTestVisible = false; baslikYeri.Visibility = not.Katli ? Visibility.Visible : Visibility.Collapsed; }
        if (not.Katli) { AramaKapat(); silgi.Acik = false; }
        SutunGoster();
        if (!YirtikSayfa) ayracYeri.Visibility = not.Katli ? Visibility.Collapsed : Visibility.Visible;
        // Görünmeyen kutular Tab ile odak almasın.
        alan.IsEnabled = resimAlani.IsEnabled = cikartmalar.IsEnabled = !not.Katli;
        ipucuYaz();
    }

    public static bool PanodaResimVar()
    {
        // Word ve Excel metnin yanına resim de koyar; metin varsa metin yapışır.
        try { return !Clipboard.ContainsText() && (Clipboard.ContainsImage() || Clipboard.ContainsData("PNG")); }
        catch (ExternalException) { return false; }
    }

    public void ResimYapistir()
    {
        try
        {
            var png = Clipboard.GetData("PNG") as Stream;
            // Panodaki düz bitmap'in saydamlık bilgisi güvenilmezdir; resim görünmez olmasın diye atılır.
            BitmapSource r = png != null
                ? BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                : (BitmapSource)new FormatConvertedBitmap(Clipboard.GetImage(), PixelFormats.Bgr24, null, 0);
            string ad = Guid.NewGuid().ToString("N") + ".png";
            string yol = app.ResimYolu(ad);
            Directory.CreateDirectory(Path.GetDirectoryName(yol));
            var yazici = new PngBitmapEncoder();
            yazici.Frames.Add(BitmapFrame.Create(r));
            using (var f = File.Create(yol)) yazici.Save(f);

            if (not.Katli) Katla();
            YaprakKaldir();
            if (not.Resimler == null) not.Resimler = new List<string>();
            not.Resimler.Add(ad);
            ResimleriYaz();
            // Resme (bandı ve eğimiyle) yer açmak için not, ekrandan taşmayacak kadar uzar.
            double pay = Math.Min(r.Height, r.Height * (Width - 16 - Sol - Kenar) / r.Width) + 34;
            Height = Math.Max(Height, Math.Min(Height + pay, CalismaAlani().Bottom - Top));
            app.Degisti();
        }
        catch (Exception h)
        {
            MessageBox.Show(h.Message, "Resim yapıştırılamadı", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void ResimleriYaz()
    {
        resimler.Children.Clear();
        foreach (string x in not.Resimler ?? new List<string>())
        {
            string ad = x, yol = app.ResimYolu(ad);
            FrameworkElement oge;
            BitmapImage b = null;
            try
            {
                b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad; // dosya kilitli kalmasın
                b.UriSource = new Uri(yol);
                b.EndInit();
                oge = Bantla(b, ad);
                oge.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) ResmiAc(yol); };
            }
            catch (Exception)
            {
                b = null;
                oge = new TextBlock { Text = "Resim açılamadı", Foreground = Brushes.DarkRed };
            }
            oge.Margin = new Thickness(0, 4, 0, 0);
            var menu = new ContextMenu();
            if (b != null)
            {
                menu.Items.Add(Oge("Resmi aç", () => ResmiAc(yol)));
                menu.Items.Add(Oge("Resmi kopyala", () => { try { Clipboard.SetImage(b); } catch (ExternalException) { } }));
            }
            menu.Items.Add(Oge("Resmi sil", () =>
            {
                not.Resimler.Remove(ad);
                ResimleriYaz();
                app.ResmiSil(ad);
                app.Degisti();
            }));
            oge.ContextMenu = menu;
            resimler.Children.Add(oge);
        }
        resimAlani.Visibility = resimler.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ResimSiniri();
    }

    static void ResmiAc(string yol)
    {
        try { Process.Start(yol); }
        catch (Exception h) { MessageBox.Show(h.Message, "Resim açılamadı", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    // Yazıya her zaman yer kalsın; sığmayan resimler kaydırılır.
    void ResimSiniri() { resimAlani.MaxHeight = Math.Max(40, Height - SeritBoyu - AltBoyu - 60); }

    // Sağ tık menüsü ve tıklanabilir bağlantılarıyla biçimli yazı kutusu.
    Yazi YaziKutusu(string metin, string bicim, string ad)
    {
        // Satır yüksekliği defter çizgilerininkidir.
        var k = new Yazi(metin, bicim, ad, SatirBoyu);
        TipiUygula(k);
        // Yırtık sayfanın hatırlatıcısı olmaz.
        Baglantilar.Ekle(k, YirtikSayfa ? null : (Action<DateTime>)TarihtenKur);
        k.GotKeyboardFocus += (s, e) => { sonYazi = k; sutunYaz(); };
        k.SelectionChanged += (s, e) => { if (k == sonYazi) sutunYaz(); };
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Kes", Command = ApplicationCommands.Cut, CommandTarget = k });
        menu.Items.Add(new MenuItem { Header = "Kopyala", Command = ApplicationCommands.Copy, CommandTarget = k });
        menu.Items.Add(Oge("Yapıştır", () => { if (PanodaResimVar()) ResimYapistir(); else k.Paste(); }));
        menu.Items.Add(new MenuItem { Header = "Tümünü seç", Command = ApplicationCommands.SelectAll, CommandTarget = k });
        menu.Items.Add(new Separator());
        var yeni = Oge("Seçimden yeni not", () => app.YeniNot(this, k.SelectedText));
        menu.Items.Add(yeni);
        // Sağdaki ayar sütunu klavyeyle gezilemez; aynı işler buradan da yapılır.
        var bicimler = Oge("Biçim", null);
        menu.Items.Add(bicimler);
        menu.Opened += (s, e) =>
        {
            yeni.IsEnabled = k.SelectionLength > 0;
            var o = bicimler.Items;
            o.Clear();
            for (int i = 0; i < tipler.Length; i++) { int no = i; o.Add(Oge(tipAdlari[i], () => { not.YaziTipi = no; TipDegisti(); }, not.YaziTipi == i)); }
            o.Add(new Separator());
            var buyut = Oge("Yazıyı büyüt", () => { not.Punto = Punto + 1; TipDegisti(); });
            var kucult = Oge("Yazıyı küçült", () => { not.Punto = Punto - 1; TipDegisti(); });
            buyut.IsEnabled = Punto < EnCokPunto;
            kucult.IsEnabled = Punto > EnAzPunto;
            o.Add(buyut);
            o.Add(kucult);
            o.Add(new Separator());
            o.Add(Oge("Fosforlu kalem", () => Bicimle(x => x.Degistir(Yazi.Fosfor)), k.Var(Yazi.Fosfor)));
            for (int i = 0; i < kalemAdlari.Length; i++) { int no = i; o.Add(Oge(kalemAdlari[i], () => Bicimle(x => x.MurekkepNo = no), k.MurekkepNo == i)); }
        };
        k.ContextMenu = menu;
        return k;
    }

    // Notun bulunduğu monitörün görev çubuğu dışındaki alanı.
    public Rect CalismaAlani()
    {
        var a = WF.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
        var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
        return new Rect(m.Transform(new Point(a.Left, a.Top)), m.Transform(new Point(a.Right, a.Bottom)));
    }

    // Yeni eklenen kutu henüz yerleşmemiş olabilir; odağı yerleşimden sonra ver.
    void Odakla(Yazi k, int imlec)
    {
        k.CaretIndex = imlec;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => k.Focus()));
    }

    void Icerik()
    {
        silgi.Vazgec();
        YaprakKaldir();
        satirlar.Children.Clear();
        if (not.Liste)
        {
            string tumu = Yazi.Duz(not.Metin), bicim = Yazi.Uydur(not.Bicim, tumu.Length);
            int bas = 0;
            foreach (string s in tumu.Split('\n'))
            {
                SatirEkle(satirlar.Children.Count, s, bicim.Substring(bas, s.Length));
                bas += s.Length + 1;
            }
            alan.Child = kaydirma;
            Odakla(SatirKutusu(0), 0);
            return;
        }
        var metin = YaziKutusu(not.Metin, not.Bicim, "Not metni");
        metin.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        metin.Padding = new Thickness(Pay);
        metin.TextChanged += (s, e) => MetniYaz(metin.Text, metin.Bicim);
        alan.Child = metin;
        Odakla(metin, 0);
    }

    void MetniYaz(string metin, string bicim)
    {
        not.Metin = metin;
        not.Bicim = bicim.Trim('0') == "" ? null : bicim;
        app.Degisti();
    }

    IEnumerable<Yazi> Kutular()
    {
        return not.Liste ? satirlar.Children.Cast<DockPanel>().Select(d => (Yazi)d.Children[1]) : new[] { (Yazi)alan.Child };
    }

    Yazi SatirKutusu(int i) { return (Yazi)((DockPanel)satirlar.Children[i]).Children[1]; }

    void ListeyiYaz()
    {
        var satir = satirlar.Children.Cast<DockPanel>().Select(d => new { Bitti = ((CheckBox)d.Children[0]).IsChecked == true ? Bitti : "", Kutu = (Yazi)d.Children[1] }).ToList();
        MetniYaz(string.Join("\n", satir.Select(x => x.Bitti + x.Kutu.Text)),
            string.Join("0", satir.Select(x => new string('0', x.Bitti.Length) + x.Kutu.Bicim)));
    }

    void SatirEkle(int yer, string yazi, string bicim)
    {
        bool bitti = yazi.StartsWith(Bitti, StringComparison.Ordinal);
        int kes = bitti ? Bitti.Length : 0;
        var kutu = YaziKutusu(yazi.Substring(kes), bicim.Substring(kes), "Madde");
        var onay = new CheckBox { IsChecked = bitti, Margin = new Thickness(0, 5, 6, 0), Cursor = Cursors.Arrow };
        AutomationProperties.SetName(onay, "Tamamlandı");
        Action ciz = () => kutu.Cizili = onay.IsChecked == true;
        ciz();
        onay.Click += (s, e) => { ciz(); ListeyiYaz(); };
        kutu.TextChanged += (s, e) => { if (kutu.Parent != null) ListeyiYaz(); };

        var satir = new DockPanel();
        satir.Children.Add(onay);
        satir.Children.Add(kutu);
        satirlar.Children.Insert(yer, satir);

        DataObject.AddPastingHandler(kutu, (s, e) =>
        {
            var pano = e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if (pano == null || pano.IndexOfAny(new[] { '\r', '\n' }) < 0) return;
            e.CancelCommand();
            if (e.IsDragDrop) return;
            Ayir(satir, pano.TrimEnd('\r', '\n'));
        });
        kutu.PreviewKeyDown += (s, e) =>
        {
            int i = satirlar.Children.IndexOf(satir);
            if (e.Key == Key.Enter && kutu.CaretIndex == 0 && kutu.SelectionLength == 0 && kutu.Text != "")
            {
                // Başta Enter üste boş madde açar; işaret kendi metninde kalır.
                SatirEkle(i, "", "");
                ListeyiYaz();
            }
            else if (e.Key == Key.Enter) Ayir(satir, "\n");
            else if (e.Key == Key.Back && i > 0 && kutu.CaretIndex == 0 && kutu.SelectionLength == 0)
                Birlestir(i - 1);
            else if ((e.Key == Key.Delete || e.Key == Key.Back && kutu.Text == "") && i < satirlar.Children.Count - 1 && kutu.SelectionLength == 0 && kutu.CaretIndex == kutu.Text.Length)
                Birlestir(i);
            else if (e.Key == Key.Up && i > 0 && kutu.IlkSatirda)
                SatirKutusu(i - 1).Focus();
            else if (e.Key == Key.Down && i < satirlar.Children.Count - 1 && kutu.SonSatirda)
                SatirKutusu(i + 1).Focus();
            else return;
            e.Handled = true;
        };
    }

    // Maddeyi altındakiyle birleştirir. Boş madde silinir, ötekinin işareti ve biçimi kalır.
    void Birlestir(int i)
    {
        var ust = SatirKutusu(i);
        var alt = SatirKutusu(i + 1);
        int imlec = ust.Text.Length;
        satirlar.Children.RemoveAt(imlec == 0 ? i : i + 1);
        if (imlec > 0) ust.Yaz(ust.Text + alt.Text, ust.Bicim + alt.Bicim);
        ListeyiYaz();
        Odakla(imlec == 0 ? alt : ust, imlec);
    }

    // Seçili yere metni koyar; satır sonlarında yeni madde açar.
    void Ayir(DockPanel satir, string eklenen)
    {
        var kutu = (Yazi)satir.Children[1];
        eklenen = Yazi.Duz(eklenen);
        string metin = kutu.Text, bicim = kutu.Bicim;
        int a = kutu.SelectionStart, b = a + kutu.SelectionLength, sonu = metin.Length - b;
        metin = metin.Substring(0, a) + eklenen + metin.Substring(b);
        bicim = bicim.Substring(0, a) + new string('0', eklenen.Length) + bicim.Substring(b);
        string[] parca = metin.Split('\n');
        int i = satirlar.Children.IndexOf(satir), bas = parca[0].Length + 1;
        for (int j = 1; j < parca.Length; j++)
        {
            SatirEkle(i + j, parca[j], bicim.Substring(bas, parca[j].Length));
            bas += parca[j].Length + 1;
        }
        bool tek = parca.Length == 1;
        // Listeden kopyalanan işaret yazıya karışmasın.
        if (parca[0].StartsWith(Bitti, StringComparison.Ordinal))
        {
            ((CheckBox)satir.Children[0]).IsChecked = kutu.Cizili = true;
            parca[0] = parca[0].Substring(Bitti.Length);
            a = 0;
            // İşaretin sonu kutuda zaten duran yazıdan gelmiş olabilir.
            if (tek) { sonu = Math.Min(sonu, parca[0].Length); b = kutu.Text.Length - sonu; }
        }
        // Yaz() geri almayı siler; bu yüzden yalnızca değişen yer değiştirilir.
        if (parca[0] != kutu.Text)
            new TextRange(kutu.Yer(a), kutu.Yer(tek ? b : kutu.Text.Length)).Text = parca[0].Substring(a, parca[0].Length - a - (tek ? sonu : 0));
        ListeyiYaz();
        var hedef = SatirKutusu(i + parca.Length - 1);
        Odakla(hedef, Math.Max(0, hedef.Text.Length - sonu));
    }

    public static MenuItem Oge(string ad, Action is_, bool secili = false)
    {
        // Menü başlığında tek alt çizgi kısayol harfi sayılır.
        var m = new MenuItem { Header = ad.Replace("_", "__"), IsChecked = secili };
        if (is_ != null) m.Click += (s, e) => is_();
        return m;
    }

    void MenuyuAc()
    {
        var menu = new ContextMenu { PlacementTarget = disli, Placement = PlacementMode.Bottom };
        var renk = Oge("Renk", null);
        for (int i = 0; i < renkler.Length; i++)
        {
            int no = i;
            var m = Oge(renkAdlari[i], () => { not.Renk = no; Boya(); AyraclariYaz(); app.Degisti(); }, not.Renk == i);
            m.Background = new SolidColorBrush(renkler[i]);
            m.Foreground = Brushes.Black;
            renk.Items.Add(m);
        }
        menu.Items.Add(renk);
        var tur = Oge("Kağıt türü", null);
        for (int i = 0; i < kagitAdlari.Length; i++)
        {
            int no = i;
            tur.Items.Add(Oge(kagitAdlari[i], () => { not.Kagit = no; KagitYaz(); app.Degisti(); }, not.Kagit == i));
        }
        menu.Items.Add(tur);
        menu.Items.Add(Oge("Katla (başlığa çift tıkla)", Katla, not.Katli));
        menu.Items.Add(Oge("Üstte tut", () => { not.Ustte = !not.Ustte; UstteYaz(); app.Degisti(); }, not.Ustte));
        menu.Items.Add(Oge("Yapılacaklar listesi", () => { not.Liste = !not.Liste; Icerik(); app.Degisti(); }, not.Liste));
        menu.Items.Add(new Separator());
        menu.Items.Add(SablonMenusu());
        menu.Items.Add(Oge("Çıkartma yapıştır…", () => Sonra(CikartmaSec)));
        menu.Items.Add(new Separator());
        // Tarihler defterindir; yırtık sayfa geri takılınca kaybolmasınlar diye ona konmaz.
        // Pencere menü kapandıktan sonra açılmalı, yoksa menüyle birlikte kapanır.
        if (!YirtikSayfa)
        {
            menu.Items.Add(Oge("Son tarih…", () => Sonra(TarihSec), not.SonTarih != null));
            menu.Items.Add(Oge("Hatırlatıcı…", () => Sonra(() => HatirlatmaSec(null)), not.Hatirlatma != null));
            if (!not.Katli) menu.Items.Add(Oge(not.Ayrac == null ? "Ayraç koy…" : "Ayracı düzenle…", () => Sonra(() =>
            {
                if (not.Ayrac == null) AyracKoy(BaslikBoyu); else AyracDuzenle(not.Numara, BaslikBoyu);
            })));
            menu.Items.Add(new Separator());
            foreach (var y in new[] { Yaprak.Icindekiler, Yaprak.Ay, Yaprak.Cep }) { var hangi = y; menu.Items.Add(Oge(YaprakAdi(y), () => Sonra(() => YaprakAc(hangi)), acikYaprak == y)); }
            menu.Items.Add(new Separator());
        }
        else menu.Items.Add(Oge("Cebe koy", () => app.CebeKoy(this)));
        menu.Items.Add(Oge(YirtikSayfa ? "Sayfayı çöpe at" : "Defteri çöpe at", () => app.Sil(this, not)));
        menu.Items.Add(new Separator());
        app.OrtakMenu(menu);
        MenuGoster(menu);
    }

    ContextMenu acikMenu;
    void MenuGoster(ContextMenu menu)
    {
        menu.Closed += (s, e) => acikMenu = null;
        acikMenu = menu;
        menu.IsOpen = true;
    }

    void Sonra(Action is_) { Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, is_); }

    Popup Acilan(params UIElement[] icerik)
    {
        var kutu = new StackPanel();
        foreach (var x in icerik)
        {
            if (x is Button) ((Button)x).Margin = new Thickness(6, 4, 6, 2);
            kutu.Children.Add(x);
        }
        var p = new Popup
        {
            PlacementTarget = disli, StaysOpen = false, AllowsTransparency = true,
            Child = new Border
            {
                Child = kutu, Background = kagit.Background, BorderBrush = new SolidColorBrush(Color.FromArgb(48, 0, 0, 0)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4)
            }
        };
        // Klavye: odak kutuya girer, içinde döner, Esc kapatır, kapanınca eski yerine gelir.
        KeyboardNavigation.SetTabNavigation(kutu, KeyboardNavigationMode.Cycle);
        var onceki = Keyboard.FocusedElement;
        p.Opened += (s, e) => Sonra(() => kutu.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
        kutu.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; p.IsOpen = false; } };
        p.Closed += (s, e) => { if (IsActive && onceki != null && !(Keyboard.FocusedElement is Yazi)) onceki.Focus(); };
        return p;
    }

    static System.Windows.Controls.Calendar Takvim(DateTime? secili)
    {
        return new System.Windows.Controls.Calendar
        {
            Language = XmlLanguage.GetLanguage("tr-TR"), SelectedDate = secili, DisplayDate = secili ?? DateTime.Today
        };
    }

    void TarihSec()
    {
        var secili = Gun.Oku(not.SonTarih);
        var takvim = Takvim(secili);
        var kaldir = new Button { Content = "Tarihi kaldır", Padding = new Thickness(6), IsEnabled = secili != null };
        var acilan = Acilan(takvim, kaldir);
        Action<DateTime?> sec = t =>
        {
            not.SonTarih = t == null ? null : Gun.Yaz(t.Value);
            acilan.IsOpen = false;
            Mouse.Capture(null);
            TarihYaz();
            YaprakYenile();
            app.Degisti();
        };
        // Ok tuşları günler arasında gezer; seçimi Enter bitirir.
        bool tusla = false;
        takvim.PreviewMouseDown += (s, e) => tusla = false;
        takvim.PreviewKeyDown += (s, e) =>
        {
            tusla = true;
            if (e.Key != Key.Enter || takvim.DisplayMode != CalendarMode.Month || takvim.SelectedDate == null) return;
            e.Handled = true;
            sec(takvim.SelectedDate);
        };
        takvim.SelectedDatesChanged += (s, e) => { if (!tusla) sec(takvim.SelectedDate); };
        kaldir.Click += (s, e) => sec(null);
        acilan.IsOpen = true;
    }

    // Yazıda tıklanan tarih. Defterin tek hatırlatıcısı vardır; doluysa üstüne yazmadan önce sorar.
    void TarihtenKur(DateTime t)
    {
        if (not.Hatirlatma == null) HatirlatmaKoy(t);
        else if (not.Hatirlatma != Gun.SaatliYaz(t)) Sonra(() => HatirlatmaSec(t));
    }

    // oneri: yazıdan gelen tarih, yoksa null.
    void HatirlatmaSec(DateTime? oneri)
    {
        var an = oneri != null ? oneri.Value : not.Hatirlatma == null ? DateTime.Now.AddHours(1) : not.Tekrar > 0 ? Gun.Sonraki(not) : Gun.Uyari(not).Value;
        var takvim = Takvim(an.Date);
        // Takvim fareyi tutar; bırakılmazsa saat kutusuna ilk tıklama boşa gider.
        takvim.SelectedDatesChanged += (s, e) => Mouse.Capture(null);
        var saat = new TextBox { Text = an.ToString("HH:mm", CultureInfo.InvariantCulture), FontSize = 15, Margin = new Thickness(6), Padding = new Thickness(3), Background = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(95, 70, 80, 125)) };
        AutomationProperties.SetName(saat, "Saat");
        var uyari = new TextBlock { Text = "Saat (örnek 14:30)", Foreground = Brushes.Black, Margin = new Thickness(6, 0, 6, 0) };
        if (oneri != null) uyari.Text = "Şimdiki silinir: " + Gun.Uyari(not).Value.ToString("d MMMM HH:mm", tr);
        var tekrar = new[] { 0, 1, 7 }.Select((gun, i) => new RadioButton
        {
            Content = new[] { "Bir kez", "Her gün", "Her hafta" }[i], Tag = gun, IsChecked = (oneri != null ? 0 : not.Tekrar) == gun,
            Foreground = Brushes.Black, Margin = new Thickness(6, 0, 6, 4)
        }).ToList();
        var kur = new Button { Content = "Hatırlatıcı kur", Padding = new Thickness(6), IsDefault = true };
        var kaldir = new Button { Content = "Hatırlatıcıyı kaldır", Padding = new Thickness(6), IsEnabled = not.Hatirlatma != null };
        var acilan = Acilan(new UIElement[] { takvim, uyari, saat }.Concat(tekrar).Concat(new[] { kur, kaldir }).ToArray());
        Action dene = () =>
        {
            DateTime s;
            bool gecerli = DateTime.TryParseExact(saat.Text.Trim(), new[] { "H:mm", "H.mm" }, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out s);
            var t = (takvim.SelectedDate ?? DateTime.Today).Date + s.TimeOfDay;
            if (!gecerli || t <= DateTime.Now)
            {
                uyari.Text = gecerli ? "Bu saat geçmiş" : "Saati 14:30 gibi yaz";
                uyari.Foreground = Brushes.DarkRed;
                return;
            }
            acilan.IsOpen = false;
            HatirlatmaKoy(t, (int)tekrar.First(r => r.IsChecked == true).Tag);
        };
        kur.Click += (s, e) => dene();
        saat.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; dene(); } };
        kaldir.Click += (s, e) => { acilan.IsOpen = false; HatirlatmaKoy(null); };
        acilan.IsOpen = true;
    }

    void ErteleDugmesi(string ad, Func<DateTime> an)
    {
        var d = new Button { Content = ad, FontSize = 12, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 4, 2) };
        d.Click += (s, e) =>
        {
            not.Ertelendi = Gun.SaatliYaz(an());
            not.Hatirlatildi = false;
            TarihYaz();
            app.Degisti();
        };
        ertele.Children.Add(d);
    }

    // Tekrarlayan hatırlatıcı kapatılınca bir sonraki zamanına kurulur.
    void HatirlatmaKapat()
    {
        if (not.Tekrar > 0) HatirlatmaKoy(Gun.Sonraki(not), not.Tekrar);
        else HatirlatmaKoy(null);
    }

    void HatirlatmaKoy(DateTime? t, int tekrar = 0)
    {
        not.Tekrar = tekrar;
        not.Ertelendi = null;
        not.Hatirlatma = t == null ? null : Gun.SaatliYaz(t.Value);
        not.Hatirlatildi = false;
        TarihYaz();
        YaprakYenile();
        app.Degisti();
    }

    public void OneGetir()
    {
        if (!IsVisible) Show(); // Kapalı defter hiç gösterilmemiş olabilir; aşağıdakiler ekrandaki yerini ister.
        if (not.Kenarda != 0) KenardanAl();
        if (not.Katli) Katla();
        OneAl();
        Activate();
    }

    public void OneAl()
    {
        Show();
        WindowState = WindowState.Normal;
        // Arka plandaki program odağı alamaz; bir an üstte tutmak pencereyi yine de öne getirir.
        Topmost = true;
        UstteYaz();
    }

    public void TarihYaz()
    {
        var h = Gun.Uyari(not);
        ertele.Visibility = h != null && not.Hatirlatildi ? Visibility.Visible : Visibility.Collapsed;
        hatirlat.Visibility = h == null ? Visibility.Collapsed : Visibility.Visible;
        if (h != null)
        {
            string yazi = (not.Hatirlatildi ? "⏰ Zamanı geldi · " : "⏰ ") + h.Value.ToString("d MMMM HH:mm", tr) +
                (not.Tekrar == 1 ? " · her gün" : not.Tekrar == 7 ? " · her hafta" : "");
            hatirlat.Content = new TextBlock { Text = yazi, TextTrimming = TextTrimming.CharacterEllipsis };
            AutomationProperties.SetName(hatirlat, yazi);
            hatirlat.ToolTip = yazi + "\n" + (not.Hatirlatildi ? "Kapatmak için tıkla" : "Hatırlatıcıyı değiştir");
            hatirlat.Foreground = not.Hatirlatildi ? Brushes.DarkRed : Brushes.Black;
            hatirlat.FontWeight = not.Hatirlatildi ? FontWeights.Bold : FontWeights.Normal;
        }

        var t = Gun.Oku(not.SonTarih);
        kalan.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        if (t == null) return;
        int gun = (t.Value - DateTime.Today).Days;
        kalan.Text = Gun.Kalan(gun) + " · " + t.Value.ToString("d MMMM yyyy", tr);
        kalan.Foreground = gun <= 3 ? Brushes.DarkRed : Brushes.Black;
        kalan.FontWeight = gun <= 3 ? FontWeights.Bold : FontWeights.Normal;
    }

    static double Sinirla(double deger, double bas, double pay)
    {
        return Math.Max(bas, Math.Min(deger, bas + pay));
    }

    void Boya()
    {
        not.Renk = (not.Renk & int.MaxValue) % renkler.Length;
        var r = renkler[not.Renk];
        kagit.Background = new SolidColorBrush(r);
        kagitBicimi.Fill = kagit.Background;
        var panel = new SolidColorBrush(Color.Add(Color.Multiply(r, 0.45f), Color.Multiply(Colors.White, 0.55f)));
        foreach (var a in adalar) a.Background = panel;
        kenarSeridi.Background = kagit.Background;
        altSayfa.Background = koseAlti.Fill = new SolidColorBrush(Koyu(r, 0.86f));
        koseKati.Fill = new LinearGradientBrush(Koyu(r, 0.82f), Color.Add(Color.Multiply(r, 0.5f), Color.Multiply(Colors.White, 0.5f)), 315);
        parcalar.InvalidateVisual();
    }

    static Color Koyu(Color r, float oran)
    {
        var k = Color.Multiply(r, oran);
        k.A = 255;
        return k;
    }

    static void Isaretle(Button d, bool isaretli) { d.Foreground = isaretli ? secili : koyu; }

    static Button Karo(UIElement simge, string ad, Dock yer, Brush renk, Action is_)
    {
        var d = Dugme(simge, ad, yer, is_);
        d.Width = 38;
        d.Foreground = renk;
        return d;
    }

    static Button SayfaKarosu(UIElement simge, string ad, Action is_)
    {
        var d = Dugme(simge, ad, Dock.Left, is_);
        d.Width = d.Height = 20;
        return d;
    }

    static Button Dugme(object icerik, string ad, Dock yer, Action is_)
    {
        var d = new Button
        {
            Content = icerik, ToolTip = ad, Width = 30, FontSize = 13.5, Foreground = koyu,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0)
        };
        d.SetResourceReference(StyleProperty, "karo");
        AutomationProperties.SetName(d, ad);
        DockPanel.SetDock(d, yer);
        d.Click += (s, e) => is_();
        return d;
    }
}

// Herhangi bir programda sağ tıklanınca menünün yanında "Nota ekle" düğmesi gösterir.
// Windows başka programların menüsüne öğe eklemeye izin vermediği için düğme menünün dışındadır.
public class SagTik
{
    [StructLayout(LayoutKind.Sequential)]
    struct Aygit { public ushort Sayfa, Tur; public uint Bayrak; public IntPtr Pencere; }
    [StructLayout(LayoutKind.Sequential)]
    struct Kutu { public int Sol, Ust, Sag, Alt; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(Aygit[] a, uint sayi, int boy);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr girdi, uint komut, byte[] veri, ref int boy, int baslikBoyu);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr p, out uint surec);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr p, out Kutu k);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr p, System.Text.StringBuilder ad, int boy);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern void keybd_event(byte tus, byte tarama, uint bayrak, UIntPtr ek);

    const int WM_INPUT = 0xFF;
    const double En = 110, Boy = 30;
    // Konsolda Ctrl+C çalışan işi durdurur; görev çubuğunda seçili yazı olmaz.
    static readonly string[] atlanan = { "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS", "mintty", "PuTTY", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };
    readonly HwndSource kaynak;
    readonly Action nota;
    readonly Action<string> uyar;
    readonly DispatcherTimer sure = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
    readonly Window pencere;
    readonly Matrix olcek;
    IntPtr hedef;

    public SagTik(HwndSource kaynak, Action nota, Action<string> uyar)
    {
        this.kaynak = kaynak;
        this.nota = nota;
        this.uyar = uyar;
        var d = new Button { Content = "📌 Nota ekle", FontSize = 13, Background = Brushes.LightPink, Foreground = Brushes.Black };
        d.Click += (s, e) => SecimiAl();
        pencere = new Window
        {
            Title = "Nota ekle", Width = En, Height = Boy, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true, Content = d, Background = Brushes.LightPink
        };
        Gorunum.Yuvarlat(pencere);
        pencere.Closing += (s, e) => { if (!pencere.Dispatcher.HasShutdownStarted) { e.Cancel = true; pencere.Hide(); } };
        olcek = HwndSource.FromHwnd(new WindowInteropHelper(pencere).EnsureHandle()).CompositionTarget.TransformFromDevice;
        sure.Tick += (s, e) => Gizle();
        kaynak.AddHook(Geldi);
    }

    // Fare olayları kancayla değil ham girdiyle izlenir: program takılsa bile fare yavaşlamaz.
    public bool Ac(bool acik)
    {
        if (!acik) Gizle();
        return RegisterRawInputDevices(new[] { new Aygit {
            Sayfa = 1, Tur = 2, Bayrak = acik ? 0x100u : 1u, Pencere = acik ? kaynak.Handle : IntPtr.Zero } }, 1, Marshal.SizeOf(typeof(Aygit)));
    }

    IntPtr Geldi(IntPtr p, int ileti, IntPtr w, IntPtr l, ref bool islendi)
    {
        if (ileti != WM_INPUT) return IntPtr.Zero;
        int baslik = 8 + 2 * IntPtr.Size;
        var veri = new byte[128];
        int boy = veri.Length;
        if (GetRawInputData(l, 0x10000003, veri, ref boy, baslik) <= 0) return IntPtr.Zero;
        int dugme = BitConverter.ToUInt16(veri, baslik + 4);
        bool ters = SystemParameters.SwapButtons;
        if ((dugme & (ters ? 0x02 : 0x08)) != 0) Goster();
        // Düğmenin dışına basılınca menü de kapanır.
        else if ((dugme & 0x15) != 0 && pencere.IsVisible && !new Rect(pencere.Left, pencere.Top, En, Boy).Contains(Fare())) Gizle();
        return IntPtr.Zero;
    }

    Point Fare() { var f = WF.Control.MousePosition; return olcek.Transform(new Point(f.X, f.Y)); }

    void Gizle() { sure.Stop(); pencere.Hide(); }

    void Goster()
    {
        Gizle();
        var p = GetForegroundWindow();
        uint surec;
        GetWindowThreadProcessId(p, out surec);
        if (p == IntPtr.Zero || surec == Process.GetCurrentProcess().Id || TamEkran(p)) return;
        var ad = new System.Text.StringBuilder(256);
        GetClassName(p, ad, ad.Capacity);
        if (atlanan.Contains(ad.ToString())) return;
        hedef = p;

        // Menü çoğunlukla imlecin sağına açılır; düğme soluna, sığmazsa ya da menü sola açılacaksa üstüne konur.
        var fare = Fare();
        var e = WF.Screen.FromPoint(WF.Control.MousePosition).WorkingArea;
        var ekran = new Rect(olcek.Transform(new Point(e.Left, e.Top)), olcek.Transform(new Point(e.Right, e.Bottom)));
        bool ust = fare.X - En - 8 < ekran.Left || fare.X > ekran.Right - 350;
        pencere.Left = ust ? Math.Max(ekran.Left, Math.Min(fare.X, ekran.Right - En)) : fare.X - En - 8;
        pencere.Top = ust ? Math.Max(ekran.Top, fare.Y - Boy - 8) : Math.Max(ekran.Top, Math.Min(fare.Y, ekran.Bottom - Boy));
        pencere.Show();
        sure.Start();
    }

    // Oyun ve sunum üstünde düğme çıkmasın. Masaüstü de tam ekran sayılır.
    static bool TamEkran(IntPtr p)
    {
        Kutu k;
        GetWindowRect(p, out k);
        var e = WF.Screen.FromHandle(p).Bounds;
        return k.Sol == e.Left && k.Ust == e.Top && k.Sag == e.Right && k.Alt == e.Bottom;
    }

    // Öndeki pencere bizimkinin bulunduğu ekranı kaplıyor mu; öteki ekrandaki oyun, masaüstü ve kendi pencerelerimiz sayılmaz.
    public static bool OndekiTamEkran(Window bizim)
    {
        var p = GetForegroundWindow();
        uint surec;
        GetWindowThreadProcessId(p, out surec);
        if (p == IntPtr.Zero || surec == Process.GetCurrentProcess().Id || !TamEkran(p)
            || !WF.Screen.FromHandle(p).Equals(WF.Screen.FromHandle(new WindowInteropHelper(bizim).Handle))) return false;
        var ad = new System.Text.StringBuilder(256);
        GetClassName(p, ad, ad.Capacity);
        return ad.ToString() != "Progman" && ad.ToString() != "WorkerW";
    }

    static DataObject PanoYedegi()
    {
        // shortcut: yalnız bu biçimler geri konur; Excel formülü gibi özel biçimler gerekirse listeye eklenir.
        var yedek = new DataObject();
        IDataObject pano;
        try { pano = Clipboard.GetDataObject(); } catch (ExternalException) { return null; }
        if (pano == null) return null;
        foreach (string b in new[] { DataFormats.UnicodeText, DataFormats.Html, DataFormats.Rtf, DataFormats.Bitmap, "PNG", DataFormats.FileDrop })
        {
            try
            {
                object veri = pano.GetDataPresent(b) ? pano.GetData(b) : null;
                if (veri != null) yedek.SetData(b, veri);
            }
            catch (Exception) { }
        }
        return yedek.GetFormats().Length > 0 ? yedek : null;
    }

    async void SecimiAl()
    {
        // Tıklama bizi öne getirdi, bu da açık menüyü kapattı. Seçimin olduğu pencereye dönüp kopyalat.
        SetForegroundWindow(hedef);
        Gizle();
        await Task.Delay(200);
        if (GetForegroundWindow() != hedef) { uyar("Seçimin olduğu pencereye dönülemedi."); return; }
        var yedek = PanoYedegi();
        uint sira = GetClipboardSequenceNumber();
        const byte ctrl = 0x11, c = 0x43;
        const uint birak = 2;
        keybd_event(ctrl, 0, 0, UIntPtr.Zero);
        keybd_event(c, 0, 0, UIntPtr.Zero);
        keybd_event(c, 0, birak, UIntPtr.Zero);
        keybd_event(ctrl, 0, birak, UIntPtr.Zero);
        for (int i = 0; i < 50 && GetClipboardSequenceNumber() == sira; i++) await Task.Delay(50);
        if (GetClipboardSequenceNumber() == sira) { uyar("Seçili yazı bulunamadı."); return; }
        // Program panoya birden çok biçimi art arda yazabilir.
        await Task.Delay(100);
        nota();
        if (yedek == null) return;
        try { Clipboard.SetDataObject(yedek, true); } catch (ExternalException) { }
    }
}

public partial class Uygulama : Application{
    readonly string yol;
    // Pinkie ilk kez seçilince dosyadan dolar (Widgy.cs, PinkieAc).
    List<Not> notlar = new List<Not>();
    readonly DispatcherTimer kayit = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer saat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
    readonly WF.NotifyIcon tepsi = new WF.NotifyIcon();
    const string RunAnahtari = @"Software\Microsoft\Windows\CurrentVersion\Run", RunAdi = "Widgy";
    static readonly string RunDegeri = "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --autostart";
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr pencere, int id, uint tuslar, uint tus);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr pencere, int id);
    const int WM_HOTKEY = 0x312;
    const uint CtrlAltTekrarsiz = 0x4003;
    HwndSource kisayol;
    SagTik sagTik;
    // Dosya varsa sağ tık düğmesi kapalıdır.
    string SagTikKapali { get { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(yol)), "sag-tik-kapali"); } }
    bool hataGosterildi, acildi; // acildi: açılış bitti
    readonly HashSet<string> hatalar = new HashSet<string>();
    string ekranlar = Ekranlar();
    public bool Kapaniyor;

    public Uygulama(string dosya, string secimDosyasi)
    {
        yol = dosya;
        secimYolu = secimDosyasi;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources = Gorunum.Bicimler();
        kayit.Tick += (s, e) => Kaydet();
        DispatcherUnhandledException += (s, e) => e.Handled = HataYakala(e.Exception);
        WF.Application.ThreadException += (s, e) => { if (!HataYakala(e.Exception)) Shutdown(); }; // tepsi simgesi ve menüsü
        SessionEnding += (s, e) => { HareketleriBitir(); if (Kaydet()) Kapaniyor = true; else e.Cancel = true; };

        using (var s = typeof(Uygulama).Assembly.GetManifestResourceStream("widgy.ico"))
            tepsi.Icon = new System.Drawing.Icon(s, WF.SystemInformation.SmallIconSize);
        tepsi.Text = "Widgy";
        var notOgeleri = new[] {
            new WF.MenuItem("Yeni not\tCtrl+Alt+N", (s, e) => YeniNot(null)),
            new WF.MenuItem("Panodan yeni not", (s, e) => PanodanNot()),
            new WF.MenuItem("Notları göster", (s, e) => Goster()),
            new WF.MenuItem("Notlarda ara", (s, e) => AramaAc()),
            new WF.MenuItem("-")
        };
        var limitUstte = new WF.MenuItem("Limitler hep üstte", (s, e) => limit.UstteDegis());
        tepsi.ContextMenu = new WF.ContextMenu(new[] { new WF.MenuItem("Widget seç…", (s, e) => SecimAc()), limitUstte, new WF.MenuItem("Güncelle  ·  Sürüm " + Surum, (s, e) => GuncellemeBak(false, true)), new WF.MenuItem("-") }
            .Concat(notOgeleri).Concat(new[] { new WF.MenuItem("Çıkış", (s, e) => Cik()) }).ToArray());
        tepsi.ContextMenu.Popup += (s, e) => { foreach (var m in notOgeleri) m.Visible = PinkieAcik; limitUstte.Visible = limit != null; limitUstte.Checked = limit != null && limit.Ustte; };
        tepsi.BalloonTipClicked += (s, e) =>
        {
            if (!balonGuncelleme) { foreach (var p in Windows.OfType<NotPenceresi>().Where(p => p.IsVisible)) p.OneAl(); return; }
            balonGuncelleme = false;
            if (GuncelDurum == Guncelleme.Var) Guncelle(); else SecimAc();
        };
        tepsi.BalloonTipClosed += (s, e) => balonGuncelleme = false;
        tepsi.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) SecimAc(); };
        tepsi.Visible = true;
        saat.Tick += (s, e) => SaatiIsle();
    }

    // Defterleri masaüstüne getirir: açılışta ya da Pinkie seçilince.
    void DefterleriAc()
    {
        Ses.Acik = File.Exists(SeslerAcik);
        CopuTemizle();
        int sira = 0;
        var acilan = notlar.Where(n => n.Silindi == null && !n.Cepte).ToList();
        // Karta tıklandı ama hepsi kapalı kalmış: bir şey görünsün diye açılır. Açılışta kapalı olan kapalı kalır.
        if (!basliyor && acilan.All(n => n.Kapali)) acilan.ForEach(n => n.Kapali = false);
        foreach (var n in acilan)
        {
            try
            {
                var p = new NotPenceresi(n, this); // Kapalı defterin penceresi de durur: arama ve hatırlatıcı onu bulur.
                if (!n.Kapali) p.KapakliAc(n.Iz == 0 ? sira++ : 0);
            }
            catch (Exception h) { HataYaz(h); } // Bozuk bir defter ötekileri kapatmasın; kaydı dosyada durur.
        }
        if (notlar.All(n => n.Silindi != null || n.Cepte)) YeniNot(null, "", true);
        saat.Start();
        KisayoluKur();
    }

    void KisayoluKur()
    {
        if (kisayol == null)
        {
            // -3: yalnızca ileti alan, görünmez pencere.
            kisayol = new HwndSource(new HwndSourceParameters("YapiskanNotlarKisayol") { ParentWindow = new IntPtr(-3) });
            kisayol.AddHook(KisayolGeldi);
            sagTik = new SagTik(kisayol, PanodanNot, m => Balon(5000, "Nota eklenemedi", m, WF.ToolTipIcon.Info));
        }
        if (!RegisterHotKey(kisayol.Handle, 1, CtrlAltTekrarsiz, 'N'))
            Balon(10000, "Ctrl+Alt+N kullanılamıyor", "Başka bir program bu kısayolu almış.", WF.ToolTipIcon.Warning);
        if (!File.Exists(SagTikKapali)) sagTik.Ac(true);
    }

    IntPtr KisayolGeldi(IntPtr pencere, int ileti, IntPtr w, IntPtr l, ref bool islendi)
    {
        if (ileti == WM_HOTKEY) { islendi = true; YeniNot(null); }
        return IntPtr.Zero;
    }

    readonly HashSet<NotPenceresi> toplanan = new HashSet<NotPenceresi>();

    // Çarpı: defterin yırtık sayfaları uçup geri takılır, ardından kapağı kapanır; öteki defterler açık kalır. Yırtık sayfanın çarpısı yalnız onu geri yollar.
    public void Kapat(NotPenceresi basilan)
    {
        bool tek = basilan.not.Iz != 0;
        var asil = tek ? Defteri(basilan.not) ?? basilan : basilan;
        if (!toplanan.Add(asil)) return;
        var takilan = Windows.OfType<NotPenceresi>().Where(p => tek ? p == basilan : p.not.Iz != 0 && Defteri(p.not) == basilan).Select(p => new { Sayfa = p, Defter = Defteri(p.not) }).ToList();
        asil.HareketiBitir();
        foreach (var x in takilan) x.Sayfa.HareketiBitir();
        var ucan = takilan.Where(x => x.Defter != null && x.Sayfa.Ucabilir && x.Defter.Ucabilir).ToList();

        Action kapaklar = () =>
        {
            // Bu arada çıkıldı ya da Pinkie seçimden çıkarıldı: yırtık sayfalar olduğu gibi kalır.
            if (Kapaniyor || "kapandi".Equals(asil.Tag)) return;
            foreach (var d in takilan.Where(x => x.Defter != null).GroupBy(x => x.Defter))
            {
                int numara = d.Key.not.Numara;
                var girenler = d.Where(x => KagitTak(x.Sayfa, x.Defter)).ToList();
                // Toplanan sayfalar açık sayfayı değiştirmesin.
                int yer = d.Key.not.Tumu().FindIndex(s => s.Numara == numara);
                if (!tek && yer >= 0) d.Key.not.Git(yer);
                d.Key.Takildi();
                girenler.ForEach(x => x.Sayfa.Close());
            }
            foreach (var x in takilan.Where(x => x.Defter == null)) x.Sayfa.Hide();
            if (tek) toplanan.Remove(asil); else basilan.KapakliKapat(() => toplanan.Remove(asil));
        };
        if (ucan.Count == 0) { kapaklar(); return; }
        var sahip = ucan[0].Defter;
        Sahne.Topla(sahip, sahip.Olcek(), ucan.Select(x => new Sahne.Ucan { Resim = x.Sayfa.Fotograf(), Bas = x.Sayfa.KagitYeri, Son = x.Defter.KagitYeri.TopLeft }).ToList(),
            () => { foreach (var x in ucan) x.Sayfa.Opacity = 0; }, kapaklar);
    }

    void CopuTemizle()
    {
        foreach (var n in notlar.Where(Gun.CopSuresiDoldu).ToList())
        {
            notlar.Remove(n);
            foreach (var s in n.Tumu()) if (s.Resimler != null) s.Resimler.ForEach(ResmiSil);
            Degisti();
        }
    }

    // GetFileName: elle bozulmuş bir kayıt Resimler klasörünün dışını gösteremesin.
    public string ResimYolu(string ad)
    {
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(yol)), "Resimler", Path.GetFileName(ad));
    }

    // Geri alınabilsin diye Geri Dönüşüm Kutusu'na atar. Atılamazsa dosya klasörde kalır, nota zararı olmaz.
    public void ResmiSil(string ad)
    {
        try { FileSystem.DeleteFile(ResimYolu(ad), UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
        catch (Exception) { }
    }

    void PanodanNot()
    {
        string metin = "";
        try { metin = Clipboard.GetText(); } catch (ExternalException) { }
        if (metin != "") YeniNot(null, metin);
        else if (NotPenceresi.PanodaResimVar()) YeniNot(null, "").ResimYapistir();
        else Balon(5000, "Pano boş", "Önce bir yazı ya da resim kopyala.", WF.ToolTipIcon.Info);
    }

    void SaatiIsle()
    {
        // Toplanan defter hatırlatıcıyla geri açılmasın; bir sonraki tıkta bakılır.
        if (toplanan.Count > 0) return;
        CopuTemizle();
        EsitlemeZamani();
        EkranaBak();
        foreach (var p in Windows.OfType<NotPenceresi>().ToList())
        {
            bool geldi = Gun.HatirlatmaGeldi(p.not);
            if (geldi) p.not.Hatirlatildi = true;
            p.TarihYaz();
            if (!geldi) continue;
            p.OneGetir();
            Balon(10000, "Hatırlatma", p.not.Ozet(), WF.ToolTipIcon.Info);
            Degisti();
        }
    }

    public static string Ekranlar() { return string.Join(";", WF.Screen.AllScreens.Select(e => e.WorkingArea)); }

    // Ekran takıldı, çıkarıldı ya da çözünürlük değişti. Çözünürlüğü değiştiren tam ekran oyun kapanana kadar beklenir.
    void EkranaBak()
    {
        string simdi = Ekranlar();
        var defterler = Windows.OfType<NotPenceresi>().ToList();
        if (simdi == ekranlar || defterler.Any(SagTik.OndekiTamEkran)) return;
        ekranlar = simdi;
        foreach (var p in defterler) p.EkranaSigdir();
    }

    // Arama satırı notun içindedir; tepsiden istenirse son kullanılan notta açılır.
    void AramaAc()
    {
        var p = Windows.OfType<NotPenceresi>().OrderBy(x => x.IsActive).ThenBy(x => x.IsVisible).LastOrDefault();
        if (p == null) { YeniNot(null); return; }
        p.OneGetir();
        p.AramaAc();
    }

    public List<Not> Bul(string q) { return notlar.Where(n => n.Silindi == null && n.Eslesir(q)).ToList(); }

    public void NotuAc(Not n, string aranan)
    {
        var p = Windows.OfType<NotPenceresi>().FirstOrDefault(x => x.not == n);
        if (p == null)
        {
            if (!n.Cepte) return;
            // Cepteki kağıdın penceresi yoktur; son kullanılan defterin cebi açılır, defter yoksa kağıt cepten çıkar.
            var d = Windows.OfType<NotPenceresi>().Where(x => x.not.Iz == 0).OrderBy(x => x.IsActive).ThenBy(x => x.IsVisible).LastOrDefault();
            if (d == null) { CeptenAl(n, null); return; }
            d.OneGetir();
            d.CepAc();
            return;
        }
        p.OneGetir();
        p.SayfayiBul(aranan);
    }

    // Kağıt yırtıldığı anda kayda girer; penceresi bırakılınca açılır.
    public void KagitEkle(Not k) { notlar.Add(k); Degisti(); }

    public void KagitAc(Not k)
    {
        var p = new NotPenceresi(k, this);
        p.Show();
        p.Activate();
        Degisti();
        p.Birles();
    }

    public NotPenceresi Defteri(Not k)
    {
        return Windows.OfType<NotPenceresi>().FirstOrDefault(p => p.not.Artiklar != null && p.not.Artiklar.Contains(k.Iz));
    }

    // Kağıt yerine kayarken biri silinmiş olabilir; o zaman takılmaz. Takılan kağıdın penceresini çağıran kapatır.
    public bool KagitTak(NotPenceresi k, NotPenceresi d)
    {
        if (k.not.Silindi != null || d.not.Silindi != null || !notlar.Contains(d.not) || !notlar.Remove(k.not)) return false;
        d.not.Tak(k.not);
        k.Tag = "takildi"; // Closing gizlemek yerine kapatsın
        Degisti();
        return true;
    }

    public void OrtakMenu(ItemsControl menu)
    {
        menu.Items.Add(NotPenceresi.Oge("Widget seç…", SecimAc));
        menu.Items.Add(NotPenceresi.Oge("Notlarda ara… (Ctrl+F)", AramaAc));
        var cop = NotPenceresi.Oge("Çöp kutusu", null);
        foreach (var n in notlar.Where(n => n.Silindi != null).Reverse())
        {
            var geri = n;
            cop.Items.Add(NotPenceresi.Oge("Geri al: " + n.Ozet(), () => GeriAl(geri)));
        }
        cop.IsEnabled = cop.Items.Count > 0;
        menu.Items.Add(cop);
        bool acik = BaslangictaAcik();
        menu.Items.Add(NotPenceresi.Oge("Windows ile başlat", () => BaslangicYaz(!acik), acik));
        bool sagAcik = !File.Exists(SagTikKapali);
        menu.Items.Add(NotPenceresi.Oge("Her programda sağ tıkta \"Nota ekle\"", () => SagTikYaz(!sagAcik), sagAcik));
        menu.Items.Add(NotPenceresi.Oge("Kağıt sesleri", () => SesleriYaz(!Ses.Acik), Ses.Acik));
    }

    void SagTikYaz(bool acik)
    {
        try
        {
            if (acik) File.Delete(SagTikKapali); else File.WriteAllText(SagTikKapali, "");
            sagTik.Ac(acik);
        }
        catch (Exception h)
        {
            MessageBox.Show(h.Message, "Sağ tık ayarı değiştirilemedi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    static bool BaslangictaAcik()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunAnahtari))
                return k != null && RunDegeri.Equals(k.GetValue(RunAdi) as string, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    static void BaslangicYaz(bool acik)
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunAnahtari))
            {
                if (acik) k.SetValue(RunAdi, RunDegeri);
                else k.DeleteValue(RunAdi, false);
            }
        }
        catch (Exception h)
        {
            MessageBox.Show(h.Message, "Başlangıç ayarı değiştirilemedi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    void GeriAl(Not n)
    {
        n.Silindi = null;
        n.Cepte = false;
        if (!notlar.Contains(n)) notlar.Add(n);
        var p = new NotPenceresi(n, this);
        p.Show();
        p.Activate();
        Degisti();
    }

    // Yeni açılan ilk defter ekranın ortasında ve en az olağan boyda durur; seçim penceresi açıksa onun sağındaki boşlukta.
    void Ortala(Not n)
    {
        var alan = SecimdenKalan(SystemParameters.WorkArea);
        n.En = Math.Min(alan.Width, Math.Max(n.En, Not.OlaganEn));
        n.Boy = Math.Min(alan.Height, Math.Max(n.Boy, Not.OlaganBoy));
        n.X = alan.Left + (alan.Width - n.En) / 2;
        n.Y = alan.Top + (alan.Height - n.Boy) / 2;
    }

    // Önce notun dört yanına, sonra ekranın sağından başlayarak ilk boş yere bakar.
    Point BosYer(NotPenceresi yanindaki, double en, double boy)
    {
        const double ara = 2;
        var alan = yanindaki == null ? SystemParameters.WorkArea : yanindaki.CalismaAlani();
        var dolu = Windows.OfType<NotPenceresi>().Where(p => p.IsVisible)
            .Select(p => new Rect(p.Left, p.Top, p.ActualWidth, p.ActualHeight)).ToList();
        var aday = new List<Point>();
        var izgara = new List<Point>();
        if (yanindaki != null)
        {
            double x = yanindaki.Left, y = yanindaki.Top;
            aday.Add(new Point(x + yanindaki.ActualWidth + ara, y));
            aday.Add(new Point(x - en - ara, y));
            aday.Add(new Point(x, y + yanindaki.ActualHeight + ara));
            aday.Add(new Point(x, y - boy - ara));
        }
        for (double x = alan.Right - en - ara; x >= alan.Left; x -= en + ara)
            for (double y = alan.Top + ara; y + boy <= alan.Bottom; y += boy + ara)
                izgara.Add(new Point(x, y));
        aday.AddRange(yanindaki == null ? izgara
            : izgara.OrderBy(a => (a - new Point(yanindaki.Left, yanindaki.Top)).Length).ToList());
        foreach (var a in aday)
        {
            var r = new Rect(a, new Size(en, boy));
            if (alan.Contains(r) && !dolu.Any(d => d.IntersectsWith(r))) return a;
        }
        // Ekran dolu: kaydırarak üst üste aç.
        double kay = dolu.Count % 8 * 30;
        return new Point(alan.Right - en - ara - kay, alan.Top + ara + kay);
    }

    public void YeniNot(NotPenceresi yanindaki) { YeniNot(yanindaki, ""); }

    // sessiz: başka programda yazarken odağı almaz.
    public NotPenceresi YeniNot(NotPenceresi yanindaki, string metin, bool kapakli = false, string baslik = "", bool sessiz = false)
    {
        var n = new Not { Metin = metin, Baslik = baslik, Renk = NotPenceresi.YeniRenk(
            notlar.LastOrDefault(x => x.Silindi == null), yanindaki == null ? null : yanindaki.not) };
        n.Boy = Math.Min(n.Boy, (yanindaki == null ? SystemParameters.WorkArea : yanindaki.CalismaAlani()).Height - 4);
        var yer = BosYer(yanindaki, n.En, n.Boy);
        n.X = yer.X;
        n.Y = yer.Y;
        if (kapakli) Ortala(n);
        notlar.Add(n);
        var p = new NotPenceresi(n, this) { ShowActivated = !sessiz };
        if (kapakli) p.KapakliAc(0); else p.Show();
        if (!sessiz) p.Activate();
        Degisti();
        return p;
    }

    public void Sil(Window p, Not n)
    {
        // Boş not çöpe girmez.
        notlar.Remove(n);
        if (!string.IsNullOrWhiteSpace(n.Baslik) || n.SonTarih != null || n.Hatirlatma != null || n.Tumu().Any(s => !s.BosSayfa))
        {
            n.Silindi = Gun.Yaz(DateTime.Today);
            notlar.Add(n);
        }
        // Cepteki kağıdın penceresi yoktur.
        if (p != null)
        {
            p.Tag = "silindi"; // Closing gizlemek yerine kapatsın
            p.Close();
        }
        Degisti();
        YapraklariYenile();
    }

    // Kapalı olanlar dahil bütün defterler; kapak yalnız kapalı olanlarda oynar.
    void Goster()
    {
        if (toplanan.Count > 0) return;
        int sira = 0;
        var acik = Windows.OfType<NotPenceresi>().ToList();
        foreach (var p in acik)
        {
            if (!p.IsVisible) p.KapakliAc(p.not.Iz == 0 ? sira++ : 0); else p.OneAl();
            p.Activate();
        }
        if (acik.Count == 0) YeniNot(null, "", true);
        else if (acik.All(p => p.not.Kenarda != 0)) acik[0].OneGetir();
    }

    // Zamanlayıcı baştan başlatılmaz: durmadan yazılırken de kaydedilsin.
    public void Degisti() { if (!kayit.IsEnabled) kayit.Start(); }

    bool Kaydet()
    {
        kayit.Stop();
        // Dosya okunmadan yazılırsa notlar silinir.
        if (!okundu) return true;
        esitlenecek = true;
        try { Depo.Yaz(yol, notlar); hataGosterildi = false; return true; }
        catch (Exception h)
        {
            if (!hataGosterildi) Balon(10000, "Notlar kaydedilemedi", h.Message, WF.ToolTipIcon.Error);
            hataGosterildi = true;
            kayit.Start();
            return false;
        }
    }

    // Defterin kapandığı hareket bitince yazılır, kapanmakta olan pencere de gizlenemez: süren hareket önce biter.
    void HareketleriBitir() { foreach (var p in Windows.OfType<NotPenceresi>().ToList()) p.HareketiBitir(); }

    // Açılıştaki ve çıkıştaki hata yutulmaz: yarım açılmış ya da kapanamayan program arkada kalmasın.
    bool HataYakala(Exception h)
    {
        if (!acildi || Kapaniyor) return false;
        HataYaz(h);
        return true;
    }

    void HataYaz(Exception h)
    {
        // Aynı hata saniyede bir gelebilir; bir kez yazılır ve gösterilir.
        if (hatalar.Count >= 20 || !hatalar.Add(h.ToString())) return;
        Kaydet();
        string dosya = Path.Combine(VeriKlasoru, "hata.txt");
        try { File.AppendAllText(dosya, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Widgy " + Surum + "\r\n" + h + "\r\n\r\n"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Balon(10000, "Widgy'de bir hata oldu", "Çalışmaya devam ediyor. Ayrıntısı: " + dosya, WF.ToolTipIcon.Warning);
    }

    void Cik()
    {
        try { HareketleriBitir(); } catch (Exception h) { HataYakala(h); } // çıkış yarıda kalmasın
        if (!Kaydet() && MessageBox.Show("Son değişiklikler kaydedilemedi. Yine de çıkılsın mı?", "Widgy",
            MessageBoxButton.YesNo, MessageBoxImage.Error, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Kapaniyor = true;
        LimitKapat();
        MuzikKapat();
        tepsi.Dispose();
        Shutdown();
    }

    // --autostart: Windows ile açılış, seçim penceresi gösterilmez. İsteğe bağlı öteki argüman kayıt klasörüdür (deneme için).
    [STAThread]
    public static void Main(string[] arg)
    {
        bool ilk;
        // Adı eski kalır: önceki sürümle aynı anda açılıp aynı notları yazmasınlar.
        using (var isaret = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\YapiskanNotlar", out ilk))
        {
            bool guncellendi = arg.Contains("--guncellendi"), guncellenemedi = arg.Contains("--guncellenemedi"), sessiz = arg.Contains("--autostart");
            if (!ilk) { if (!sessiz) isaret.Set(); return; }
            // Kurucu, güncellemeden ve kaldırmadan önce programı bununla kaydettirip kapatır (kurulum/install.ps1).
            using (var kapat = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\YapiskanNotlarKapat"))
            try
            {
                string deneme = arg.FirstOrDefault(a => !a.StartsWith("--"));
                string klasor = deneme ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Yapışkan Notlar");
                string secim = deneme ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Widgy");
                var app = new Uygulama(Path.Combine(klasor, "notlar.json"), Path.Combine(secim, "secim.txt"));
                ThreadPool.RegisterWaitForSingleObject(isaret,
                    (s, z) => app.Dispatcher.BeginInvoke(new Action(app.SecimAc)), null, -1, false);
                ThreadPool.RegisterWaitForSingleObject(kapat,
                    (s, z) => app.Dispatcher.BeginInvoke(new Action(app.Cik)), null, -1, false);
                app.Startup += (s, e) => app.Basla(sessiz, guncellendi, guncellenemedi);
                app.Run();
            }
            catch (Exception h)
            {
                MessageBox.Show(h.Message, "Widgy açılamadı", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
