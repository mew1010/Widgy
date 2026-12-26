using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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
using System.Windows.Shapes;
using System.Windows.Threading;
using D = System.Drawing;
using Path = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;

// Hava: boştayken iki satırlık küçük kart, fare gelince önümüzdeki saatler ve günlerle büyür.
// Bilgi Open-Meteo'dan gelir; hesap ve anahtar gerekmez. Oraya seçilen şehrin koordinatından başka bir şey gitmez.

[DataContract]
public class HavaSaatleri
{
    [DataMember(Name = "time")] public List<string> Zaman;
    [DataMember(Name = "temperature_2m")] public List<double?> Derece;
    [DataMember(Name = "weather_code")] public List<double?> Kod;
    [DataMember(Name = "is_day")] public List<double?> Gunduz;
}

[DataContract]
public class HavaGunleri
{
    [DataMember(Name = "time")] public List<string> Zaman;
    [DataMember(Name = "weather_code")] public List<double?> Kod;
    [DataMember(Name = "temperature_2m_max")] public List<double?> EnYuksek;
    [DataMember(Name = "temperature_2m_min")] public List<double?> EnDusuk;
}

[DataContract]
public class HavaSimdi
{
    [DataMember(Name = "temperature_2m")] public double? Derece;
    [DataMember(Name = "weather_code")] public double? Kod;
    [DataMember(Name = "is_day")] public double? Gunduz;
}

[DataContract]
public class HavaVerisi
{
    [DataMember(Name = "utc_offset_seconds")] public double Fark;
    [DataMember(Name = "current")] public HavaSimdi Simdi;
    [DataMember(Name = "hourly")] public HavaSaatleri Saatler;
    [DataMember(Name = "daily")] public HavaGunleri Gunler;

    // Şehrin kendi saati; bilgisayarınki farklı olabilir.
    public DateTime Saat { get { return DateTime.UtcNow.AddSeconds(Fark); } }

    public static HavaVerisi Coz(byte[] json)
    {
        using (var s = new MemoryStream(json))
        {
            var v = (HavaVerisi)new DataContractJsonSerializer(typeof(HavaVerisi)).ReadObject(s);
            if (v.Simdi == null || v.Saatler == null || v.Saatler.Zaman == null || v.Saatler.Derece == null || v.Saatler.Kod == null || v.Gunler == null || v.Gunler.Zaman == null
                || v.Gunler.Kod == null || v.Gunler.EnYuksek == null || v.Gunler.EnDusuk == null) throw new InvalidDataException("Eksik hava bilgisi");
            return v;
        }
    }

    public int SaatNo(DateTime t) { return Saatler.Zaman.IndexOf(t.ToString("yyyy-MM-dd'T'HH':00'", CultureInfo.InvariantCulture)); }
    public int GunNo(DateTime t) { return Gunler.Zaman.IndexOf(t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); }
    public static double? Al(List<double?> x, int i) { return x == null || i < 0 || i >= x.Count ? null : x[i]; }
}

[DataContract]
public class Sehir
{
    [DataMember(Name = "name")] public string Ad;
    [DataMember(Name = "latitude")] public double Enlem;
    [DataMember(Name = "longitude")] public double Boylam;
    [DataMember(Name = "admin1")] public string Il;
    [DataMember(Name = "country")] public string Ulke;
    [DataMember(Name = "feature_code")] public string Tur;

    [DataContract] public class Sonuclar { [DataMember(Name = "results")] public List<Sehir> Hepsi; }

    // Aynı adda birden çok yer olabilir.
    public string Ayrinti { get { return string.Join(", ", new[] { Il, Ulke == "Türkiye Cumhuriyeti" ? "Türkiye" : Ulke }.Where(x => !string.IsNullOrEmpty(x) && x != Ad)); } }

    public static List<Sehir> Coz(byte[] json)
    {
        using (var s = new MemoryStream(json))
        {
            var v = (Sonuclar)new DataContractJsonSerializer(typeof(Sonuclar)).ReadObject(s);
            return (v.Hepsi ?? new List<Sehir>()).Where(x => !string.IsNullOrEmpty(x.Ad) && (x.Tur ?? "").StartsWith("PPL", StringComparison.Ordinal)).ToList();
        }
    }

    public static readonly List<Sehir> Iller = (
        "Adana 37.00 35.32|Adıyaman 37.76 38.28|Afyonkarahisar 38.76 30.54|Ağrı 39.72 43.05|Aksaray 38.37 34.03|Amasya 40.65 35.83|Ankara 39.93 32.86|Antalya 36.90 30.70|Ardahan 41.11 42.70|Artvin 41.18 41.82|" +
        "Aydın 37.85 27.84|Balıkesir 39.65 27.88|Bartın 41.64 32.34|Batman 37.88 41.13|Bayburt 40.26 40.22|Bilecik 40.14 29.98|Bingöl 38.88 40.50|Bitlis 38.40 42.11|Bolu 40.74 31.61|Burdur 37.72 30.29|" +
        "Bursa 40.19 29.06|Çanakkale 40.15 26.41|Çankırı 40.60 33.62|Çorum 40.55 34.95|Denizli 37.78 29.09|Diyarbakır 37.91 40.24|Düzce 40.84 31.16|Edirne 41.68 26.56|Elazığ 38.68 39.22|Erzincan 39.75 39.49|" +
        "Erzurum 39.90 41.27|Eskişehir 39.78 30.52|Gaziantep 37.07 37.38|Giresun 40.91 38.39|Gümüşhane 40.46 39.48|Hakkâri 37.57 43.74|Hatay 36.20 36.16|Iğdır 39.92 44.04|Isparta 37.76 30.55|İstanbul 41.01 28.98|" +
        "İzmir 38.42 27.14|Kahramanmaraş 37.58 36.93|Karabük 41.20 32.63|Karaman 37.18 33.22|Kars 40.60 43.10|Kastamonu 41.38 33.78|Kayseri 38.73 35.48|Kırıkkale 39.85 33.51|Kırklareli 41.74 27.22|Kırşehir 39.15 34.16|" +
        "Kilis 36.72 37.12|Kocaeli 40.77 29.92|Konya 37.87 32.48|Kütahya 39.42 29.98|Malatya 38.35 38.31|Manisa 38.61 27.43|Mardin 37.31 40.74|Mersin 36.80 34.63|Muğla 37.22 28.36|Muş 38.74 41.49|" +
        "Nevşehir 38.62 34.71|Niğde 37.97 34.68|Ordu 40.98 37.88|Osmaniye 37.07 36.25|Rize 41.02 40.52|Sakarya 40.77 30.40|Samsun 41.29 36.33|Siirt 37.93 41.94|Sinop 42.03 35.15|Sivas 39.75 37.02|" +
        "Şanlıurfa 37.16 38.79|Şırnak 37.52 42.46|Tekirdağ 40.98 27.51|Tokat 40.31 36.55|Trabzon 41.00 39.72|Tunceli 39.11 39.55|Uşak 38.68 29.41|Van 38.49 43.38|Yalova 40.65 29.27|Yozgat 39.82 34.81|Zonguldak 41.45 31.79")
        .Split('|').Select(x => x.Split(' ')).Select(x => new Sehir { Ad = x[0], Enlem = Hava.Oku(x[1]), Boylam = Hava.Oku(x[2]) }).ToList();

