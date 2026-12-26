# Widgy'yi alışılmadık durumlarda açar, sonucu "SONUC" satırlarıyla yazar. Bir HATA varsa 1 ile çıkar.
param([ValidateSet('ekran', 'dosya', 'masaustu', 'dil', 'yuk', 'bos')][string]$Grup)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public class Pen { public IntPtr H; public string Ad, Sinif, Yazi; public int Sol, Ust, En, Boy; public override string ToString() { return Ad + "[" + Sol + "," + Ust + " " + En + "x" + Boy + "]"; } }
public static class Api {
  delegate bool Gez(IntPtr h, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Ri, B; }
  [DllImport("user32.dll")] static extern bool EnumWindows(Gez g, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Gez g, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int p);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern int GetGuiResources(IntPtr p, int t);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string s, string ad);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string ad, int no, byte[] d);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(byte[] d, int f);
  static string Oku(IntPtr h) { var s = new StringBuilder(500); GetWindowText(h, s, 500); return s.ToString(); }
  public static List<Pen> Pencereler(int surec) {
    var l = new List<Pen>();
    EnumWindows((h, x) => {
      int p; GetWindowThreadProcessId(h, out p);
      if (p != surec || !IsWindowVisible(h)) return true;
      var c = new StringBuilder(200); GetClassName(h, c, 200); R r; GetWindowRect(h, out r);
      if (r.Ri - r.L < 2) return true;
      var y = ""; if (c.ToString() == "#32770") EnumChildWindows(h, (k, z) => { y += Oku(k) + " / "; return true; }, IntPtr.Zero);
      l.Add(new Pen { H = h, Ad = Oku(h), Sinif = c.ToString(), Yazi = y, Sol = r.L, Ust = r.T, En = r.Ri - r.L, Boy = r.B - r.T });
      return true;
    }, IntPtr.Zero);
    return l;
  }
  // DEVMODEW: boyu 68, en 172, boy 176. baytlarında
  public static int Ekran(int en, int boy) {
    for (int i = 0; ; i++) {
      var d = new byte[220]; d[68] = 220;
      if (!EnumDisplaySettings(null, i, d)) return -99;
      if (BitConverter.ToInt32(d, 172) == en && BitConverter.ToInt32(d, 176) == boy) return ChangeDisplaySettings(d, 0);
    }
  }
}
'@
$ae = [Windows.Automation.AutomationElement]
$script:hatali = 0
$hepsi = 'pinkie', 'limitler', 'muzik', 'hava'
$adlar = @{ pinkie = 'Pinkie'; limitler = 'Limitler'; muzik = 'Müzik'; hava = 'Hava' }
$bes = (Get-Date).AddHours(2).ToString('o')
[IO.File]::WriteAllText("$PWD\limit.json", '{"at":"' + (Get-Date).ToString('o') + '","claude":{"plan":"Claude Max","limits":[{"window":"5h","model":null,"used":73,"reset":"' + $bes + '"},{"window":"weekly","model":null,"used":41.5,"reset":"' + $bes + '","today":6.5,"days":[4,9,null,3,7,11,6.5]}]},"gemini":{"limits":[{"window":"5h","model":null,"used":21,"reset":"' + $bes + '"}]},"chatgpt":{"login":true,"missing":true}}')
$env:WIDGY_LIMIT_DENEME = "$PWD\limit.json"; $env:WIDGY_HAVA_DENEME = "$PWD\yok.json"

