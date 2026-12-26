# Claude, Gemini ve ChatGPT (Codex) plan limitlerini okur. yaz.ps1, giris.ps1 ve test.ps1 bu dosyayı içine alır.
$ErrorActionPreference = 'Stop'
$accounts = 'Claude', 'Gemini', 'ChatGPT'

# Masaüstü uygulaması claude.exe'yi sürüm adlı klasörde tutar ve güncellemede değiştirir; en yenisini al.
# Kurucu PATH'i değiştirir ama açık programlar bunu görmez; kurulum yerine de bak. Program yoksa boş döner.
function Find-App($name) {
  if ($name -eq 'Gemini') { return Get-Item "$env:LOCALAPPDATA\agy\bin\agy.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName }
  if ($name -eq 'ChatGPT') {
    $exe = "$env:LOCALAPPDATA\Programs\OpenAI\Codex\bin\codex.exe"
    if (Test-Path -LiteralPath $exe) { return $exe }
    return Get-Command codex.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1 | ForEach-Object Source
  }
  $found = @(Get-Item "$env:LOCALAPPDATA\Claude-Data\*\claude-code\*\*\claude.exe" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending) +
    @(Get-Item "$env:USERPROFILE\.local\bin\claude.exe" -ErrorAction SilentlyContinue)
  if ($found) { return $found[0].FullName }
  # WindowsApps'teki Claude.exe masaüstü uygulamasıdır, limit okuyamaz.
  Get-Command claude -CommandType Application -ErrorAction SilentlyContinue | Where-Object Source -notlike '*\Microsoft\WindowsApps\*' |
    Select-Object -First 1 | ForEach-Object Source
}

# -Talk: giriş açık kalır, süreç karşılıklı konuşmak için olduğu gibi döner.
function Start-App($exe, $arguments, [switch]$Talk) {
  $p = New-Object Diagnostics.Process
  $p.StartInfo = New-Object Diagnostics.ProcessStartInfo $exe, $arguments -Property @{
    UseShellExecute = $false; CreateNoWindow = $true; WorkingDirectory = [IO.Path]::GetTempPath()
    RedirectStandardInput = $true; RedirectStandardOutput = $true; StandardOutputEncoding = [Text.Encoding]::UTF8
  }
  [void]$p.Start()
  if ($Talk) { return $p }
  $p.StandardInput.Close()
  [pscustomobject]@{ process = $p; out = $p.StandardOutput.ReadToEndAsync() }
}

function Wait-App($app) {
  $p = $app.process; $out = $app.out
  try {
    if (-not $p.WaitForExit(60000)) { $p.Kill(); throw 'Program 60 saniyede yanıt vermedi' }
    if (-not $out.Wait(5000)) { throw 'Çıktı kapanmadı' } # Arkada kalan bir alt süreç çıktıyı açık tutabilir.
    [pscustomobject]@{ code = $p.ExitCode; text = $out.Result }
  } finally { $p.Dispose() }
}

# Hata kodunda da çıktıda açıklayıcı JSON olabilir.
function Wait-Json($app) {
  $r = Wait-App $app
  if (-not $r.text.Trim()) { throw "Boş çıktı (kod $($r.code))" }
  $r.text | ConvertFrom-Json
}

# Codex uygulama sunucusu: her satır bir JSON iletisi.
function Send-Codex($p, $json) {
  $bytes = [Text.Encoding]::UTF8.GetBytes("$json`n") # StandardInput'un kendisi başa BOM koyabilir.
  $p.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
  $p.StandardInput.BaseStream.Flush()
}

function Receive-Codex($p, $id) {
  $end = (Get-Date).AddSeconds(60)
  while ($true) {
    $line = $p.StandardOutput.ReadLineAsync()
    if (-not $line.Wait([int][math]::Max(0.0, ($end - (Get-Date)).TotalMilliseconds))) { throw 'Codex 60 saniyede yanıt vermedi' }
    if ($null -eq $line.Result) { throw 'Codex yanıt vermeden kapandı' }
    $message = $line.Result | ConvertFrom-Json
    if ($message.id -ne $id -or $message.method) { continue } # Araya giren bildirimler.
    if ($message.error) { throw "Codex: $($message.error.message)" }
    return $message.result
  }
}

function Stop-Codex($p) {
  try {
    $p.StandardInput.Close()
    if (-not $p.WaitForExit(2000)) { $p.Kill() }
  } catch { } finally { $p.Dispose() }
}

$months = 'jan', 'feb', 'mar', 'apr', 'may', 'jun', 'jul', 'aug', 'sep', 'oct', 'nov', 'dec'
# "Dec 30, 12pm (Europe/Istanbul)" ya da "8pm (Europe/Istanbul)"; saat dilimi bu bilgisayarınki.
function ConvertTo-Reset($text, [datetime]$now) {
  if ($text -notmatch '^(?:([a-z]{3})[a-z]* (\d{1,2})(?:,? (\d{4}))?(?:,| at)? )?(\d{1,2})(?::(\d{2}))?\s?([ap])m') { return }
  $m = $Matches
  $clock = New-TimeSpan -Hours ([int]$m[4] % 12 + $(if ($m[6] -eq 'p') { 12 } else { 0 })) -Minutes ([int]$m[5])
  if ($m[1]) {
    $year = if ($m[3]) { [int]$m[3] } else { $now.Year }
    $d = (New-Object datetime $year, ([array]::IndexOf($months, $m[1].ToLowerInvariant()) + 1), 1).AddDays([int]$m[2] - 1) + $clock
    if (-not $m[3] -and ($now - $d).TotalDays -gt 180) { $d = $d.AddYears(1) }
  } else {
    $d = $now.Date + $clock
    if (($now - $d).TotalMinutes -gt 5) { $d = $d.AddDays(1) }
  }
  ([datetimeoffset]$d).ToString('o')
}

function ConvertFrom-ClaudeUsage($text, [datetime]$now) {
  $rows = [regex]::Matches(($text -replace "`r"), '(?im)^\W*Current (session|week)(?: \(([^)]+)\))?:?\s*(\d+(?:\.\d+)?)% used(?:.*?resets (.+))?$')
  if (-not $rows.Count) { throw "Claude limit çıktısı okunamadı ($text)" }
  foreach ($row in $rows) {
    $scope = $row.Groups[2].Value
    [pscustomobject]@{
      window = if ($row.Groups[1].Value -eq 'session') { '5h' } else { 'weekly' }
      model = $(if ($scope -and $scope -ne 'all models') { $scope -replace ' only$' })
      used = [double]$row.Groups[3].Value
      reset = ConvertTo-Reset $row.Groups[4].Value $now
      today = $null
    }
  }
}

function ConvertFrom-GeminiUsage($json) {
  $group = $json.command.data.groups | Where-Object name -match 'gemini' | Select-Object -First 1
  if (-not $group) { throw 'Gemini limit çıktısı okunamadı' }
  foreach ($b in $group.buckets) {
    [pscustomobject]@{ window = $b.window; model = $null; used = (1 - [double]$b.remaining_fraction) * 100; reset = $b.reset_time; today = $null }
  }
}

# Pencere uzunluğu pakete göre değişir; ücretsiz pakette tek ve uzun pencere olabilir.
function ConvertFrom-CodexUsage($json) {
  $rows = foreach ($slot in 'primary', 'secondary') {
    $w = $json.rateLimits.$slot
    if (-not $w) { continue }
    $minutes = if ($w.windowDurationMins) { $w.windowDurationMins } elseif ($slot -eq 'primary') { 300 } else { 10080 }
    [pscustomobject]@{
      window = if ($minutes -le 1440) { '5h' } elseif ($minutes -le 10080) { 'weekly' } else { 'monthly' }
      model = $null
      used = [double]$w.usedPercent
      reset = $(if ($w.resetsAt) { [datetimeoffset]::FromUnixTimeSeconds($w.resetsAt).ToString('o') })
      today = $null
    }
  }
  if (-not $rows) { throw 'Codex limit çıktısı okunamadı' }
  $rows
}

function Format-Plan($name, $plan) {
  if ($plan -match '^[a-z]+$' -and $plan -ne 'unknown') { "$name $($plan.Substring(0, 1).ToUpperInvariant())$($plan.Substring(1))" }
}

$week = 7 * 864e5
function Get-Ms([datetimeoffset]$time) { $time.ToUnixTimeMilliseconds() }

# Haftalık limitten gece yarısından beri harcanan yüzde. Gün içinde sıfırlandıysa önceki pencerenin payı da eklenir.
# Gece yarısından önce okuma yoksa bugünün ilk okumasından sayar, eksik kalabilir.
function Get-SpentToday($used, $reset, $samples, [datetime]$now) {
  if (-not $reset) { return 0 }
  $midnight = Get-Ms $now.Date
  $start = (Get-Ms $reset) - $week
  $spent = {
    param($list, $end)
    $base = @($list | Where-Object at -le $midnight)[-1]
    if (-not $base) { $base = @($list)[0] }
    if ($base) { [math]::Max(0.0, $end - $base.used) } else { 0 }
  }
  if ($start -le $midnight) { return & $spent @($samples | Where-Object at -ge $start) $used }
  $old = @($samples | Where-Object { $_.at -lt $start -and $_.at -ge $start - $week })
  $used + (& $spent $old $(if ($old) { $old[-1].used }))
}

# Son 7 günün her birinde haftalık limitten harcanan yüzde; okuma olmayan gün boş.
function Get-DailySpend($samples, [datetime]$now) {
  $first = $now.Date.AddDays(-6)
  $days = New-Object object[] 7
  $peak = $null
  foreach ($s in $samples) {
    # Gemini'nin yüzdesi bir iki puan geri oynayabiliyor; ancak belirgin düşüş sıfırlanmadır.
    $reset = $null -ne $peak -and ($s.used -lt $peak - 5 -or $s.used -lt $peak / 2)
    $add = if ($null -eq $peak) { 0 } elseif ($reset) { $s.used } else { [math]::Max(0.0, $s.used - $peak) }
    if ($null -eq $peak -or $reset -or $s.used -gt $peak) { $peak = $s.used }
    $day = ([datetimeoffset]::FromUnixTimeMilliseconds($s.at).LocalDateTime.Date - $first).Days
    if ($day -ge 0 -and $day -le 6) { $days[$day] += $add }
  }
  , $days
}

$historyFile = "$PSScriptRoot\gecmis.jsonl"
$history = $null

function Import-History {
  $script:history = @()
  if (-not (Test-Path -LiteralPath $historyFile)) { return }
  $lines = [IO.File]::ReadAllLines($historyFile)
  $oldest = (Get-Ms (Get-Date)) - $week
  $kept = New-Object Collections.Generic.List[string]
  $script:history = @(foreach ($line in $lines) {
    try { $row = $line | ConvertFrom-Json } catch { continue } # Yarım kalmış satır.
    if ($row.at -gt $oldest) { $row; $kept.Add($line) }
  })
  if ($kept.Count -eq $lines.Count) { return }
  try {
    [IO.File]::WriteAllLines("$historyFile.tmp", $kept)
    [IO.File]::Replace("$historyFile.tmp", $historyFile, [NullString]::Value)
  } catch { } # Eski satırlar bir sonraki açılışta temizlenir.
}

# Okumayı geçmişe ekler, haftalık limite bugün harcananı (today) yazar.
function Add-History($data) {
  if ($null -eq $script:history) { Import-History }
  $now = Get-Date
  $row = [ordered]@{ at = Get-Ms $now }
  foreach ($account in 'claude', 'gemini', 'chatgpt') { # Geçmişteki anahtarlar küçük harfli.
    foreach ($limit in $data.$account.limits) {
      $key = (@($account, $limit.window, $limit.model) | Where-Object { $_ }) -join ' '
      if ($limit.window -eq 'weekly') {
        $samples = @(foreach ($r in $script:history) { if ($null -ne $r.$key) { [pscustomobject]@{ at = $r.at; used = $r.$key } } })
        $limit.today = Get-SpentToday $limit.used $limit.reset $samples $now
        $days = Get-DailySpend $samples $now
        $days[6] = $limit.today
        $limit | Add-Member days $days
      }
      $row[$key] = $limit.used
    }
  }
  if ($row.Count -eq 1) { return }
  # Her okuma yazılırsa yedi günde on bin satır birikir ve hepsi her okumada çözülür; on dakikada bir yeter.
  $last = @($script:history)[-1]
  if ($last -and $row.at - $last.at -lt 595000 -and -not @($row.Keys | Where-Object { $null -eq $last.$_ })) { return }
  $oldest = $row.at - $week
  $script:history = @($script:history | Where-Object at -gt $oldest) + [pscustomobject]$row
  try { [IO.File]::AppendAllText($historyFile, "$([pscustomobject]$row | ConvertTo-Json -Compress)`n") } catch { } # Geçmiş yazılamazsa limitler yine görünsün.
}

# Hesapları aynı anda okur. $names verilirse yalnızca onları; ötekiler boş kalır.
function Read-Limits($names = $accounts) {
  $names = @($names | Select-Object -Unique)
  $data = [pscustomobject]@{ at = (Get-Date).ToString('o'); claude = $null; gemini = $null; chatgpt = $null }
  $exe = @{}; $app = @{}; $plan = @{}
  $start = {
    $exe[$name] = Find-App $name
    if (-not $exe[$name]) { $data.$name = [pscustomobject]@{ login = $true; missing = $true }; return }
    switch ($name) {
      # Girişsizken claude /usage hata vermez, limitsiz bir maliyet özeti basar; önce girişi sor.
      Claude { $app[$name] = Start-App $exe[$name] 'auth status' }
      Gemini { $app[$name] = Start-App $exe[$name] 'login --status' }
      ChatGPT {
        $app[$name] = Start-App $exe[$name] 'app-server' -Talk
        Send-Codex $app[$name] '{"id":0,"method":"initialize","params":{"clientInfo":{"name":"limitler","title":"Limitler","version":"1.0"},"capabilities":null}}'
      }
    }
  }
  $usage = {
    $signedIn = switch ($name) {
      Claude {
        $auth = Wait-Json $app[$name]
        $plan[$name] = Format-Plan $name $auth.subscriptionType
        [bool]$auth.loggedIn
      }
      Gemini {
        $code = (Wait-App $app[$name]).code # 0: giriş yapılmış, 1: yapılmamış.
        if ($code -notin 0, 1) { throw "agy giriş durumu okunamadı (kod $code)" }
        $code -eq 0
      }
      ChatGPT {
        [void](Receive-Codex $app[$name] 0)
        Send-Codex $app[$name] '{"method":"initialized"}'
        Send-Codex $app[$name] '{"id":1,"method":"account/read","params":{}}'
        $account = (Receive-Codex $app[$name] 1).account
        $plan[$name] = Format-Plan $name $account.planType
        [bool]$account
      }
    }
    if (-not $signedIn) { $data.$name = [pscustomobject]@{ login = $true }; return }
    switch ($name) {
      Claude { $app[$name] = Start-App $exe[$name] '-p /usage --output-format json --no-session-persistence --safe-mode' }
      Gemini { $app[$name] = Start-App $exe[$name] 'usage --json' }
      ChatGPT { Send-Codex $app[$name] '{"id":2,"method":"account/rateLimits/read"}' }
    }
  }
  $finish = {
    $limits = switch ($name) {
      Claude { ConvertFrom-ClaudeUsage "$((Wait-Json $app[$name]).result)" (Get-Date) }
      Gemini { ConvertFrom-GeminiUsage (Wait-Json $app[$name]) }
      ChatGPT { ConvertFrom-CodexUsage (Receive-Codex $app[$name] 2) }
    }
    foreach ($limit in $limits) { foreach ($key in 'model', 'reset') { if ($null -eq $limit.$key) { $limit.$key = $null } } } # Boş boru sonucu JSON'a {} diye yazılır (PowerShell 5.1); gerçek null olsun.
    $data.$name = [pscustomobject]@{ plan = $plan[$name]; limits = @($limits) }
  }
  foreach ($step in $start, $usage, $finish) {
    foreach ($name in $names) {
      if ($data.$name) { continue }
      try { . $step } catch { $data.$name = [pscustomobject]@{ error = "$_" } }
    }
  }
  if ($app.ChatGPT) { Stop-Codex $app.ChatGPT }
  Add-History $data
  $data
}