    // "B" yazınca B ile başlayan iller; "ist" İstanbul'u, "igdir" Iğdır'ı bulur.
    public static List<Sehir> Ara(string q) { return Iller.Where(x => q == "" || Not.Yeri(x.Ad, q) == 0).ToList(); }

    // En yakın il merkezi; 150 km'den uzaksa (yurt dışı) null.
    public static Sehir Yakin(double enlem, double boylam)
    {
        Func<Sehir, double> uzak = x =>
        {
            double dy = (x.Enlem - enlem) * 111, dx = (x.Boylam - boylam) * 111 * Math.Cos(enlem * Math.PI / 180);
            return Math.Sqrt(dx * dx + dy * dy);
        };
        var en = Iller.OrderBy(uzak).First();
        return uzak(en) <= 150 ? en : null;
    }
}

public static class Hava
{
    public enum Gok { Acik, Parcali, Bulut, Sis, Yagmur, Kar, Firtina }

    public static double Oku(string s) { return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture); }
    static string Yaz(double d) { return d.ToString("0.####", CultureInfo.InvariantCulture); }

    // Dünya Meteoroloji Örgütü'nün hava kodları.
    public static Gok Tur(double kod)
    {
        return kod < 1 ? Gok.Acik : kod < 3 ? Gok.Parcali : kod < 45 ? Gok.Bulut : kod < 51 ? Gok.Sis : kod >= 95 ? Gok.Firtina
            : kod >= 71 && kod <= 77 || kod == 85 || kod == 86 ? Gok.Kar : Gok.Yagmur;
    }

    public static string Adi(double kod)
    {
        switch ((int)kod)
        {
            case 0: return "Açık";
            case 1: return "Az bulutlu";
            case 2: return "Parçalı bulutlu";
            case 3: return "Bulutlu";
            case 61: case 80: return "Hafif yağmurlu";
            case 65: case 82: return "Kuvvetli yağmur";
        }
        var t = Tur(kod);
        return t == Gok.Sis ? "Sisli" : t == Gok.Kar ? "Karlı" : t == Gok.Firtina ? "Gök gürültülü" : t == Gok.Bulut ? "Bulutlu" : kod < 60 ? "Çiseliyor" : "Yağmurlu";
    }

    static string Yagis(double? kod)
    {
        if (kod == null) return null;
        var t = Tur(kod.Value);
        return t == Gok.Kar ? "kar" : t == Gok.Yagmur || t == Gok.Firtina ? "yağmur" : null;
    }

    static readonly string[] ek = "da de de te te te da de de da da de de te te te da de de da de de de te".Split(' ');
    public static string Saatte(DateTime t) { return t.ToString("HH'.00'", CultureInfo.InvariantCulture) + "'" + ek[t.Hour]; }

    // Önümüzdeki 12 saatte yağış başlıyor ya da diniyorsa söyler, yoksa null. kisa: büyük kartın dar sütunu için.
    public static string Haber(HavaVerisi v, DateTime simdi, double? kod, bool kisa)
    {
        string yagan = Yagis(kod);
        for (int i = 1; i <= 12; i++)
        {
            var t = simdi.AddHours(i);
            var k = HavaVerisi.Al(v.Saatler.Kod, v.SaatNo(t));
            if (k == null) break;
            string y = Yagis(k);
            if (yagan == null && y != null) return Saatte(t) + " " + y + (kisa ? "" : " başlıyor");
            if (yagan != null && y == null) return Saatte(t) + (kisa ? " diniyor" : " " + yagan + " diniyor");
        }
        return yagan == null ? null : (yagan == "kar" ? "Kar" : "Yağmur") + " sürüyor";
    }

    // ---- İnternet ----

    static byte[] Indir(string adres)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        using (var w = new WebClient()) return w.DownloadData(adres);
    }

    public static HavaVerisi Cek(Sehir s)
    {
        string deneme = Environment.GetEnvironmentVariable("WIDGY_HAVA_DENEME"); // yalnız deneme için: internet yerine bu dosya
        return HavaVerisi.Coz(!string.IsNullOrEmpty(deneme) ? File.ReadAllBytes(deneme) : Indir("https://api.open-meteo.com/v1/forecast?latitude=" + Yaz(s.Enlem) + "&longitude=" + Yaz(s.Boylam) +
            "&current=temperature_2m,weather_code,is_day&hourly=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=7"));
    }

    public static List<Sehir> SehirAra(string q)
    {
        return Sehir.Coz(Indir("https://geocoding-api.open-meteo.com/v1/search?count=10&language=tr&format=json&name=" + Uri.EscapeDataString(q)));
    }

    // Windows'un konumundan en yakın il; konum kapalıysa ya da bulunamazsa null.
    public static async Task<Sehir> Konum()
    {
        try
        {
            var is_ = MuzikWidget.Bekle(new Windows.Devices.Geolocation.Geolocator().GetGeopositionAsync(TimeSpan.FromHours(1), TimeSpan.FromSeconds(20)));
            if (await Task.WhenAny(is_, Task.Delay(30000)) != is_) return null;
            var p = (await is_).Coordinate.Point.Position;
            return Sehir.Yakin(p.Latitude, p.Longitude);
        }
        catch (Exception) { return null; }
    }

    // ---- Simgeler (24x24) ----

    static Path Sekil(string veri, string dolgu, string cizgi = null, double kalin = 0)
    {
        var p = new Path { Data = Geometry.Parse(veri) };
        if (dolgu != null) p.Fill = LimitWidget.Firca(dolgu);
        if (cizgi != null) { p.Stroke = LimitWidget.Firca(cizgi); p.StrokeThickness = kalin; p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; }
        return p;
    }

    static Path Bulut(double x, double y, double olcek)
    {
        var p = Sekil("M7,18H17.5A4,4 0 0 0 17.9,10A6,6 0 0 0 6.4,9.2A4.4,4.4 0 0 0 7,18Z", "#E6EBF1");
        p.RenderTransform = new MatrixTransform(olcek, 0, 0, olcek, x, y);
        return p;
    }

    static void Gunes(Canvas c, double x, double y, double r)
    {
        c.Children.Add(new Path { Data = new EllipseGeometry(new Point(x, y), r, r), Fill = LimitWidget.Firca("#FFC447") });
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, k = Math.Cos(a), s = Math.Sin(a);
            c.Children.Add(new Path { Data = new LineGeometry(new Point(x + k * (r + 2), y + s * (r + 2)), new Point(x + k * (r + 4), y + s * (r + 4))), Stroke = LimitWidget.Firca("#FFC447"), StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
    }

    public static FrameworkElement Resim(double? kod, bool gece, double boy)
    {
        var c = new Canvas { Width = 24, Height = 24 };
        var t = kod == null ? Gok.Bulut : Tur(kod.Value);
        const string ay = "M14.5,3.2A9,9 0 1 0 21,14.6A7.4,7.4 0 0 1 14.5,3.2Z";
        if (t == Gok.Acik) { if (gece) c.Children.Add(Sekil(ay, "#F3E3B0")); else Gunes(c, 12, 12, 5); }
        else if (t == Gok.Parcali)
        {
            if (gece) { var a = Sekil(ay, "#F3E3B0"); a.RenderTransform = new MatrixTransform(0.6, 0, 0, 0.6, 1, 1); c.Children.Add(a); } else Gunes(c, 9, 8.5, 3.6);
            c.Children.Add(Bulut(3, 4, 0.85));
        }
        else
        {
            c.Children.Add(Bulut(0, t == Gok.Bulut ? -1 : -4, 1));
            if (t == Gok.Yagmur) c.Children.Add(Sekil("M8,16.5L6.5,21 M12.5,16.5L11,21 M17,16.5L15.5,21", null, "#5FB0FF", 1.8));
            if (t == Gok.Kar) c.Children.Add(Sekil("M7.5,17.2V17.3 M12,17.2V17.3 M16.5,17.2V17.3 M9.7,21V21.1 M14.3,21V21.1", null, "#BFE0FF", 2.4));
            if (t == Gok.Sis) c.Children.Add(Sekil("M5.5,17.5H18.5 M8,21H16", null, "#AEB6C0", 1.8));
            if (t == Gok.Firtina) c.Children.Add(Sekil("M13.2,12.5L8.8,18.6H12L10.6,23.4L15.8,16.8H12.6L14.6,12.5Z", "#FFC447"));
        }
        return new Viewbox { Width = boy, Height = boy, Child = c };
    }

    public static FrameworkElement Konumluk(double boy, Brush renk)
    {
        return new Viewbox { Width = boy, Height = boy, Child = new Canvas { Width = 24, Height = 24, Children = { new Path { Data = Geometry.Parse("F0 M12,1A8,8 0 0 0 4,9C4,15 12,23 12,23C12,23 20,15 20,9A8,8 0 0 0 12,1Z M12,6A3,3 0 1 1 12,12A3,3 0 1 1 12,6Z"), Fill = renk } } } };
    }
}

public class HavaWidget : Window, IMiknatisli
{
    static readonly double[] boylar = { 0.85, 1, 1.25 };
    static readonly Brush beyaz = Brushes.White, soluk = LimitWidget.Firca("#B2B2B8"), mavi = LimitWidget.Firca("#7CC0FF");
    static readonly CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");

    readonly Uygulama app;
    readonly string ayarDosyasi;
    // Pencere hep büyük halin boyundadır; kart içinde, küçük kartın durduğu köşeden büyür. Boş yer saydamdır, tıklamayı geçirir.
    readonly Grid kok = new Grid { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
    readonly Border kart = new Border { CornerRadius = new CornerRadius(14), Background = LimitWidget.Firca("#BF000000") };
    readonly Canvas ic = new Canvas { ClipToBounds = true };
    FrameworkElement buyuk, kucuk;
    Size kucukBoyut;
    readonly DispatcherTimer saat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }, ayrilma = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };

    // Ayarlar. Yer küçük kartın sol üst köşesidir; boşsa ekranın sağ altı.
    double? sol, ust;
    int boy = 1;
    bool ustte, oto = true;
    Sehir sehir = Sehir.Iller.First(x => x.Ad == "Mersin");

    HavaVerisi veri;
    DateTime okundu, sonraki; // UTC
    bool okunuyor, kapandi, acik, sagda, altta;
    int sira, konumSira, dakika = -1; // sira: şehir değişince eski okuma yazılmaz
    ContextMenu menu;
    SehirPenceresi secim;

    public HavaWidget(Uygulama app, string ayarDosyasi)
    {
        this.app = app;
        this.ayarDosyasi = ayarDosyasi;
        AyarOku();
        Title = "Hava";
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
        LimitWidget.MasayaBagla(this);
        kart.Child = ic;
        kok.Children.Add(kart);
        Content = kok;

        MouseEnter += (s, e) => { ayrilma.Stop(); Ac(true); };
        MouseLeave += (s, e) => { ayrilma.Stop(); ayrilma.Start(); };
        ayrilma.Tick += (s, e) =>
        {
            if (IsMouseOver || Miknatis.Suruluyor || menu != null || secim != null) return; // kapanınca bir sonraki vuruşta toplanır
            ayrilma.Stop();
            Ac(false);
        };
        MouseLeftButtonDown += (s, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            if (Miknatis.Surukle(this, acik ? new Rect(Left, Top, Width, Height) : Cerceve) && acik) { Yonel(); Tasindi(); }
            if (!IsMouseOver) ayrilma.Start();
        };
        MouseRightButtonUp += (s, e) => MenuAc(null);
        SourceInitialized += (s, e) => { Doldur(); Seviye(); };
        saat.Tick += (s, e) => Saat();
        Closed += (s, e) => { kapandi = true; saat.Stop(); ayrilma.Stop(); if (secim != null) secim.Kapat(); };
        saat.Start();
        Oku();
        if (oto) KonumBul(false);
    }

    // ---- Yer ----

    double Olcek { get { return boylar[boy]; } }

    // Mıknatıs küçük karta göredir: kart fare gidince ona döner.
    public Rect Cerceve
    {
        get
        {
            double en = kucukBoyut.Width * Olcek, b = kucukBoyut.Height * Olcek;
            if (en == 0) return Rect.Empty;
            return new Rect(Left + (sagda ? Width - en : 0), Top + (altta ? Height - b : 0), en, b);
        }
    }
    public bool Tasinir { get { return true; } }
    public void Tasindi() { var c = Cerceve; sol = c.Left; ust = c.Top; AyarYaz(); if (!acik) Yerlestir(); }

    string ekranlar; // kart yerleştirilirken takılı olan ekranlar

    // Küçük kart bırakıldığı yerde durur (ekran çıkarıldıysa kalan ekranın içinde); büyüğün sığdığı yöne açılır.
    void Yerlestir()
    {
        var kaynak = PresentationSource.FromVisual(this);
        if (kaynak == null || buyuk == null) return;
        ekranlar = Uygulama.Ekranlar();
        double o = Olcek, en = kucukBoyut.Width * o, b = kucukBoyut.Height * o, dip = kaynak.CompositionTarget.TransformFromDevice.M11;
        var ana = SystemParameters.WorkArea;
        double x = sol ?? ana.Right - en - 24, y = ust ?? ana.Bottom - b - 24;
        var e = WF.Screen.FromRectangle(new D.Rectangle((int)(x / dip), (int)(y / dip), (int)(en / dip), (int)(b / dip))).WorkingArea;
        x = Math.Max(e.Left * dip, Math.Min(x, e.Right * dip - en));
        y = Math.Max(e.Top * dip, Math.Min(y, e.Bottom * dip - b));
        if (x != sol || y != ust)
        {
            var bos = Miknatis.BosYer(this, new Rect(x, y, en, b), new Rect(e.Left * dip, e.Top * dip, e.Width * dip, e.Height * dip));
            x = bos.X;
            y = bos.Y;
        }
        var boyut = LimitWidget.Olc(buyuk); // her içerikte aynıdır
        kok.LayoutTransform = new ScaleTransform(o, o);
        kok.Width = boyut.Width;
        kok.Height = boyut.Height;
        Width = boyut.Width * o;
        Height = boyut.Height * o;
        sagda = x + Width > e.Right * dip;
        altta = y + Height > e.Bottom * dip;
        Left = sagda ? x + en - Width : x;
        Top = altta ? y + b - Height : y;
        Hizala();
    }

    // Büyükken bırakıldı: küçük kart, bitiştiği widget'a, yoksa ekranın kenarına en yakın köşede kalır.
    void Yonel()
    {
        double dip = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.M11;
        var a = new Rect(Left, Top, Width, Height);
        var e = WF.Screen.FromRectangle(new D.Rectangle((int)(a.X / dip), (int)(a.Y / dip), (int)(a.Width / dip), (int)(a.Height / dip))).WorkingArea;
        var k = Miknatis.Komsu(this, a);
        var b = k.IsEmpty ? new Rect(e.X * dip, e.Y * dip, e.Width * dip, e.Height * dip) : k;
        sagda = Math.Abs(b.Right - a.Right) < Math.Abs(b.Left - a.Left);
        altta = Math.Abs(b.Bottom - a.Bottom) < Math.Abs(b.Top - a.Top);
        if (!k.IsEmpty)
        {
            const double pay = 2;
            if (k.Left >= a.Right - pay) sagda = true; else if (k.Right <= a.Left + pay) sagda = false;
            else altta = k.Top >= a.Bottom - pay;
        }
        Hizala();
    }

    // İçerik, kartın büyürken yerinden oynamayan köşesine bağlıdır.
    void Hizala()
    {
        kart.HorizontalAlignment = sagda ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        kart.VerticalAlignment = altta ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        foreach (var p in new[] { buyuk, kucuk })
        {
            Canvas.SetLeft(p, sagda ? double.NaN : 0);
            Canvas.SetRight(p, sagda ? 0 : double.NaN);
            Canvas.SetTop(p, altta ? double.NaN : 0);
            Canvas.SetBottom(p, altta ? 0 : double.NaN);
        }
    }

    // Büyürken öteki pencerelerin önüne gelir; fare gidince, hep üstte değilse, en arkaya döner.
    void Seviye()
    {
        Topmost = ustte || acik;
        LimitWidget.Sirala(this);
    }

    void Ac(bool ac)
    {
        if (acik == ac) return;
        acik = ac;
        Seviye();
        Boyutla(true);
    }

    // Kartı istenen hale getirir; canli: büyüyüp küçülerek.
    void Boyutla(bool canli)
    {
        canli &= SystemParameters.ClientAreaAnimation;
        var hedef = LimitWidget.Olc(acik ? buyuk : kucuk);
        buyuk.IsHitTestVisible = acik;
        kucuk.IsHitTestVisible = !acik;
        double en = kart.ActualWidth, b = kart.ActualHeight;
        foreach (var d in new[] { WidthProperty, HeightProperty }) kart.BeginAnimation(d, null);
        kart.Width = hedef.Width;
        kart.Height = hedef.Height;
        foreach (var x in new[] { buyuk, kucuk })
        {
            bool gorunur = (x == buyuk) == acik;
            x.BeginAnimation(OpacityProperty, canli ? LimitWidget.Gecis(gorunur ? 0 : 1, gorunur ? 1 : 0, gorunur ? 220 : 110) : null);
            x.Opacity = gorunur ? 1 : 0;
        }
        if (!canli) { if (!acik) Yerlestir(); return; }
        kart.BeginAnimation(WidthProperty, LimitWidget.Gecis(en, hedef.Width, 220));
        var son = LimitWidget.Gecis(b, hedef.Height, 220);
        // Büyükken sürüklendiyse açılacağı yön ancak toplanınca değişir, kart farenin altından kaçmaz.
        son.Completed += (s, e) => { if (!acik && !Miknatis.Suruluyor && !kapandi) Yerlestir(); };
        kart.BeginAnimation(HeightProperty, son);
    }

    // ---- Ayarlar ----

    // Satırlar: sol, üst, boy, hep üstte, konum otomatik, şehir, enlem, boylam.
    void AyarOku()
    {
        string[] a = { };
        try { a = File.ReadAllLines(ayarDosyasi); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        if (a.Length < 8) return;
        double x, y;
        int n;
        if (Sayi(a[0], out x) && Sayi(a[1], out y)) { sol = x; ust = y; }
        if (int.TryParse(a[2], out n) && n >= 0 && n < boylar.Length) boy = n;
        ustte = a[3] == "1";
        oto = a[4] != "0";
        if (a[5] != "" && Sayi(a[6], out x) && Sayi(a[7], out y)) sehir = new Sehir { Ad = a[5], Enlem = x, Boylam = y };
    }

    static bool Sayi(string s, out double d) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d); }
    static string Yaz(double? d) { return d == null ? "" : d.Value.ToString(CultureInfo.InvariantCulture); }

    void AyarYaz()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ayarDosyasi));
            File.WriteAllLines(ayarDosyasi, new[] { Yaz(sol), Yaz(ust), boy.ToString(), ustte ? "1" : "0", oto ? "1" : "0", sehir.Ad, Yaz(sehir.Enlem), Yaz(sehir.Boylam) });
        }
        catch (Exception) { } // Yazılamazsa ayar bu açılışta yine geçerlidir.
    }

    void MenuAc(UIElement yer)
    {
        menu = new ContextMenu { PlacementTarget = yer ?? this, Placement = yer == null ? PlacementMode.MousePoint : PlacementMode.Bottom };
        menu.Items.Add(NotPenceresi.Oge("Şehir…", () => Dispatcher.BeginInvoke(new Action(SehirAc), DispatcherPriority.ContextIdle)));
        var b = NotPenceresi.Oge("Boyut", null);
        string[] adlar = { "Küçük", "Normal", "Büyük" };
        for (int i = 0; i < adlar.Length; i++) { int no = i; b.Items.Add(NotPenceresi.Oge(adlar[i], () => { boy = no; AyarYaz(); Yerlestir(); }, i == boy)); }
        menu.Items.Add(b);
        menu.Items.Add(NotPenceresi.Oge("Hep üstte", () => { ustte = !ustte; AyarYaz(); Seviye(); }, ustte));
        menu.Items.Add(new Separator());
        menu.Items.Add(NotPenceresi.Oge("Widget seç…", app.SecimAc));
        menu.Items.Add(NotPenceresi.Oge("Hava'yı kapat", () => app.Sec(app.Widgetlar.First(w => w.Kod == "hava"), false)));
        menu.Closed += (s, e) => { menu = null; if (!kapandi) ayrilma.Start(); };
        menu.IsOpen = true;
    }

    // ---- Şehir ----

    void SehirAc()
    {
        if (secim != null || kapandi) return;
        Ac(true);
        var c = new Rect(Left, Top, Width, Height);
        secim = new SehirPenceresi(oto, SehirSec, () => { oto = true; AyarYaz(); KonumBul(true); });
        secim.Closed += (s, e) => { secim = null; if (!kapandi) ayrilma.Start(); };
        secim.Yaklas(c, PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.M11);
        secim.Show();
        secim.Activate();
    }

    void SehirSec(Sehir s)
    {
        oto = false;
        konumSira++;
        SehirYaz(s);
    }

    void SehirYaz(Sehir s)
    {
        bool ayni = s.Ad == sehir.Ad && s.Enlem == sehir.Enlem && s.Boylam == sehir.Boylam;
        sehir = s;
        AyarYaz();
        if (ayni) return;
        veri = null;
        Oku();
    }

    async void KonumBul(bool elle)
    {
        int bu = ++konumSira;
        var s = await Hava.Konum();
        if (kapandi || !oto || bu != konumSira) return;
        if (s != null) SehirYaz(s);
        else if (elle) app.Balon(10000, "Konum bulunamadı", "Windows'ta konum kapalı olabilir. Şehri listeden elle seçebilirsin.", WF.ToolTipIcon.Info);
    }

    // ---- Okuma ----

    void Saat()
    {
        LimitWidget.MasayaBagla(this);
        // Bilgisayar açılırken ikinci ekran sonradan gelebilir: kart o zaman kendi yerine döner.
        if (!acik && !Miknatis.Suruluyor && ekranlar != Uygulama.Ekranlar()) Yerlestir();
        // Hep üstteyken oyun ve videonun üstünde durmasın.
        bool gizle = ustte && SagTik.OndekiTamEkran(this);
        if (gizle == IsVisible) { if (gizle) { Hide(); Ac(false); } else { Show(); Seviye(); } }
        if (!okunuyor && DateTime.UtcNow >= sonraki) Oku();
        // Saatler ilerlesin.
        else if (dakika != DateTime.Now.Minute) Doldur();
    }

    async void Oku()
    {
        int bu = ++sira;
        okunuyor = true;
        var yer = sehir;
        if (veri == null) Doldur();
        HavaVerisi gelen = null;
        try { gelen = await Task.Run(() => Hava.Cek(yer)); }
        catch (Exception) { } // Önceki bilgi kalır, bir dakika sonra yine denenir.
        if (kapandi || bu != sira) return;
        okunuyor = false;
        if (gelen != null) { veri = gelen; okundu = DateTime.UtcNow; }
        sonraki = DateTime.UtcNow.AddMinutes(gelen != null ? 30 : 1);
        Doldur();
    }

    // ---- İçerik ----

    static string Derece(double? d) { return (d == null ? "–" : ((int)Math.Round(d.Value)).ToString()) + "°"; }

    // Büyük yazının yanında, aynı alt çizgide küçük gri en düşük sıcaklık.
    static TextBlock Ikili(double? buyuk, double punto, double? kucuk, double kucukPunto)
    {
        var t = new TextBlock();
        t.Inlines.Add(new Run(Derece(buyuk)) { FontSize = punto, FontWeight = FontWeights.SemiBold });
        if (kucuk != null) t.Inlines.Add(new Run(" " + Derece(kucuk)) { FontSize = kucukPunto, Foreground = soluk });
        return t;
    }

    static T Koy<T>(T x, double sol, double ust, double sag, double alt) where T : FrameworkElement { x.Margin = new Thickness(sol, ust, sag, alt); return x; }

    void Doldur()
    {
        if (PresentationSource.FromVisual(this) == null) return;
        if (Miknatis.Suruluyor || menu != null) { dakika = -1; return; } // bitince Saat doldurur
        dakika = DateTime.Now.Minute;
        var simdi = veri == null ? DateTime.Now : veri.Saat;
        double? derece = null, kod = null, enDusuk = null;
        bool gece = false;
        string haber = null, kisa = null;
        if (veri != null)
        {
            // Bilgi eskidiyse şimdiki hava tahminden okunur.
            int no = veri.SaatNo(simdi);
            bool eski = DateTime.UtcNow - okundu > TimeSpan.FromHours(1) && HavaVerisi.Al(veri.Saatler.Derece, no) != null;
            derece = eski ? HavaVerisi.Al(veri.Saatler.Derece, no) : veri.Simdi.Derece;
            kod = eski ? HavaVerisi.Al(veri.Saatler.Kod, no) : veri.Simdi.Kod;
            gece = (eski ? HavaVerisi.Al(veri.Saatler.Gunduz, no) : veri.Simdi.Gunduz) == 0;
            enDusuk = HavaVerisi.Al(veri.Gunler.EnDusuk, veri.GunNo(simdi));
            haber = Hava.Haber(veri, simdi, kod, false);
            kisa = Hava.Haber(veri, simdi, kod, true);
        }
        else haber = kisa = okunuyor ? "Okunuyor…" : "Hava okunamadı";
        kucuk = KucukKur(derece, kod, gece, enDusuk, haber);
        buyuk = BuyukKur(derece, kod, gece, kisa, simdi);
        kucukBoyut = LimitWidget.Olc(kucuk);
        ic.Children.Clear();
        ic.Children.Add(buyuk);
        ic.Children.Add(kucuk);
        // Büyükken sürüklenmiş olabilir; yeri toplanınca hesaplanır.
        if (acik) Hizala(); else Yerlestir();
        Boyutla(false);
        AutomationProperties.SetName(this, "Hava");
        AutomationProperties.SetHelpText(this, sehir.Ad + " " + Derece(derece) + (haber == null ? "" : ", " + haber));
    }

    // Boyu yalnız şehre göre değişir: içeriği değişince yanındaki widget'a binmesin, ondan kopmasın.
    FrameworkElement KucukKur(double? derece, double? kod, bool gece, double? enDusuk, string haber)
    {
        var ust = new DockPanel { Height = 26 };
        ust.Children.Add(Koy(Hava.Resim(kod, gece, 26), 0, 0, 8, 0));
        var d = Ikili(derece, 18, enDusuk, 11.5);
        d.VerticalAlignment = VerticalAlignment.Center;
        ust.Children.Add(d);
        ust.Children.Add(Koy(Hava.Konumluk(12, soluk), 10, 1, 4, 0));
        var ad = LimitWidget.Yazi(sehir.Ad, 14, beyaz);
        ad.VerticalAlignment = VerticalAlignment.Center;
        ad.MaxWidth = 130;
        ust.Children.Add(ad);
        var p = new StackPanel { MinWidth = Math.Max(146, LimitWidget.Olc(ad).Width + 108), Margin = new Thickness(11, 8, 14, 8) };
        p.Children.Add(ust);
        p.Children.Add(Koy(LimitWidget.Yazi(haber ?? (kod == null ? " " : Hava.Adi(kod.Value)), 12.5, veri == null || haber == null ? soluk : mavi), 3, 3, 0, 0));
        return p;
    }

    FrameworkElement BuyukKur(double? derece, double? kod, bool gece, string haber, DateTime simdi)
    {
        var p = new StackPanel { Width = 280, Margin = new Thickness(16, 9, 16, 14) };

        // Üst satır: şehir ve çark.
        var ust = new DockPanel { Height = 26, Margin = new Thickness(-6, 0, -5, 3) };
        Button disli = null;
        disli = LimitWidget.Dugme(Simge.Cark(15), Brushes.Transparent, () => MenuAc(disli));
        disli.Padding = new Thickness(5);
        disli.ToolTip = "Ayarlar";
        AutomationProperties.SetName(disli, "Ayarlar");
        DockPanel.SetDock(disli, Dock.Right);
        ust.Children.Add(disli);
        var yer = new StackPanel { Orientation = Orientation.Horizontal };
        yer.Children.Add(Koy(Hava.Konumluk(12, soluk), 0, 0, 5, 0));
        var ad = LimitWidget.Yazi(sehir.Ad, 13, beyaz);
        ad.MaxWidth = 150;
        yer.Children.Add(ad);
        yer.Children.Add(new Path { Data = Geometry.Parse("M0,0L3.5,3.5L7,0"), Stroke = soluk, StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 2, 0, 0) });
        var sec = LimitWidget.Dugme(yer, Brushes.Transparent, SehirAc);
        sec.Padding = new Thickness(6, 3, 6, 4);
        sec.ToolTip = "Şehri değiştir";
        AutomationProperties.SetName(sec, "Şehir: " + sehir.Ad);
        ust.Children.Add(sec);
        double yas = veri == null ? 0 : (DateTime.UtcNow - okundu).TotalMinutes;
        var eski = LimitWidget.Yazi(yas < 45 ? "" : yas < 120 ? (int)yas + " dk önce" : (int)(yas / 60) + " sa önce", 11, soluk);
        eski.VerticalAlignment = VerticalAlignment.Center;
        eski.HorizontalAlignment = HorizontalAlignment.Right;
        ust.Children.Add(Koy(eski, 0, 0, 4, 0));
        p.Children.Add(ust);

        // Şimdiki hava, sağında önümüzdeki dört saat.
        var orta = new Grid { Height = 90 };
        var s = new StackPanel { Width = 134, HorizontalAlignment = HorizontalAlignment.Left };
        var derecesi = new StackPanel { Orientation = Orientation.Horizontal, Height = 47 };
        derecesi.Children.Add(Koy(Hava.Resim(kod, gece, 44), 0, 0, 9, 0));
        var d = LimitWidget.Yazi(Derece(derece), 34, beyaz, true);
        d.VerticalAlignment = VerticalAlignment.Center;
        derecesi.Children.Add(Koy(d, 0, -4, 0, 0));
        s.Children.Add(derecesi);
        var hal = LimitWidget.Yazi(kod == null ? "" : Hava.Adi(kod.Value), 13, beyaz);
        hal.FontWeight = FontWeights.Medium;
        s.Children.Add(Koy(hal, 0, 3, 0, 0));
        if (haber != null) s.Children.Add(Koy(LimitWidget.Yazi(haber, 12.5, veri == null ? soluk : mavi), 0, 2, 0, 0));
        orta.Children.Add(s);
        if (veri != null) orta.Children.Add(CizgiKur(simdi));
        p.Children.Add(orta);
        p.Children.Add(new Border { Height = 1, Background = LimitWidget.Firca("#20FFFFFF"), Margin = new Thickness(0, 9, 0, 8) });

        // Yarından başlayan beş gün.
        var gunler = new UniformGrid { Columns = 5, Height = 68 };
        for (int i = 1; i <= 5; i++)
        {
            var gun = simdi.Date.AddDays(i);
            int no = veri == null ? -1 : veri.GunNo(gun);
            var k = new StackPanel();
            var t = LimitWidget.Yazi(i == 1 ? "Yarın" : gun.ToString("ddd", tr), 12, soluk);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            k.Children.Add(t);
            double? hava = veri == null ? null : HavaVerisi.Al(veri.Gunler.Kod, no);
            var r = Koy(Hava.Resim(hava, false, 28), 0, 3, 0, 1);
            if (hava == null) r.Opacity = 0.25;
            else k.ToolTip = gun.ToString("d MMMM dddd", tr) + ": " + Hava.Adi(hava.Value).ToLower(tr);
            k.Children.Add(r);
            var iki = Ikili(veri == null ? null : HavaVerisi.Al(veri.Gunler.EnYuksek, no), 14, veri == null ? null : HavaVerisi.Al(veri.Gunler.EnDusuk, no), 11.5);
            iki.HorizontalAlignment = HorizontalAlignment.Center;
            k.Children.Add(iki);
            gunler.Children.Add(k);
        }
        p.Children.Add(gunler);
        return p;
    }

    // Dört saat: üstte simge ve derece, altında sıcaklığa göre inip çıkan çizgi. Yağışlı saatin noktası mavidir.
    FrameworkElement CizgiKur(DateTime simdi)
    {
        const double aralik = 37;
        var c = new Canvas { Width = 148, Height = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, -4, 0) };
        var saatler = Enumerable.Range(1, 4).Select(i => simdi.AddHours(i)).ToList();
        var dereceler = saatler.Select(t => HavaVerisi.Al(veri.Saatler.Derece, veri.SaatNo(t))).ToList();
        if (dereceler.Any(x => x == null)) return c; // Bilgi çok eski.
        double enCok = dereceler.Max().Value, fark = Math.Max(3, enCok - dereceler.Min().Value);
        var noktalar = dereceler.Select((x, i) => new Point(aralik * (i + 0.5), 47 + 14 * (enCok - x.Value) / fark)).ToList();
        c.Children.Add(new Polyline { Points = new PointCollection(noktalar), Stroke = LimitWidget.Firca("#55FFFFFF"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round });
        for (int i = 0; i < 4; i++)
        {
            int no = veri.SaatNo(saatler[i]);
            var kod = HavaVerisi.Al(veri.Saatler.Kod, no);
            var n = noktalar[i];
            bool yagis = kod != null && Hava.Tur(kod.Value) >= Hava.Gok.Yagmur;
            var nokta = new Ellipse { Width = 7, Height = 7, Fill = yagis ? LimitWidget.Firca("#5FB0FF") : LimitWidget.Firca("#E6EBF1") };
            Canvas.SetLeft(nokta, n.X - 3.5); Canvas.SetTop(nokta, n.Y - 3.5); c.Children.Add(nokta);
            var r = Hava.Resim(kod, HavaVerisi.Al(veri.Saatler.Gunduz, no) == 0, 20);
            Canvas.SetLeft(r, n.X - 10); Canvas.SetTop(r, n.Y - 43); c.Children.Add(r);
            Ortala(c, LimitWidget.Yazi(Derece(dereceler[i]), 12.5, beyaz), n.X, n.Y - 23, aralik);
            Ortala(c, LimitWidget.Yazi(saatler[i].ToString("HH'.00'"), 11, soluk), n.X, 74, aralik);
        }
        return c;
    }

    static void Ortala(Canvas c, TextBlock t, double x, double y, double en)
    {
        t.Width = en;
        t.TextAlignment = TextAlignment.Center;
        Canvas.SetLeft(t, x - en / 2);
        Canvas.SetTop(t, y);
        c.Children.Add(t);
    }
}

