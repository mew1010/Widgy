using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using WF = System.Windows.Forms;

// Defterin ayraçları, kağıt türü, dışa aktarması ve ekran kenarına yapışması.
public partial class NotPenceresi
{
    const double AyracEn = 24, BaslikPunto = 21.333, Soluk = 0.5;
    readonly Grid hepsi = new Grid();
    readonly List<Border> adalar = new List<Border>();
    Button aktar;

    // Kağıdın solundaki saydam pay; defterde ayraçlar buraya taşar.
    double Sol { get { return YirtikSayfa ? Kenar : Kenar + AyracEn; } }
    double EnAzEn { get { return 278 + Sol; } }

    void Payla()
    {
        kagit.Margin = new Thickness(Sol, Spiral.Tasma, Kenar, Kenar);
        altSayfa.Margin = new Thickness(Sol + 1, Spiral.Tasma + 2, Kenar - 2, Kenar - 2);
        enAlt.Margin = new Thickness(Sol + 2, Spiral.Tasma + 3, Kenar - 4, Kenar - 4);
        sayfaKosesi.Margin = new Thickness(Sol, 0, 0, Kenar);
    }

    // Yarı saydam durur, fare üstüne gelince belirginleşir.
    static void Belirginles(UIElement x)
    {
        Action<double, double> git = (deger, sn) => x.BeginAnimation(OpacityProperty,
            new DoubleAnimation(deger, TimeSpan.FromSeconds(Sahne.Acik ? sn : 0)) { EasingFunction = new QuadraticEase() });
        x.MouseEnter += (s, e) => git(1, 0.15);
        x.MouseLeave += (s, e) => git(Soluk, 0.35);
    }

    Point Imlec()
    {
        var p = WF.Cursor.Position;
        return kagit.PointFromScreen(new Point(p.X, p.Y));
    }

    void UstteYaz() { Topmost = not.Ustte || not.Kenarda != 0; }

    // Defter kapanırken Uygulama'nın kullandıkları.
    public Rect KagitYeri { get { return new Rect(Left + Sol, Top + Spiral.Tasma, kagit.ActualWidth, kagit.ActualHeight); } }
    public bool Ucabilir { get { return IsVisible && !not.Katli && not.Kenarda == 0 && Sahne.Acik; } }
    public void HareketiBitir() { SahneKapat(); }
    public void Takildi() { SahneKapat(); SayfaYenile(); }

    // ---- Kağıt türü ----

    static readonly string[] kagitAdlari = { "Çizgili", "Kareli", "Noktalı", "Düz" };

    static Drawing Desen(int tur)
    {
        var renk = new SolidColorBrush(Color.FromArgb(tur == 2 ? (byte)150 : tur == 1 ? (byte)70 : (byte)95, 70, 80, 125));
        var yatay = new RectangleGeometry(new Rect(0, SatirBoyu - 1, SatirBoyu, 1));
        if (tur == 1) return new GeometryDrawing(renk, null, new GeometryGroup { FillRule = FillRule.Nonzero, Children = { yatay, new RectangleGeometry(new Rect(SatirBoyu - 1, 0, 1, SatirBoyu)) } });
        if (tur == 2) return new GeometryDrawing(renk, null, new EllipseGeometry(new Point(SatirBoyu / 2, SatirBoyu - 1.5), 1.2, 1.2));
        return tur == 3 ? null : new GeometryDrawing(renk, null, yatay);
    }

    void KagitYaz()
    {
        not.Kagit = (not.Kagit & int.MaxValue) % kagitAdlari.Length;
        cizgiler.Drawing = Desen(not.Kagit);
    }

    // ---- Ayraçlar ----

    static readonly Brush[] ayracRenkleri = new[] { 0xFF8A80, 0xFFB74D, 0xFFE066, 0x7BD389, 0x7FB5FF, 0xC29BFF }
        .Select(k => (Brush)new SolidColorBrush(Color.FromRgb((byte)(k >> 16), (byte)(k >> 8), (byte)k))).ToArray();
    static readonly string[] ayracRenkAdlari = { "Kırmızı", "Turuncu", "Sarı", "Yeşil", "Mavi", "Mor" };
    readonly StackPanel ayraclar = new StackPanel();
    ScrollViewer ayracYeri;

