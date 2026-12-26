. "$PSScriptRoot\oku.ps1"
function Assert-Equal($got, $want) { if ("$got" -cne "$want") { throw "Beklenen: $want, gelen: $got`n$((Get-PSCallStack)[1].Position.Text)" } }
function New-Time { New-Object datetime $args }
function Read-Reset($text, $now) { $r = ConvertTo-Reset $text $now; if ($r) { ([datetimeoffset]$r).LocalDateTime } }

$now = New-Time 2026 12 23 19 0 0
Assert-Equal (Read-Reset '8pm (Europe/Istanbul)' $now) (New-Time 2026 12 23 20 0 0)
Assert-Equal (Read-Reset '12:30am (Europe/Istanbul)' $now) (New-Time 2026 12 24 0 30 0)
Assert-Equal (Read-Reset 'Dec 30, 12pm (Europe/Istanbul)' $now) (New-Time 2026 12 30 12 0 0)
Assert-Equal (Read-Reset 'Jan 2 at 9:59am' $now) (New-Time 2027 1 2 9 59 0)
Assert-Equal (Read-Reset 'Jan 31, 9am' $now) (New-Time 2027 1 31 9 0 0)
Assert-Equal (Read-Reset '7pm' $now.AddSeconds(30)) (New-Time 2026 12 23 19 0 0)
Assert-Equal (Read-Reset 'yakında' $now) $null

$rows = ConvertFrom-ClaudeUsage "You are currently using your subscription`r`n`r`nCurrent session: 34.5% used · resets 8pm (Europe/Istanbul)`r`nCurrent week (all models): 9% used · resets Dec 30, 12pm (Europe/Istanbul)`nCurrent week (Sonnet only): 0% used" $now
Assert-Equal (($rows | ForEach-Object { "$($_.window)/$($_.model)/$($_.used)/$([bool]$_.reset)" }) -join ' ') '5h//34.5/True weekly//9/True weekly/Sonnet/0/False'
# Widgy.exe'nin gördüğü: "model" boşken genel limit sayılmalı (PowerShell 5.1 onu {} yazar).
$json = [pscustomobject]@{ claude = [pscustomobject]@{ plan = 'Claude Pro'; limits = @($rows) } } | ConvertTo-Json -Depth 6 -Compress

$seen = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot\..\Widgy.exe")).GetType('LimitWidget')::Coz([Text.Encoding]::UTF8.GetBytes($json)).Claude
Assert-Equal $seen.Asil.Dolu 34.5
Assert-Equal $seen.Genel('weekly').Dolu 9
$failed = try { ConvertFrom-ClaudeUsage 'Failed to load usage data' $now; $false } catch { $true }
Assert-Equal $failed $true

$usage = '{"command":{"data":{"groups":[{"name":"Claude"},{"name":"Gemini Models","buckets":[{"window":"5h","remaining_fraction":0.5}]}]}}}' | ConvertFrom-Json
Assert-Equal (ConvertFrom-GeminiUsage $usage).used 50

$codex = '{"rateLimits":{"primary":{"usedPercent":25,"windowDurationMins":300,"resetsAt":1798106400},"secondary":{"usedPercent":7,"windowDurationMins":10080,"resetsAt":null}}}' | ConvertFrom-Json
Assert-Equal ((ConvertFrom-CodexUsage $codex | ForEach-Object { "$($_.window)/$($_.used)/$([bool]$_.reset)" }) -join ' ') '5h/25/True weekly/7/False'
Assert-Equal (ConvertFrom-CodexUsage ('{"rateLimits":{"primary":{"usedPercent":3,"windowDurationMins":43200}}}' | ConvertFrom-Json)).window 'monthly'
Assert-Equal "$(Format-Plan ChatGPT plus)/$(Format-Plan ChatGPT unknown)" 'ChatGPT Plus/'

# Haftalık harcama: pencere başlangıcı ve okumalar, gece yarısına göre saat olarak.
function Get-Spent($used, $start, $samples) {
  $night = $now.Date
  $list = foreach ($s in $samples) { [pscustomobject]@{ at = Get-Ms $night.AddHours($s[0]); used = $s[1] } }
  Get-SpentToday $used ([datetimeoffset]$night.AddHours($start).AddDays(7)).ToString('o') @($list) $night.AddHours(12)
}
Assert-Equal (Get-Spent 30 -48 @((-5, 10), (-1, 20), (1, 22))) 10 # gece yarısından önceki son okuma
Assert-Equal (Get-Spent 30 -48 @(, (1, 22))) 8                    # dünden okuma yok
Assert-Equal (Get-Spent 30 -48 @()) 0
Assert-Equal (Get-Spent 5 6 @((-1, 90), (5, 97))) 12              # gün içinde sıfırlandı: 7 + 5
Assert-Equal (Get-Spent 16 6 @()) 16
Assert-Equal (Get-Spent 3 -6 @((-8, 90), (-1, 2))) 1              # dün sıfırlandı
Assert-Equal (Get-SpentToday 0 $null @() $now) 0

# Günlük harcama: 0,8 puanlık geri oynama sayılmaz, 30 -> 2 sıfırlanmadır.
$list = foreach ($s in @(-30, 10), @(-20, 14), @(-2, 13.2), @(-1, 15), @(1, 30), @(2, 2), @(3, 4), @(30, 5)) { [pscustomobject]@{ at = Get-Ms $now.Date.AddHours($s[0]); used = $s[1] } }
Assert-Equal (((Get-DailySpend $list $now) | ForEach-Object { "[$_]" }) -join '') '[][][][][0][5][19]'

# Geçmiş: eski ve bozuk satır atılır, yeni okuma eklenir, bugün harcanan yazılır.
$historyFile = [IO.Path]::GetTempFileName()
try {
  $ms = Get-Ms (Get-Date)
  [IO.File]::WriteAllText($historyFile, "{`"at`":1,`"claude weekly`":1}`n{`"at`":$($ms - 660000),`"claude weekly`":10}`n{`"at`":")
  $read = { [pscustomobject]@{ claude = [pscustomobject]@{ limits = @([pscustomobject]@{ window = 'weekly'; model = $null; used = 12.5; reset = (Get-Date).AddDays(1).ToString('o'); today = $null }) }; gemini = [pscustomobject]@{ login = $true } } }
  $data = & $read
  Add-History $data
  Assert-Equal $data.claude.limits[0].today 2.5
  Assert-Equal $data.claude.limits[0].days[6] 2.5
  # yaz.ps1 gibi: dizi {value, Count} değil, düz dizi yazılmalı.
  Remove-TypeData System.Array -ErrorAction Ignore
  Assert-Equal (($data | ConvertTo-Json -Depth 6 -Compress) -match '"limits":\[\{.*"days":\[null,.*2\.5\]') True
  $lines = [IO.File]::ReadAllLines($historyFile)
  Assert-Equal $lines.Count 2
  Assert-Equal ($lines[1] | ConvertFrom-Json).'claude weekly' 12.5
  # On dakika dolmadan yazılmaz; yeni eklenen hesabın ilk okuması beklemez.
  Add-History (& $read)
  Assert-Equal ([IO.File]::ReadAllLines($historyFile)).Count 2
  $data = & $read; $data.gemini = [pscustomobject]@{ limits = @([pscustomobject]@{ window = '5h'; model = $null; used = 1; reset = $null; today = $null }) }
  Add-History $data
  Assert-Equal ([IO.File]::ReadAllLines($historyFile)).Count 3
} finally { Remove-Item -LiteralPath $historyFile }
'tamam'
