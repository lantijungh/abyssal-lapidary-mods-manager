# Compares the Chinese texts in the sources with en.txt. Prints what is missing, not used or has other placeholders.
#   .\check-texts.ps1          run it after every change to a text
#   .\check-texts.ps1 -List    print all texts that need a translation
# ASCII only on purpose, like build.ps1.
param([switch]$List)
$utf8 = New-Object Text.UTF8Encoding $false
$zh = '[\u3000-\u9fff\uff00-\uffef]'
# the same in both languages, or never shown as it is: names, signs
$plain = '\u4e2d\u6587', '\u5730 \u6e0a \u73e0 \u5b9d \u5320', '\u5730\u6e0a\u73e0\u5b9d\u5320 Mods Manager', '\u4f7f\u7528\u8bf4\u660e.txt', '\u5c0f\u952e\u76d8 ',
  '\u5207\u6362\u8bed\u8a00 / Language', '\u3000', '\u3001', '\u3002', '\uff0c', '\uff1b' | ForEach-Object { [regex]::Unescape($_) }
$used = New-Object 'Collections.Generic.List[string]'
foreach ($f in Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.cs) {
  $t = [regex]::Replace([IO.File]::ReadAllText($f.FullName, $utf8), '(?m)^\s*\[assembly:.*$', '')
  foreach ($m in [regex]::Matches($t, '//[^\n]*|@"(?:[^"]|"")*"|''(?:\\.|[^''\\])''|"(?<s>(?:\\.|[^"\\])*)"')) {
    $s = $m.Groups['s'].Value
    if ($s -match $zh -and $s -notmatch '\\u4e00|^\^' -and $plain -notcontains $s) { $used.Add($s.Replace('\n', [string][char]0x21B5).Replace('\\', '\').Replace('\"', '"')) }
  }
}
foreach ($m in [regex]::Matches([IO.File]::ReadAllText("$PSScriptRoot\window.xaml", $utf8), '(?<==")[^"]*[\u3000-\uffef][^"]*(?=")')) { if ($plain -notcontains $m.Value) { $used.Add($m.Value) } }
foreach ($l in [IO.File]::ReadAllLines("$PSScriptRoot\known.txt", $utf8)) {
  if ($l -notmatch '^(#|author |ready |was )' -and $l -match $zh) { $s = $l.Split([char[]]' ', 4)[3]; if (-not $s.StartsWith($plain[4])) { $used.Add($s) } }
}
$used = @($used | Select-Object -Unique)
if ($List) { $used; return }

$en = @{}; $key = $null; $bad = 0
foreach ($l in [IO.File]::ReadAllLines("$PSScriptRoot\en.txt", $utf8)) {
  if ($l -eq '' -or $l.StartsWith('#')) { continue }
  if ($null -eq $key) { $key = $l; continue }
  if ($en.ContainsKey($key)) { "TWICE: $key"; $bad++ }
  $en[$key] = $l; $key = $null
}
if ($key) { "WITHOUT ENGLISH AT THE END: $key"; $bad++ }
foreach ($s in $used) {
  if (-not $en.ContainsKey($s)) { "MISSING: $s"; $bad++; continue }
  $a, $b = $s, $en[$s] | ForEach-Object { ([regex]::Matches($_, '\{\d\}') | ForEach-Object { $_.Value } | Sort-Object -Unique) -join '' }
  if ($a -ne $b) { "OTHER PLACEHOLDERS: $s -> $($en[$s])"; $bad++ }
}
foreach ($k in $en.Keys) { if ($used -notcontains $k) { "NOT USED: $k"; $bad++ } }
"$($used.Count) texts, $bad problems"