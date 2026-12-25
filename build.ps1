param()
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$build=Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $build -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath=Join-Path $build 'payload.zip'
$hashPath=Join-Path $build 'payload.sha256'
$zip=[IO.Compression.ZipArchive]::new([IO.File]::Create($zipPath),[IO.Compression.ZipArchiveMode]::Create)
$hashes=[IO.StreamWriter]::new($hashPath,$false,[Text.Encoding]::ASCII)
function Add-Resource([string]$source,[string]$entry){
  $path=(Resolve-Path -LiteralPath $source).Path
  $hashes.WriteLine((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)
  [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,$entry,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
}
try {
  Add-Resource 'third-party\node\node.exe' 'runtime/node.exe'
  Add-Resource 'third-party\node\LICENSE.txt' 'runtime/LICENSE.txt'
  Add-Resource 'src\backend\app.cjs' 'resources/app.cjs'
  Add-Resource 'LICENSE' 'resources/LICENSE.txt'
  Add-Resource 'third-party\liquid-glass\LICENSE.txt' 'resources/LICENSE-Liquid-Glass.txt'
  foreach($name in @('qrcode','dijkstrajs')) {
    $base=(Resolve-Path -LiteralPath (Join-Path 'src\backend\node_modules' $name)).Path
    foreach($file in Get-ChildItem -File -Recurse -LiteralPath $base) {
      $relative=$file.FullName.Substring($base.Length+1).Replace('\','/')
      Add-Resource $file.FullName ('resources/node_modules/'+$name+'/'+$relative)
    }
  }
} finally { $hashes.Dispose(); $zip.Dispose() }
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fw\csc.exe" /nologo /define:PORTABLE /r:System.IO.Compression.dll /resource:$zipPath,payload.zip /resource:$hashPath,payload.sha256 /win32icon:src\desktop\Aitle.ico /resource:src\desktop\Aitle.ico,Aitle.ico /r:System.Security.dll /codepage:65001 /target:winexe /optimize+ /out:$build\学习计划.exe /resource:src\desktop\Main.xaml,Main.xaml /resource:src\desktop\LiquidGlass.frag,LiquidGlass.frag /resource:src\desktop\LiquidControls.frag,LiquidControls.frag /r:System.Web.Extensions.dll /r:"$fw\WPF\WindowsBase.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\PresentationFramework.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\desktop\Desktop.cs src\desktop\Subjects.cs src\desktop\Portable.cs src\desktop\GlassTabs.cs src\desktop\GlassRenderer.cs src\desktop\GlassControls.cs src\desktop\GlassDialog.cs src\desktop\ProgressWidgetWindow.cs src\desktop\Settings.cs
if($LASTEXITCODE -ne 0){ throw 'Build failed' }
Get-Item $build\学习计划.exe | Select-Object FullName,Length
