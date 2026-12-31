$ErrorActionPreference='SilentlyContinue'
$OutputEncoding=[Console]::OutputEncoding=[Text.UTF8Encoding]::new()
function Get-DeckShortcuts {
 param([string[]]$Roots)
 $excluded=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 foreach($name in @('Arsiv','Arşiv','archive','archives','.venv','venv','Kaynaklar','_internal','build','dist','node_modules','cache','.cache','__pycache__','.git','Aktarim','Aktarım')){[void]$excluded.Add($name)}
 $visited=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $pending=[Collections.Generic.Stack[IO.DirectoryInfo]]::new()
 foreach($root in $Roots){
  if(-not $root){continue}
  $directory=Get-Item -LiteralPath $root -Force -ErrorAction SilentlyContinue
  if($directory -is [IO.DirectoryInfo] -and -not ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -and -not $excluded.Contains($directory.Name)){$pending.Push($directory)}
 }
 while($pending.Count -gt 0){
  $directory=$pending.Pop()
  if(-not $visited.Add($directory.FullName)){continue}
  foreach($item in (Get-ChildItem -LiteralPath $directory.FullName -Force -ErrorAction SilentlyContinue)){
   if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){continue}
   if($item -is [IO.DirectoryInfo]){
    if(-not $excluded.Contains($item.Name)){$pending.Push($item)}
   }elseif($item.Extension -eq '.lnk'){$item}
  }
 }
}
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot 'shell_icons.ps1')
$shell=New-Object -ComObject WScript.Shell
$result=[Collections.Generic.List[object]]::new()
$seen=@{}
$folders=@([Environment]::GetFolderPath('StartMenu'),[Environment]::GetFolderPath('CommonStartMenu'),[Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('CommonDesktopDirectory'))
foreach($folder in $folders){
 foreach($file in (Get-DeckShortcuts -Roots @($folder))){
  $link=$shell.CreateShortcut($file.FullName)
  if(-not $link.TargetPath -or -not (Test-Path -LiteralPath $link.TargetPath)){continue}
  $name=$file.BaseName
  if($name -match '(?i)uninstall|kaldır|readme|help|license'){continue}
  if($seen.ContainsKey($name)){continue}
  $seen[$name]=$true
  $icon=[DeckIcon]::Read($link.TargetPath)
  if(-not $icon){try {
   $source=$link.IconLocation -replace ',\-?\d+$',''
   if(-not (Test-Path -LiteralPath $source)){$source=$link.TargetPath}
   $ico=[Drawing.Icon]::ExtractAssociatedIcon($source)
   if($ico){$bmp=$ico.ToBitmap();$ms=[IO.MemoryStream]::new();$bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png);$icon='data:image/png;base64,'+[Convert]::ToBase64String($ms.ToArray());$ms.Dispose();$bmp.Dispose();$ico.Dispose()}
  }catch{}}
  if(-not $icon){$icon=[DeckIcon]::Read($file.FullName)}
  $result.Add(@{name=$name;target=$file.FullName;exe=$link.TargetPath;kind='shortcut';icon=$icon})
 }
}
foreach($app in (Get-StartApps)){
 if(-not $seen.ContainsKey($app.Name)){
  $seen[$app.Name]=$true
  $icon=[DeckIcon]::Read('shell:AppsFolder\'+$app.AppID)
  $result.Add(@{name=$app.Name;target=$app.AppID;exe='';kind='shell';icon=$icon})
 }
}
ConvertTo-Json -InputObject @($result) -Depth 4 -Compress
