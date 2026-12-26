using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

// Seçim penceresindeki bir kart. Yeni widget eklemek için Uygulama.Widgetlar'a bir satır yeter.
public class Widget
{
    public string Kod, Ad, Aciklama, Resim;   // Resim: 200x120 önizleme (XAML)
    public Func<bool> Acik;
    public Action Ac, Kapat;
}

// Hangi widget'ların masaüstünde olduğu: açma, kapama, hatırlama.
public partial class Uygulama
{
    readonly string secimYolu;
    SecimPenceresi secim;
    bool okundu, basliyor;
    public bool PinkieAcik;

    List<Widget> widgetlar;
    public List<Widget> Widgetlar
    {
        get
        {
            return widgetlar ?? (widgetlar = new List<Widget> {
                new Widget { Kod = "pinkie", Ad = "Pinkie", Aciklama = "Spiralli not defteri", Resim = SecimPenceresi.DefterResmi, Acik = () => PinkieAcik, Ac = PinkieAc, Kapat = PinkieKapat },
                new Widget { Kod = "limitler", Ad = "Limitler", Aciklama = "Claude, Gemini ve ChatGPT limitlerin", Resim = SecimPenceresi.LimitResmi, Acik = () => limit != null, Ac = LimitAc, Kapat = LimitKapat },
                new Widget { Kod = "muzik", Ad = "Müzik", Aciklama = "Çalan parça ve düğmeleri", Resim = SecimPenceresi.MuzikResmi, Acik = () => muzik != null, Ac = MuzikAc, Kapat = MuzikKapat },
                new Widget { Kod = "hava", Ad = "Hava", Aciklama = "Şehrinin havası, yağmur ne zaman", Resim = SecimPenceresi.HavaResmi, Acik = () => hava != null, Ac = HavaAc, Kapat = HavaKapat }
            });
        }
    }

