using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using D = System.Drawing;
using WF = System.Windows.Forms;

// Limitler: ekran kenarına yapışık siyah çubuk. Boştayken bir noktadır; fare gelince akarak halkalara, bilgi kutusuna ve panele dönüşür.
// Limitleri LimitWidget\yaz.ps1 okur (JSON), burası yalnızca gösterir.

[DataContract]
public class LimitSatiri
{
    [DataMember(Name = "window")] public string Pencere;   // 5h, weekly, monthly
    [DataMember(Name = "model")] public string Model;      // yalnızca bir modele özel limitte dolu
    [DataMember(Name = "used")] public double Dolu;
    [DataMember(Name = "reset")] public string Sifirlanma;
    [DataMember(Name = "days")] public List<double?> Gunler;

    // PowerShell 5.1 boş alanı {} yazabilir; o da "" olarak gelir.
    public bool ModeleOzel { get { return !string.IsNullOrEmpty(Model); } }

    public DateTime? Biter
    {
        get { DateTimeOffset d; return DateTimeOffset.TryParse(Sifirlanma, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.LocalDateTime : (DateTime?)null; }
    }
}

[DataContract]
public class HesapVerisi
{
    [DataMember(Name = "plan")] public string Plan;
    [DataMember(Name = "limits")] public List<LimitSatiri> Limitler;
    [DataMember(Name = "login")] public bool? GirisYok;
    [DataMember(Name = "missing")] public bool? AracYok;
    [DataMember(Name = "error")] public string Hata;

    public bool Eklenmemis { get { return GirisYok == true; } }
    public LimitSatiri Genel(string pencere) { return Limitler == null ? null : Limitler.FirstOrDefault(l => l.Pencere == pencere && !l.ModeleOzel); }
    // Halkada görünen: en kısa pencere.
    public LimitSatiri Asil { get { return LimitWidget.Pencereler.Select(p => Genel(p.Kod)).FirstOrDefault(l => l != null); } }
}

[DataContract]
public class LimitVerisi
{
    [DataMember(Name = "at")] public string An;
    [DataMember(Name = "claude")] public HesapVerisi Claude;
    [DataMember(Name = "gemini")] public HesapVerisi Gemini;
    [DataMember(Name = "chatgpt")] public HesapVerisi ChatGPT;

    public HesapVerisi Al(string ad) { return ad == "Claude" ? Claude : ad == "Gemini" ? Gemini : ChatGPT; }
}

// LimitWidget\widget.json. Eski sürümün aynı adlı ayarları okunur.
[DataContract]
public class LimitAyari
{
    [DataMember(Name = "side")] public string Kenar;            // left, right, top
    [DataMember(Name = "y")] public double? Y;                  // kenar boyunca orta noktası, 0-1
    [DataMember(Name = "screen")] public string Ekran;
    [DataMember(Name = "rings")] public bool? Halkalar;         // fare yokken de halkalar dursun
    [DataMember(Name = "above")] public bool? Ustte;
    [DataMember(Name = "scale")] public double? Olcek;
    [DataMember(Name = "notify")] public bool? Bildirim;
    [DataMember(Name = "gemini")] public string GeminiAdi;      // agy paketi bildirmiyor, adı elle yazılır
    [DataMember(Name = "hidden")] public List<string> Gizli;

    public void Tamamla()
    {
        Halkalar = true; // Seçeneği kalktı; eski dosyada kapalıysa da açılır.
        if (Kenar != "left" && Kenar != "top") Kenar = "right";
        Y = Y >= 0 && Y <= 1 ? Y : 0.4;
        Ustte = Ustte ?? true;
        Olcek = Olcek >= 0.6 && Olcek <= 2 ? Olcek : 1;
        Bildirim = Bildirim ?? true;
        if (string.IsNullOrWhiteSpace(GeminiAdi)) GeminiAdi = "Gemini";
        Gizli = (Gizli ?? new List<string>()).Where(LimitWidget.Hesaplar.Contains).Distinct().ToList();
        if (Gizli.Count == LimitWidget.Hesaplar.Length) Gizli.Clear();
    }
}

// Hedefine taşmadan, yumuşak varan değer.
public class Yay
{
    public double Deger, Hiz, Hedef;
    readonly double sertlik;
    public Yay(double sertlik) { this.sertlik = sertlik; }
    public void Atla(double d) { Deger = Hedef = d; Hiz = 0; }

