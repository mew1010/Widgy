# Widgy'yi kurar, günceller ya da kaldırır; yönetici yetkisi gerekmez. Notlara (Belgeler\Yapışkan Notlar) dokunmaz.
#   Ayrı kurulmuş eski Pinkie ve LimitWidget varsa ayarları alınır, sonra ikisi de silinir.
#   Widgy-Setup.exe bunu indirip çalıştırır; elle: powershell -ExecutionPolicy Bypass -File kurulum\install.ps1
#   -Uninstall  kaldırır (Ayarlar > Uygulamalar'daki "Kaldır" bunu çağırır)
# Kaynak GitHub'dan iner, Windows'un içindeki derleyiciyle derlenir, %LOCALAPPDATA%\Programs\Widgy içine konur.
#   -Sessiz     Widgy'nin içindeki güncelleyici kullanır: pencere ve soru yok, adımlar ve hata guncelleme.txt'ye yazılır
param([switch]$Uninstall, [switch]$Sessiz)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Windows PowerShell 5.1'de ilerleme çubuğu indirmeyi çok yavaşlatır
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$local = [Environment]::GetFolderPath('LocalApplicationData')
$dir = Join-Path $local 'Programs\Widgy'
$exe = Join-Path $dir 'Widgy.exe'
$limit = Join-Path $dir 'LimitWidget'
$data = Join-Path $local 'Widgy'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Widgy.lnk'
$progress = Join-Path $data 'guncelleme.txt'
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Widgy.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Widgy'
# Birleşmeden önceki iki program
$oldPinkie = Join-Path $local 'Programs\Pinkie'
$oldPinkieKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Pinkie'
$oldLimitLink = Join-Path ([Environment]::GetFolderPath('Startup')) 'Limitler.lnk'
$repo = 'https://github.com/mew1010/Widgy'
$branch = if ($env:WIDGY_BRANCH) { $env:WIDGY_BRANCH } else { 'main' }   # yalnız deneme için

function Write-Step($text) {
    Write-Host $text
    if ($Sessiz) { try { [IO.File]::WriteAllText($progress, $text) } catch { } }   # Widgy o an okuyor olabilir
}

# Zorla kapatılmaz: yazılmakta olan not kaybolmasın. Başka klasörden açılmış kopya da kapanır, çünkü aynı anda tek Widgy çalışır. Eski Pinkie de aynı işareti dinler.
function Stop-Widgy {
    $session = (Get-Process -Id $PID).SessionId
    $running = @(Get-Process Widgy, Pinkie -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })
    if (-not $running) { return }
    $closed = $false
    try {
        $signal = [Threading.EventWaitHandle]::OpenExisting('Local\YapiskanNotlarKapat')
        [void]$signal.Set(); $signal.Dispose(); $closed = $true
    } catch { }   # eski sürüm bu işareti bilmez
    foreach ($p in $running) { if (-not $closed -or -not $p.WaitForExit(15000)) { throw "$($p.ProcessName) açık ve kapatılamadı. Saatin yanındaki simgesine sağ tıklayıp Çıkış de (açık bir uyarısı varsa onu da kapat), sonra yeniden dene." } }
}

# Ayrı kurulmuş LimitWidget'ın klasörleri: başlangıç kısayolunun gösterdiği ve olağan yeri.
function Find-OldLimit {
    $found = @()
    if (Test-Path -LiteralPath $oldLimitLink) { $found += (New-Object -ComObject WScript.Shell).CreateShortcut($oldLimitLink).WorkingDirectory }
    $found += Join-Path $local 'LimitWidget'
    $found | Where-Object { $_ -and $_ -ne $limit -and (Test-Path -LiteralPath "$_\tepsi.ps1") } | Select-Object -Unique
}