    public void Basla(bool sessiz, bool guncellendi, bool guncellenemedi)
    {
        string[] secili = { };
        try { secili = File.ReadAllLines(secimYolu); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        var acilacak = Widgetlar.Where(w => secili.Contains(w.Kod)).ToList();
        if (sessiz && acilacak.Count == 0) { Cik(); return; }
        // Pencere önce açılır ki defter onun yanına yerleşsin.
        if (!sessiz && !((guncellendi || guncellenemedi) && acilacak.Count > 0)) SecimAc();
        basliyor = true;
        foreach (var w in acilacak) Dene(w.Ac);
        basliyor = false;
        if (secim != null) { secim.Yenile(); secim.Activate(); }
        GuncellemeyiBaslat(guncellendi, guncellenemedi);
        acildi = true;
    }

    // Tepsi simgesine tıklandı ya da program açıkken yeniden başlatıldı.
    public void SecimAc()
    {
        if (secim == null)
        {
            secim = new SecimPenceresi(this);
            secim.Closed += (s, e) =>
            {
                secim = null;
                // Masaüstünde hiçbir şey yoksa arka planda durmanın anlamı yok.
                if (!Kapaniyor && GuncelDurum != Guncelleme.Kuruluyor && Widgetlar.All(w => !w.Acik())) Cik();
            };
        }
        secim.Yenile();
        secim.Show();
        secim.WindowState = WindowState.Normal;
        // Arka plandaki program odağı alamaz; bir an üstte tutmak pencereyi yine de öne getirir.
        secim.Topmost = true;
        secim.Topmost = false;
        secim.Activate();
    }

    // Karta tıklandı: widget hemen gelir ya da gider, seçim bir sonraki açılış için yazılır.
    public void Sec(Widget w, bool acik)
    {
        if (w.Acik() != acik) Dene(acik ? w.Ac : w.Kapat);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(secimYolu)));
            File.WriteAllLines(secimYolu, Widgetlar.Where(x => x.Acik()).Select(x => x.Kod));
        }
        catch (Exception h) { MessageBox.Show(h.Message, "Seçim kaydedilemedi", MessageBoxButton.OK, MessageBoxImage.Error); }
        if (secim != null) { secim.Yenile(); secim.Activate(); }
    }

    static void Dene(Action is_)
    {
        try { is_(); }
        catch (Exception h) { MessageBox.Show(h.Message, "Widget açılamadı", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    Rect SecimdenKalan(Rect alan)
    {
        if (secim == null || !secim.IsVisible) return alan;
        double sol = secim.Left + secim.ActualWidth;
        return sol < alan.Left || alan.Right - sol < Not.OlaganEn ? alan : new Rect(sol, alan.Top, alan.Right - sol, alan.Height);
    }

    public bool BaslangicAcik { get { return BaslangictaAcik(); } set { BaslangicYaz(value); } }

    // ---- Pinkie ----

    void PinkieAc()
    {
        if (!okundu)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(yol)));
            notlar = Depo.Oku(yol);
            okundu = true;
            eklenen.UnionWith(notlar.SelectMany(n => n.Tumu()).Select(s => s.GelenId).Where(i => i != null));
            if (Depo.BozukDosya != null)
                MessageBox.Show("Not dosyası okunamadı. Silinmedi, şurada duruyor:\n" + Depo.BozukDosya, "Pinkie",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        PinkieAcik = true;
        DefterleriAc();
    }

    // Notlar bellekte kalır: kaydedilemediyse zamanlayıcı yeniden dener, Pinkie yeniden seçilince oradan sürer.
    void PinkieKapat()
    {
        PinkieAcik = false;
        saat.Stop();
        UnregisterHotKey(kisayol.Handle, 1);
        sagTik.Ac(false);
        var acik = Windows.OfType<NotPenceresi>().ToList();
        HareketleriBitir();
        toplanan.Clear();
        foreach (var p in acik)
        {
            p.Tag = "kapandi"; // Closing gizlemek yerine kapatsın
            p.Close();
        }
        tepsi.Text = "Widgy";
        Kaydet();
    }

    // ---- Limitler (Limitler.cs) ----

    LimitWidget limit;

    void LimitAc()
    {
        limit = new LimitWidget(this);
        limit.Closed += (s, e) =>
        {
            if (s != limit || limit.Istenerek || Kapaniyor) return;
            MasaustuGelince(() => s != limit, LimitAc);
        };
        limit.Show();
    }

    // Explorer yeniden başladı: masaüstüyle birlikte kapanan widget, masaüstü gelince yeniden açılır.
    void MasaustuGelince(Func<bool> vazgec, Action ac)
    {
        var bekle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        bekle.Tick += (x, y) =>
        {
            if (vazgec() || Kapaniyor) bekle.Stop();
            else if (LimitWidget.Masaustu() != IntPtr.Zero) { bekle.Stop(); ac(); }
        };
        bekle.Start();
    }

    void LimitKapat()
    {
        var l = limit;
        limit = null;
        if (l != null) l.Kapat();
    }

    // ---- Müzik (Muzik.cs) ----

    MuzikWidget muzik;

    void MuzikAc()
    {
        muzik = new MuzikWidget(this, Path.Combine(VeriKlasoru, "muzik.txt"));
        muzik.Closed += (s, e) => { if (s == muzik && !Kapaniyor) MasaustuGelince(() => s != muzik, MuzikAc); };
        muzik.Show();
    }

    void MuzikKapat()
    {
        var m = muzik;
        muzik = null;
        if (m != null) m.Close();
    }

    // ---- Hava (Hava.cs) ----

    HavaWidget hava;

    void HavaAc()
    {
        hava = new HavaWidget(this, Path.Combine(VeriKlasoru, "hava.txt"));
        hava.Closed += (s, e) => { if (s == hava && !Kapaniyor) MasaustuGelince(() => s != hava, HavaAc); };
        hava.Show();
    }

    void HavaKapat()
    {
        var h = hava;
        hava = null;
        if (h != null) h.Close();
    }
}

// Kartlar: tıklanan widget masaüstüne gelir, yeniden tıklanınca gider.
public class SecimPenceresi : Window
{
    const double En = 900;
    readonly Uygulama app;
    readonly List<ToggleButton> kartlar = new List<ToggleButton>();
    readonly CheckBox baslangic;
    readonly TextBlock surum;
    readonly Button guncelle;
    bool yazilan;

    public SecimPenceresi(Uygulama app)
    {
        this.app = app;
        Title = "Widgy";
        Width = En;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        using (var s = typeof(Uygulama).Assembly.GetManifestResourceStream("widgy.ico"))
            Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        // Yanında bir defterlik yer kalacak kadar solda.
        var alan = SystemParameters.WorkArea;
        Left = alan.Left + Math.Max(8, (alan.Width - En - Not.OlaganEn - 40) / 2);
        Loaded += (s, e) => Top = alan.Top + Math.Max(0, (alan.Height - ActualHeight) / 2);

        var kok = (FrameworkElement)XamlReader.Parse(govde);
        var yer = (Panel)kok.FindName("kartlar");
        foreach (var w in app.Widgetlar)
        {
            var bu = w;
            var icerik = (FrameworkElement)XamlReader.Parse("<StackPanel " + Ad + "><Viewbox Height='132'>" + w.Resim + "</Viewbox>" +
                "<TextBlock x:Name='ad' FontSize='17' FontWeight='SemiBold' Margin='0,12,0,2'/><TextBlock x:Name='aciklama' FontSize='12.5' Opacity='0.7' TextWrapping='Wrap'/></StackPanel>");
            ((TextBlock)icerik.FindName("ad")).Text = w.Ad;
            ((TextBlock)icerik.FindName("aciklama")).Text = w.Aciklama;
            var kart = new ToggleButton { Content = icerik, Style = (Style)kok.FindResource("kart") };
            AutomationProperties.SetName(kart, w.Ad);
            AutomationProperties.SetHelpText(kart, w.Aciklama);
            RoutedEventHandler degisti = (s, e) => { if (!yazilan) app.Sec(bu, kart.IsChecked == true); };
            kart.Checked += degisti;
            kart.Unchecked += degisti;
            kartlar.Add(kart);
            yer.Children.Add(kart);
        }
        baslangic = (CheckBox)kok.FindName("baslangic");
        baslangic.Click += (s, e) => { app.BaslangicAcik = baslangic.IsChecked == true; Yenile(); };
        surum = (TextBlock)kok.FindName("surum");
        guncelle = (Button)kok.FindName("guncelle");
        guncelle.Click += (s, e) => app.GuncelBas();
        Content = kok;
    }

    public void Yenile()
    {
        yazilan = true;
        for (int i = 0; i < kartlar.Count; i++) kartlar[i].IsChecked = app.Widgetlar[i].Acik();
        baslangic.IsChecked = app.BaslangicAcik;
        app.GuncelYaz(surum, guncelle);
        yazilan = false;
    }

    const string Ad = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    const string govde = @"
<StackPanel " + Ad + @" Background='#FBF7F9' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.Foreground='#2D2433'>
  <StackPanel.Resources>
    <Style x:Key='kart' TargetType='ToggleButton'>
      <Setter Property='Margin' Value='8'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Foreground' Value='#2D2433'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value>
        <ControlTemplate TargetType='ToggleButton'>
          <Grid>
            <Border x:Name='kutu' Background='White' BorderBrush='#E4DAE0' BorderThickness='2' CornerRadius='14' Padding='14,14,14,16'><ContentPresenter/></Border>
            <Grid x:Name='tik' Width='26' Height='26' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,10,10,0' Visibility='Hidden'>
              <Ellipse Fill='#D6336C'/><Path Data='M7.5,13.5L11.5,17.5L18.5,9.5' Stroke='White' StrokeThickness='2.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
            </Grid>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='kutu' Property='BorderBrush' Value='#D9A3BC'/></Trigger>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='kutu' Property='BorderBrush' Value='#2D2433'/></Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='kutu' Property='BorderBrush' Value='#D6336C'/>
              <Setter TargetName='kutu' Property='Background' Value='#FFF1F6'/>
              <Setter TargetName='tik' Property='Visibility' Value='Visible'/>
            </Trigger>
            <MultiTrigger>
              <MultiTrigger.Conditions><Condition Property='IsChecked' Value='True'/><Condition Property='IsKeyboardFocused' Value='True'/></MultiTrigger.Conditions>
              <Setter TargetName='kutu' Property='BorderBrush' Value='#8E1845'/>
            </MultiTrigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value></Setter>
    </Style>
  </StackPanel.Resources>
  <TextBlock Text='Masaüstünde ne olsun?' FontSize='22' FontWeight='SemiBold' Margin='24,20,24,2'/>
  <TextBlock Text='Tıkla, hemen gelsin. Birden fazla seçebilirsin.' FontSize='13.5' Opacity='0.7' Margin='24,0,24,8'/>
  <UniformGrid x:Name='kartlar' Columns='4' Margin='14,0'/>
  <CheckBox x:Name='baslangic' Content='Windows ile başlat' Margin='24,10,24,8' FontSize='13' HorizontalAlignment='Left' VerticalContentAlignment='Center'/>
  <DockPanel Margin='24,4,24,18'>
    <Button x:Name='guncelle' DockPanel.Dock='Right' Cursor='Hand' FontSize='12.5' Foreground='White'>
      <Button.Template><ControlTemplate TargetType='Button'>
        <Border x:Name='k' Background='#D6336C' CornerRadius='8' Padding='14,6,14,7'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='k' Property='Background' Value='#B92A5C'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='k' Property='Background' Value='#8E1845'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='k' Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Button.Template>
    </Button>
    <TextBlock x:Name='surum' FontSize='12.5' Opacity='0.7' VerticalAlignment='Center' TextTrimming='CharacterEllipsis' Margin='0,0,12,0'/>
  </DockPanel>
</StackPanel>";

    public const string DefterResmi = @"
<Canvas Width='200' Height='120'>
  <Border Canvas.Left='54' Canvas.Top='16' Width='96' Height='102' CornerRadius='8' Background='#C98DB0'/>
  <Border Canvas.Left='50' Canvas.Top='12' Width='96' Height='102' CornerRadius='8' Background='#F6C3DD'/>
  <Path Data='M50,32H146' Stroke='#D6283E' StrokeThickness='2'/>
  <Path Data='M60,48H134 M60,62H126 M60,76H134 M60,90H108' Stroke='#8A86B8' StrokeThickness='3' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
  <Path Data='M62,20V8A3.5,3.5 0 0 1 69,8V20 M79,20V8A3.5,3.5 0 0 1 86,8V20 M96,20V8A3.5,3.5 0 0 1 103,8V20 M113,20V8A3.5,3.5 0 0 1 120,8V20 M130,20V8A3.5,3.5 0 0 1 137,8V20' Stroke='#2B2A30' StrokeThickness='3'/>
</Canvas>";

    public const string MuzikResmi = @"
<Canvas Width='200' Height='120'>
  <Border Canvas.Left='12' Canvas.Top='26' Width='176' Height='68' CornerRadius='14' Background='#3B2A4A'/>
  <Border Canvas.Left='22' Canvas.Top='36' Width='48' Height='48' CornerRadius='7' Background='#E8739A'/>
  <Path Data='M42,68V50L56,47V65' Stroke='White' StrokeThickness='3' StrokeLineJoin='Round'/>
  <Ellipse Canvas.Left='34' Canvas.Top='64' Width='10' Height='8' Fill='White'/>
  <Ellipse Canvas.Left='48' Canvas.Top='61' Width='10' Height='8' Fill='White'/>
  <Border Canvas.Left='82' Canvas.Top='39' Width='78' Height='7' CornerRadius='3.5' Background='White'/>
  <Border Canvas.Left='82' Canvas.Top='51' Width='50' Height='5' CornerRadius='2.5' Background='#A99BB5'/>
  <Path Data='M93,66V80L83,73Z M112,65V81L125,73Z M144,66V80L154,73Z' Fill='White'/>
</Canvas>";

    public const string HavaResmi = @"
<Canvas Width='200' Height='120'>
  <Border Canvas.Left='14' Canvas.Top='22' Width='172' Height='76' CornerRadius='14' Background='#26282E'/>
  <Ellipse Canvas.Left='32' Canvas.Top='32' Width='26' Height='26' Fill='#FFC447'/>
  <Path Data='M40,74H66A9,9 0 0 0 67,56A14,14 0 0 0 40,54A10,10 0 0 0 40,74Z' Fill='#E6EBF1'/>
  <Path Data='M45,79L42,87 M55,79L52,87 M65,79L62,87' Stroke='#5FB0FF' StrokeThickness='3.4' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
  <TextBlock Canvas.Left='92' Canvas.Top='29' Text='14°' FontSize='32' FontWeight='SemiBold' Foreground='White'/>
  <Border Canvas.Left='93' Canvas.Top='77' Width='74' Height='7' CornerRadius='3.5' Background='#7CC0FF'/>
</Canvas>";

    public const string LimitResmi = @"
<Canvas Width='200' Height='120'>
  <Path Data='M190,0A12,12 0 0 1 178,8H158A16,16 0 0 0 142,24V30A10,10 0 0 1 132,40H50A12,12 0 0 0 38,52V72A12,12 0 0 0 50,84H132A10,10 0 0 1 142,94V98A14,14 0 0 0 156,112H178A12,12 0 0 1 190,120Z' Fill='Black'/>
  <Border Canvas.Left='52' Canvas.Top='51' Width='36' Height='9' CornerRadius='4.5' Background='White'/>
  <Border Canvas.Left='52' Canvas.Top='67' Width='22' Height='5' CornerRadius='2.5' Background='#77777C'/>
  <Border Canvas.Left='98' Canvas.Top='51' Width='28' Height='9' CornerRadius='4.5' Background='White'/>
  <Border Canvas.Left='98' Canvas.Top='67' Width='22' Height='5' CornerRadius='2.5' Background='#77777C'/>
  <Ellipse Canvas.Left='150' Canvas.Top='17' Width='24' Height='24' Stroke='#333336' StrokeThickness='4'/>
  <Path Data='M162,19A10,10 0 0 1 172,29' Stroke='#D97757' StrokeThickness='4' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
  <Ellipse Canvas.Left='150' Canvas.Top='49' Width='24' Height='24' Stroke='#333336' StrokeThickness='4'/>
  <Path Data='M162,51A10,10 0 1 1 152,61' Stroke='#6EA8FF' StrokeThickness='4' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
  <Ellipse Canvas.Left='150' Canvas.Top='81' Width='24' Height='24' Stroke='#333336' StrokeThickness='4'/>
  <Path Data='M162,83A10,10 0 0 1 162,103' Stroke='#2FBF94' StrokeThickness='4' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
</Canvas>";
}