function Sonuc($durum, $ne, $ayrinti) { if ($durum -eq 'HATA') { $script:hatali++ }; Write-Host "SONUC $durum | $ne | $ayrinti" }
function Yeni($secim) { $k = "$PWD\durum-$([guid]::NewGuid().ToString('N').Substring(0, 8))"; New-Item -ItemType Directory $k | Out-Null; [IO.File]::WriteAllLines("$k\secim.txt", [string[]]$secim); $k }
function Baslat($k) { $p = Start-Process .\Widgy.exe -ArgumentList '--autostart', "`"$k`"" -PassThru; $null = $p.Handle; $p }
function Pen($p) { if (-not $p.HasExited) { [Api]::Pencereler($p.Id) } }
# İstenen pencereler gelene kadar bekler; gelmeyenleri döndürür.
function Eksik($p, $secim, $sn = 15) {
  foreach ($i in 1..($sn * 4)) { $v = @(Pen $p | ForEach-Object Ad); $e = @($secim | Where-Object { $v -notcontains $adlar[$_] }); if (-not $e -or $p.HasExited) { break }; Start-Sleep -Milliseconds 250 }
  $e
}
function Oldur($p) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }; Start-Sleep -Milliseconds 400 }
function Kapat($p) { try { [void][Threading.EventWaitHandle]::OpenExisting('Local\YapiskanNotlarKapat').Set() } catch { }; $p.WaitForExit(10000) }
function Gunluk($k) { if (Test-Path "$k\hata.txt") { ((Get-Content "$k\hata.txt" -TotalCount 9) -join ' ').Trim() } }
# Açık mı, pencereler var mı, hata kutusu ya da günlüğü var mı?
function Bak($ne, $p, $k, $secim = $hepsi, $sn = 15) {
  $e = Eksik $p $secim $sn; Start-Sleep -Milliseconds 800
  $pen = @(Pen $p); $kutu = @($pen | Where-Object Sinif -eq '#32770' | ForEach-Object { "$($_.Ad): $($_.Yazi)" }); $g = Gunluk $k
  $s = [Windows.Forms.Screen]::AllScreens.Bounds
  $disari = @($pen | Where-Object { $_.Sinif -like 'HwndWrapper*' } | Where-Object { $r = New-Object Drawing.Rectangle $_.Sol, $_.Ust, $_.En, $_.Boy; -not @($s | Where-Object { $i = [Drawing.Rectangle]::Intersect($_, $r); $i.Width -ge 20 -and $i.Height -ge 20 }) })
  $dert = @(if ($p.HasExited) { "kapandı ($($p.ExitCode))" }; if ($e) { "eksik: $e" }; if ($kutu) { "kutu: $kutu" }; if ($g) { "hata.txt: $g" }; if ($disari) { "ekran dışında: $disari" })
  Sonuc $(if ($dert) { 'HATA' } else { 'ok' }) $ne ("$($dert -join '; ') $($pen -join ' ')")
}
function Resim($ad) {
  $b = [Windows.Forms.SystemInformation]::VirtualScreen; $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
  [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
  $m = New-Object IO.MemoryStream; $c = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
  $a = New-Object Drawing.Imaging.EncoderParameters 1; $a.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 55L
  $bmp.Save($m, $c, $a); $t = [Convert]::ToBase64String($m.ToArray())
  Write-Host "RESIM $ad BASLA"; for ($i = 0; $i -lt $t.Length; $i += 4000) { Write-Host "RES:$($t.Substring($i, [Math]::Min(4000, $t.Length - $i)))" }; Write-Host "RESIM $ad BITTI"
}
# Sahibi masaüstü olan pencereyi "Masaüstünü göster" gizlemez.
function Bag($ne, $p) {
  $m = [Api]::FindWindow('Progman', [NullString]::Value); $l = @(Pen $p | Where-Object Ad -in 'Müzik', 'Hava', 'Limitler' | ForEach-Object { [pscustomobject]@{ Ad = $_.Ad; Sahip = [Api]::GetWindow($_.H, 4) } })
  Sonuc $(if ($m -eq [IntPtr]::Zero -or @($l | Where-Object Sahip -ne $m)) { 'HATA' } else { 'ok' }) "$ne masaüstüne bağlı" "masaüstü $m; $(($l | ForEach-Object { "$($_.Ad) $($_.Sahip)" }) -join ', ')"
}
function Ustuste($pen) {
  $w = @($pen | Where-Object { $adlar.Values -contains $_.Ad })
  foreach ($i in 0..($w.Count - 1)) { foreach ($j in ($i + 1)..($w.Count)) { if ($j -lt $w.Count) {
    $r = [Drawing.Rectangle]::Intersect((New-Object Drawing.Rectangle $w[$i].Sol, $w[$i].Ust, $w[$i].En, $w[$i].Boy), (New-Object Drawing.Rectangle $w[$j].Sol, $w[$j].Ust, $w[$j].En, $w[$j].Boy))
    if ($r.Width -gt 2 -and $r.Height -gt 2) { "$($w[$i].Ad)+$($w[$j].Ad) $($r.Width)x$($r.Height)" } } } }
}

(New-Object -ComObject Shell.Application).MinimizeAll(); [void][Api]::SetCursorPos(400, 5)
$en = [Api]::GetSystemMetrics(0); $boy = [Api]::GetSystemMetrics(1)

if ($Grup -eq 'ekran') {
  foreach ($b in @(800, 600), @(1024, 768), @(1280, 720), @(1920, 1080)) {
    $r = [Api]::Ekran($b[0], $b[1]); Start-Sleep 1
    if ([Api]::GetSystemMetrics(0) -ne $b[0]) { Sonuc 'atla' "$b" "çözünürlük yok ($r)"; continue }
    $k = Yeni $hepsi; $p = Baslat $k; Bak "ilk açılış $($b -join 'x')" $p $k
    $u = Ustuste (Pen $p); Sonuc $(if ($u) { 'BAK' } else { 'ok' }) "ilk açılış $($b -join 'x') üst üste" "$($u -join '; ')"; Resim "ilk-$($b[0])"; Oldur $p
  }
  # Hepsi açıkken çözünürlük art arda değişir, sonunda herkes yerine döner
  [void][Api]::Ekran($en, $boy); Start-Sleep 1
  $k = Yeni $hepsi; $p = Baslat $k; $null = Eksik $p $hepsi; Start-Sleep 2; $once = (Pen $p | Sort-Object Ad) -join ' '
  foreach ($i in 1..4) { [void][Api]::Ekran(800, 600); Start-Sleep -Milliseconds 700; [void][Api]::Ekran($en, $boy); Start-Sleep -Milliseconds 700 }
  Start-Sleep 12; $sonra = (Pen $p | Sort-Object Ad) -join ' '
  Bak 'çözünürlük sekiz kez değişti' $p $k; Sonuc $(if ($once -eq $sonra) { 'ok' } else { 'BAK' }) 'yerlerine döndüler mi' "$once -> $sonra"
  # Uzun süre küçük ekranda kalıp dönünce (defter de)
  [void][Api]::Ekran(800, 600); Start-Sleep 14; Bak 'küçük ekranda' $p $k; Resim 'kucuk'; [void][Api]::Ekran($en, $boy); Start-Sleep 14
  $sonra = (Pen $p | Sort-Object Ad) -join ' '; Sonuc $(if ($once -eq $sonra) { 'ok' } else { 'BAK' }) 'küçük ekrandan dönünce' "$once -> $sonra"; Oldur $p
  # Kayıtlı yerleri küçük ekrana sığmayan kartlar
  $k = Yeni 'muzik', 'hava'; Set-Content "$k\muzik.txt" '1600', '800', '1', '0', '0'; Set-Content "$k\hava.txt" '1600', '900', '1', '1', '0', 'Mersin', '36.8', '34.6'
  $p = Baslat $k; Bak 'yeri olmayan ekranda kayıtlı kartlar' $p $k @('muzik', 'hava'); $u = Ustuste (Pen $p); Sonuc $(if ($u) { 'BAK' } else { 'ok' }) 'yeri olmayan ekranda üst üste' "$u"; Resim 'cakisma'; Oldur $p
}

if ($Grup -eq 'dosya') {
  $sayilar = @{ 'NaN' = 'NaN', 'NaN'; 'sonsuz' = 'Infinity', '-Infinity'; 'çok büyük' = '1e300', '-1e300'; 'milyar' = '3000000000', '3000000000'; 'yazı' = 'abc', 'xyz'; 'boş satır' = '', '' }
  foreach ($a in $sayilar.Keys) {
    $k = Yeni 'muzik', 'hava'; [IO.File]::WriteAllLines("$k\muzik.txt", [string[]]($sayilar[$a] + '99', '-5', 'x')); [IO.File]::WriteAllLines("$k\hava.txt", [string[]]($sayilar[$a] + '99', '7', '0', 'Mersin', $sayilar[$a][0], $sayilar[$a][1]))
    $p = Baslat $k; Bak "müzik ve hava yeri: $a" $p $k @('muzik', 'hava') 8; Oldur $p
  }
  $k = Yeni $hepsi; foreach ($f in 'muzik.txt', 'hava.txt', 'spotify.txt', 'guncelleme.txt') { [IO.File]::WriteAllBytes("$k\$f", [byte[]](0..255)) }; [IO.File]::WriteAllText("$PWD\LimitWidget\widget.json", '{"side":5,"y":"x"')
  $p = Baslat $k; Bak 'bütün ayar dosyaları bozuk' $p $k; Oldur $p
  [IO.File]::WriteAllText("$PWD\LimitWidget\widget.json", '{"side":"top","y":-3,"screen":"\\\\.\\DISPLAY9","scale":50,"hidden":["Claude","Gemini","ChatGPT","yok"]}')
  $k = Yeni 'limitler'; $p = Baslat $k; Bak 'limit ayarı saçma değerler' $p $k @('limitler'); Oldur $p; Remove-Item "$PWD\LimitWidget\widget.json"
  $notlar = [ordered]@{
    'boş dosya' = ''; 'null' = 'null'; 'boş liste' = '[]'; 'yarım' = '[{"Metin":"yar'; 'içinde null' = '[null]'; 'dizi değil' = '{"a":1}'
    'çok uzak' = '[{"Metin":"a","X":1e300,"Y":-1e300,"En":444,"Boy":500}]'; 'boy sıfır' = '[{"Metin":"a","X":10,"Y":10,"En":0,"Boy":-5}]'; 'dev boy' = '[{"Metin":"a","X":10,"Y":10,"En":1e9,"Boy":1e9}]'
    'olmayan kenar' = '[{"Metin":"a","X":10,"Y":10,"En":444,"Boy":500,"Kenarda":9}]'; 'olmayan renk' = '[{"Metin":"a","X":10,"Y":10,"En":444,"Boy":500,"Renk":99,"Kagit":99,"Yazi":-4,"Kalem":77,"Kapak":50}]'
    'bozuk tarih' = '[{"Metin":"a","X":10,"Y":10,"En":444,"Boy":500,"SonTarih":"yarın","Hatirlatma":"2026-99-99","Tekrar":-4}]'; 'metin yok' = '[{"X":10,"Y":10,"En":444,"Boy":500}]'
    'resim dosyası yok' = '[{"Metin":"a","X":10,"Y":10,"En":444,"Boy":500,"Resimler":["yok.png"]}]'
    'bir defter bozuk' = '[{"Metin":"sağlam","X":300,"Y":10,"En":444,"Boy":500},{"Metin":"a","X":10,"Y":10,"En":444,"Boy":500,"Resimler":["yok.png",null],"Cikartmalar":[{"Tur":999,"X":-1e9}]}]'; 'biçim uzun' = '[{"Metin":"a","Bicim":"99999999999","X":10,"Y":10,"En":444,"Boy":500}]'
  }
  foreach ($a in $notlar.Keys) { $k = Yeni 'pinkie'; [IO.File]::WriteAllText("$k\notlar.json", $notlar[$a]); $p = Baslat $k
    if ($a -in 'boş dosya', 'null', 'yarım', 'içinde null') {   # uyarı beklenir; kapatılınca boş defter gelir, dosya saklanır
      foreach ($i in 1..40) { $u = @(Pen $p | Where-Object Sinif -eq '#32770'); if ($u) { break }; Start-Sleep -Milliseconds 250 }
      $s = @(Get-ChildItem $k -Filter *.bozuk).Count; Sonuc $(if ($u -and $s -eq 1) { 'ok' } else { 'HATA' }) "notlar.json: $a uyarısı" "saklanan $s"; $u | ForEach-Object { [void][Api]::PostMessage($_.H, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) }
    }
    if ($a -eq 'bir defter bozuk') { $null = Eksik $p @('pinkie') 8; Start-Sleep 2; $g = Gunluk $k; Sonuc $(if ($g -and (Pen $p | Where-Object Ad -eq 'Pinkie')) { 'ok' } else { 'HATA' }) "notlar.json: $a" "$(Pen $p) $g"; Remove-Item "$k\hata.txt" }
    Bak "notlar.json: $a" $p $k @('pinkie') 8; if ($a -eq 'dev boy' -or $a -eq 'boy sıfır') { Resim "not-$($a -replace '\W')" }; $c = Kapat $p; if (-not $c) { Sonuc 'HATA' "notlar.json: $a" 'kapanmadı' }; Oldur $p }
  $iyi = '[{"Metin":"önemli","X":300,"Y":60,"En":444,"Boy":500}]'
  $k = Yeni 'pinkie', 'muzik'; [IO.File]::WriteAllText("$k\notlar.json", $iyi); $kilit = [IO.File]::Open("$k\notlar.json", 'Open', 'Read', 'None')
  $p = Baslat $k; Start-Sleep 2; $kilit.Dispose(); Bak 'not dosyası açılışta iki saniye kilitli' $p $k @('pinkie', 'muzik'); Oldur $p
  $k = Yeni 'pinkie'; [IO.File]::WriteAllText("$k\notlar.json", $iyi); (Get-Item "$k\notlar.json").IsReadOnly = $true
  $p = Baslat $k; Bak 'not dosyası salt okunur' $p $k @('pinkie'); (Get-Item "$k\notlar.json" -Force).IsReadOnly = $false; Oldur $p; Sonuc $(if ([IO.File]::ReadAllText("$k\notlar.json").Contains('önemli')) { 'ok' } else { 'HATA' }) 'salt okunur not duruyor' ''
  $k = Yeni $hepsi; Remove-Item $k -Recurse; $p = Baslat $k; Start-Sleep 4; Sonuc 'BAK' 'veri klasörü yok' "kapandı: $($p.HasExited) $(Pen $p)"; Oldur $p
}

if ($Grup -eq 'masaustu') {
  $k = Yeni $hepsi; $p = Baslat $k; $null = Eksik $p $hepsi; Start-Sleep 2; Bag 'olağan açılan' $p; $once = (Pen $p | Sort-Object Ad) -join ' '
  foreach ($i in 1..2) {
    Get-Process explorer | Stop-Process -Force; Start-Sleep 2; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer }; Start-Sleep 8
    Bak "explorer çöktü, yeniden açıldı ($i)" $p $k; $sonra = (Pen $p | Sort-Object Ad) -join ' '; Sonuc $(if ($once -eq $sonra) { 'ok' } else { 'BAK' }) "explorer sonrası yerler ($i)" "$once -> $sonra"
  }
  Resim 'explorer'; Oldur $p
  # Masaüstü hazır değilken açılır (bilgisayar yeni açılmış)
  Set-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon' -Name AutoRestartShell -Value 0
  Get-Process explorer | Stop-Process -Force; Start-Sleep 2; $k = Yeni $hepsi; $p = Baslat $k; Start-Sleep 5; $x = (Pen $p) -join ' '; Start-Process explorer; Start-Sleep 8
  Bak "masaüstünden önce açıldı (o sırada: $x)" $p $k; 
  Bag 'masaüstünden önce açılan' $p
  $u = Ustuste (Pen $p); Sonuc $(if ($u) { 'BAK' } else { 'ok' }) 'masaüstünden önce açılınca üst üste' "$u"; Oldur $p
  # Aynı anda beş kez başlatılır: biri kalır
  $k = Yeni $hepsi; $l = 1..5 | ForEach-Object { Baslat $k }; Start-Sleep 6; $kalan = @($l | Where-Object { -not $_.HasExited }); Sonuc $(if ($kalan.Count -eq 1) { 'ok' } else { 'HATA' }) 'aynı anda beş kez başlatıldı' "kalan $($kalan.Count)"; $kalan | ForEach-Object { Oldur $_ }
  # Açılırken kapatılır
  foreach ($ms in 100, 300, 600, 900, 1300, 2000) {
    $k = Yeni $hepsi; [IO.File]::WriteAllText("$k\notlar.json", '[{"Metin":"önemli","X":300,"Y":60,"En":444,"Boy":500}]'); $p = Baslat $k; Start-Sleep -Milliseconds $ms
    $c = Kapat $p; if (-not $c) { $c = Kapat $p }; $n = [IO.File]::ReadAllText("$k\notlar.json").Contains('önemli'); $g = Gunluk $k
    Sonuc $(if ($c -and $n -and -not $g -and $p.ExitCode -eq 0) { 'ok' } else { 'HATA' }) "açılırken kapatıldı ($ms ms)" "kapandı $c, kod $($p.ExitCode), not duruyor $n $g $(Pen $p | ForEach-Object Yazi)"; Oldur $p
  }
  # Yazarken elektrik kesilir gibi öldürülür
  $k = Yeni 'pinkie'; [IO.File]::WriteAllText("$k\notlar.json", '[{"Metin":"önemli","X":300,"Y":60,"En":444,"Boy":500}]'); $kayip = 0
  foreach ($i in 1..8) {
    $p = Baslat $k; $null = Eksik $p @('pinkie'); $h = (Pen $p | Where-Object Ad -eq 'Pinkie')[0].H; $t = [Diagnostics.Stopwatch]::StartNew()
    $o = $ae::FromHandle($h).GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern); while ($t.ElapsedMilliseconds -lt 1200 + 77 * $i) { $o.Move(200 + $t.ElapsedMilliseconds % 200, 60) }
    Oldur $p; $f = @("$k\notlar.json", "$k\notlar.json.tmp" | Where-Object { Test-Path $_ })[0]; if (-not [IO.File]::ReadAllText($f).Contains('önemli')) { $kayip++ }
  }
  Sonuc $(if ($kayip) { 'HATA' } else { 'ok' }) 'kaydederken öldürüldü' "8 denemede kayıp: $kayip; bozuk: $(@(Get-ChildItem $k -Filter *.bozuk).Count)"
}

if ($Grup -eq 'dil') {
  foreach ($d in 'tr-TR', 'ar-SA', 'th-TH', 'fa-IR', 'de-DE') {
    Set-Culture $d
    $k = Yeni $hepsi; [IO.File]::WriteAllText("$k\notlar.json", '[{"Metin":"yarın 15:30 İĞNE\n100,5 + 20 =","X":300,"Y":60,"En":444,"Boy":500,"SonTarih":"2027-01-05","Hatirlatma":"2027-01-05 10:00"}]')
    Set-Content "$k\muzik.txt" '40.5', '300.25', '1', '0', '0'; Set-Content "$k\hava.txt" '700', '30.5', '1', '0', '0', 'Mersin', '36.8', '34.6'
    $p = Baslat $k; Bak "bölge $d" $p $k; Resim "dil-$d"
    $h = (Pen $p | Where-Object Ad -eq 'Pinkie')[0].H; $ae::FromHandle($h).GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern).Move(250, 80); Start-Sleep 2; $c = Kapat $p
    $j = [IO.File]::ReadAllText("$k\notlar.json"); Sonuc $(if ($c -and $j.Contains('2027-01-05 10:00') -and $j.Contains('"X":250')) { 'ok' } else { 'HATA' }) "bölge $d kayıt" $j; Oldur $p
    if ($d -in 'tr-TR', 'ar-SA', 'th-TH') { foreach ($t in '.\derle.ps1', '.\LimitWidget\test.ps1') { $o = powershell.exe -NoProfile -ExecutionPolicy Bypass -File $t 2>&1 | Out-String; Sonuc $(if ($LASTEXITCODE) { 'HATA' } else { 'ok' }) "bölge $d $t" $o.Trim().Substring(0, [Math]::Min(500, $o.Trim().Length)) } }
  }
}

if ($Grup -eq 'yuk') {
  function Olc($p) { $p.Refresh(); "bellek $([int]($p.PrivateMemorySize64 / 1MB)) MB, tutamaç $($p.HandleCount), GDI $([Api]::GetGuiResources($p.Handle, 0)), USER $([Api]::GetGuiResources($p.Handle, 1)), işlemci $([Math]::Round($p.TotalProcessorTime.TotalSeconds, 1)) sn" }
  $uzun = 'Uzun bir satır, içinde https://ornek.com ve yarın 15:30 var. 12 * 3 =\n' * 4000
  $k = Yeni 'pinkie'; [IO.File]::WriteAllText("$k\notlar.json", '[{"Metin":"' + $uzun + '","X":300,"Y":60,"En":444,"Boy":500}]'); $t = [Diagnostics.Stopwatch]::StartNew(); $p = Baslat $k; Bak '4000 satırlık not' $p $k @('pinkie') 40; Sonuc 'BAK' '4000 satır açılış' "$($t.Elapsed.TotalSeconds) sn; $(Olc $p)"; Oldur $p
  $n = 1..40 | ForEach-Object { '{"Metin":"not ' + $_ + '","X":' + (20 * $_) + ',"Y":' + (5 * $_) + ',"En":444,"Boy":500}' }
  $k = Yeni $hepsi; [IO.File]::WriteAllText("$k\notlar.json", "[$($n -join ',')]"); $t = [Diagnostics.Stopwatch]::StartNew(); $p = Baslat $k; $null = Eksik $p $hepsi 60; while (@(Pen $p | Where-Object Ad -eq 'Pinkie').Count -lt 40 -and $t.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 300 }
  Sonuc 'BAK' '40 defter açılış' "$($t.Elapsed.TotalSeconds) sn; $(@(Pen $p | Where-Object Ad -eq 'Pinkie').Count) defter; $(Olc $p)"; Bak '40 defter' $p $k; Oldur $p
  # Boşta işlemci ve bellek
  $k = Yeni $hepsi; $p = Baslat $k; $null = Eksik $p $hepsi; Start-Sleep 10; $a = Olc $p; $c = $p.TotalProcessorTime.TotalSeconds; Start-Sleep 60; $p.Refresh(); $b = Olc $p
  Sonuc 'BAK' 'boşta 60 saniye' "işlemci %$([Math]::Round(($p.TotalProcessorTime.TotalSeconds - $c) / 60 * 100, 2)); $a -> $b"
  # Seçim penceresinden aç kapa: sızıntı ve çökme
  Start-Process .\Widgy.exe; Start-Sleep 3; $s = $ae::FromHandle((Pen $p | Where-Object Ad -eq 'Widgy')[0].H)
  foreach ($w in $hepsi) {
    $d = $s.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition $ae::NameProperty, $adlar[$w])).GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    foreach ($i in 1..3) { $d.Toggle(); $d.Toggle() }; Start-Sleep 2; $a = Olc $p
    foreach ($i in 1..25) { $d.Toggle(); Start-Sleep -Milliseconds 60; $d.Toggle(); Start-Sleep -Milliseconds 60 }; Start-Sleep 5
    Bak "$w 25 kez aç kapa" $p $k; Sonuc 'BAK' "$w aç kapa ölçüm" "$a -> $(Olc $p)"
  }
  Oldur $p
}
if ($Grup -eq 'bos') {
  # Uzun süre açık durunca bellek ve tutamaç artıyor mu? Limitler asıl betikle okunur.
  $env:WIDGY_LIMIT_DENEME = $null; $k = Yeni $hepsi; $p = Baslat $k; $null = Eksik $p $hepsi; Start-Sleep 20
  foreach ($i in 0..8) { $p.Refresh(); Sonuc 'BAK' "açık duruyor, $($i * 45) sn" "bellek $([int]($p.PrivateMemorySize64 / 1MB)) MB, tutamaç $($p.HandleCount), GDI $([Api]::GetGuiResources($p.Handle, 0)), işlemci $([Math]::Round($p.TotalProcessorTime.TotalSeconds, 1)) sn"; Start-Sleep 45 }
  Bak 'altı dakika sonra' $p $k; Oldur $p
}
Write-Host "BITTI $Grup, hata: $script:hatali"
if ($script:hatali) { exit 1 }