// Şehir kutusu: yazdıkça iller süzülür, üç harften sonra ilçeler ve yurt dışı da internetten eklenir.
public class SehirPenceresi : Window
{
    readonly TextBox kutu;
    readonly ListBox liste;
    readonly Action<Sehir> sec;
    readonly DispatcherTimer bekle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
    bool kapaniyor;

    public SehirPenceresi(bool oto, Action<Sehir> sec, Action konum)
    {
        this.sec = sec;
        Title = "Şehir seç";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Width = 240;
        Height = 300;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        var kok = (FrameworkElement)XamlReader.Parse(govde);
        kutu = (TextBox)kok.FindName("kutu");
        liste = (ListBox)kok.FindName("liste");
        var bul = (Button)kok.FindName("konum");
        var yazi = new StackPanel { Orientation = Orientation.Horizontal };
        yazi.Children.Add(Hava.Konumluk(12, bul.Foreground));
        yazi.Children.Add(new TextBlock { Text = oto ? "Konumumu bul (açık)" : "Konumumu bul", Margin = new Thickness(7, 0, 0, 0) });
        bul.Content = yazi;
        AutomationProperties.SetName(bul, "Konumumu bul");
        bul.Click += (s, e) => { Kapat(); konum(); };
        Content = kok;
        kutu.TextChanged += (s, e) => { Suz(); bekle.Stop(); if (kutu.Text.Trim().Length >= 3) bekle.Start(); };
        bekle.Tick += (s, e) => { bekle.Stop(); InternettenAra(kutu.Text.Trim()); };
        PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) Kapat();
            else if (e.Key == Key.Enter && !bul.IsKeyboardFocused) Al(liste.SelectedItem as ListBoxItem);
            else if ((e.Key == Key.Down || e.Key == Key.Up) && liste.Items.Count > 0)
            {
                liste.SelectedIndex = Math.Max(0, Math.Min(liste.Items.Count - 1, liste.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                liste.ScrollIntoView(liste.SelectedItem);
            }
            else return;
            e.Handled = true;
        };
        Loaded += (s, e) => kutu.Focus();
        Deactivated += (s, e) => Kapat();
        Closing += (s, e) => { kapaniyor = true; bekle.Stop(); };
        Suz();
    }

