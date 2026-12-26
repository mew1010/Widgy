# Builds Widgy.exe with the compiler that ships with Windows, then checks saving and loading.
# -BuildOnly skips the checks (the installer uses it).
param([switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
# A running exe cannot be overwritten, but it can be renamed.
$winmd = "$env:WINDIR\System32\WinMetadata"   # Müzik: Windows'un medya denetimi; Hava: konumu
$old = "eski-{0:yyyyMMddHHmmss}.exe" -f (Get-Date)
if (Test-Path Widgy.exe) { Move-Item Widgy.exe $old }
& "$net\csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:widgy.ico /resource:widgy.ico /resource:surum.json /out:Widgy.exe "/lib:$net\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll `
    /r:System.Runtime.Serialization.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.VisualBasic.dll /r:System.Security.dll `
    /r:$winmd\Windows.Foundation.winmd /r:$winmd\Windows.Media.winmd /r:$winmd\Windows.Storage.winmd /r:$winmd\Windows.Devices.winmd `
    /r:System.Runtime.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll Notlar.cs Sahne.cs Yazi.cs Simge.cs Aktar.cs Ekler.cs Esitle.cs Akilli.cs Ses.cs Yapraklar.cs Sablon.cs Cikartma.cs Widgy.cs Limitler.cs Muzik.cs Spotify.cs Hava.cs SesDuzeyi.cs Miknatis.cs Guncelle.cs
if ($LASTEXITCODE) {
    if (Test-Path $old) { Move-Item -Force $old Widgy.exe }
    throw 'Build failed'
}
Get-ChildItem eski-*.exe | ForEach-Object { try { [IO.File]::Delete($_.FullName) } catch {} }
if ($BuildOnly) { return }

# Load from bytes so the exe is not locked for the next build.
$asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot\Widgy.exe"))
$depo = $asm.GetType('Depo')
$dir = Join-Path $env:TEMP ('notlar-test-' + [guid]::NewGuid())
New-Item -ItemType Directory $dir | Out-Null
try {
    $f = "$dir\notlar.json"
    $list = $depo.GetMethod('Oku').Invoke($null, @($f))
    if ($list.Count -ne 0) { throw 'Missing file should give no notes' }
    $n = [Activator]::CreateInstance($asm.GetType('Not'))
    $n.Metin = [string][char]0x131 + [char]0x15F + "`r`n" + [char]11 + '"x"'
    $n.X = -12.5
    $list.Add($n)
    1..2 | ForEach-Object { $depo.GetMethod('Yaz').Invoke($null, @($f, $list)) }
    $back = $depo.GetMethod('Oku').Invoke($null, @($f))
    if ($back.Count -ne 1 -or $back[0].Metin -cne $n.Metin -or $back[0].X -ne -12.5) { throw 'Round trip failed' }
    [IO.File]::WriteAllText($f, '[{"Metin":"yar')
    $back = $depo.GetMethod('Oku').Invoke($null, @($f))
    if ($back.Count -ne 0 -or @(Get-ChildItem $dir -Filter *.bozuk).Count -ne 1) { throw 'Corrupt file was not kept' }
    [IO.File]::WriteAllText($f, '[{"Boy":220,"En":240,"Metin":"a","Renk":1,"X":1,"Y":2}]')
    $old = $depo.GetMethod('Oku').Invoke($null, @($f))[0]
    if ($old.Metin -ne 'a' -or $old.Liste -or $old.SonTarih -or $old.Silindi) { throw 'Old file format failed' }
    # Weather: next rain start/stop with the right Turkish suffix, city search, nearest province.
    $t0 = [DateTime]'2026-12-25'; $codes = @(3) * 48; 17..18 | ForEach-Object { $codes[$_] = 61 }; 23..24 | ForEach-Object { $codes[$_] = 73 }
    $times = 0..47 | ForEach-Object { '"' + $t0.AddHours($_).ToString('yyyy-MM-ddTHH:00') + '"' }
    $json = '{"utc_offset_seconds":10800,"current":{"temperature_2m":14.2,"weather_code":2,"is_day":1},"hourly":{"time":[' + ($times -join ',') + '],"temperature_2m":[' + ((0..47) -join ',') + '],"weather_code":[' + ($codes -join ',') + ']},"daily":{"time":["2026-12-25"],"weather_code":[null],"temperature_2m_max":[14],"temperature_2m_min":[7]}}'
    $hava = $asm.GetType('Hava'); $v = $asm.GetType('HavaVerisi')::Coz([Text.Encoding]::UTF8.GetBytes($json))
    $rain = 'ya' + [char]0x11F + 'mur'; $starts = 'ba' + [char]0x15F + 'l' + [char]0x131 + 'yor'
    foreach ($c in @(15.6, 3, $false, "17.00'de $rain $starts"), @(15.6, 3, $true, "17.00'de $rain"), @(17.2, 61, $false, "19.00'da $rain diniyor"), @(20, 3, $false, "23.00'te kar $starts"), @(23.5, 73, $false, "01.00'de kar diniyor"), @(26, 3, $false, $null)) {
        $got = $hava::Haber($v, $t0.AddHours($c[0]), $c[1], $c[2]); if ($got -ne $c[3]) { throw "Weather text failed: $got, expected $($c[3])" }
    }
    $sehir = $asm.GetType('Sehir')
    if ($sehir::Iller.Count -ne 81 -or $sehir::Ara('igd').Count -ne 1 -or $sehir::Ara('IST').Count -ne 1 -or $sehir::Ara('b').Count -ne 10) { throw 'City search failed' }
    if ($sehir::Yakin(36.6, 34.3).Ad -ne 'Mersin' -or $sehir::Yakin(52.5, 13.4)) { throw 'Nearest province failed' }
    $gun = $asm.GetType('Gun')
    if ($gun::Kalan(12) -notlike '12 g?n kald?' -or $gun::Kalan(-2) -notlike '2 g?n ge?ti') { throw 'Day text failed' }
    foreach ($c in @(29, $false), @(30, $true)) {
        $old.Silindi = $gun::Yaz([DateTime]::Today.AddDays(-$c[0]))
        if ($gun::CopSuresiDoldu($old) -ne $c[1]) { throw "Trash age $($c[0]) failed" }
    }
    $old.Silindi = $null
    if ($gun::CopSuresiDoldu($old)) { throw 'Live note treated as trash' }
    $old.Metin = 'ISPARTA ' + [char]0xD6 + 'zet'
    if (-not $old.Eslesir('ozet') -or -not $old.Eslesir(([char]0x131) + 'sparta') -or $old.Eslesir('yok')) { throw 'Search failed' }
    $old.Baslik = 'Kongre'
    if (-not $old.Eslesir('kongre') -or $old.Ozet() -ne 'Kongre') { throw 'Title failed' }
    $old = [Activator]::CreateInstance($asm.GetType('Not'))
    foreach ($c in @(-1, $true), @(5, $false)) {
        $old.Hatirlatma = $gun::SaatliYaz([DateTime]::Now.AddMinutes($c[0]))
        if ($gun::HatirlatmaGeldi($old) -ne $c[1]) { throw "Reminder $($c[0]) failed" }
    }
    # Daily reminder missed for three days: one alert, at the latest time, then quiet until tomorrow.
    $past = [DateTime]::Now.AddDays(-3).AddMinutes(-5)
    $old.Hatirlatma = $gun::SaatliYaz($past); $old.Tekrar = 1; $old.Hatirlatildi = $true
    if (-not $gun::HatirlatmaGeldi($old) -or $old.Hatirlatma -ne $gun::SaatliYaz($past.AddDays(3))) { throw 'Repeat failed' }
    $old.Hatirlatildi = $true
    if ($gun::HatirlatmaGeldi($old) -or $gun::SaatliYaz($gun::Sonraki($old)) -ne $gun::SaatliYaz($past.AddDays(4))) { throw 'Repeat next failed' }
    $old.Hatirlatildi = $false; $old.Ertelendi = $gun::SaatliYaz([DateTime]::Now.AddMinutes(10))
    if ($gun::HatirlatmaGeldi($old)) { throw 'Snooze failed' }
    $links = @($asm.GetType('Baglantilar')::Bul('bak (https://a.com/x_(y)), www.b.org. http://c.d/?q=1! file:///c:/x https://') | ForEach-Object { $_.Value })
    if (($links -join ' ') -ne 'https://a.com/x_(y) www.b.org http://c.d/?q=1') { throw "Links failed: $links" }
    # Formatted text: round trip, erasing a word; tearing keeps the format. (WPF undo works only in a shown window.)
    $y = [Activator]::CreateInstance($asm.GetType('Yazi'), @("bir iki uc`r`nson", '00001110', 'x', [double]24))
    if ($y.Text -cne "bir iki uc`nson" -or $y.Bicim -ne '00001110000000') { throw "Format failed: $($y.Bicim)" }
    $y.Cikar([int[]](4, 5, 6))
    if ($y.Text -cne "bir uc`nson" -or $y.Bicim -ne '0000000000') { throw "Erase failed: $($y.Text)" }
    $n = [Activator]::CreateInstance($asm.GetType('Not')); $n.Metin = 'a'; $n.Bicim = '1'; $n.YaziTipi = 2; $n.Punto = 9; $n.Git(1)
    $k = $n.Kopar(1)
    if ($k.Bicim -ne '1' -or $k.YaziTipi -ne 2 -or $k.Punto -ne 9 -or $n.Bicim) { throw 'Tear lost the format' }
    # Page tabs and paper type: saved, torn off and put back with the page; a tabbed blank page is kept.
    $n = [Activator]::CreateInstance($asm.GetType('Not')); $n.Metin = 'a'; $n.Kagit = 2; $n.Git(1); $n.Ayrac = 'x'; $n.AyracRenk = 3; $n.Git(0)
    $list = $depo.GetMethod('Oku').Invoke($null, @("$dir\yok.json")); $list.Add($n)
    $depo.GetMethod('Yaz').Invoke($null, @($f, $list)); $n = $depo.GetMethod('Oku').Invoke($null, @($f))[0]
    if ($n.Tumu().Count -ne 2 -or $n.Ayrac -ne $null) { throw 'Tabbed page was dropped' }
    $n.Git(2); $k = $n.Kopar(1)
    if ($k.Ayrac -ne 'x' -or $k.AyracRenk -ne 3 -or $k.Kagit -ne 2) { throw 'Tear lost the tab' }
    $n.Tak($k)
    if (@($n.Tumu() | Where-Object { $_.Ayrac -eq 'x' }).Count -ne 1) { throw 'Putting back lost the tab' }
    # Pages: turn, tear, put back. Trailing blank pages vanish; no text may be lost.
    $n = [Activator]::CreateInstance($asm.GetType('Not'))
    $n.Metin = 'bir'; $n.Git(1); $n.Metin = 'iki'; $n.Git(2); $n.Metin = 'uc'; $n.Git(1)
    $all = { ($n.Tumu() | ForEach-Object { $_.Metin }) -join ',' }
    if ((& $all) -ne 'bir,iki,uc' -or $n.Numara -ne 2 -or -not $n.Eslesir('uc')) { throw 'Pages failed' }
    $n.Git(2); $n.Git(3); $n.Git(2)
    if ((& $all) -ne 'bir,iki,uc') { throw 'Blank page was kept' }
    $k = $n.Kopar(77)
    if ($k.Metin -ne 'iki' -or $k.Numara -ne 2 -or (& $all) -ne 'bir,uc' -or $n.Metin -ne 'uc' -or -not $n.Artiklar.Contains(77)) { throw 'Tear failed' }
    $list = $depo.GetMethod('Oku').Invoke($null, @("$dir\yok.json")); $list.Add($n); $list.Add($k)
    $depo.GetMethod('Yaz').Invoke($null, @($f, $list))
    $back = $depo.GetMethod('Oku').Invoke($null, @($f)); $n = $back[0]; $k = $back[1]
    $n.Tak($k)
    if ((& $all) -ne 'bir,iki,uc' -or $n.Metin -ne 'iki' -or $n.Artiklar.Count) { throw 'Put back failed' }
    $n = [Activator]::CreateInstance($asm.GetType('Not')); $n.Metin = 'tek'; $n.Git(1); $k = $n.Kopar(5)
    if ((& $all) -ne '' -or $n.Numara -ne 2 -or $k.Numara -ne 1) { throw 'Only page tear failed' }
    $n.Tak($k)
    if ((& $all) -ne 'tek') { throw 'Only page put back failed' }
    if ($n.Numara -ne 1 -or $n.SonNumara -ne 1) { throw 'Page number was not released' }
    # Always tearing the first page: numbers go on, and any put-back order restores the notebook.
    $torn = foreach ($i in 1..3) { $n.Metin = "s$i"; $n.Git($n.Sira + 1); $n.Kopar(100 + $i) }
    if (($torn.Numara -join ',') -ne '1,2,3' -or $n.Numara -ne 4) { throw "Torn numbers failed: $($torn.Numara)" }
    $n.Metin = 's4'
    foreach ($i in 1, 2, 0) { $n.Tak($torn[$i]) }
    if ((& $all) -ne 's1,s2,s3,s4' -or (($n.Tumu() | ForEach-Object { $_.Numara }) -join ',') -ne '1,2,3,4') { throw 'Put back order failed' }
    # Files saved before pages had numbers.
    [IO.File]::WriteAllText($f, '[{"Metin":"d","Artiklar":[7,8,9],"Onceki":[{"Metin":"a"}],"Sonraki":[]},{"Iz":7,"Yer":1,"Metin":"b"},{"Iz":8,"Yer":1,"Metin":"c"},{"Iz":5,"Yer":2}]')
    $back = $depo.GetMethod('Oku').Invoke($null, @($f))
    if (($back.Numara -join ',') -ne '4,2,3,3' -or $back[0].Onceki[0].Numara -ne 1 -or $back[0].SonNumara -ne 4) { throw "Old page numbers failed: $($back.Numara)" }
    # Claude copy: trash stays out, a torn page goes inside its notebook, an added page goes last.
    [IO.File]::WriteAllText($f, '[{"Baslik":"D","Metin":"b","Numara":2,"SonNumara":3,"Artiklar":[7],"Onceki":[{"Metin":"a","Numara":1}]},{"Iz":7,"Metin":"c","Numara":3},{"Metin":"cop","Silindi":"2026-01-01"}]')
    $back = $depo.GetMethod('Oku').Invoke($null, @($f))
    $back[0].SonaEkle('yeni', 'id1')
    $c = $asm.GetType('Esitleme').GetMethod('Kopya').Invoke($null, @(, $back))
    $got = ($c | ForEach-Object { $_.Ad + ':' + (($_.Sayfalar | ForEach-Object { "$($_.No)$($_.Metin)$($_.Yirtik)" }) -join ',') }) -join ' '
    if ($got -ne 'D:1aFalse,2bFalse,3cTrue,4yeniFalse' -or $back[0].Metin -ne 'b') { throw "Claude copy failed: $got" }
    # The id of an added page survives saving and turning pages, and the name does not change with the open page.
    $back[0].Git(2); $back[0].Baslik = ''
    $depo.GetMethod('Yaz').Invoke($null, @($f, $back))
    $n = $depo.GetMethod('Oku').Invoke($null, @($f))[0]
    if ($n.GelenId -ne 'id1' -or $n.Ozet() -ne 'yeni' -or $n.Ad() -ne 'a') { throw "Page id or name failed: $($n.GelenId) $($n.Ad())" }
    $n.Baslik = ('x' * 39) + [char]::ConvertFromUtf32(0x1F600)
    if ($n.Ozet() -ne (('x' * 39) + [char]0x2026)) { throw 'Summary cut an emoji in half' }
    # Line sums: Turkish numbers, only a line that ends with "=", nothing for phones, dates or broken input.
    $sum = $asm.GetType('Hesap').GetMethod('Bul')
    foreach ($t in @(@('450 + 120 =', '570'), @('1.250*2=', '2.500'), @('1,5 x 3 = ', '4,5'), @('Pazar: (2+3)*4 =', '20'), @('- 5+3 =', '8'), @('1. 5+3 =', '8'), @('12.50+1 =', '13,5'),
        @('2+3*4=', '14'), @('100 TL + 50 + 25 =', ''), @('100 TL -50 + 25 =', ''), @('2 kg x 30 + 10 =', ''), @('0.250 x 4 =', ''), @('Fax 5+3 =', '8'), @('Market - 5+3 =', '8'), @('3 - -2 =', '5'), @('5/0 =', ''), @('0532 - 5 =', ''), @('24.12.2026 - 3 =', ''), @('x = 5', ''), @('570 =', ''), @('(2+3 =', ''), @("5+3 =`n1+1", '8'), @('99999999999999999999*99999999999999999999 =', ''))) {
        $got = ($sum.Invoke($null, @($t[0])) | ForEach-Object { $_.Yazi }) -join '|'
        if ($got -ne $t[1]) { throw "Sum failed: $($t[0]) gave '$got'" }
    }
    # Dates in text, read on Wednesday 23 December 2026, 14:00.
    $find = $asm.GetType('Tarih').GetMethod('Bul')
    $simdi = New-Object DateTime 2026, 12, 23, 14, 0, 0
    foreach ($t in @(@('Yar\u0131n 15:30 di\u015f\u00e7i', '24.12.2026 15:30'), @('cumaya rapor', '25.12.2026 09:00'), @('haftaya sal\u0131 10:00', '29.12.2026 10:00'), @("ay\u0131n 5'inde kira", '05.01.2027 09:00'),
        @('\u00f6b\u00fcr g\u00fcn \u00f6\u011fleden sonra 3 bu\u00e7uk', '25.12.2026 15:30'), @("ak\u015fam 8'de", '23.12.2026 20:00'), @('2 saat sonra', '23.12.2026 16:00'), @('\u00e7ar\u015famba 10:00', '30.12.2026 10:00'),
        @('5 ocak 2027', '05.01.2027 09:00'), @('07.02.2027 saat 9', '07.02.2027 09:00'), @('cuma 12.50 tl', '25.12.2026 09:00'), @('saat 11:00, cuma', '25.12.2026 11:00'), @('13:00', '24.12.2026 13:00'),
        @('5 Ocak Sal\u0131 14:30', '05.01.2027 14:30'), @('Sal\u0131, 5 ocak 14:30', '05.01.2027 14:30'), @('1,5 saat sonra', ''), @('yar\u0131n \u0661\u0665:\u0663\u0660', '24.12.2026 09:00'),
        @('23 aral\u0131k toplant\u0131', ''), @('yar\u0131n gece 12', '25.12.2026 00:00'), @('05.01.2027 sal\u0131 g\u00fcn\u00fc saat 9', '05.01.2027 09:00'), @("5 ocak'ta", '05.01.2027 09:00'), @('bug\u00fcn', ''), @('31 \u015fubat', ''), @('0532 123 45 67', ''), @('pazarlama', ''), @('3/4 elma', ''), @('5 ocak 2020', ''), @('12.50 tl', ''))) {
        $text = [regex]::Unescape($t[0])
        $got = @($find.Invoke($null, @($text, $simdi)) | ForEach-Object { $_.An.ToString('dd.MM.yyyy HH:mm', [Globalization.CultureInfo]::InvariantCulture) } | Select-Object -Unique) -join '|'
        if ($got -ne $t[1]) { throw "Date failed: $text gave '$got'" }
    }
    # Month page: a weekly reminder shows on its later weeks, a due date only on its day.
    $n = New-Object ($asm.GetType('Not')); $n.SonTarih = '2026-12-30'; $n.Hatirlatma = '2026-12-23 10:00'; $n.Tekrar = 7
    $liste = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($asm.GetType('Not'))); $liste.Add($n)
    $got = (22, 23, 24, 30 | ForEach-Object { $gun::Olaylar($liste, [DateTime]"2026-12-$_").Count }) -join ','
    if ($got -ne '0,1,0,2') { throw "Month page failed: $got" }
    # A torn sheet put into another notebook goes last with a new number.
    $d = New-Object ($asm.GetType('Not')); $d.Metin = 'a'; $k = New-Object ($asm.GetType('Not')); $k.Metin = 'k'; $k.Iz = 5; $k.Numara = 9
    $d.SonaTak($k)
    if ($d.Metin -ne 'k' -or $d.Numara -ne 2 -or $d.Tumu().Count -ne 2) { throw "Sheet into another notebook failed: $($d.Metin) $($d.Numara)" }
    if ($asm.GetType('Ses').GetMethod('Dalga').Invoke($null, @([Enum]::ToObject($asm.GetType('Ses+Tur'), 0))).Length -lt 1000) { throw 'Sound is empty' }
    # Templates: built-in text and marks line up, own ones reopen finished items and leave pictures out.
    $sablon = $asm.GetType('Sablon')
    foreach ($h in $sablon.GetMethod('Hazir').Invoke($null, @([DateTime]'2026-12-23'))) { if ($h.Metin.Length -ne $h.Bicim.Length -or $h.Metin.Contains('*')) { throw "Template broken: $($h.Baslik)" } }
    foreach ($t in @(@('2026-12-23', "21 $([char]0x2013) 27 "), @('2026-12-26', '28 '), @('2026-12-27', '28 '))) { if (-not $sablon.GetMethod('Hazir').Invoke($null, @([DateTime]$t[0]))[1].Metin.StartsWith($t[1])) { throw "Week failed: $($t[0])" } }
    $k = New-Object ($asm.GetType('Not')); $c = $asm.GetType('NotPenceresi').GetField('Bitti').GetValue($null); $k.Metin = "${c}a`nb`n${c}cd"; $k.Bicim = '00100102'.PadRight($k.Metin.Length, '3'); $k.Liste = $true
    $k.Resimler = [Collections.Generic.List[string]]@('x.png')
    $y = $sablon::Yap($k, 'ad')
    if ($y.Metin -ne "a`nb`ncd" -or $y.Bicim -ne '100133' -or -not $y.Liste -or $y.Resimler) { throw "Own template failed: $($y.Metin) $($y.Bicim)" }
    # A page that only holds a sticker is not blank, survives turning and saving.
    $n = New-Object ($asm.GetType('Not')); $n.Cikartmalar = [Activator]::CreateInstance([Collections.Generic.List``1].MakeGenericType($asm.GetType('Cikartma')))
    $c = New-Object ($asm.GetType('Cikartma')); $c.Tur = 5; $c.X = 12.5; $n.Cikartmalar.Add($c); $n.Git(1); $n.Git(0)
    if ($n.BosSayfa -or $n.Cikartmalar[0].X -ne 12.5) { throw 'Sticker lost' }
    $n.Git(1); if ($n.Cikartmalar -or -not $n.Onceki[0].Cikartmalar) { throw 'Sticker on the wrong page' }
    # Limit widget: alerts on crossing 70/90 and on reset; reader output with nulls is understood.
    $lw = $asm.GetType('LimitWidget')
    $got = (@(60, 72), @(72, 80), @(80, 100), @(100, 3), @(3, 95) | ForEach-Object { $lw::Haber($_[0], $_[1]) }) -join ','
    if ($got -ne '70,0,90,-1,90') { throw "Limit alerts failed: $got" }
    $v = $lw::Coz([Text.Encoding]::UTF8.GetBytes('{"at":"2026-12-24T10:00:00+03:00","claude":{"plan":"Claude Max","limits":[{"window":"weekly","model":null,"used":9,"reset":null,"today":1.5,"days":[null,2,0,null,1,3,1.5]},{"window":"5h","model":null,"used":34.5,"reset":"2026-12-24T12:00:00+03:00","today":null}]},"gemini":{"login":true,"missing":true},"chatgpt":null}'))
    if ($v.Claude.Asil.Dolu -ne 34.5 -or -not $v.Claude.Asil.Biter -or $v.Claude.Genel('weekly').Gunler.Count -ne 7 -or -not $v.Gemini.Eklenmemis -or $v.ChatGPT) { throw 'Limit data failed' }
    # Music: the player's name in Windows matches its process in the volume mixer.
    $sd = $asm.GetType('SesDuzeyi')
    foreach ($t in @('Spotify.exe', 'Spotify', $true), @('SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify', 'Spotify', $true), @('MSEdge', 'msedge', $true), @('Spotify.exe', 'chrome', $false), @($null, 'chrome', $false)) { if ($sd::AyniProgram($t[0], $t[1]) -ne $t[2]) { throw "Volume match failed: $t" } }
    # Artist click: Spotify gets a search address, other players none (their own window opens).
    $mw = $asm.GetType('MuzikWidget')
    if ($mw::SpotifyAdresi('Spotify.exe', 'A & B') -ne 'spotify:search:A%20%26%20B' -or $mw::SpotifyAdresi('MSEdge', 'A')) { throw 'Artist address failed' }
    # Spotify: only playlists have songs to show; the PKCE hash matches the example in RFC 7636.
    $sp = $asm.GetType('SpotifyHesabi')
    if ($sp::ListeNo('spotify:playlist:37i9dQ') -ne '37i9dQ' -or $sp::ListeNo('spotify:user:a:playlist:x1') -ne 'x1' -or $sp::ListeNo('spotify:album:x1') -or $sp::ListeNo('spotify:playlist:x/../y') -or $sp::ListeNo($null)) { throw 'Playlist address failed' }
    if (-not $sp::Begenilen('spotify:user:a:collection') -or $sp::Begenilen('spotify:album:x')) { throw 'Liked songs failed' }
    if ($sp::Ozet('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk') -ne 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM') { throw 'PKCE failed' }
    # Magnet: snaps to a near edge and lines up the ends; far or overlapping widgets are left alone.
    $mk = $asm.GetType('Miknatis')
    $r = { param($x, $y, $w, $h) New-Object Windows.Rect $x, $y, $w, $h }
    foreach ($t in @(@(292, 105), '8,-5'), @(@(292, 180), '8,0'), @(@(280, 100), '0,0'), @(@(605, 100), '-5,0'), @(@(450, 193), '0,7'), @(@(292, 300), '0,0')) {
        $k = $mk::Kayma([Windows.Rect[]]@(& $r $t[0][0] $t[0][1] 100 100), [Windows.Rect[]]@(& $r 400 100 200 100))
        if ("$($k.X),$($k.Y)" -ne $t[1]) { throw "Magnet failed: $($t[0]) gave $($k.X),$($k.Y)" }
    }
    if (-not $mk::Degiyor((& $r 300 150 100 100), (& $r 400 100 200 100)) -or $mk::Degiyor((& $r 296 100 100 100), (& $r 400 100 200 100)) -or $mk::Degiyor((& $r 300 250 100 100), (& $r 400 100 200 100))) { throw 'Magnet touch failed' }
    # A card whose saved place is off screen goes next to the others, not on top; with no room it stays.
    $list = New-Object 'Collections.Generic.List[Windows.Rect]'; $list.Add((& $r 744 560 280 160))
    foreach ($t in @(@(824, 650, 200, 70), '824,482'), @(@(24, 560, 200, 70), '24,560')) {
        $k = $mk::BosYer((& $r $t[0][0] $t[0][1] $t[0][2] $t[0][3]), (& $r 0 0 1024 720), $list); if ("$($k.X),$($k.Y)" -ne $t[1]) { throw "Free place failed: $($k.X),$($k.Y)" }
    }
    $k = $mk::BosYer((& $r 0 0 100 100), (& $r 0 0 120 120), [Collections.Generic.List[Windows.Rect]]@(& $r 0 0 120 120)); if ("$($k.X),$($k.Y)" -ne '0,0') { throw 'Full screen place failed' }
    # Updater: numeric version order; the version file matches the exe, or installed copies would update forever.
    $sb = $asm.GetType('SurumBilgisi')
    if (-not $sb::Yeni('0.10.0', '0.9.1') -or $sb::Yeni('0.5.0', '0.5.0') -or $sb::Yeni('0.4.9', '0.5.0') -or $sb::Yeni('x', '0.5.0')) { throw 'Version order failed' }
    $s = $asm.GetManifestResourceStream('surum.json'); $v = $sb::Coz($s); $s.Dispose()
    if ($v.Surum -ne $asm.GetName().Version.ToString(3) -or -not $v.Yenilikler.Count) { throw "surum.json ($($v.Surum)) does not match the exe" }
    # An unexpected error must not close the app; it is logged once.
    $app = [Activator]::CreateInstance($asm.GetType('Uygulama'), [object[]]@("$dir\hata-notlar.json", "$dir\secim.txt"))
    $app.GetType().GetField('acildi', 'NonPublic, Instance').SetValue($app, $true)
    1..2 | ForEach-Object { [void]$app.Dispatcher.BeginInvoke([Action] { [int]::Parse('beklenmeyen') }) }
    $app.Dispatcher.Invoke([Action] { }, [Windows.Threading.DispatcherPriority]::Background)
    $app.GetType().GetField('tepsi', 'NonPublic, Instance').GetValue($app).Dispose()
    if (@(Select-String -LiteralPath "$dir\hata.txt" -Pattern '^\d{4}-.*Widgy').Count -ne 1) { throw 'Unexpected error was not logged once' }
    'OK'
} finally { [IO.Directory]::Delete($dir, $true) }
