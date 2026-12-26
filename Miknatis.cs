using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using D = System.Drawing;
using WF = System.Windows.Forms;

// Mıknatıs: sürüklenen widget ötekinin kenarına yaklaşınca yapışır, bitişik duranlar birlikte taşınır. Ctrl basılıyken sürüklenen ayrılır.
// Bağ ayrıca kaydedilmez: bitişik duran bağlıdır, yerler zaten hatırlanır.
public interface IMiknatisli
{
    Rect Cerceve { get; }   // gölge ve boş pay dışında kalan yer; yapışılamıyorsa Empty
    bool Tasinir { get; }   // bağlı olduğu widget'la birlikte gelir
    void Tasindi();
}

public static class Miknatis
{
    const double Cekim = 12, Bitisik = 1.5;

    [StructLayout(LayoutKind.Sequential)] struct Kutu { public int Sol, Ust, Sag, Alt; }

    static bool YanYana(Rect a, Rect b) { return a.Top < b.Bottom && b.Top < a.Bottom; }
    static bool AltAlta(Rect a, Rect b) { return a.Left < b.Right && b.Left < a.Right; }

    public static bool Degiyor(Rect a, Rect b)
    {
        return YanYana(a, b) && (Math.Abs(a.Right - b.Left) <= Bitisik || Math.Abs(b.Right - a.Left) <= Bitisik)
            || AltAlta(a, b) && (Math.Abs(a.Bottom - b.Top) <= Bitisik || Math.Abs(b.Bottom - a.Top) <= Bitisik);
    }

    // a'yı en yakın hedefin kenarına bitiştiren kayma; uçları da yakınsa hizalar. Yakında hedef yoksa sıfır.
    public static Vector Kayma(IEnumerable<Rect> tasinan, IEnumerable<Rect> hedefler)
    {
        double enAz = Cekim;
        var kayma = new Vector();
        foreach (var a in tasinan)
            foreach (var b in hedefler)
            {
                if (YanYana(a, b))
                    foreach (double x in new[] { b.Left - a.Right, b.Right - a.Left })
                        if (Math.Abs(x) <= enAz) { enAz = Math.Abs(x); kayma = new Vector(x, Hiza(b.Top - a.Top, b.Bottom - a.Bottom)); }
                if (AltAlta(a, b))
                    foreach (double y in new[] { b.Top - a.Bottom, b.Bottom - a.Top })
                        if (Math.Abs(y) <= enAz) { enAz = Math.Abs(y); kayma = new Vector(Hiza(b.Left - a.Left, b.Right - a.Right), y); }
            }
        return kayma;
    }

    static double Hiza(double bas, double son)
    {
        double d = Math.Abs(bas) <= Math.Abs(son) ? bas : son;
        return Math.Abs(d) <= Cekim ? d : 0;
    }

    static Rect Yeri(Window p) { return ((IMiknatisli)p).Cerceve; }

    // Sürme bitene dek kimse kendini başka yere koymasın.
    public static bool Suruluyor;

    // Verilen yere bitişik duran öteki widget; yoksa Empty.
    public static Rect Komsu(Window p, Rect yer)
    {
        return Application.Current.Windows.OfType<Window>().Where(x => x != p && x is IMiknatisli && x.IsVisible).Select(Yeri).Where(x => !x.IsEmpty && Degiyor(yer, x)).DefaultIfEmpty(Rect.Empty).First();
    }

    // Yeri ekranda olmayan kart ötekinin üstüne binmesin: ötekilerin çevresindeki en yakın boş yer. Boş yer yoksa verilen yer.
    public static Point BosYer(Window p, Rect yer, Rect alan)
    {
        return BosYer(yer, alan, Application.Current.Windows.OfType<Window>().Where(x => x != p && x is IMiknatisli && !(x is NotPenceresi) && x.IsVisible).Select(Yeri).Where(x => !x.IsEmpty && x.Width > 0).ToList());
    }

