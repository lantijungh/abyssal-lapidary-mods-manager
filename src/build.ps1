# Builds the manager with the C# compiler that ships with Windows: .\build.ps1 [-OutDir <folder>], default ..\dist
# UE4SS lies beside the exe as plain files, and there are no mods. AbyssalLapidaryModsManager.zip has all of it in one folder.
# "<exe> /pack <folder> <new zip> /one-click" makes the same with mods.
# runtime.zip: UE4SS v4.0.0 with its settings, as it goes to GCMC\Binaries\Win64.
# author.txt: who made the manager, then who made the original installer and its design.
# manual.txt, manual-<language>.txt: the usage text. en.txt, ru.txt, cs.txt, ko.txt, zh-Hant.txt: the texts of the window in these languages. known.txt: what is known about some mods.
# workshop.lua, workshop-main.lua: the fix for the list of Workshop designs that the manager puts into the game, see Mend in Engine.cs. The first is the same file as in our mods.
# linux.sh: opens the manager on Linux.
# name.txt: the names of the exe and of the two usage texts. art.png: the picture on the left side.
# ASCII only on purpose: Windows PowerShell reads scripts without BOM in the system code page.
param([string]$OutDir = (Join-Path (Split-Path $PSScriptRoot) 'dist'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$utf8 = New-Object Text.UTF8Encoding $false

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('lapidary-build-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null
try {
  # icon: a cut emerald on a dark plate with a gold rim; only the emerald when small
  $pngs = foreach ($n in 256, 128, 64, 48, 32, 24, 16) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.ScaleTransform($n / 100, $n / 100)
    $pts = { param($a) ,[Drawing.PointF[]]@(for ($i = 0; $i -lt $a.Count; $i += 2) { New-Object Drawing.PointF $a[$i], $a[$i + 1] }) }
    $fill = { param($c, $a) $b = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($c)); $g.FillPolygon($b, (& $pts $a)); $b.Dispose() }
    if ($n -ge 48) {
      $r = New-Object Drawing.Drawing2D.GraphicsPath
      foreach ($c in @(4, 4, 180), @(60, 4, 270), @(60, 60, 0), @(4, 60, 90)) { $r.AddArc($c[0], $c[1], 36, 36, $c[2], 90) }
      $r.CloseFigure()
      $area = New-Object Drawing.RectangleF 0, 0, 100, 100
      $b = New-Object Drawing.Drawing2D.LinearGradientBrush $area, ([Drawing.ColorTranslator]::FromHtml('#20383a')), ([Drawing.ColorTranslator]::FromHtml('#091316')), 90
      $g.FillPath($b, $r); $b.Dispose()
      $p = New-Object Drawing.Pen ([Drawing.ColorTranslator]::FromHtml('#b58d55')), 2.6; $g.DrawPath($p, $r); $p.Dispose(); $r.Dispose()
      & $fill '#f3cf97' @(79, 12, 80.8, 18.2, 87, 20, 80.8, 21.8, 79, 28, 77.2, 21.8, 71, 20, 77.2, 18.2)
      $g.TranslateTransform(50, 53); $g.ScaleTransform(0.68, 0.68); $g.TranslateTransform(-50, -50)
    }
    & $fill '#d6b06a' @(28, 4, 72, 4, 96, 28, 96, 72, 72, 96, 28, 96, 4, 72, 4, 28)
    & $fill '#14392c' @(31, 11, 69, 11, 89, 31, 89, 69, 69, 89, 31, 89, 11, 69, 11, 31)
    & $fill '#7fe0b8' @(31, 11, 69, 11, 62, 30, 38, 30)
    & $fill '#4dbb8f' @(31, 11, 38, 30, 30, 38, 11, 31)
    & $fill '#3aa079' @(69, 11, 89, 31, 70, 38, 62, 30)
    & $fill '#2f8c69' @(11, 31, 30, 38, 30, 62, 11, 69)
    & $fill '#23694f' @(89, 31, 89, 69, 70, 62, 70, 38)
    & $fill '#1f5f47' @(11, 69, 30, 62, 38, 70, 31, 89)
    & $fill '#1a4f3b' @(31, 89, 38, 70, 62, 70, 69, 89)
    & $fill '#174535' @(69, 89, 62, 70, 70, 62, 89, 69)
    & $fill '#40ad83' @(38, 30, 62, 30, 70, 38, 70, 62, 62, 70, 38, 70, 30, 62, 30, 38)
    & $fill '#5cc79c' @(38, 30, 62, 30, 70, 38, 30, 62, 30, 38)
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    [pscustomobject]@{ N = $n; Data = $ms.ToArray() }
  }
  $w = New-Object IO.BinaryWriter ([IO.File]::Create("$tmp\app.ico"))
  $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $at = 6 + 16 * $pngs.Count
  foreach ($p in $pngs) {
    $w.Write([byte]($p.N % 256)); $w.Write([byte]($p.N % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$p.Data.Length); $w.Write([uint32]$at); $at += $p.Data.Length
  }
  foreach ($p in $pngs) { $w.Write([byte[]]$p.Data) }
  $w.Close()

  # signatures and usage text
  $exeName, $manualName, $manualNameEn = [IO.File]::ReadAllLines("$PSScriptRoot\name.txt", $utf8) | Where-Object { $_.Trim() }
  $author, $partner = [IO.File]::ReadAllLines("$PSScriptRoot\author.txt", $utf8) | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim() }
  $quote = { param($s) '"' + $s.Replace('\', '\\').Replace('"', '\"') + '"' }
  [IO.File]::WriteAllText("$tmp\Signature.cs", "namespace AbyssalLauncher { static class Signature { public const string Author = $(& $quote $author), Partner = $(& $quote $partner); } }", $utf8)
  $version = [regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\Program.cs", $utf8), 'AssemblyVersion\("(\d+\.\d+\.\d+)').Groups[1].Value
  $manuals = 'manual.txt', 'manual-zh-Hant.txt', 'manual-en.txt', 'manual-ru.txt', 'manual-ko.txt', 'manual-cs.txt'
  foreach ($f in $manuals) {
    $manual = [IO.File]::ReadAllText("$PSScriptRoot\$f", $utf8).Replace('{AUTHOR}', $author).Replace('{PARTNER}', $partner).Replace('{VERSION}', $version)
    $manual = $manual.Replace("`r`n", "`n").Replace("`n", "`r`n")
    [IO.File]::WriteAllText("$tmp\$f", $manual, (New-Object Text.UTF8Encoding $true)) # BOM, so that every Notepad shows it right
  }

  # UE4SS, and a list of its files with their SHA-256 for the exe
  Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
  $pack = "$tmp\AbyssalLapidaryModsManager"
  [IO.Compression.ZipFile]::ExtractToDirectory("$PSScriptRoot\runtime.zip", "$pack\UE4SS")
  $list = Get-ChildItem -LiteralPath "$pack\UE4SS" -Recurse -File | ForEach-Object { "$((Get-FileHash -LiteralPath $_.FullName).Hash.ToLower()) $($_.FullName.Substring("$pack\UE4SS\".Length).Replace('\', '/'))" }
  [IO.File]::WriteAllLines("$tmp\ue4ss.txt", $list, $utf8)
  Copy-Item -LiteralPath "$pack\UE4SS\ue4ss\Mods\mods.txt" -Destination $tmp

  $net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $cs = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.cs | ForEach-Object { $_.FullName }) + "$tmp\Signature.cs"
  $files = @($manuals + 'ue4ss.txt', 'mods.txt' | ForEach-Object { "$tmp\$_" }) + ('known.txt', 'ue4ss-online.txt', 'en.txt', 'ru.txt', 'cs.txt', 'ko.txt', 'zh-Hant.txt', 'workshop.lua', 'workshop-main.lua', 'settings-main.lua', 'settings-api.lua', 'settings-theme.lua', 'window.xaml', 'art.png' | ForEach-Object { "$PSScriptRoot\$_" })
  & "$net\csc.exe" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ /warn:4 "/out:$tmp\$exeName" "/win32icon:$tmp\app.ico" "/win32manifest:$PSScriptRoot\app.manifest" `
    ($files | ForEach-Object { "/resource:$_,$(Split-Path $_ -Leaf)" }) "/lib:$net\WPF" `
    /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.IO.Compression.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll $cs
  if ($LASTEXITCODE -ne 0) { throw "csc failed with $LASTEXITCODE" }

  New-Item -ItemType Directory -Force $OutDir | Out-Null
  $exe = Join-Path $OutDir $exeName
  Copy-Item -LiteralPath "$tmp\manual.txt" -Destination "$pack\$manualName"
  Copy-Item -LiteralPath "$tmp\manual-en.txt" -Destination "$pack\$manualNameEn"
  Copy-Item -LiteralPath "$tmp\$exeName" -Destination $pack
  Copy-Item -LiteralPath "$(Split-Path $PSScriptRoot)\LICENSE" -Destination "$pack\LICENSE.txt"
  Copy-Item -LiteralPath "$PSScriptRoot\linux.sh" -Destination $pack
  if (Test-Path -LiteralPath "$OutDir\UE4SS") { Remove-Item -LiteralPath "$OutDir\UE4SS" -Recurse -Force }
  Get-ChildItem -LiteralPath $pack | Copy-Item -Destination $OutDir -Recurse -Force
  $zip = "$OutDir\AbyssalLapidaryModsManager.zip"
  if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
  $z = [IO.Compression.ZipFile]::Open($zip, 'Create') # with '/' in the names, which .NET Framework does not do by itself
  Get-ChildItem -LiteralPath $pack -Recurse -File | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $_.FullName, $_.FullName.Substring("$tmp\".Length).Replace('\', '/'), 'Optimal') }
  $z.Dispose()
  Get-Item -LiteralPath $exe, $zip | Select-Object Name, Length
}
finally { Remove-Item -LiteralPath $tmp -Recurse -Force }