    public bool Adim(double dt, double esik)
    {
        double x = Deger - Hedef, c = Hiz + sertlik * x, e = Math.Exp(-sertlik * dt);
        Deger = Hedef + (x + c * dt) * e;
        Hiz = (Hiz - sertlik * c * dt) * e;
        if (Math.Abs(Deger - Hedef) > esik || Math.Abs(Hiz) > esik * 20) return true;
        Atla(Hedef);
        return false;
    }
}

// Kenara yapışık siyah şekil: üst üste duran şeritlerin genişlikleri; bütün köşeler, içe dönenler de, yuvarlanır.
public class Govde : FrameworkElement
{
    public const double Kose = 18;
    public Geometry Sekil = Geometry.Empty;
    public Brush Renk = Brushes.Black;
    public Point Disli;
    public double DisliYari;
    // Görünmez ama fareyi tutan alan: çubuktan dişliye giderken fare widget'tan çıkmış sayılmaz. Saydamlık 0 olsa tıklama arkaya geçerdi.
    public Rect Kopru;
    static readonly Brush neredeyseSaydam = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));

    public struct Serit { public double Ust, Alt, En; public Serit(double ust, double alt, double en) { Ust = ust; Alt = alt; En = en; } }

    // Ust, Alt kenar boyuncadır. nokta: (kenardan uzaklık, kenar boyunca yer) çiftini tuvale çevirir.
    public static Geometry Ciz(IEnumerable<Serit> seritler, Func<double, double, Point> nokta, bool ters)
    {
        var s = seritler.Where(a => a.Alt - a.Ust > 0.01 && a.En > 0.01).ToList();
        if (s.Count == 0) return Geometry.Empty;
        var y = s.SelectMany(a => new[] { a.Ust, a.Alt }).Distinct().OrderBy(a => a).ToList();
        var p = new List<Serit>();
        for (int i = 0; i + 1 < y.Count; i++)
        {
            double en = s.Where(a => a.Ust <= y[i] && a.Alt >= y[i + 1]).Select(a => a.En).DefaultIfEmpty(0).Max();
            if (p.Count > 0 && Math.Abs(p[p.Count - 1].En - en) < 0.01) p[p.Count - 1] = new Serit(p[p.Count - 1].Ust, y[i + 1], en);
            else p.Add(new Serit(y[i], y[i + 1], en));
        }
        p.Insert(0, new Serit(y[0] - 4 * Kose, y[0], 0));
        p.Add(new Serit(y[y.Count - 1], y[y.Count - 1] + 4 * Kose, 0));

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            bool ilk = true;
            for (int i = 1; i < p.Count; i++)
            {
                double a = p[i - 1].En, b = p[i].En, sinir = p[i].Ust, yon = Math.Sign(b - a), fark = Math.Abs(b - a) / 2;
                double r1 = Math.Min(Kose, Math.Min(fark, (p[i - 1].Alt - p[i - 1].Ust) / 2)), r2 = Math.Min(Kose, Math.Min(fark, (p[i].Alt - p[i].Ust) / 2));
                var bas = nokta(a, sinir - r1);
                if (ilk) { c.BeginFigure(bas, true, true); ilk = false; } else c.LineTo(bas, true, false);
                // Genişlerken ilk köşe içe, ikincisi dışa döner; daralırken tersi.
                bool saat = (yon > 0) == ters;
                c.ArcTo(nokta(a + yon * r1, sinir), new Size(r1, r1), 0, false, saat ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
                c.LineTo(nokta(b - yon * r2, sinir), true, false);
                c.ArcTo(nokta(b, sinir + r2), new Size(r2, r2), 0, false, saat ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (DisliYari > 0.5 && !Kopru.IsEmpty) dc.DrawRectangle(neredeyseSaydam, null, Kopru);
        dc.DrawGeometry(Renk, null, Sekil);
        if (DisliYari > 0.5) dc.DrawEllipse(Renk, null, Disli, DisliYari, DisliYari);
    }
}

public partial class LimitWidget : Window, IMiknatisli
{
    public class Aralik { public string Kod, Ad; public double Saat; }
    public static readonly string[] Hesaplar = { "Claude", "Gemini", "ChatGPT" };
    public static readonly Aralik[] Pencereler = {
        new Aralik { Kod = "5h", Ad = "5 saatlik", Saat = 5 }, new Aralik { Kod = "weekly", Ad = "Haftalık", Saat = 168 }, new Aralik { Kod = "monthly", Ad = "Aylık" } };
    static readonly CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");
    static readonly Dictionary<string, Brush> renkler = new Dictionary<string, Brush> { { "Claude", Firca("#D97757") }, { "Gemini", Firca("#6EA8FF") }, { "ChatGPT", Firca("#2FBF94") } };
    static readonly Brush beyaz = Brushes.White, soluk = Firca("#B2B2B8"), iz = Firca("#2EFFFFFF"), secili = Firca("#3AFFFFFF"), kutu = Firca("#1AFFFFFF"), oyuk = Firca("#50000000"), carpiZemini = Firca("#3A3A3E"), pembe = Firca("#D6336C"), yesil = Firca("#7FD6A4"), gri = Firca("#9C9CA2"), sonuk = Firca("#95959B"), koyuIz = Firca("#20FFFFFF"), turuncu = Firca("#F5A13B"), kirmizi = Firca("#FF5A4F");
    // Logoların kendi renkleri. ChatGPT'nin logosu tek renktir; koyu zeminde beyaz kullanılır.
    static readonly Dictionary<string, Brush> logoRenkleri = new Dictionary<string, Brush> { { "Claude", renkler["Claude"] }, { "Gemini", GeminiRengi() }, { "ChatGPT", beyaz } };
    // Logolar: Simple Icons (CC0), 24x24.
    static readonly Dictionary<string, Geometry> logolar = new Dictionary<string, Geometry> {
        { "Claude", Geometry.Parse("m4.7144 15.9555 4.7174-2.6471.079-.2307-.079-.1275h-.2307l-.7893-.0486-2.6956-.0729-2.3375-.0971-2.2646-.1214-.5707-.1215-.5343-.7042.0546-.3522.4797-.3218.686.0608 1.5179.1032 2.2767.1578 1.6514.0972 2.4468.255h.3886l.0546-.1579-.1336-.0971-.1032-.0972L6.973 9.8356l-2.55-1.6879-1.3356-.9714-.7225-.4918-.3643-.4614-.1578-1.0078.6557-.7225.8803.0607.2246.0607.8925.686 1.9064 1.4754 2.4893 1.8336.3643.3035.1457-.1032.0182-.0728-.164-.2733-1.3539-2.4467-1.445-2.4893-.6435-1.032-.17-.6194c-.0607-.255-.1032-.4674-.1032-.7285L6.287.1335 6.6997 0l.9957.1336.419.3642.6192 1.4147 1.0018 2.2282 1.5543 3.0296.4553.8985.2429.8318.091.255h.1579v-.1457l.1275-1.706.2368-2.0947.2307-2.6957.0789-.7589.3764-.9107.7468-.4918.5828.2793.4797.686-.0668.4433-.2853 1.8517-.5586 2.9021-.3643 1.9429h.2125l.2429-.2429.9835-1.3053 1.6514-2.0643.7286-.8196.85-.9046.5464-.4311h1.0321l.759 1.1293-.34 1.1657-1.0625 1.3478-.8804 1.1414-1.2628 1.7-.7893 1.36.0729.1093.1882-.0183 2.8535-.607 1.5421-.2794 1.8396-.3157.8318.3886.091.3946-.3278.8075-1.967.4857-2.3072.4614-3.4364.8136-.0425.0304.0486.0607 1.5482.1457.6618.0364h1.621l3.0175.2247.7892.522.4736.6376-.079.4857-1.2142.6193-1.6393-.3886-3.825-.9107-1.3113-.3279h-.1822v.1093l1.0929 1.0686 2.0035 1.8092 2.5075 2.3314.1275.5768-.3218.4554-.34-.0486-2.2039-1.6575-.85-.7468-1.9246-1.621h-.1275v.17l.4432.6496 2.3436 3.5214.1214 1.0807-.17.3521-.6071.2125-.6679-.1214-1.3721-1.9246L14.38 17.959l-1.1414-1.9428-.1397.079-.674 7.2552-.3156.3703-.7286.2793-.6071-.4614-.3218-.7468.3218-1.4753.3886-1.9246.3157-1.53.2853-1.9004.17-.6314-.0121-.0425-.1397.0182-1.4328 1.9672-2.1796 2.9446-1.7243 1.8456-.4128.164-.7164-.3704.0667-.6618.4008-.5889 2.386-3.0357 1.4389-1.882.929-1.0868-.0062-.1579h-.0546l-6.3385 4.1164-1.1293.1457-.4857-.4554.0608-.7467.2307-.2429 1.9064-1.3114Z") },
        { "Gemini", Geometry.Parse("M11.04 19.32Q12 21.51 12 24q0-2.49.93-4.68.96-2.19 2.58-3.81t3.81-2.55Q21.51 12 24 12q-2.49 0-4.68-.93a12.3 12.3 0 0 1-3.81-2.58 12.3 12.3 0 0 1-2.58-3.81Q12 2.49 12 0q0 2.49-.96 4.68-.93 2.19-2.55 3.81a12.3 12.3 0 0 1-3.81 2.58Q2.49 12 0 12q2.49 0 4.68.96 2.19.93 3.81 2.55t2.55 3.81") },
        { "ChatGPT", Geometry.Parse("M22.2819 9.8211a5.9847 5.9847 0 0 0-.5157-4.9108 6.0462 6.0462 0 0 0-6.5098-2.9A6.0651 6.0651 0 0 0 4.9807 4.1818a5.9847 5.9847 0 0 0-3.9977 2.9 6.0462 6.0462 0 0 0 .7427 7.0966 5.98 5.98 0 0 0 .511 4.9107 6.051 6.051 0 0 0 6.5146 2.9001A5.9847 5.9847 0 0 0 13.2599 24a6.0557 6.0557 0 0 0 5.7718-4.2058 5.9894 5.9894 0 0 0 3.9977-2.9001 6.0557 6.0557 0 0 0-.7475-7.0729zm-9.022 12.6081a4.4755 4.4755 0 0 1-2.8764-1.0408l.1419-.0804 4.7783-2.7582a.7948.7948 0 0 0 .3927-.6813v-6.7369l2.02 1.1686a.071.071 0 0 1 .038.052v5.5826a4.504 4.504 0 0 1-4.4945 4.4944zm-9.6607-4.1254a4.4708 4.4708 0 0 1-.5346-3.0137l.142.0852 4.783 2.7582a.7712.7712 0 0 0 .7806 0l5.8428-3.3685v2.3324a.0804.0804 0 0 1-.0332.0615L9.74 19.9502a4.4992 4.4992 0 0 1-6.1408-1.6464zM2.3408 7.8956a4.485 4.485 0 0 1 2.3655-1.9728V11.6a.7664.7664 0 0 0 .3879.6765l5.8144 3.3543-2.0201 1.1685a.0757.0757 0 0 1-.071 0l-4.8303-2.7865A4.504 4.504 0 0 1 2.3408 7.872zm16.5963 3.8558L13.1038 8.364 15.1192 7.2a.0757.0757 0 0 1 .071 0l4.8303 2.7913a4.4944 4.4944 0 0 1-.6765 8.1042v-5.6772a.79.79 0 0 0-.407-.667zm2.0107-3.0231l-.142-.0852-4.7735-2.7818a.7759.7759 0 0 0-.7854 0L9.409 9.2297V6.8974a.0662.0662 0 0 1 .0284-.0615l4.8303-2.7866a4.4992 4.4992 0 0 1 6.6802 4.66zM8.3065 12.863l-2.02-1.1638a.0804.0804 0 0 1-.038-.0567V6.0742a4.4992 4.4992 0 0 1 7.3757-3.4537l-.142.0805L8.704 5.459a.7948.7948 0 0 0-.3927.6813zm1.0976-2.3654l2.602-1.4998 2.6069 1.4998v2.9994l-2.5974 1.4997-2.6067-1.4997Z") }
    };

    // Ölçüler ölçeksizdir; pencere en geniş hal kadardır, boş yeri saydamdır ve tıklamayı geçirir.
    const double En = 360, Boy = 690, Cubuk = 66, Hucre = 96, UcanBoy = 96, Panel = 326, PanelEnCok = 610, Pay = 10, DisliYeri = 50, UstCubuk = 96;
    enum Durum { Kapali, Cubuk, Panel }

    readonly Uygulama app;
    TextBlock guncelYazi;
    Button guncelDugme;
    readonly string klasor = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LimitWidget");
    readonly LimitAyari ayar;
    LimitVerisi veri = new LimitVerisi();

    readonly Canvas tuval = new Canvas { Width = En, Height = Boy }, icerik = new Canvas { Width = En, Height = Boy };
    readonly Govde govde = new Govde { Width = En, Height = Boy };
    readonly Ellipse nokta = new Ellipse { Width = 6, Height = 6, IsHitTestVisible = false };
    readonly Canvas halkalar = new Canvas { IsHitTestVisible = false };
    readonly Canvas ucan = new Canvas { IsHitTestVisible = false };
    readonly Border panel = new Border { Width = Panel - 2 * 18, Visibility = Visibility.Collapsed };
    readonly FrameworkElement disli;

    // Çubuk (a) ve ondan uzanan bilgi kutusu (b): üst, alt, genişlik; ardından içeriklerin saydamlığı.
    readonly Yay aUst = new Yay(17), aAlt = new Yay(17), aEn = new Yay(17), bUst = new Yay(17), bAlt = new Yay(17), bEn = new Yay(17);
    readonly Yay oNokta = new Yay(24), oHalka = new Yay(24), oUcan = new Yay(26), oPanel = new Yay(20), oDisli = new Yay(17);
    Durum durum;
    int uzerinde = -1, igne = -1, ucanNo = -1, sekme = 1; // sekme: 0 son 7 gün, 1 ayarlar
    double gorunenUst, gorunenAlt = Boy, merkez = Boy / 2, derinlik = Boy, panelBoyu = 300;
    bool yakin, yenileniyor; // fare widget'ın çevresinde; elle yenileme sürüyor
    bool ciziliyor, kapaniyor, kapandi;
    D.Rectangle ekranAlani;
    TimeSpan sonKare;

    readonly DispatcherTimer saat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    readonly DispatcherTimer ayrilma = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    readonly WF.NotifyIcon tepsi = new WF.NotifyIcon();
    IntPtr tepsiResmi;
    DateTime sonraki = DateTime.MinValue;
    int dakika = -1;
    bool okunuyor;
    readonly HashSet<string> yeniGiris = new HashSet<string>();
    readonly Dictionary<string, Process> girisler = new Dictionary<string, Process>();
    static readonly Dictionary<string, double> gorulen = new Dictionary<string, double>();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string sinif, string ad);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr p, uint hangisi);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr p, IntPtr arka, int x, int y, int en, int boy, uint bayrak);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr p);

    public static IntPtr Masaustu() { return FindWindow("Progman", null); }
    // Widgy masaüstünden önce açıldıysa sonra yeniden denenir.
    public static void MasayaBagla(Window p)
    {
        var masa = Masaustu();
        var h = new WindowInteropHelper(p);
        // Masaüstü yokken WPF kendi gizli penceresini sahip yapar; o yüzden gerçek sahibe bakılır (4: GW_OWNER).
        if (masa != IntPtr.Zero && (h.Handle == IntPtr.Zero || GetWindow(h.Handle, 4) != masa)) h.Owner = masa;
    }

    public LimitWidget(Uygulama app)
    {
        this.app = app;
        ayar = AyarOku();
        Title = "Limitler";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Foreground = beyaz;
        FontSize = 13;
        // Sahibi masaüstü olunca "Masaüstünü göster" (Win+D) widget'ı gizlemez.
        MasayaBagla(this);

        disli = Cizim("M12,15.2A3.2,3.2 0 1 0 12,8.8A3.2,3.2 0 1 0 12,15.2Z M10.3,2.8H13.7L14.3,5.4L16.3,6.5L18.8,5.7L20.5,8.7L18.6,10.5V13.5L20.5,15.3L18.8,18.3L16.3,17.5L14.3,18.6L13.7,21.2H10.3L9.7,18.6L7.7,17.5L5.2,18.3L3.5,15.3L5.4,13.5V10.5L3.5,8.7L5.2,5.7L7.7,6.5L9.7,5.4Z", 20, beyaz, null, 1.7);
        disli.IsHitTestVisible = false;
        Content = tuval;
        govde.Renk = Firca("#BF000000");
        icerik.Children.Add(halkalar);
        icerik.Children.Add(ucan);
        icerik.Children.Add(panel);
        tuval.Children.Add(govde);
        tuval.Children.Add(icerik);
        tuval.Children.Add(nokta);
        tuval.Children.Add(disli);

        MouseEnter += (s, e) => { ayrilma.Stop(); if (!yakin) { yakin = true; Seviye(); } if (durum == Durum.Kapali) Gec(Durum.Cubuk); else Hedefle(); };
        MouseLeave += (s, e) => { ayrilma.Stop(); ayrilma.Interval = TimeSpan.FromMilliseconds(durum == Durum.Panel ? 1500 : 900); ayrilma.Start(); };
        ayrilma.Tick += (s, e) =>
        {
            ayrilma.Stop();
            if (IsMouseOver || tutulan != null) return;
            yakin = false;
            Seviye();
            uzerinde = -1;
            Gec(ayar.Halkalar == true || igne >= 0 ? Durum.Cubuk : Durum.Kapali);
        };
        MouseMove += FareGezdi;
        MouseLeftButtonDown += (s, e) =>
        {
            if (panel.IsMouseOver) return;
            tutulan = WF.Cursor.Position;
            tasindi = false;
            CaptureMouse();
        };
        MouseLeftButtonUp += (s, e) => { if (tutulan == null) return; var y = e.GetPosition(tuval); bool tasinan = tasindi; ReleaseMouseCapture(); if (!tasinan) Tikla(y); };
        LostMouseCapture += (s, e) => { if (tutulan == null) return; tutulan = null; Seviye(); if (tasindi) Kaydet(); if (!IsMouseOver) ayrilma.Start(); };

        var ustte = new WF.MenuItem("Hep üstte", (s, e) => UstteDegis());
        tepsi.ContextMenu = new WF.ContextMenu(new[] {
            ustte,
            new WF.MenuItem("Son 7 gün", (s, e) => PaneliAc(0)),
            new WF.MenuItem("Şimdi yenile", (s, e) => ElleYenile()),
            new WF.MenuItem("Ayarlar", (s, e) => PaneliAc(1)),
            new WF.MenuItem("Widget seç…", (s, e) => app.SecimAc()) });
        tepsi.ContextMenu.Popup += (s, e) => ustte.Checked = Ustte;
        tepsi.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) PaneliAc(0); };

        SourceInitialized += (s, e) =>
        {
            Yerlestir();
            Seviye();
            // Bulunduğu yerde, kenarın içinden çıksın.
            aUst.Atla(aUst.Hedef);
            aAlt.Atla(aAlt.Hedef);
            aEn.Atla(0);
            bEn.Atla(0);
            Hedefle();
        };
        MouseRightButtonUp += (s, e) => PaneliAc(1);
        Closed += (s, e) => { kapandi = true; saat.Stop(); ayrilma.Stop(); CompositionTarget.Rendering -= Kare; tepsi.Dispose(); if (tepsiResmi != IntPtr.Zero) DestroyIcon(tepsiResmi); };
        saat.Tick += (s, e) => Saat();
        Yenile();
        durum = ayar.Halkalar == true ? Durum.Cubuk : Durum.Kapali;
        tepsi.Visible = true;
        saat.Start();
    }

    // Explorer yeniden başlarsa sahibi olan masaüstüyle birlikte bu pencere de kapanır; o zaman Kapandi false döner ve yenisi açılır.
    public bool Istenerek { get { return kapaniyor; } }
    public void Kapat() { kapaniyor = true; Close(); }

    // ---- Ayarlar ----

    LimitAyari AyarOku()
    {
        LimitAyari a = null;
        try { using (var s = File.OpenRead(System.IO.Path.Combine(klasor, "widget.json"))) { if (s.ReadByte() != 0xEF) s.Position = 0; else s.Position = 3; a = (LimitAyari)new DataContractJsonSerializer(typeof(LimitAyari)).ReadObject(s); } }
        catch (Exception) { } // Dosya yoksa ya da bozuksa varsayılan.
        a = a ?? new LimitAyari();
        a.Tamamla();
        return a;
    }

    void Kaydet()
    {
        try { using (var s = File.Create(System.IO.Path.Combine(klasor, "widget.json"))) new DataContractJsonSerializer(typeof(LimitAyari)).WriteObject(s, ayar); }
        catch (Exception) { } // Yazılamazsa ayar bu açılışta yine geçerlidir.
    }

    public bool Ustte { get { return ayar.Ustte == true; } }
    public void UstteDegis() { Degistir(() => ayar.Ustte = !Ustte); }
    void Degistir(Action is_) { is_(); Kaydet(); Seviye(); Yerlestir(); Yenile(); }

    // Hep üstte kapalıysa en alta: masaüstünde dursun, pencerelerin üstüne çıkmasın. Fare üstündeyken ya da panel açıkken öne gelir.
    void Seviye()
    {
        Topmost = ayar.Ustte == true || yakin || durum == Durum.Panel;
        // Öteki hep üstte pencereler de kutuyu örtmesin diye fare gelince onların da önüne geçer.
        if (!Topmost || yakin) Sirala(this);
    }

    // Hep üstteyse en öne, değilse en arkaya.
    public static void Sirala(Window p) { SetWindowPos(new WindowInteropHelper(p).Handle, new IntPtr(p.Topmost ? -1 : 1), 0, 0, 0, 0, 0x13); }

    // ---- Yer ----

    bool Sagda { get { return ayar.Kenar == "right"; } }
    bool Yatay { get { return ayar.Kenar == "top"; } }
    // Üst kenarda çubuk yataydır: hücreler yan yana, bilgi kutusu aşağı açılır.
    double CubukDerin { get { return Yatay ? UstCubuk : Cubuk; } }
    double UcanDerin { get { return Yatay ? UstCubuk + 88 : Cubuk + ucanEni; } }
    double CubukBoyu { get { return 2 * Pay + gosterilen.Count * HucreBoyu; } }
    double HucreBoyu { get { return Yatay ? Cubuk : Hucre; } }
    double HucreBasi { get { return (CubukBoyu - gosterilen.Count * HucreBoyu) / 2; } }
    Point Yer(double uzaklik, double boyunca) { return Yatay ? new Point(boyunca, uzaklik) : new Point(Sagda ? En - uzaklik : uzaklik, boyunca); }
    // Mıknatıs: çubuğa yapışılır ama çubuk ekranın kenarında kalır.
    public Rect Cerceve
    {
        get
        {
            if (durum != Durum.Cubuk) return Rect.Empty;
            double o = ayar.Olcek.Value;
            var r = new Rect(Yer(0, aUst.Hedef), Yer(CubukDerin, aAlt.Hedef));
            return new Rect(Left + r.X * o, Top + r.Y * o, r.Width * o, r.Height * o);
        }
    }
    public bool Tasinir { get { return false; } }
    public void Tasindi() { }

    // Kenardan uzaklığı bas ile son arasında duran, en genişliğindeki öğenin sol kenarı.
    double Sol(double uzaklik, double en) { return Sagda ? En - uzaklik - en : uzaklik; }

    D.Rectangle EkranAlani() { return (WF.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == ayar.Ekran) ?? WF.Screen.PrimaryScreen).WorkingArea; }

    void Yerlestir()
    {
        var kaynak = PresentationSource.FromVisual(this);
        if (kaynak == null) return;
        var m = kaynak.CompositionTarget.TransformFromDevice;
        var e = EkranAlani();
        ekranAlani = e;
        var alan = new Rect(m.Transform(new Point(e.Left, e.Top)), m.Transform(new Point(e.Right, e.Bottom)));
        double o = ayar.Olcek.Value;
        tuval.LayoutTransform = new ScaleTransform(o, o);
        foreach (var t in new FrameworkElement[] { tuval, icerik, govde }) { t.Width = Yatay ? Boy : En; t.Height = Boy; }
        // Küçük ekranda Windows pencereyi kısaltır; aynı değer yeniden yazılınca WPF boyu düzeltmez.
        if (IsLoaded) { Width = ActualWidth; Height = ActualHeight; }
        Width = tuval.Width * o;
        Height = Boy * o;
        derinlik = alan.Height / o;
        if (Yatay)
        {
            double x = alan.Left + ayar.Y.Value * alan.Width;
            Top = alan.Top;
            Left = Math.Max(alan.Left, Math.Min(x - Width / 2, alan.Right - Width));
            merkez = (x - Left) / o;
            gorunenUst = (alan.Left - Left) / o;
            gorunenAlt = (alan.Right - Left) / o;
            Hedefle();
            return;
        }
        Left = Sagda ? alan.Right - Width : alan.Left;
        // Pencere ekrandan taşmaz; uçlara yaklaşınca çubuk pencerenin içinde kayar.
        double y = alan.Top + ayar.Y.Value * alan.Height;
        Top = Math.Max(alan.Top, Math.Min(y - Height / 2, alan.Bottom - Height));
        merkez = (y - Top) / o;
        gorunenUst = (alan.Top - Top) / o;
        gorunenAlt = (alan.Bottom - Top) / o;
        Hedefle();
    }

    // ---- Fare ----

    D.Point? tutulan;
    bool tasindi;

    int HalkaNo(Point p)
    {
        double uzak = Yatay ? p.Y : Sagda ? En - p.X : p.X, boyunca = Yatay ? p.X : p.Y;
        if (durum != Durum.Cubuk || uzak > CubukDerin || boyunca < aUst.Deger || boyunca > aAlt.Deger) return -1;
        return Math.Max(0, Math.Min(gosterilen.Count - 1, (int)((boyunca - aUst.Deger - HucreBasi) / HucreBoyu)));
    }

    bool Disli_(Point p) { return oDisli.Deger > 0.5 && (p - govde.Disli).Length <= 21; }

    void FareGezdi(object s, MouseEventArgs e)
    {
        var imlec = WF.Cursor.Position;
        if (tutulan != null)
        {
            if (!tasindi && Math.Abs(imlec.X - tutulan.Value.X) + Math.Abs(imlec.Y - tutulan.Value.Y) < 8) return;
            tasindi = true;
            var ekran = WF.Screen.FromPoint(imlec);
            var a = ekran.WorkingArea;
            ayar.Ekran = ekran.DeviceName;
            // En yakın kenar; alt kenar görev çubuğunun.
            int sol = imlec.X - a.Left, sag = a.Right - imlec.X, ust = imlec.Y - a.Top;
            string kenar = ust < Math.Min(sol, sag) ? "top" : sol < sag ? "left" : "right";
            ayar.Y = Math.Max(0, Math.Min(1, kenar == "top" ? sol / (double)a.Width : ust / (double)a.Height));
            uzerinde = -1;
            if (kenar != ayar.Kenar) { ayar.Kenar = kenar; bEn.Atla(0); bUst.Atla(0); bAlt.Atla(0); Yenile(); }
            Yerlestir();
            return;
        }
        var p = e.GetPosition(tuval);
        bool disliUstu = Disli_(p);
        Cursor = disliUstu || !panel.IsMouseOver && durum != Durum.Panel ? Cursors.Hand : Cursors.Arrow;
        int no = HalkaNo(p);
        if (no < 0 && !disliUstu) return; // Bilgi kutusunun üstünde: olduğu gibi kalsın.
        if (no == uzerinde) return;
        uzerinde = no;
        Hedefle();
    }

    void Tikla(Point p)
    {
        if (Disli_(p)) { if (durum == Durum.Panel) Gec(Durum.Cubuk); else PaneliAc(sekme); return; }
        if (durum == Durum.Kapali) { Gec(Durum.Cubuk); return; }
        if (durum != Durum.Cubuk) return;
        int no = HalkaNo(p);
        if (no >= 0)
        {
            double bas = aUst.Deger + HucreBasi + no * HucreBoyu;
            var yer = Yatay ? new Point(p.X - bas, p.Y - 2) : new Point(p.X - Sol(0, Cubuk), p.Y - bas);
            if (CarpiVar(no) && (yer - carpiYeri).Length <= 12)
            {
                string gizlenen = gosterilen[no];
                uzerinde = igne = -1;
                Degistir(() => ayar.Gizli.Add(gizlenen));
                return;
            }
            var b = veri.Al(gosterilen[no]);
            if (b != null && b.Eklenmemis) HesapEkle(gosterilen[no]); else ElleYenile();
            return;
        }
        // Bilgi kutusu: hesabı ekler ya da kutuyu iğneler.
        no = ucanNo;
        if (no < 0 || no >= gosterilen.Count || !govde.Sekil.FillContains(p)) return;
        var h = veri.Al(gosterilen[no]);
        if (h != null && h.Eklenmemis) { HesapEkle(gosterilen[no]); return; }
        igne = igne == no ? -1 : no;
        UcaniKur();
        Hedefle();
    }

    // Halkaya tıklanınca: logolar okuma bitene kadar döner.
    void ElleYenile()
    {
        sonraki = DateTime.MinValue;
        yenileniyor = true;
        Yenile();
    }

    void PaneliAc(int hangi)
    {
        sekme = hangi;
        PaneliKur();
        Gec(Durum.Panel);
        // Tepsiden açıldıysa fare hiç uğramayabilir; açık kalmasın.
        if (IsMouseOver) return;
        ayrilma.Stop();
        ayrilma.Interval = TimeSpan.FromSeconds(8);
        ayrilma.Start();
    }

    // ---- Hareket ----

    void Gec(Durum d)
    {
        if (d == Durum.Panel && durum != Durum.Panel) PaneliKur();
        bool panelDegisti = (d == Durum.Panel) != (durum == Durum.Panel);
        durum = d;
        if (panelDegisti) Seviye();
        Hedefle();
    }

    double Sigdir(double ust, double boy) { return Math.Max(gorunenUst + 14, Math.Min(ust, gorunenAlt - boy - 14)); }

    void Hedefle()
    {
        double boy = durum == Durum.Kapali ? 46 : durum == Durum.Cubuk ? CubukBoyu : Yatay ? Panel : panelBoyu;
        double alttaki = durum == Durum.Kapali ? 0 : DisliYeri;
        double ust = Sigdir(merkez - (boy + alttaki) / 2, boy + alttaki);
        aUst.Hedef = ust;
        aAlt.Hedef = ust + boy;
        aEn.Hedef = durum == Durum.Kapali ? 17 : durum == Durum.Cubuk ? CubukDerin : Yatay ? panelBoyu : Panel;

        int no = durum != Durum.Cubuk || tutulan != null && tasindi ? -1 : uzerinde >= 0 ? uzerinde : igne;
        if (no >= gosterilen.Count) no = -1;
        istenen = no;
        if (no >= 0)
        {
            ucanEni = UcanEni(no);
            double kBoy = Yatay ? Math.Max(boy, ucanEni) : UcanBoy;
            // Üstte kutu çubuktan geniş olabilir; o zaman iki yana eşit taşar.
            double kUst = Yatay ? Sigdir(ust + (boy - kBoy) / 2, kBoy + alttaki) : Math.Max(ust, Math.Min(ust + HucreBasi + (no + 0.5) * HucreBoyu - kBoy / 2, ust + boy - kBoy));
            // İlk ve son halkanın kutusu çubuğun ucuyla birleşsin, arada basamak kalmasın.
            if (Yatay) { } else if (kUst - ust < Govde.Kose) kUst = ust; else if (ust + boy - kUst - kBoy < Govde.Kose) kUst = ust + boy - kBoy;
            // Kapalıyken kendi halkasından uzasın, eski yerinden kaymasın.
            if (bEn.Deger < CubukDerin + 8) { bUst.Atla(Yatay ? aUst.Deger : kUst); bAlt.Atla(Yatay ? aAlt.Deger : kUst + kBoy); if (bEn.Deger < CubukDerin) bEn.Atla(Math.Min(aEn.Deger, CubukDerin)); }
            bUst.Hedef = kUst;
            bAlt.Hedef = kUst + kBoy;
            bEn.Hedef = UcanDerin;
        }
        else
        {
            bEn.Hedef = Math.Min(17, aEn.Hedef);
            if (Yatay) { bUst.Hedef = ust; bAlt.Hedef = ust + boy; }
            if (durum == Durum.Kapali) { bUst.Hedef = ust + 6; bAlt.Hedef = ust + boy - 6; }
        }
        Canlandir();
    }

    void Canlandir()
    {
        if (ciziliyor || kapandi) return;
        ciziliyor = true;
        sonKare = TimeSpan.Zero;
        CompositionTarget.Rendering += Kare;
    }

    int istenen = -1;
    double ucanEni = 180, cizilenEn = 180; // bilgi kutusunun istenen ve şu an çizili genişliği

    void Kare(object s, EventArgs e)
    {
        var an = ((RenderingEventArgs)e).RenderingTime;
        if (an == sonKare) return;
        double dt = sonKare == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.04, (an - sonKare).TotalSeconds);
        sonKare = an;
        bool degerler = DegerleriOynat(dt);
        // Windows'ta animasyonlar kapalıysa doğrudan son hale geçilir.
        bool aninda = !SystemParameters.ClientAreaAnimation;

        // Yazılar ancak şekil yerine oturunca belirir.
        bool oturdu = aninda || Math.Abs(aEn.Deger - aEn.Hedef) < 14 && Math.Abs(aAlt.Deger - aUst.Deger - aAlt.Hedef + aUst.Hedef) < 20;
        oNokta.Hedef = durum == Durum.Kapali && oturdu ? 1 : 0;
        oHalka.Hedef = durum == Durum.Cubuk && oturdu ? 1 : 0;
        oPanel.Hedef = durum == Durum.Panel && oturdu ? 1 : 0;
        oDisli.Hedef = durum == Durum.Panel || durum == Durum.Cubuk && (ayar.Halkalar != true || yakin || igne >= 0) ? 1 : 0;
        if (ucanNo != istenen && (oUcan.Deger < 0.05 || aninda)) { ucanNo = istenen; UcaniKur(); }
        oUcan.Hedef = istenen >= 0 && ucanNo == istenen && (aninda || Math.Abs(bEn.Deger - UcanDerin) < 24 && Math.Abs(bUst.Deger - bUst.Hedef) < 12) ? 1 : 0;

        bool suruyor = degerler;
        foreach (var y in new[] { aUst, aAlt, aEn, bUst, bAlt, bEn }) if (aninda) y.Atla(y.Hedef); else suruyor |= y.Adim(dt, 0.15);
        foreach (var y in new[] { oNokta, oHalka, oUcan, oPanel, oDisli }) if (aninda) y.Atla(y.Hedef); else suruyor |= y.Adim(dt, 0.004);
        Ciz();
        // Kutu yeni sayfasına geçmeyi bekliyorsa bir kare daha.
        if (suruyor || ucanNo != istenen) return;
        ciziliyor = false;
        CompositionTarget.Rendering -= Kare;
    }

    void Ciz()
    {
        govde.Sekil = Govde.Ciz(new[] { new Govde.Serit(aUst.Deger, aAlt.Deger, aEn.Deger), new Govde.Serit(bUst.Deger, bAlt.Deger, bEn.Deger) }, Yer, Sagda || Yatay);
        double son = Yatay ? Math.Max(aAlt.Deger, bAlt.Deger) : aAlt.Deger; // dişli geniş kutunun da dışında dursun
        govde.Disli = Yer(Cubuk / 2 + 2, son + 30);
        govde.DisliYari = 20 * oDisli.Deger;
        var kUc = Yer(0, aUst.Deger - 10);
        govde.Kopru = !yakin ? Rect.Empty : new Rect(kUc, Yer(Math.Max(CubukDerin, aEn.Deger) + 12, son + DisliYeri + 14));
        govde.InvalidateVisual();
        icerik.Clip = govde.Sekil;

        nokta.Opacity = oNokta.Deger;
        var orta = Yer(8.5, (aUst.Deger + aAlt.Deger) / 2);
        Canvas.SetLeft(nokta, orta.X - 3);
        Canvas.SetTop(nokta, orta.Y - 3);
        halkalar.Opacity = oHalka.Deger;
        Canvas.SetLeft(halkalar, Yatay ? aUst.Deger + HucreBasi : Sol(0, Cubuk));
        Canvas.SetTop(halkalar, Yatay ? 2 : aUst.Deger + HucreBasi);
        ucan.Opacity = oUcan.Deger;
        Canvas.SetLeft(ucan, Yatay ? (bUst.Deger + bAlt.Deger - cizilenEn) / 2 : Sol(Cubuk, cizilenEn));
        Canvas.SetTop(ucan, Yatay ? UstCubuk - 6 : bUst.Deger);
        panel.Opacity = oPanel.Deger;
        panel.Visibility = oPanel.Deger > 0.01 ? Visibility.Visible : Visibility.Collapsed;
        panel.IsHitTestVisible = durum == Durum.Panel;
        Canvas.SetLeft(panel, Yatay ? aUst.Deger + 18 : Sol(18, Panel - 2 * 18));
        Canvas.SetTop(panel, Yatay ? 14 : aUst.Deger + 14);
        disli.Opacity = oDisli.Deger;
        Canvas.SetLeft(disli, govde.Disli.X - 10);
        Canvas.SetTop(disli, govde.Disli.Y - 10);
    }

    // ---- İçerik ----

    List<string> gosterilen = new List<string>(Hesaplar);

    void Yenile()
    {
        gosterilen = Hesaplar.Where(h => !ayar.Gizli.Contains(h)).ToList();
        if (igne >= gosterilen.Count) igne = -1;
        if (uzerinde >= gosterilen.Count) uzerinde = -1;
        halkalar.Children.Clear();
        halkaCizim.Clear();
        for (int i = 0; i < gosterilen.Count; i++) HalkaKur(i);
        double enDolu = gosterilen.Select(h => veri.Al(h)).Where(h => h != null && h.Asil != null).Select(h => h.Asil.Dolu).DefaultIfEmpty(0).Max();
        nokta.Fill = Uyari(enDolu, beyaz);
        AutomationProperties.SetName(this, "Limitler");
        AutomationProperties.SetHelpText(this, Ozet());
        UcaniKur();
        if (durum == Durum.Panel) PaneliKur();
        TepsiYaz();
        Hedefle();
    }

    static Brush Uyari(double dolu, Brush olagan) { return dolu >= 90 ? kirmizi : dolu >= 70 ? turuncu : olagan; }
    static int Tam(double n) { return (int)Math.Min(100, Math.Round(n)); }
    static string Yuzde(double n) { return n.ToString(n < 9.95 ? "0.#" : "0", tr); }

    string Durumu(string ad)
    {
        var h = veri.Al(ad);
        if (girisler.ContainsKey(ad)) return "Açılan pencerede girişi tamamla…";
        if (yeniGiris.Contains(ad) || h == null) return "Okunuyor…";
        return h.Eklenmemis ? "＋ Hesabı ekle" : h.Asil == null ? "Okunamadı" : null;
    }

    // Okunamadıysa nedeni, tek satır.
    string Neden(string ad)
    {
        var h = veri.Al(ad);
        if (h == null || h.Eklenmemis || h.Asil != null) return null;
        string n = string.IsNullOrEmpty(h.Hata) ? "Araç limit bilgisi vermedi." : System.Text.RegularExpressions.Regex.Replace(h.Hata, @"\s+", " ").Trim();
        return n.Length > 300 ? n.Substring(0, 300) + "…" : n;
    }

    string Baslik(string ad)
    {
        var h = veri.Al(ad);
        return ad == "Gemini" ? ayar.GeminiAdi : h != null && !string.IsNullOrEmpty(h.Plan) ? h.Plan : ad;
    }

    static string Zaman(LimitSatiri l)
    {
        var d = l.Biter;
        if (d == null) return "";
        double m = Math.Max(0, Math.Ceiling((d.Value - DateTime.Now).TotalMinutes)), s = Math.Floor(m / 60);
        return m < 60 ? m + " dk" : s < 24 ? s + " sa " + m % 60 + " dk" : Math.Floor(s / 24) + " gün " + s % 24 + " sa";
    }

    static void Koy(Canvas c, UIElement x, double sol, double ust) { Canvas.SetLeft(x, sol); Canvas.SetTop(x, ust); c.Children.Add(x); }

    public static TextBlock Yazi(string metin, double punto, Brush renk, bool kalin = false)
    {
        return new TextBlock { Text = metin, FontSize = punto, Foreground = renk, FontWeight = kalin ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
    }

    static FrameworkElement Cizim(string veri, double boy, Brush cizgi, Brush dolgu, double kalin)
    {
        var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(veri), Stroke = cizgi, Fill = dolgu, StrokeThickness = kalin, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        return new Viewbox { Width = boy, Height = boy, Child = new Canvas { Width = 24, Height = 24, Children = { p } } };
    }

    // Mavi zemine soldan yeşil, üstten kırmızı, sol uçtan sarı geçer; ölçüler logonun 24x24 ızgarasında.
    static Brush GeminiRengi()
    {
        var alan = new RectangleGeometry(new Rect(0, 0, 24, 24));
        var katlar = new DrawingGroup();
        katlar.Children.Add(new GeometryDrawing(Firca("#3186FF"), null, alan));
        katlar.Children.Add(new GeometryDrawing(Gecis("08B962", 7, 15.5, 11, 12, 1), null, alan));
        katlar.Children.Add(new GeometryDrawing(Gecis("F94543", 8, 5.5, 11.5, 11, 1), null, alan));
        katlar.Children.Add(new GeometryDrawing(Gecis("FABC12", 3.5, 13.5, 17.5, 12, 0.46), null, alan));
        var b = new DrawingBrush(katlar);
        b.Freeze();
        return b;
    }

    static Brush Gecis(string renk, double x1, double y1, double x2, double y2, double son)
    {
        var duraklar = new GradientStopCollection { new GradientStop((Color)ColorConverter.ConvertFromString("#FF" + renk), 0), new GradientStop((Color)ColorConverter.ConvertFromString("#00" + renk), son) };
        return new LinearGradientBrush(duraklar, new Point(x1, y1), new Point(x2, y2)) { MappingMode = BrushMappingMode.Absolute };
    }

    static UIElement Logo(string ad, double boy, Brush renk)
    {
        return new System.Windows.Shapes.Path { Data = logolar[ad], Fill = renk, Width = boy, Height = boy, Stretch = Stretch.Uniform };
    }

    // ---- Yumuşak geçiş ----

    // Görünen yüzdeler: yeni okuma gelince eski değerden kayar, ilk okumada sıfırdan dolar.
    readonly Dictionary<string, Yay> gorunen = new Dictionary<string, Yay>();
    // Görünen değer değiştikçe çizimi tazeleyenler; içerik yeniden kurulunca listesi boşalır.
    readonly List<Action> halkaCizim = new List<Action>(), ucanCizim = new List<Action>();

    Yay Gorunen(string ad, LimitSatiri l)
    {
        string k = ad + "|" + l.Pencere + "|" + (l.ModeleOzel ? l.Model : "");
        Yay y;
        if (!gorunen.TryGetValue(k, out y)) gorunen[k] = y = new Yay(7);
        y.Hedef = Math.Max(0, Math.Min(100, l.Dolu));
        if (!SystemParameters.ClientAreaAnimation) y.Atla(y.Hedef);
        return y;
    }

    static void Bagla(List<Action> liste, Action ciz) { ciz(); liste.Add(ciz); }

    // Değişen bir şey kaldıysa true.
    bool DegerleriOynat(double dt)
    {
        bool degisti = false, suruyor = false;
        foreach (var y in gorunen.Values) if (y.Deger != y.Hedef) { degisti = true; suruyor |= y.Adim(dt, 0.05); }
        if (degisti) foreach (var ciz in halkaCizim.Concat(ucanCizim)) ciz();
        return suruyor;
    }

    static void HalkaCiz(Canvas c, double sol, double ust, double cap, double kalin, Brush zemin, Yay dolu, Brush renk, List<Action> liste)
    {
        Koy(c, new Ellipse { Width = cap, Height = cap, Stroke = zemin, StrokeThickness = kalin }, sol, ust);
        if (dolu == null) return;
        double r = (cap - kalin) / 2, o = cap / 2;
        var yay = new ArcSegment { Size = new Size(r, r), SweepDirection = SweepDirection.Clockwise };
        var p = new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { new PathFigure(new Point(o, o - r), new PathSegment[] { yay }, false) }), StrokeThickness = kalin, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        Koy(c, p, sol, ust);
        Bagla(liste, () =>
        {
            double aci = Math.Min(359.9, dolu.Deger * 3.6) * Math.PI / 180;
            yay.Point = new Point(o + r * Math.Sin(aci), o - r * Math.Cos(aci));
            yay.IsLargeArc = aci > Math.PI;
            p.Stroke = Uyari(dolu.Deger, renk);
            p.Visibility = dolu.Deger < 0.5 ? Visibility.Hidden : Visibility.Visible;
        });
    }

    static TextBlock YuzdeYazi(Yay dolu, double punto, Brush renk, bool kalin, List<Action> liste)
    {
        var t = Yazi("", punto, renk, kalin);
        Bagla(liste, () => { t.Text = "%" + Tam(dolu.Deger); t.Foreground = Uyari(dolu.Deger, renk); });
        return t;
    }

    // Eklenmemiş hesabın halkasındaki çarpı; son kalan hesap gizlenemez.
    bool CarpiVar(int i) { var h = veri.Al(gosterilen[i]); return gosterilen.Count > 1 && h != null && h.Eklenmemis; }
    static readonly Point carpiYeri = new Point(55, 11); // hücrenin içinde

    // 5 saatlik limitin sıfırlanmasına 20 dakikadan az kaldıysa süre, yoksa null. Küçük görünümde haftalık yüzdenin yerine geçer.
    static string AzKaldi(HesapVerisi h)
    {
        var l = h == null ? null : h.Genel("5h");
        if (l == null || l.Biter == null) return null;
        double dk = (l.Biter.Value - DateTime.Now).TotalMinutes;
        return dk > 0 && dk < 20 ? "↻ " + Math.Ceiling(dk) + " dk" : null;
    }

    // İçte kalın 5 saatlik halka, dışta ince gri haftalık halka; altında iki yüzde.
    void HalkaKur(int i)
    {
        string ad = gosterilen[i];
        var h = veri.Al(ad);
        var l = h == null ? null : h.Asil;
        var hafta = l == null || l.Pencere == "weekly" ? null : h.Genel("weekly") ?? h.Genel("monthly");
        bool canli = l != null;
        const double dis = 50, ic = 40;
        double x = Yatay ? i * Cubuk : 0, y = Yatay ? 0 : i * Hucre, sol = x + (Cubuk - dis) / 2, ust = y + 5;
        Yay dolu = canli ? Gorunen(ad, l) : null, haftaDolu = hafta != null ? Gorunen(ad, hafta) : null;
        if (hafta != null) HalkaCiz(halkalar, sol, ust, dis, 2, koyuIz, haftaDolu, gri, halkaCizim);
        HalkaCiz(halkalar, sol + 5, ust + 5, ic, 4, iz, dolu, renkler[ad], halkaCizim);
        var logo = (FrameworkElement)Logo(ad, 17, canli ? logoRenkleri[ad] : sonuk);
        if (yenileniyor && (h == null || !h.Eklenmemis) && SystemParameters.ClientAreaAnimation)
        {
            var don = new RotateTransform();
            logo.RenderTransformOrigin = new Point(0.5, 0.5);
            logo.RenderTransform = don;
            don.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        Koy(halkalar, logo, sol + 16.5, ust + 16.5);
        var yazi = canli ? YuzdeYazi(dolu, 13.5, beyaz, true, halkaCizim) : Yazi(h != null && h.Eklenmemis ? "＋" : h == null ? "…" : "?", 13.5, soluk);
        yazi.Width = Cubuk;
        yazi.TextAlignment = TextAlignment.Center;
        Koy(halkalar, yazi, x, ust + dis + 1);
        string az = AzKaldi(h);
        if (hafta != null || az != null)
        {
            var ikinci = az != null ? Yazi(az, 10.5, yesil, true) : YuzdeYazi(haftaDolu, 10.5, gri, false, halkaCizim);
            ikinci.Width = Cubuk;
            ikinci.TextAlignment = TextAlignment.Center;
            Koy(halkalar, ikinci, x, ust + dis + 18);
        }
        if (!CarpiVar(i)) return;
        Koy(halkalar, new Ellipse { Width = 16, Height = 16, Fill = carpiZemini }, x + carpiYeri.X - 8, y + carpiYeri.Y - 8);
        Koy(halkalar, Cizim("M6,6L18,18 M18,6L6,18", 8, beyaz, null, 3), x + carpiYeri.X - 4, y + carpiYeri.Y - 4);
    }

    // Bilgi kutusunun iç boşluğu: halkaların tarafında az, dışta köşe kadar.
    double UcanBas { get { return Yatay || Sagda ? 18 : 6; } }
    double UcanSon { get { return Yatay || !Sagda ? 18 : 6; } }

    public static Size Olc(FrameworkElement x) { x.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return x.DesiredSize; }

    double YaziEni(string metin, double punto, bool kalin = false)
    {
        var t = Yazi(metin, punto, null, kalin);
        t.FontFamily = FontFamily;
        return Olc(t).Width;
    }

    // İçeriğine göre genişlik; uzun hata yazısı iki satıra sığsın diye geniş kalır.
    double UcanEni(int no)
    {
        string ad = gosterilen[no], not = Durumu(ad);
        double en = Math.Min(200, YaziEni(Baslik(ad) + Eskilik(ad), 13)) + (not == null ? 25 : 0);
        if (not != null) en = Math.Max(en, Neden(ad) != null ? 160 : YaziEni(not, 13));
        else
        {
            double toplam = 0;
            int sayi = 0;
            foreach (var p in Pencereler)
            {
                var l = veri.Al(ad).Genel(p.Kod);
                if (l == null || sayi == 2) continue;
                bool ilk = sayi++ == 0;
                double alt = ilk ? 11 : 10.5;
                toplam += (ilk ? 0 : 14) + Math.Max(YaziEni("%" + Tam(l.Dolu), ilk ? 24 : 16, ilk), Math.Max(YaziEni(p.Ad, alt), l.Biter == null ? 0 : YaziEni("↻ " + Zaman(l), alt)));
            }
            en = Math.Max(en, toplam);
        }
        return Math.Min(En - Cubuk - 20, Math.Ceiling(en) + 1 + UcanBas + UcanSon);
    }

    void UcaniKur()
    {
        ucan.Children.Clear();
        ucanCizim.Clear();
        if (ucanNo < 0 || ucanNo >= gosterilen.Count) return;
        string ad = gosterilen[ucanNo], not = Durumu(ad);
        cizilenEn = UcanEni(ucanNo);
        double bas = UcanBas, ic = cizilenEn - bas - UcanSon;
        var baslik = Yazi(Baslik(ad) + Eskilik(ad), 13, beyaz);
        baslik.Width = not == null ? ic - 21 : ic;
        Koy(ucan, baslik, bas, 11);
        if (not != null)
        {
            string neden = Neden(ad);
            Koy(ucan, Yazi(not, 13, beyaz), bas, neden == null ? 40 : 30);
            if (neden != null) Koy(ucan, new TextBlock { Text = neden, FontSize = 11, Foreground = soluk, Width = ic, MaxHeight = 32, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis }, bas, 50);
            return;
        }
        bool igneli = igne == ucanNo;
        Koy(ucan, Cizim("M8.5,3.5H15.5 M9.5,3.5V10L6.5,13.5V15H17.5V13.5L14.5,10V3.5 M12,15V21", 15, igneli ? renkler[ad] : gri, igneli ? renkler[ad] : null, 1.6), bas + ic - 15, 11);
        // Birinci büyük ve beyaz, ikinci küçük ve gri; aynı satıra otururlar.
        var sira = new StackPanel { Orientation = Orientation.Horizontal };
        var h = veri.Al(ad);
        foreach (var p in Pencereler)
        {
            var l = h.Genel(p.Kod);
            if (l == null || sira.Children.Count == 2) continue;
            bool ilk = sira.Children.Count == 0;
            var k = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(ilk ? 0 : 14, 0, 0, 0) };
            k.Children.Add(YuzdeYazi(Gorunen(ad, l), ilk ? 24 : 16, ilk ? beyaz : gri, ilk, ucanCizim));
            k.Children.Add(Yazi(p.Ad, ilk ? 11 : 10.5, ilk ? soluk : sonuk));
            k.Children.Add(Yazi(l.Biter == null ? " " : "↻ " + Zaman(l), ilk ? 11 : 10.5, ilk ? soluk : sonuk));
            sira.Children.Add(k);
        }
        Koy(ucan, sira, bas, 27);
    }

    // ---- Panel ----

    static readonly ControlTemplate dugmeKalibi = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Border x:Name='k' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='k' Property='Opacity' Value='0.75'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate>");

    public static Button Dugme(object icerik, Brush arka, Action is_)
    {
        var d = new Button { Template = dugmeKalibi, Content = icerik, Background = arka, Foreground = beyaz, Cursor = Cursors.Hand, Focusable = false, FontSize = 12.5, Padding = new Thickness(8, 5, 8, 6) };
        d.Click += (s, e) => is_();
        return d;
    }

    ScrollViewer kaydirici;
    int kaydirilan;

    // İçerik her okumada yeniden kurulur; aynı sayfa açıksa kaydırıldığı yerde kalır.
    ScrollViewer Kaydirici(UIElement icerik, int sayfa, bool acikti)
    {
        double yer = acikti && kaydirici != null && kaydirilan == sayfa ? kaydirici.VerticalOffset : 0;
        var k = new ScrollViewer { Content = icerik, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        if (yer > 0) k.Loaded += (s, e) => k.ScrollToVerticalOffset(yer);
        kaydirici = k;
        kaydirilan = sayfa;
        return k;
    }

    void PaneliKur()
    {
        var ust = new DockPanel { Margin = new Thickness(-8, 0, 0, 10) };
        var kapat = Dugme(Cizim("M6,6L18,18 M18,6L6,18", 13, beyaz, null, 2.4), secili, () => { uzerinde = -1; Gec(Durum.Cubuk); });
        AutomationProperties.SetName(kapat, "Kapat");
        DockPanel.SetDock(kapat, Dock.Right);
        ust.Children.Add(kapat);
        string[] adlar = { "Son 7 gün", "Ayarlar" };
        for (int i = 0; i < adlar.Length; i++)
        {
            int no = i;
            var d = Dugme(adlar[i], Brushes.Transparent, () => { sekme = no; PaneliKur(); Hedefle(); });
            d.FontSize = 14;
            d.Foreground = sekme == i ? beyaz : soluk;
            ust.Children.Add(d);
        }
        ust.Children.Add(new Border());
        var govdesi = new StackPanel();
        if (sekme == 0) GunleriDoldur(govdesi); else AyarlariDoldur(govdesi);
        var tum = new DockPanel();
        DockPanel.SetDock(ust, Dock.Top);
        tum.Children.Add(ust);
        tum.Children.Add(Kaydirici(govdesi, sekme, durum == Durum.Panel));
        panel.Child = null;
        tum.Measure(new Size(panel.Width, double.PositiveInfinity));
        double enCok = Math.Min(PanelEnCok, Yatay ? derinlik - 14 : gorunenAlt - gorunenUst - DisliYeri - 28);
        panelBoyu = Math.Max(160, Math.Min(enCok, tum.DesiredSize.Height + 32));
        panel.Height = panelBoyu - 28;
        panel.Child = tum;
    }

    // Son 7 gün: hesap başına bir sıra çubuk, hepsi aynı ölçekte.
    void GunleriDoldur(Panel p)
    {
        p.Children.Add(new TextBlock { Text = "Haftalık limitinin yüzde kaçını hangi gün kullandın", FontSize = 12, Foreground = soluk, TextWrapping = TextWrapping.Wrap });
        var harcanan = gosterilen.Select(h => new { Ad = h, L = veri.Al(h) == null ? null : veri.Al(h).Genel("weekly") }).Where(x => x.L != null && x.L.Gunler != null).ToList();
        if (harcanan.Count == 0) { p.Children.Add(new TextBlock { Text = "Henüz kayıt yok", Margin = new Thickness(0, 10, 0, 10) }); return; }
        double enCok = Math.Max(5, harcanan.SelectMany(x => x.L.Gunler).Max() ?? 0);
        foreach (var x in harcanan)
        {
            var ust = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var toplam = Yazi("bu hafta %" + Tam(x.L.Dolu), 12, Uyari(x.L.Dolu, soluk));
            toplam.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(toplam, Dock.Right);
            ust.Children.Add(toplam);
            ust.Children.Add(Yazi(Baslik(x.Ad), 13, beyaz, true));
            p.Children.Add(ust);
            var sira = new UniformGrid { Columns = 7, Height = 58 };
            foreach (var n in x.L.Gunler)
            {
                var k = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
                k.Children.Add(new TextBlock { Text = n == null ? "–" : "%" + Yuzde(n.Value), FontSize = 11, Foreground = n == null ? soluk : beyaz, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
                if (n != null) k.Children.Add(new Border { Width = 26, Height = Math.Max(2, 38 * n.Value / enCok), CornerRadius = new CornerRadius(5), Background = renkler[x.Ad] });
                sira.Children.Add(k);
            }
            p.Children.Add(sira);
        }
        var gunler = new UniformGrid { Columns = 7, Margin = new Thickness(0, 5, 0, 0) };
        for (int g = 6; g >= 0; g--) gunler.Children.Add(new TextBlock { Text = g == 0 ? "bugün" : DateTime.Today.AddDays(-g).ToString("ddd", tr), FontSize = 11, Foreground = soluk, HorizontalAlignment = HorizontalAlignment.Center });
        p.Children.Add(gunler);
    }

    void AyarlariDoldur(Panel p)
    {
        var g = Grup(p, "Görünüm");
        double[] boylar = { 0.85, 1, 1.25 };
        Satir(g, "Boyut", Secim(new[] { "Küçük", "Normal", "Büyük" }, i => ayar.Olcek == boylar[i], i => ayar.Olcek = boylar[i]));

        g = Grup(p, "Hesaplar");
        foreach (string hesap in Hesaplar)
        {
            string ad = hesap;
            bool acik = !ayar.Gizli.Contains(ad);
            var a = Anahtar(ad, acik, renkler[ad], () => { igne = -1; if (ayar.Gizli.Remove(ad)) yeniGiris.Add(ad); else ayar.Gizli.Add(ad); });
            a.IsEnabled = !acik || gosterilen.Count > 1; // En az bir hesap görünsün.
            Satir(g, ad, a, Logo(ad, 14, acik ? logoRenkleri[ad] : sonuk));
        }

        g = Grup(p, "Davranış");
        Satir(g, "Bildirimler", Anahtar("Bildirimler", ayar.Bildirim == true, pembe, () => ayar.Bildirim = ayar.Bildirim != true));
        Satir(g, "Hep üstte", Anahtar("Hep üstte", ayar.Ustte == true, pembe, () => ayar.Ustte = !Ustte));
        sonAnahtar = null;

        var alt = new DockPanel { Margin = new Thickness(2, 10, 0, 0) };
        guncelDugme = Dugme(null, pembe, app.GuncelBas);
        guncelDugme.FontSize = 12;
        DockPanel.SetDock(guncelDugme, Dock.Right);
        alt.Children.Add(guncelDugme);
        guncelYazi = Yazi("", 12, soluk);
        guncelYazi.VerticalAlignment = VerticalAlignment.Center;
        guncelYazi.TextTrimming = TextTrimming.CharacterEllipsis;
        guncelYazi.Margin = new Thickness(0, 0, 8, 0);
        alt.Children.Add(guncelYazi);
        p.Children.Add(alt);
        GuncelYaz();
    }

    // Ayarların en altındaki satır; panel yeniden kurulmaz ki kaydırıldığı yer bozulmasın.
    public void GuncelYaz()
    {
        if (guncelDugme == null) return;
        app.GuncelYaz(guncelYazi, guncelDugme);
        guncelDugme.Opacity = guncelDugme.IsEnabled ? 1 : 0.45;
    }

    static Panel Grup(Panel p, string ad)
    {
        var baslik = Yazi(ad, 12, soluk);
        baslik.Margin = new Thickness(2, p.Children.Count == 0 ? 0 : 9, 0, 4);
        p.Children.Add(baslik);
        var ic = new StackPanel();
        p.Children.Add(new Border { Background = kutu, CornerRadius = new CornerRadius(10), Padding = new Thickness(11, 1, 6, 1), Child = ic });
        return ic;
    }

    static void Satir(Panel grup, string ad, FrameworkElement sag, UIElement logo = null)
    {
        if (grup.Children.Count > 0) grup.Children.Add(new Border { Height = 1, Background = koyuIz, Margin = new Thickness(0, 0, 5, 0) });
        var s = new DockPanel { Height = 33 };
        sag.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(sag, Dock.Right);
        s.Children.Add(sag);
        if (logo != null) s.Children.Add(new Border { Child = logo, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        var yazi = Yazi(ad, 12.5, beyaz);
        yazi.VerticalAlignment = VerticalAlignment.Center;
        s.Children.Add(yazi);
        grup.Children.Add(s);
    }

    FrameworkElement Secim(string[] adlar, Func<int, bool> secilen, Action<int> sec)
    {
        var sira = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < adlar.Length; i++)
        {
            int no = i;
            var d = Dugme(adlar[i], secilen(i) ? secili : Brushes.Transparent, () => Degistir(() => sec(no)));
            d.FontSize = 12;
            d.Padding = new Thickness(8, 2, 8, 4);
            if (!secilen(i)) d.Foreground = soluk;
            sira.Children.Add(d);
        }
        return new Border { Background = oyuk, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = sira };
    }

    public static DoubleAnimation Gecis(double bas, double son, int ms)
    {
        return new DoubleAnimation(bas, son, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
    }

    string sonAnahtar; // az önce basılan; topu yerine kayarak gelsin

    static readonly ControlTemplate anahtarKalibi = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate TargetType='ToggleButton' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Border Background='Transparent' Padding='8,5,5,5'><Border Width='34' Height='20' CornerRadius='10' Background='{TemplateBinding Background}'><ContentPresenter/></Border></Border>
  <ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger></ControlTemplate.Triggers>
</ControlTemplate>");

    ToggleButton Anahtar(string ad, bool acik, Brush renk, Action is_)
    {
        var yer = new TranslateTransform(acik ? 17 : 3, 0);
        var top = new Ellipse { Width = 14, Height = 14, Fill = beyaz, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = yer };
        if (sonAnahtar == ad && SystemParameters.ClientAreaAnimation) yer.BeginAnimation(TranslateTransform.XProperty, Gecis(acik ? 3 : 17, acik ? 17 : 3, 160));
        var a = new ToggleButton { Template = anahtarKalibi, IsChecked = acik, Content = top, Background = acik ? renk : secili, Cursor = Cursors.Hand, Focusable = false };
        AutomationProperties.SetName(a, ad);
        a.Click += (s, e) => { sonAnahtar = ad; Degistir(is_); };
        return a;
    }

    // ---- Tepsi ve bildirim ----

    string Ozet()
    {
        var satirlar = gosterilen.Where(h => veri.Al(h) != null && !veri.Al(h).Eklenmemis).Select(ad => ad + " " +
            (veri.Al(ad).Asil == null ? "okunamadı" : string.Join(" · ", Pencereler.Select(p => veri.Al(ad).Genel(p.Kod)).Where(l => l != null).Select(l => "%" + Tam(l.Dolu))))).ToList();
        return satirlar.Count == 0 ? "Limitler" : string.Join("\n", satirlar);
    }

    // Saatin yanındaki simge: ilk hesabın halkadaki yüzdesi.
    void TepsiYaz()
    {
        var h = veri.Al(gosterilen[0]);
        double? dolu = h == null || h.Asil == null ? (double?)null : h.Asil.Dolu;
        object acik = null;
        try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) if (k != null) acik = k.GetValue("SystemUsesLightTheme"); } catch (Exception) { }
        string yazi = dolu == null ? "?" : Tam(dolu.Value).ToString();
        var renk = dolu >= 90 ? D.Color.FromArgb(255, 90, 79) : dolu >= 70 ? D.Color.FromArgb(245, 161, 59) : acik is int && (int)acik != 0 ? D.Color.Black : D.Color.White;
        using (var b = new D.Bitmap(32, 32))
        {
            using (var g = D.Graphics.FromImage(b))
            using (var f = new D.Font("Segoe UI Semibold", yazi.Length > 2 ? 17 : 25, D.FontStyle.Regular, D.GraphicsUnit.Pixel))
            using (var firca = new D.SolidBrush(renk))
            using (var bicim = new D.StringFormat(D.StringFormat.GenericTypographic) { Alignment = D.StringAlignment.Center, LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap | D.StringFormatFlags.NoClip })
            {
                g.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(yazi, f, firca, new D.RectangleF(0, 0, 32, 32), bicim);
            }
            var eski = tepsiResmi;
            tepsiResmi = b.GetHicon();
            tepsi.Icon = D.Icon.FromHandle(tepsiResmi);
            if (eski != IntPtr.Zero) DestroyIcon(eski);
        }
        string ozet = Ozet();
        tepsi.Text = ozet.Length > 63 ? ozet.Substring(0, 63) : ozet;
    }

    // Bir önceki okumaya göre: -1 dolu limit sıfırlandı, 70 ya da 90 o sınır aşıldı, 0 haber yok.
    public static int Haber(double eski, double yeni)
    {
        if (eski >= 100 && yeni < 100) return -1;
        return eski < 90 && yeni >= 90 ? 90 : eski < 70 && yeni >= 70 ? 70 : 0;
    }

    void Haberler()
    {
        var satirlar = new List<string>();
        foreach (string ad in gosterilen)
            foreach (var p in Pencereler)
            {
                var l = veri.Al(ad) == null ? null : veri.Al(ad).Genel(p.Kod);
                if (l == null) continue;
                double yeni = Math.Round(l.Dolu), eski;
                bool ilk = !gorulen.TryGetValue(ad + p.Kod, out eski);
                gorulen[ad + p.Kod] = yeni;
                int haber = ilk ? 0 : Haber(eski, yeni);
                if (haber < 0) satirlar.Add(ad + " " + p.Ad.ToLower(tr) + " limit sıfırlandı");
                else if (haber > 0) satirlar.Add(ad + " " + p.Ad.ToLower(tr) + " limit %" + yeni + " doldu" + (l.Biter == null ? "" : ", sıfırlanma: " + l.Biter.Value.ToString("ddd HH:mm", tr)));
            }
        if (satirlar.Count > 0 && ayar.Bildirim == true) tepsi.ShowBalloonTip(10000, "Limitler", string.Join("\n", satirlar), WF.ToolTipIcon.Info);
    }

    // ---- Okuma ve giriş ----

    void Saat()
    {
        MasayaBagla(this);
        // Oyun ve videonun üstünde durmasın.
        bool gizle = Ustte && SagTik.OndekiTamEkran(this);
        if (gizle == IsVisible && tutulan == null) { if (gizle) Hide(); else { Show(); Seviye(); } }
        // Ekran takıldı, çıkarıldı ya da görev çubuğu yer değiştirdi.
        if (tutulan == null && EkranAlani() != ekranAlani) Yerlestir();
        foreach (string ad in girisler.Keys.ToList())
        {
            if (!girisler[ad].HasExited) continue;
            girisler[ad].Dispose();
            girisler.Remove(ad);
            yeniGiris.Add(ad);
            Yenile();
        }
        // Süreler ilerlesin.
        if (dakika != DateTime.Now.Minute) { bool ilk = dakika < 0; dakika = DateTime.Now.Minute; if (!ilk && !panel.IsMouseOver) Yenile(); }
        if (!okunuyor && (yeniGiris.Count > 0 || DateTime.Now - sonraki >= TimeSpan.FromMinutes(IsVisible ? 0 : 9))) Oku(); // oyun ve videoda on dakikada bir
    }

    async void Oku()
    {
        okunuyor = true;
        var basla = DateTime.Now;
        var onceki = sonraki;
        if ((DateTime.Now - onceki).TotalMinutes > 2) hatali.Clear(); // Uykudan uyanıldı ya da elle yenilendi: erken deneme hakkı yenilensin.
        sonraki = DateTime.MaxValue; // Okurken "Yenile"ye basılırsa değişir, o zaman hemen yeniden okunur.
        // Girişten sonra yalnızca yeni hesap okunur; ötekilerin son değeri kalır.
        var istenenler = yeniGiris.Count > 0 ? yeniGiris.ToList() : gosterilen;
        bool hepsi = yeniGiris.Count == 0;
        double bekle = 60;
        bool betikHatasi = false;
        LimitVerisi gelen = null;
        string betik = System.IO.Path.Combine(klasor, "yaz.ps1");
        try { gelen = await Task.Run(() => BetiktenOku(betik, istenenler)); }
        catch (Exception h)
        {
            betikHatasi = true;
            // Önceki okuma varsa o kalır; hiç yoksa neden görünsün.
            gelen = new LimitVerisi { An = veri.An };
            var yok = new HesapVerisi { Hata = h.Message };
            if (veri.Claude == null) gelen.Claude = yok;
            if (veri.Gemini == null) gelen.Gemini = yok;
            if (veri.ChatGPT == null) gelen.ChatGPT = yok;
        }
        okunuyor = false;
        if (kapandi) return;
        yeniGiris.ExceptWith(istenenler);
        if (gelen != null)
        {
            // Uykudan uyanınca ağ geç gelebilir: hesap okunamadıysa erken dene.
            // Sürüyorsa olağan aralığa dön, hizmeti sık sorguyla yorma.
            var simdi = istenenler.Where(h => betikHatasi || gelen.Al(h) != null && gelen.Al(h).Hata != null).ToList();
            if (simdi.Any(h => !hatali.Contains(h))) bekle = 30;
            hatali.ExceptWith(istenenler);
            hatali.UnionWith(simdi);
            gelen.Claude = Sec("Claude", gelen);
            gelen.Gemini = Sec("Gemini", gelen);
            gelen.ChatGPT = Sec("ChatGPT", gelen);
            veri = gelen;
            Haberler();
        }
        // Aralık okumanın başından sayılır; okuma uzun sürerse de ardı ardına başlamasın.
        double kalan = Math.Max(10, bekle - (DateTime.Now - basla).TotalSeconds);
        if (sonraki == DateTime.MaxValue) sonraki = hepsi || bekle <= 30 ? DateTime.Now.AddSeconds(kalan) : onceki;
        if (sonraki > DateTime.Now) yenileniyor = false;
        Yenile();
    }

    readonly HashSet<string> hatali = new HashSet<string>(); // son okuması başarısız hesaplar
    readonly Dictionary<string, DateTime> sonIyi = new Dictionary<string, DateTime>(); // hesabın son başarılı okuması

    // Okuma aksadıysa yüzdenin ne kadar eski olduğu başlıkta görünsün.
    string Eskilik(string ad)
    {
        DateTime iyi;
        if (Durumu(ad) != null || !sonIyi.TryGetValue(ad, out iyi)) return "";
        double dk = Math.Floor((DateTime.Now - iyi).TotalMinutes);
        return dk < 3 ? "" : " · " + (dk < 60 ? dk + " dk" : Math.Floor(dk / 60) + " sa") + " önce";
    }

    // Okunmayan hesabın son değeri kalır; gelip geçici hatada da 10 dakika boyunca eski yüzde durur.
    HesapVerisi Sec(string ad, LimitVerisi gelen)
    {
        HesapVerisi yeni = gelen.Al(ad), eski = veri.Al(ad);
        if (yeni == null) return eski;
        if (yeni.Asil != null) sonIyi[ad] = DateTime.Now;
        DateTime iyi;
        return yeni.Hata != null && eski != null && eski.Asil != null && sonIyi.TryGetValue(ad, out iyi) && DateTime.Now - iyi < TimeSpan.FromMinutes(10) ? eski : yeni;
    }

    static LimitVerisi BetiktenOku(string betik, List<string> hesaplar)
    {
        // Deneme için: betik yerine bu dosya okunur.
        string deneme = Environment.GetEnvironmentVariable("WIDGY_LIMIT_DENEME");
        if (!string.IsNullOrEmpty(deneme)) return Coz(File.ReadAllBytes(deneme));
        var b = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + betik + "\" " + string.Join(",", hesaplar))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = Environment.SystemDirectory };
        using (var p = Process.Start(b))
        using (var bellek = new MemoryStream())
        {
            var kopya = p.StandardOutput.BaseStream.CopyToAsync(bellek);
            if (!p.WaitForExit(240000)) { p.Kill(); throw new TimeoutException(); }
            // Arkada kalan bir alt süreç çıktıyı açık tutabilir.
            if (!kopya.Wait(5000)) throw new TimeoutException();
            return Coz(bellek.ToArray());
        }
    }

    public static LimitVerisi Coz(byte[] json) { using (var s = new MemoryStream(json)) return (LimitVerisi)new DataContractJsonSerializer(typeof(LimitVerisi)).ReadObject(s); }

    // Araç yoksa bir kez onay alır; kurulum ve giriş giris.ps1'de.
    void HesapEkle(string ad)
    {
        if (girisler.ContainsKey(ad) || yeniGiris.Contains(ad)) return;
        if (veri.Al(ad).AracYok == true)
        {
            string arac = ad == "Claude" ? "Anthropic'in resmi aracı (Claude Code)" : ad == "Gemini" ? "Google'ın resmi aracı (Antigravity CLI)" : "OpenAI'ın resmi aracı (Codex CLI)";
            if (MessageBox.Show(ad + " limitini okumak için " + arac + " bu bilgisayara kurulacak. Ardından tarayıcı açılacak, hesabınla giriş yapacaksın.\n\nDevam edilsin mi?",
                ad + " hesabı ekle", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }
        try { girisler[ad] = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + System.IO.Path.Combine(klasor, "giris.ps1") + "\" " + ad) { UseShellExecute = true }); }
        catch (Exception h) { MessageBox.Show(h.Message, ad + " hesabı eklenemedi", MessageBoxButton.OK, MessageBoxImage.Error); }
        Yenile();
    }

    public static Brush Firca(string renk) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(renk)); b.Freeze(); return b; }
}