    public static Point BosYer(Rect yer, Rect alan, List<Rect> dolu)
    {
        const double ara = 8;
        Func<Point, bool> bos = a => { var r = new Rect(a, yer.Size); return !dolu.Select(d => Rect.Intersect(d, r)).Any(k => !k.IsEmpty && k.Width > 1 && k.Height > 1); };
        if (bos(yer.TopLeft)) return yer.TopLeft;
        var x = dolu.SelectMany(d => new[] { d.Left - ara - yer.Width, d.Right + ara }).Concat(new[] { yer.X });
        var y = dolu.SelectMany(d => new[] { d.Top - ara - yer.Height, d.Bottom + ara }).Concat(new[] { yer.Y }).ToList();
        return x.SelectMany(a => y.Select(b => new Point(a, b)))
            .Where(a => a.X >= alan.Left && a.Y >= alan.Top && a.X + yer.Width <= alan.Right && a.Y + yer.Height <= alan.Bottom && bos(a))
            .OrderBy(a => (a - yer.TopLeft).Length).DefaultIfEmpty(yer.TopLeft).First();
    }

    // DragMove'un yerine geçer; fare bırakılınca döner. gorunen verilirse ekranın kenarlarına da yapışır; yanında kimse yoksa
    // Cerceve yerine o yapıştırılır ve true döner.
    public static bool Surukle(Window p, Rect? gorunen = null)
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed) return false; // hızlı tıklama, dokunma: DragMove hata verirdi
        var hepsi = Application.Current.Windows.OfType<Window>().Where(x => x is IMiknatisli && x.IsVisible && !Yeri(x).IsEmpty).ToList();
        var grup = new List<Window> { p };
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            for (int i = 0; i < grup.Count; i++)
                grup.AddRange(hepsi.Where(x => ((IMiknatisli)x).Tasinir && !grup.Contains(x) && Degiyor(Yeri(grup[i]), Yeri(x))).ToList());
        var hedefler = hepsi.Except(grup).Select(Yeri).ToList();
        bool tek = gorunen != null && grup.Count == 1;
        var yerler = tek ? new List<Rect> { gorunen.Value } : grup.Select(Yeri).Where(x => !x.IsEmpty).ToList();
        var baslar = grup.Select(x => new Point(x.Left, x.Top)).ToList();

        var kaynak = (HwndSource)PresentationSource.FromVisual(p);
        double dip = kaynak.CompositionTarget.TransformFromDevice.M11;
        if (gorunen != null)
            foreach (var e in WF.Screen.AllScreens.Select(x => x.WorkingArea))
            {
                double sol = e.Left * dip, ust = e.Top * dip, en = e.Width * dip, boy = e.Height * dip;
                hedefler.AddRange(new[] { new Rect(sol, ust, 0, boy), new Rect(sol + en, ust, 0, boy), new Rect(sol, ust, en, 0), new Rect(sol, ust + boy, en, 0) });
            }
        D.Point imlec = WF.Cursor.Position;
        HwndSourceHook kanca = (IntPtr pencere, int ileti, IntPtr w, IntPtr l, ref bool islendi) =>
        {
            if (ileti != 0x216) return IntPtr.Zero; // WM_MOVING: Windows'un koyacağı yer değiştirilebilir
            var simdi = WF.Cursor.Position;
            var git = new Vector((simdi.X - imlec.X) * dip, (simdi.Y - imlec.Y) * dip);
            git += Kayma(yerler.Select(r => Rect.Offset(r, git)), hedefler);
            var k = (Kutu)Marshal.PtrToStructure(l, typeof(Kutu));
            int en = k.Sag - k.Sol, boy = k.Alt - k.Ust;
            k.Sol = (int)Math.Round((baslar[0].X + git.X) / dip);
            k.Ust = (int)Math.Round((baslar[0].Y + git.Y) / dip);
            k.Sag = k.Sol + en;
            k.Alt = k.Ust + boy;
            Marshal.StructureToPtr(k, l, false);
            for (int i = 1; i < grup.Count; i++) { grup[i].Left = baslar[i].X + git.X; grup[i].Top = baslar[i].Y + git.Y; }
            islendi = true;
            return new IntPtr(1);
        };
        kaynak.AddHook(kanca);
        Suruluyor = true;
        try { p.DragMove(); }
        finally { Suruluyor = false; kaynak.RemoveHook(kanca); }
        if (p.Left == baslar[0].X && p.Top == baslar[0].Y)
        {
            // Esc: Windows yalnız sürükleneni geri koyar.
            for (int i = 1; i < grup.Count; i++) { grup[i].Left = baslar[i].X; grup[i].Top = baslar[i].Y; }
            return false;
        }
        foreach (var x in grup) ((IMiknatisli)x).Tasindi();
        return tek;
    }
}
