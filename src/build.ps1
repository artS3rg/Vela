param([switch]$Tests)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$wv = Join-Path $PSScriptRoot '..\deps\wv'
$pkg = Join-Path $PSScriptRoot '..\deps\webview2.zip'
$out = Join-Path $PSScriptRoot '..\bin'
New-Item -ItemType Directory -Force -Path $out,(Split-Path -Parent $wv) | Out-Null
if (!(Test-Path $pkg)) {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile $pkg
}
if ((Get-FileHash $pkg -Algorithm SHA256).Hash -ne 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B') { throw 'WebView2 package differs from the original build.' }
if (!(Test-Path "$wv\lib\net462\Microsoft.Web.WebView2.Core.dll")) { Expand-Archive -LiteralPath $pkg -DestinationPath $wv -Force }
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$compiler = (Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
if (!$compiler) {throw 'Install .NET SDK 8 or newer.'}
$managed = "$wv\lib\net462\Microsoft.Web.WebView2.Core.dll"
$loader = "$wv\runtimes\win-x64\native\WebView2Loader.dll"
$refs = @('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Web.Extensions','System.Xml','System.IO.Compression','System.Net.Http') | ForEach-Object { "/reference:$fx\$_.dll" }
$name='Vela'
$refs += @("/reference:$fx\System.Runtime.WindowsRuntime.dll","/reference:$fx\System.Runtime.dll","/reference:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd","/reference:$env:WINDIR\System32\WinMetadata\Windows.Security.winmd")
$flags=@()
if ($Tests) { $name='VelaTests'; $flags+='/define:CHECKS' }
& dotnet $compiler /noconfig /nostdlib+ /nologo /target:winexe /platform:x64 /optimize+ /deterministic+ /langversion:latest /codepage:65001 /win32manifest:app.manifest /win32icon:Vela.ico "/out:$out\$name.exe" $refs "/reference:$managed" "/resource:Vela.cer,ReleaseKey" "/resource:YouTube.js,YouTubeFilter" "/resource:$managed,WebCore" "/resource:$loader,WebLoader" "/resource:$wv\LICENSE.txt,License" "/resource:$wv\NOTICE.txt,Notices" $flags *.cs
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
Copy-Item -LiteralPath "$wv\LICENSE.txt","$wv\NOTICE.txt" -Destination $out -Force
Get-Item "$out\$name.exe" | Select-Object FullName,Length