    public void Kapat() { if (!kapaniyor) Close(); }

    // Kartın yanına, sığmazsa öteki yanına.
    public void Yaklas(Rect k, double dip)
    {
        var e = WF.Screen.FromRectangle(new D.Rectangle((int)(k.X / dip), (int)(k.Y / dip), (int)(k.Width / dip), (int)(k.Height / dip))).WorkingArea;
        Left = Math.Max(e.Left * dip, k.Right + 8 + Width <= e.Right * dip ? k.Right + 8 : k.Left - 8 - Width);
        Top = Math.Max(e.Top * dip, Math.Min(k.Top, e.Bottom * dip - Height));
    }

    void Al(ListBoxItem o)
    {
        if (o == null || kapaniyor) return;
        Kapat();
        sec((Sehir)o.Tag);
    }

    void Ekle(Sehir s)
    {
        var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        t.Inlines.Add(new Run(s.Ad));
        if (s.Ayrinti != "") t.Inlines.Add(new Run("  " + s.Ayrinti) { FontSize = 11, Foreground = LimitWidget.Firca("#B2B2B8") });
        var o = new ListBoxItem { Content = t, Tag = s, ToolTip = s.Ayrinti == "" ? null : s.Ad + ", " + s.Ayrinti };
        AutomationProperties.SetName(o, s.Ad);
        o.PreviewMouseLeftButtonUp += (x, e) => { e.Handled = true; Al(o); };
        liste.Items.Add(o);
    }