    UIElement AyracKur()
    {
        ayracYeri = new ScrollViewer
        {
            Content = ayraclar, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Width = Sol + 8,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, Spiral.Tasma + Spiral.Delik + BaslikBoyu, 0, Kenar + 30)
        };
        WindowChrome.SetIsHitTestVisibleInChrome(ayraclar, true);
        return ayracYeri;
    }

    Sayfa SayfaAl(int numara)
    {
        return not.Numara == numara ? not : (not.Onceki ?? new List<Sayfa>()).Concat(not.Sonraki ?? new List<Sayfa>()).FirstOrDefault(s => s.Numara == numara);
    }

    void AyraclariYaz()
    {
        if (YirtikSayfa) return;
        ayraclar.Children.Clear();
        foreach (var x in not.Tumu().Where(x => x.Ayrac != null))
        {
            var s = x;
            bool acikSayfa = s.Numara == not.Numara;
            string ad = s.Ayrac.Trim() == "" ? s.Numara.ToString() : s.Ayrac.Trim();
            var t = Etiket(ad, ayracRenkleri[(s.AyracRenk & int.MaxValue) % ayracRenkleri.Length], acikSayfa ? 4 : 10);
            t.ToolTip = ad + (acikSayfa ? "\nDüzenlemek için tıkla" : "\nSayfa " + s.Numara + " · düzenlemek için sağ tıkla");
            t.MouseLeftButtonUp += (o, e) => { e.Handled = true; if (acikSayfa) AyracDuzenle(s.Numara, Hiza(t)); else AyracaGit(s.Numara); };
            t.MouseRightButtonUp += (o, e) => { e.Handled = true; AyracDuzenle(s.Numara, Hiza(t)); };
        }
        if (not.Ayrac != null) return;
        var ekle = Etiket("+", new SolidColorBrush(Koyu(renkler[(not.Renk & int.MaxValue) % renkler.Length], 0.86f)), 10);
        ekle.Opacity = Soluk;
        Belirginles(ekle);
        ekle.ToolTip = "Bu sayfaya ayraç koy";
        AutomationProperties.SetName(ekle, "Bu sayfaya ayraç koy");
        ekle.MouseLeftButtonUp += (o, e) => { e.Handled = true; AyracKoy(Hiza(ekle)); };
    }

    double Hiza(UIElement t) { return t.TranslatePoint(new Point(), kagit).Y; }

    // Açık sayfaya en az kullanılan renkte ayraç koyar.
    void AyracKoy(double y)
    {
        var kullanilan = not.Tumu().Where(s => s.Ayrac != null).Select(s => s.AyracRenk).ToList();
        not.AyracRenk = Enumerable.Range(0, ayracRenkleri.Length).OrderBy(i => kullanilan.Count(k => k == i)).First();
        not.Ayrac = "";
        app.Degisti();
        AyraclariYaz();
        AyracDuzenle(not.Numara, y);
    }

    Border Etiket(string ad, Brush renk, double girinti)
    {
        var yazi = new TextBlock
        {
            Text = ad, FontFamily = yaziTipi, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = koyu, MaxWidth = 110,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        // Döndürülünce şeridin enine göre kırpılmasın.
        yazi.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        yazi.Width = Math.Ceiling(yazi.DesiredSize.Width);
        yazi.LayoutTransform = new RotateTransform(-90);
        var t = new Border
        {
            // Sağ ucu kağıdın altında kalır.
            Child = yazi, Background = renk, CornerRadius = new CornerRadius(7, 0, 0, 7), Padding = new Thickness(0, 9, 8, 9), MinHeight = 34,
            Margin = new Thickness(girinti, 0, 0, 4), Cursor = Cursors.Hand
        };
        AutomationProperties.SetName(t, "Ayraç: " + ad);
        // İş, tuş bırakılınca yapılır: basılıyken açılan kutuyu bırakış "dışarı tıklandı" diye kapatır.
        t.MouseLeftButtonDown += (s, e) => e.Handled = true;
        ayraclar.Children.Add(t);
        return t;
    }

    void AyracaGit(int numara)
    {
        if (cekiliyor) return;
        SahneKapat();
        SayfayaGit(not.Tumu().FindIndex(s => s.Numara == numara));
    }

    void AyracDuzenle(int numara, double y)
    {
        var ilk = SayfaAl(numara);
        if (ilk == null || ilk.Ayrac == null) return;
        // Sayfa bu arada değişmiş olabilir; her düzenlemede yeniden aranır.
        Action<Action<Sayfa>> degistir = is_ =>
        {
            var s = SayfaAl(numara);
            if (s == null || s.Ayrac == null) return;
            is_(s);
            AyraclariYaz();
            app.Degisti();
        };
        var ad = new TextBox
        {
            Text = ilk.Ayrac, MaxLength = 30, FontSize = 15, Margin = new Thickness(6), Padding = new Thickness(3),
            Background = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(95, 70, 80, 125))
        };
        AutomationProperties.SetName(ad, "Ayraç başlığı");
        ad.TextChanged += (s, e) => degistir(x => x.Ayrac = ad.Text);
        var renkSirasi = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 0) };
        for (int i = 0; i < ayracRenkleri.Length; i++)
        {
            int no = i;
            var d = Dugme(new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = ayracRenkleri[i], Stroke = koyu, StrokeThickness = 0.7 }, ayracRenkAdlari[i], Dock.Left, () => degistir(x => x.AyracRenk = no));
            d.Width = d.Height = 29;
            renkSirasi.Children.Add(d);
        }
        var kaldir = new Button { Content = "Ayracı kaldır", Padding = new Thickness(6) };
        var p = Acilan(new TextBlock { Text = "Ayraç başlığı", FontSize = 13, Foreground = koyu, Margin = new Thickness(7, 4, 6, 0) }, ad, renkSirasi, kaldir);
        p.PlacementTarget = kagit;
        p.Placement = PlacementMode.Relative;
        p.HorizontalOffset = 6;
        p.VerticalOffset = y;
        kaldir.Click += (s, e) => { p.IsOpen = false; degistir(x => x.Ayrac = null); };
        ad.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; p.IsOpen = false; } };
        p.Opened += (s, e) => Sonra(() => { ad.Focus(); ad.SelectAll(); });
        p.IsOpen = true;
    }

    // ---- Dışa aktarma ----

    void AktarMenusu()
    {
        var menu = new ContextMenu { PlacementTarget = aktar, Placement = PlacementMode.Bottom };
        menu.Items.Add(Oge("Bu sayfa: resim (PNG)…", () => Sonra(() => Aktar(false))));
        if (!YirtikSayfa) menu.Items.Add(Oge("Bütün defter: PDF…", () => Sonra(() => Aktar(true))));
        MenuGoster(menu);
    }

    void Aktar(bool pdf)
    {
        string ad = string.Concat(not.Ozet().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.', '…');
        var sor = new Microsoft.Win32.SaveFileDialog
        {
            FileName = ad == "" ? "Not" : ad, AddExtension = true, DefaultExt = pdf ? ".pdf" : ".png",
            Filter = pdf ? "PDF belgesi|*.pdf" : "PNG resmi|*.png"
        };
        if (sor.ShowDialog(this) != true) return;
        try
        {
            AktarYaz(sor.FileName, pdf);
            Process.Start("explorer.exe", "/select,\"" + sor.FileName + "\"");
        }
        catch (Exception h) { MessageBox.Show(this, h.Message, "Dışa aktarılamadı", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void AktarYaz(string dosya, bool pdf)
    {
        var m = new MemoryStream();
        if (pdf)
        {
            var dolu = not.Tumu().Where(s => !s.BosSayfa).ToList();
            if (dolu.Count == 0) dolu.Add(not);
            Pdf.Yaz(m, dolu.Select(SayfaResmi).ToList());
        }
        else
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(SayfaResmi(not)));
            png.Save(m);
        }
        // Dosya ancak içerik eksiksiz hazırsa yazılır.
        File.WriteAllBytes(dosya, m.ToArray());
    }

    // Sayfanın, ekranda kaydırılarak görünen kısmı dahil tamamı.
    BitmapSource SayfaResmi(Sayfa s)
    {
        double en = Math.Max(not.En, EnAzEn) - Sol - Kenar;
        var ic = new StackPanel { Margin = new Thickness(Pay) };
        string metin = Yazi.Duz(s.Metin), bicim = Yazi.Uydur(s.Bicim, metin.Length);
        int bas = 0;
        foreach (string satir in s.Liste ? metin.Split('\n') : new[] { metin })
        {
            bool bitti = s.Liste && satir.StartsWith(Bitti, StringComparison.Ordinal);
            int kes = bitti ? Bitti.Length : 0;
            var k = new Yazi(satir.Substring(kes), bicim.Substring(bas + kes, satir.Length - kes), "", SatirBoyu) { Padding = new Thickness(0) };
            TipiUygula(k);
            bas += satir.Length + 1;
            if (!s.Liste) { ic.Children.Add(k); continue; }
            k.Cizili = bitti;
            var d = new DockPanel();
            d.Children.Add(new CheckBox { IsChecked = bitti, Margin = new Thickness(0, 5, 6, 0) });
            d.Children.Add(k);
            ic.Children.Add(d);
        }
        foreach (string ad in s.Resimler ?? new List<string>())
        {
            try
            {
                var b = BitmapFrame.Create(new Uri(app.ResimYolu(ad)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                var resim = Bantla(b, ad);
                resim.Margin = new Thickness(0, 8, 0, 0);
                ic.Children.Add(resim);
            }
            catch (Exception) { ic.Children.Add(new TextBlock { Text = "Resim açılamadı", Foreground = Brushes.DarkRed }); }
        }
        var ust = new Canvas();
        // Ekrandaki gibi: yazısı silinmiş yerde kalan çıkartma sayfayı uzatmasın.
        ic.Measure(new Size(en, double.PositiveInfinity));
        double sinir = Math.Max(ic.DesiredSize.Height, Math.Max(EnAzBoy, not.Boy) - Spiral.Tasma - Kenar - AltBoyu);
        foreach (var c in s.Cikartmalar ?? new List<Cikartma>())
        {
            var r_ = Cikartma.Resim(c.Tur);
            r_.RenderTransform = new RotateTransform(c.Aci, Cikartma.Boy / 2, Cikartma.Boy / 2);
            CikartmaYeri(r_, c, en, sinir, 0);
            ust.MinHeight = Math.Max(ust.MinHeight, Canvas.GetTop(r_) + Cikartma.Boy);
            ust.Children.Add(r_);
        }
        var tum = new DockPanel { Background = new SolidColorBrush(renkler[not.Renk]), Width = en, MinHeight = Math.Max(EnAzBoy, not.Boy) - Spiral.Tasma - Kenar };
        Action<UIElement, Dock> ekle = (x, yer) => { DockPanel.SetDock(x, yer); tum.Children.Add(x); };
        if (!string.IsNullOrWhiteSpace(not.Baslik))
        {
            ekle(new TextBlock { Text = not.Baslik, FontFamily = yaziTipi, FontSize = BaslikPunto, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(Pay + 2, 12, Pay, 8) }, Dock.Top);
            ekle(new Border { Height = 1.5, Background = kirmiziCarpi }, Dock.Top);
        }
        ekle(new TextBlock { Text = s.Numara.ToString(), FontFamily = yaziTipi, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = koyu, TextAlignment = TextAlignment.Center, Height = AltBoyu, Padding = new Thickness(0, 7, 0, 0) }, Dock.Bottom);
        tum.Children.Add(new Border
        {
            Child = new Grid { Children = { ic, ust } },
            Background = new DrawingBrush(Desen(not.Kagit))
            {
                TileMode = TileMode.Tile, ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = cizgiler.Viewbox, Viewport = new Rect(0, Pay, SatirBoyu, SatirBoyu)
            }
        });
        tum.Measure(new Size(en, double.PositiveInfinity));
        tum.Arrange(new Rect(tum.DesiredSize));
        tum.UpdateLayout();
        // shortcut: WPF 32000 pikselden sonrasını çizmez; çok uzun sayfada önce çözünürlük, sonra boyut düşer. Gerekirse sayfa bölünür.
        double olcek = Math.Max(Math.Min(2, 16000 / tum.ActualHeight), Math.Min(1, 32000 / tum.ActualHeight));
        if (olcek < 1) MessageBox.Show("Sayfa " + s.Numara + " çok uzun; resminde yazılar küçük çıkacak.", "Dışa aktarma", MessageBoxButton.OK, MessageBoxImage.Warning);
        var r = new RenderTargetBitmap((int)Math.Ceiling(en * olcek), (int)Math.Ceiling(tum.ActualHeight * olcek), 96 * olcek, 96 * olcek, PixelFormats.Pbgra32);
        r.Render(tum);
        r.Freeze();
        return r;
    }

    // ---- Kenara yapışma ----

    const double SeritKalin = 26, SeritUzun = 190, SeritPay = 6;
    Border kenarSeridi;
    TextBlock seritYazisi;
    readonly Border seritCizgisi = new Border { Background = kirmiziCarpi };

    // Yırtık kağıt defterine takılır, kenardaki şerit yerinde durur; ikisi de mıknatısa katılmaz.
    public Rect Cerceve { get { return YirtikSayfa || not.Kenarda != 0 || Opacity < 1 ? Rect.Empty : KagitAlani(); } }
    public bool Tasinir { get { return true; } }
    public void Tasindi() { } // Yerini LocationChanged yazar.
    Rect KagitAlani() { return new Rect(Left + Sol, Top + Spiral.Tasma, Math.Max(0, ActualWidth - Sol - Kenar), Math.Max(0, ActualHeight - Spiral.Tasma - Kenar)); }

    // Pencereyi fareyle taşır. Kenara yapıştıysa ya da defterine takılıyorsa true döner.
    bool Surukle()
    {
        // Windows kendi kenar yaslamasını yapıp pencereyi büyütmesin.
        var eski = ResizeMode;
        ResizeMode = ResizeMode.NoResize;
        double x = Left, y = Top;
        try { Miknatis.Surukle(this); }
        finally { ResizeMode = eski; }
        // Yalnızca tıklandıysa yerinden oynamaz.
        if (Left == x && Top == y) return false;
        if (CebeBirak() || KenaraYapis()) return true;
        Birles();
        return !IsEnabled;
    }

    bool KenaraYapis()
    {
        const double yakin = 3;
        var a = CalismaAlani();
        var k = KagitAlani();
        int kenarNo = k.Left <= a.Left + yakin ? 1 : k.Right >= a.Right - yakin ? 2 : k.Top <= a.Top + yakin ? 3 : k.Bottom >= a.Bottom - yakin ? 4 : 0;
        if (kenarNo == 0) return false;
        AramaKapat();
        SahneKapat();
        silgi.Acik = false;
        // Açılacağı yer ekranın içinde kalsın.
        not.X = Sinirla(Left, a.Left, a.Width - ActualWidth);
        not.Y = Sinirla(Top, a.Top, a.Height - ActualHeight);
        not.Kenarda = kenarNo;
        KenarUygula();
        app.Degisti();
        return true;
    }

    void SeritKur()
    {
        seritYazisi = new TextBlock
        {
            FontFamily = yaziTipi, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = koyu, TextTrimming = TextTrimming.CharacterEllipsis,
            Width = SeritUzun - 30, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        kenarSeridi = new Border
        {
            Visibility = Visibility.Collapsed, Cursor = Cursors.SizeAll, Child = new Grid { Children = { seritCizgisi, seritYazisi } }, ToolTip = "Açmak için tutup çek",
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.4 }
        };
        WindowChrome.SetIsHitTestVisibleInChrome(kenarSeridi, true);
        var bas = new Point();
        kenarSeridi.MouseLeftButtonDown += (s, e) =>
        {
            e.Handled = true;
            if (e.ClickCount == 2) { KenardanAl(); return; }
            bas = e.GetPosition(this);
            kenarSeridi.CaptureMouse();
        };
        kenarSeridi.MouseLeftButtonUp += (s, e) => kenarSeridi.ReleaseMouseCapture();
        kenarSeridi.MouseMove += (s, e) =>
        {
            if (!kenarSeridi.IsMouseCaptured || (e.GetPosition(this) - bas).Length < 8) return;
            kenarSeridi.ReleaseMouseCapture();
            KenardanAl();
            // Defter görünür olunca: görünmezken mıknatısa katılmaz.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => Surukle()));
        };
    }

    // Defteri kenarda ince bir şeride indirir.
    void KenarUygula()
    {
        int k = not.Kenarda;
        bool dik = k <= 2;
        var a = CalismaAlani();
        hepsi.Visibility = Visibility.Collapsed;
        kenarSeridi.Visibility = Visibility.Visible;
        AutomationProperties.SetName(kenarSeridi, "Kenardaki not: " + not.Ozet());
        seritYazisi.Text = not.Ozet();
        seritYazisi.LayoutTransform = dik ? new RotateTransform(k == 1 ? 90 : -90) : Transform.Identity;
        const double p = SeritPay, y = 9;
        kenarSeridi.Margin = new Thickness(k == 1 ? 0 : p, k == 3 ? 0 : p, k == 2 ? 0 : p, k == 4 ? 0 : p);
        kenarSeridi.CornerRadius = k == 1 ? new CornerRadius(0, y, y, 0) : k == 2 ? new CornerRadius(y, 0, 0, y) : k == 3 ? new CornerRadius(0, 0, y, y) : new CornerRadius(y, y, 0, 0);
        // Kırmızı çizgi ekranın kenarındadır.
        seritCizgisi.Width = dik ? 3 : double.NaN;
        seritCizgisi.Height = dik ? double.NaN : 3;
        seritCizgisi.HorizontalAlignment = k == 1 ? HorizontalAlignment.Left : k == 2 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
        seritCizgisi.VerticalAlignment = k == 3 ? VerticalAlignment.Top : k == 4 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;

        ResizeMode = ResizeMode.NoResize;
        kenar.ResizeBorderThickness = new Thickness(0);
        MinWidth = MinHeight = 0;
        Width = dik ? SeritKalin + p : SeritUzun + 2 * p;
        Height = dik ? SeritUzun + 2 * p : SeritKalin + p;
        Left = k == 1 ? a.Left : k == 2 ? a.Right - Width : Sinirla(not.X + (not.En - Width) / 2, a.Left, a.Width - Width);
        Top = k == 3 ? a.Top : k == 4 ? a.Bottom - Height : Sinirla(not.Y + 40, a.Top, a.Height - Height);
        UstteYaz();
        if (!Sahne.Acik) return;
        // Şerit kenardan içeri kayar.
        var git = new TranslateTransform();
        kenarSeridi.RenderTransform = git;
        git.BeginAnimation(dik ? TranslateTransform.XProperty : TranslateTransform.YProperty,
            new DoubleAnimation(k == 1 || k == 3 ? -SeritKalin : SeritKalin, 0, TimeSpan.FromSeconds(0.22)) { EasingFunction = new CubicEase() });
    }

    // Şerit yeni kenara gider. Açık defter ancak üstünden tutulamayacak yerde kaldıysa taşınır.
    public void EkranaSigdir()
    {
        HareketiBitir();
        var kaynak = PresentationSource.FromVisual(this);
        if (kaynak == null) // hiç gösterilmemiş kapalı defter
        {
            Left = Sinirla(Left, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth - Width);
            Top = Sinirla(Top, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight - Height);
            return;
        }
        if (WindowState != WindowState.Normal) return;
        if (not.Kenarda != 0) { KenarUygula(); return; }
        var m = kaynak.CompositionTarget.TransformFromDevice;
        foreach (var e in System.Windows.Forms.Screen.AllScreens)
        {
            var g = new Rect(m.Transform(new Point(e.WorkingArea.Left, e.WorkingArea.Top)), m.Transform(new Point(e.WorkingArea.Right, e.WorkingArea.Bottom)));
            g.Intersect(new Rect(Left, Top, ActualWidth, 40));
            if (!g.IsEmpty && g.Width >= 80 && g.Height >= 20) return;
        }
        var a = CalismaAlani();
        Left = Sinirla(Left, a.Left, a.Width - ActualWidth);
        Top = Sinirla(Top, a.Top, a.Height - ActualHeight);
    }

    // Şeridi eski boyuna açar; kenardan biraz içeride durur ki bırakınca yeniden yapışmasın.
    void KenardanAl()
    {
        const double ara = 14;
        int k = not.Kenarda;
        var a = CalismaAlani();
        // Defter yeni yerinde çizilene kadar görünmez.
        Opacity = gizli;
        kenarSeridi.Visibility = Visibility.Collapsed;
        hepsi.Visibility = Visibility.Visible;
        MinWidth = EnAzEn;
        Width = Math.Max(EnAzEn, not.En);
        KatlamayiUygula();
        double x = k == 1 ? a.Left + ara : k == 2 ? a.Right - Width - ara : not.X, y = k == 3 ? a.Top + ara : k == 4 ? a.Bottom - Height - ara : not.Y;
        Left = not.X = Sinirla(x, a.Left, a.Width - Width);
        Top = not.Y = Sinirla(y, a.Top, a.Height - Height);
        not.Kenarda = 0;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => Opacity = 1));
        UstteYaz();
        app.Degisti();
    }
}
