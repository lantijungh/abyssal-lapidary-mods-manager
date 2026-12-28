# Compares the Chinese texts in the sources with en.txt, ru.txt, cs.txt, ko.txt and zh-Hant.txt. Prints what is missing, not used or has other placeholders.
#   .\check-texts.ps1          run it after every change to a text
#   .\check-texts.ps1 -List    print all texts that need a translation
# ASCII only on purpose, like build.ps1.
param([switch]$List)
$utf8 = New-Object Text.UTF8Encoding $false
$zh = '[\u3000-\u9fff\uff00-\uffef]'
$numpad = [regex]::Unescape('\u5c0f\u952e\u76d8 ')
# the same in every language, or never shown as it is: names, signs
$plain = '\u7b80\u4f53\u4e2d\u6587', '\u7e41\u9ad4\u4e2d\u6587', '\u5730 \u6e0a \u73e0 \u5b9d \u5320', '\u5730\u6e0a\u73e0\u5b9d\u5320 Mods Manager', '\u5730\u6df5\u73e0\u5bf6\u5320 Mods Manager',
  '\u4f7f\u7528\u8bf4\u660e.txt', '\u4f7f\u7528\u8aaa\u660e.txt', $numpad, '\u5207\u6362\u8bed\u8a00 / Language', '\u3000', '\u3001', '\u3002', '\uff0c', '\uff1b' | ForEach-Object { [regex]::Unescape($_) }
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
  if ($l -notmatch '^(#|author |ready |was |own )' -and $l -match $zh) { $s = $l.Split([char[]]' ', 4)[3]; if (-not $s.StartsWith($numpad)) { $used.Add($s) } }
}
$used = @($used | Select-Object -Unique)
if ($List) { $used; return }

$bad = 0
foreach ($file in 'en.txt', 'ru.txt', 'cs.txt', 'ko.txt', 'zh-Hant.txt') {
  $its = New-Object 'Collections.Generic.Dictionary[string,string]'; $key = $null
  foreach ($l in [IO.File]::ReadAllLines("$PSScriptRoot\$file", $utf8)) {
    if ($l -eq '' -or $l.StartsWith('#')) { continue }
    if ($null -eq $key) { $key = $l; continue }
    if ($its.ContainsKey($key)) { "$file TWICE: $key"; $bad++ }
    $its[$key] = $l; $key = $null
  }
  if ($key) { "$file WITHOUT A TRANSLATION AT THE END: $key"; $bad++ }
  foreach ($s in $used) {
    if (-not $its.ContainsKey($s)) { "$file MISSING: $s"; $bad++; continue }
    $a, $b = $s, $its[$s] | ForEach-Object { ([regex]::Matches($_, '\{\d\}') | ForEach-Object { $_.Value } | Sort-Object -Unique) -join '' }
    if ($a -ne $b) { "$file OTHER PLACEHOLDERS: $s -> $($its[$s])"; $bad++ }
  }
  foreach ($k in $its.Keys) { if ($used -cnotcontains $k) { "$file NOT USED: $k"; $bad++ } }
}
"$($used.Count) texts, $bad problems"