$work = $null
try {
    Set-Location -LiteralPath $env:SystemRoot   # silinecek klasörde durulmasın
    if ($Uninstall) {
        Write-Host 'Widgy kaldırılıyor...'
        Stop-Widgy
        # Önce exe: silinemezse bu betik yerinde kalsın ki "Kaldır" yeniden denenebilsin.
        Remove-Item -LiteralPath $exe -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $exe) { throw "$exe silinemedi" }
        $files = @($startMenu, $desktop, $progress, "$dir\install.ps1", "$data\setup.log", "$data\secim.txt", "$data\muzik.txt", "$data\hava.txt", "$data\spotify.txt", "$data\hata.txt") + ('oku.ps1', 'giris.ps1', 'yaz.ps1', 'tepsi.ps1', 'widget.json', 'gecmis.jsonl' | ForEach-Object { "$limit\$_" })
        Remove-Item -LiteralPath $files -Force -ErrorAction SilentlyContinue
        Remove-Item -Path "$data\widgy-guncelle-*.ps1" -Force -ErrorAction SilentlyContinue
        foreach ($d in $limit, $dir, $data) { try { [IO.Directory]::Delete($d) } catch { } }   # yalnız boşsa silinir
        if ((Get-ItemProperty -Path $runKey -ErrorAction SilentlyContinue).Widgy) { Remove-ItemProperty -Path $runKey -Name Widgy }
        Remove-Item -LiteralPath $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host 'Kaldırıldı. Notların Belgeler klasöründeki "Yapışkan Notlar" içinde duruyor.'
        Start-Sleep -Seconds 4
        exit 0
    }

    if (-not [Environment]::Is64BitOperatingSystem) { throw 'Widgy 64 bit Windows 10/11 ister.' }
    # TEMP değil: kullanıcı adında Türkçe harf olunca kısa (8.3) yol olur, Windows PowerShell 5.1 bazen bulamaz
    $work = Join-Path $local ('Temp\widgy-kurulum-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $work | Out-Null

    Write-Step 'Widgy indiriliyor...'
    Invoke-WebRequest "$repo/archive/refs/heads/$branch.zip" -OutFile "$work\kaynak.zip" -UseBasicParsing
    Expand-Archive -LiteralPath "$work\kaynak.zip" -DestinationPath "$work\kaynak"
    $source = (Get-ChildItem -LiteralPath "$work\kaynak" -Directory | Select-Object -First 1).FullName

    Write-Step 'Derleniyor...'
    & (Join-Path $source 'derle.ps1') -BuildOnly | Where-Object { $_ -match '\berror\b' }
    Set-Location -LiteralPath $env:SystemRoot   # derle.ps1 kendi klasörüne geçer

    # Eski sürüm, yenisi hazır olunca kapanır.
    $first = -not (Test-Path -LiteralPath $uninstallKey)
    $hadPinkie = Test-Path -LiteralPath $oldPinkieKey
    $oldLimits = @(Find-OldLimit)
    New-Item -ItemType Directory -Force $dir, $limit, $data | Out-Null
    Copy-Item -LiteralPath (Join-Path $source 'Widgy.exe') -Destination "$exe.yeni" -Force
    Copy-Item -LiteralPath (Join-Path $source 'kurulum\install.ps1') -Destination $dir -Force
    $wasPinkie = @(Get-Process Pinkie -ErrorAction SilentlyContinue).Count -gt 0
    Stop-Widgy
    for ($i = 1; ; $i++) {   # kapanan exe'yi virüs tarayıcısı kısa süre tutabilir
        try { Move-Item -LiteralPath "$exe.yeni" -Destination $exe -Force; break }
        catch {
            if ($i -lt 10) { Start-Sleep -Seconds 1; continue }
            # eskisi yeniden açılsın (-Sessiz'de aşağıdaki catch açar)
            if ($Sessiz) { }
            elseif ($wasPinkie -and (Test-Path -LiteralPath "$oldPinkie\Pinkie.exe")) { Start-Process "$oldPinkie\Pinkie.exe" -WorkingDirectory $oldPinkie }
            elseif (Test-Path -LiteralPath $exe) { Start-Process $exe -ArgumentList '--autostart' -WorkingDirectory $dir }
            throw
        }
    }
    foreach ($f in 'oku.ps1', 'giris.ps1', 'yaz.ps1') { Copy-Item -LiteralPath "$source\LimitWidget\$f" -Destination $limit -Force }
    Remove-Item -LiteralPath "$limit\tepsi.ps1" -Force -ErrorAction SilentlyContinue   # 0.2.0'dan kalma

    # Eski LimitWidget: ayarları ve geçmişi alınır, kendisi kapatılıp silinir.
    foreach ($oldLimit in $oldLimits) {
        Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" |
            Where-Object { $_.CommandLine -and $_.CommandLine.Contains("$oldLimit\tepsi.ps1") } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        foreach ($f in 'widget.json', 'gecmis.jsonl') {
            $from = Get-Item -LiteralPath "$oldLimit\$f" -Force -ErrorAction SilentlyContinue
            $to = Get-Item -LiteralPath "$limit\$f" -Force -ErrorAction SilentlyContinue
            if ($from -and (-not $to -or $from.LastWriteTime -gt $to.LastWriteTime)) { Copy-Item -LiteralPath $from.FullName -Destination $limit -Force }   # en son kullanılan kalır
        }
        if ((Test-Path -LiteralPath "$oldLimit\.git") -or (Test-Path -LiteralPath "$(Split-Path $oldLimit)\.git")) { continue }   # kaynak kod deposu, kurulum değil
        # Yalnız kendi dosyaları; klasörde başka bir şey varsa o ve klasör kalır.
        $names = 'oku.ps1', 'giris.ps1', 'baslat.cmd', 'widget.json', 'gecmis.jsonl', 'gecmis.jsonl.tmp', 'tepsi.ps1'
        if ($oldLimit -eq (Join-Path $local 'LimitWidget')) { $names += 'test.ps1', 'paketle.ps1', 'README.md', '.gitignore', 'LimitWidget-Kur.cmd' }   # depodan elle kopyalanmışsa
        $files = $names | ForEach-Object { "$oldLimit\$_" }
        for ($i = 1; $i -le 10; $i++) {   # kapanan süreç dosyayı kısa süre tutabilir
            Remove-Item -LiteralPath $files -Force -ErrorAction SilentlyContinue
            if (-not @($files | Where-Object { Test-Path -LiteralPath $_ })) { break }
            Start-Sleep -Milliseconds 500
        }
        try { [IO.Directory]::Delete($oldLimit) } catch { }   # yalnız boşsa silinir
    }
    # Kullandığı widget'lar seçili gelsin.
    if (-not (Test-Path -LiteralPath "$data\secim.txt")) {
        [IO.File]::WriteAllLines("$data\secim.txt", [string[]]@($(if ($hadPinkie) { 'pinkie' }; if ($oldLimits) { 'limitler' })))
    }

    # Masaüstü simgesi bir kez konur; sonradan silindiyse güncelleme geri getirmez.
    $links = @($startMenu) + @(if (-not (Get-ItemProperty -Path $uninstallKey -ErrorAction SilentlyContinue).DesktopIcon) { $desktop })
    foreach ($path in $links) {
        try {
            $l = (New-Object -ComObject WScript.Shell).CreateShortcut($path)
            $l.TargetPath = $exe; $l.WorkingDirectory = $dir; $l.IconLocation = "$exe,0"; $l.Description = 'Widgy'; $l.Save()
        }
        catch { Write-Host "Kısayol konamadı ($path): $_" }   # klasör korumalı olabilir; kurulum sürsün
    }
    # İlk kurulumda Windows ile açılır; sonradan çark menüsünden kapatıldıysa güncelleme geri açmaz.
    $run = Get-ItemProperty -Path $runKey -ErrorAction SilentlyContinue
    if ($run.Widgy -or $run.Pinkie -or ($first -and -not $hadPinkie) -or (Test-Path -LiteralPath $oldLimitLink)) {
        if (-not (Test-Path $runKey)) { New-Item -Path $runKey | Out-Null }
        Set-ItemProperty -Path $runKey -Name Widgy -Value "`"$exe`" --autostart"
    }

    # Eski Pinkie'nin yerini Widgy aldı; notları ortak klasörde olduğu için aynen açılır.
    if ($run.Pinkie) { Remove-ItemProperty -Path $runKey -Name Pinkie }
    Remove-Item -LiteralPath $oldLimitLink, (Join-Path ([Environment]::GetFolderPath('Programs')) 'Pinkie.lnk'), "$oldPinkie\Pinkie.exe", "$oldPinkie\install.ps1", "$oldPinkie\Pinkie.exe.yeni", "$local\Pinkie\setup.log" -Force -ErrorAction SilentlyContinue
    foreach ($d in $oldPinkie, "$local\Pinkie") { try { [IO.Directory]::Delete($d) } catch { } }   # yalnız boşsa silinir
    Remove-Item -LiteralPath $oldPinkieKey -Recurse -Force -ErrorAction SilentlyContinue

    $version = ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -split '\.')[0..2] -join '.'
    New-Item -Path $uninstallKey -Force | Out-Null
    $values = @{ DisplayName = 'Widgy'; DisplayVersion = $version; Publisher = 'mew1010'; DisplayIcon = $exe
        InstallLocation = $dir; URLInfoAbout = $repo
        UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$dir\install.ps1`" -Uninstall" }
    foreach ($k in $values.Keys) { Set-ItemProperty -Path $uninstallKey -Name $k -Value $values[$k] }
    foreach ($k in 'NoModify', 'NoRepair', 'DesktopIcon') { Set-ItemProperty -Path $uninstallKey -Name $k -Value 1 -Type DWord }

    if ($Sessiz) { Remove-Item -LiteralPath $progress -Force -ErrorAction SilentlyContinue; Start-Process $exe -ArgumentList '--guncellendi' -WorkingDirectory $dir }
    else { Start-Process $exe -WorkingDirectory $dir }
    Write-Host "Widgy $version kuruldu ve açılıyor. Başlat menüsünde de var."
    if (-not $Sessiz -and -not [Console]::IsOutputRedirected) { Start-Sleep -Seconds 4 }   # pencere kapanmadan okunsun; Widgy-Setup.exe kendisi gösterir
}
catch {
    Write-Host "HATA: $_"
    if ($Sessiz) { try { [IO.File]::WriteAllText($progress, "$_") } catch { }
        # Widgy bu yüzden kapandıysa geri aç; nedeni oradan görünür.
        if (-not (Get-Process Widgy -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq (Get-Process -Id $PID).SessionId }) -and (Test-Path -LiteralPath $exe)) { Start-Process $exe -ArgumentList '--guncellenemedi' -WorkingDirectory $dir }
        exit 1
    }
    # Widgy-Setup.exe çıktıyı okur; Enter beklenmez
    if (-not [Console]::IsOutputRedirected) { Read-Host 'Kapatmak için Enter' | Out-Null }
    exit 1
}
finally {
    Remove-Item -LiteralPath "$exe.yeni" -Force -ErrorAction SilentlyContinue
    if ($Sessiz -and $PSCommandPath -like '*\widgy-guncelle-*.ps1') { Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue }   # Widgy'nin indirdiği geçici kopya
    if ($work) { Set-Location -LiteralPath $env:SystemRoot; Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