    void Suz()
    {
        liste.Items.Clear();
        foreach (var s in Sehir.Ara(kutu.Text.Trim())) Ekle(s);
        liste.SelectedIndex = liste.Items.Count > 0 ? 0 : -1;
    }

    async void InternettenAra(string q)
    {
        List<Sehir> gelen;
        try { gelen = await Task.Run(() => Hava.SehirAra(q)); }
        catch (Exception) { return; } // İnternet yoksa iller yine seçilebilir.
        if (kapaniyor || kutu.Text.Trim() != q) return;
        var olan = liste.Items.Cast<ListBoxItem>().Select(o => ((Sehir)o.Tag).Ad).ToList();
        foreach (var s in gelen.Where(s => !olan.Contains(s.Ad) || s.Il != s.Ad)) Ekle(s);
        if (liste.SelectedIndex < 0 && liste.Items.Count > 0) liste.SelectedIndex = 0;
    }

    const string govde = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='#1E1F23' BorderBrush='#33FFFFFF' BorderThickness='1' CornerRadius='12' Padding='8' TextElement.Foreground='White' TextElement.FontSize='13'>
  <DockPanel>
    <TextBox x:Name='kutu' DockPanel.Dock='Top' MaxLength='60' Foreground='White' CaretBrush='White' FontSize='13' AutomationProperties.Name='Şehir ara'>
      <TextBox.Template><ControlTemplate TargetType='TextBox'><Border CornerRadius='8' Background='#24FFFFFF' BorderBrush='#5FB0FF' BorderThickness='1' Padding='7,6'><ScrollViewer x:Name='PART_ContentHost'/></Border></ControlTemplate></TextBox.Template>
    </TextBox>
    <Button x:Name='konum' DockPanel.Dock='Top' Foreground='#7CC0FF' Cursor='Hand' Margin='0,4'>
      <Button.Template><ControlTemplate TargetType='Button'>
        <Border x:Name='k' Background='#01000000' CornerRadius='7' Padding='10,6'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='k' Property='Background' Value='#1FFFFFFF'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='k' Property='Background' Value='#1FFFFFFF'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Button.Template>
    </Button>
    <Border DockPanel.Dock='Top' Height='1' Background='#1CFFFFFF' Margin='0,0,0,4'/>
    <ListBox x:Name='liste' Background='Transparent' BorderThickness='0' Padding='0' Foreground='White' ScrollViewer.HorizontalScrollBarVisibility='Disabled' AutomationProperties.Name='Şehirler'>
      <ListBox.ItemContainerStyle><Style TargetType='ListBoxItem'>
        <Setter Property='Foreground' Value='White'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='k' Background='Transparent' CornerRadius='7' Padding='10,5,10,6'><ContentPresenter/></Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='k' Property='Background' Value='#14FFFFFF'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='k' Property='Background' Value='#24FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate></Setter.Value></Setter>
      </Style></ListBox.ItemContainerStyle>
    </ListBox>
  </DockPanel>
</Border>";
}
