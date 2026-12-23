param([switch]$Sign)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
$stage=Join-Path $root 'bin\setup'
New-Item -ItemType Directory -Force $stage | Out-Null
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$compiler=(Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll"|Sort-Object LastWriteTime -Descending|Select-Object -First 1).FullName
if(!$compiler){ throw 'Install .NET SDK 8 or newer.' }
$refs=@('mscorlib','System','System.Core','System.Windows.Forms','System.Runtime.WindowsRuntime','System.Runtime')|ForEach-Object { "/reference:$fx\$_.dll" }
$refs+=@('Foundation','Management','ApplicationModel','Storage','System')|ForEach-Object { "/reference:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
$helper=Join-Path $stage 'Vela.Identity.exe'
& dotnet $compiler /noconfig /nostdlib+ /nologo /target:winexe /platform:x64 /optimize+ /deterministic+ /langversion:latest /codepage:65001 "/win32manifest:$PSScriptRoot\identity.manifest" "/win32icon:$root\src\Vela.ico" "/out:$helper" $refs "/resource:$root\src\Vela.cer,Vela.cer" "$PSScriptRoot\Identity.cs" "$PSScriptRoot\Registration.cs"
if ($LASTEXITCODE -ne 0) { throw 'Platform helper compilation failed.' }
function Get-SetupInput([string]$Path,[string]$Uri,[string]$Hash) {
    if(!(Test-Path -LiteralPath $Path)) {Invoke-WebRequest -UseBasicParsing -Uri $Uri -OutFile $Path}
    if((Get-FileHash -LiteralPath $Path).Hash -ne $Hash){throw "Unexpected file: $Path"}
}
$inno=Join-Path $root 'deps\inno.zip'
New-Item -ItemType Directory -Force "$root\deps" | Out-Null
Get-SetupInput $inno 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4'
Expand-Archive -LiteralPath $inno -DestinationPath "$root\deps\inno" -Force
$compiler=Join-Path $root 'deps\inno\tools\ISCC.exe'
if((Get-AuthenticodeSignature -LiteralPath $compiler).Status -ne 'Valid'){throw 'Invalid compiler signature.'}
$pkgUrl='https://github.com/artS3rg/Vela/releases/download/v1.6.4'
New-Item -ItemType Directory -Force $dist | Out-Null
Get-SetupInput "$dist\Vela.Identity.msix" "$pkgUrl/Vela.Identity.msix" '1F4DDE8D752558B6560755ED39D7B3F34B79B9F0E1EC30B12918CFEA2391594B'
Get-SetupInput "$dist\Vela.Icons.zip" "$pkgUrl/Vela.Icons.zip" '6C8956ED510FE218F978400235F028E1377F329F47933ED0CD7DD230A66C5AAF'
Expand-Archive -LiteralPath "$dist\Vela.Icons.zip" -DestinationPath "$stage\icons" -Force
# Wizard artwork is generated only from Vela's public icon.
Add-Type -AssemblyName System.Drawing
$canvas=[Drawing.Bitmap]::new(492,942)
$graphics=[Drawing.Graphics]::FromImage($canvas)
$logo=[Drawing.Image]::FromFile("$stage\icons\Assets\Square150x150Logo.png")
$brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(492,942),[Drawing.Color]::FromArgb(48,49,51),[Drawing.Color]::FromArgb(18,19,21))
$font=[Drawing.Font]::new('Segoe UI Semibold',74,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
$format=[Drawing.StringFormat]::new()
try {
    $graphics.FillRectangle($brush,0,0,492,942)
    $graphics.DrawImage($logo,171,299,150,150)
    $format.Alignment=[Drawing.StringAlignment]::Center
    $graphics.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $graphics.DrawString('Vela',$font,[Drawing.Brushes]::White,[Drawing.PointF]::new(246,472),$format)
    $canvas.Save("$stage\banner.bmp",[Drawing.Imaging.ImageFormat]::Bmp)
} finally {foreach($resource in @($format,$font,$brush,$logo,$graphics,$canvas)){$resource.Dispose()}}
$bootstrap=Join-Path $root 'deps\MicrosoftEdgeWebview2Setup.exe'
if(!(Test-Path -LiteralPath $bootstrap)) {
    Invoke-WebRequest -UseBasicParsing -Uri 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $bootstrap
}
$ms=Get-AuthenticodeSignature -LiteralPath $bootstrap
if($ms.Status -ne 'Valid' -or $ms.SignerCertificate.Subject -notlike 'CN=Microsoft Corporation,*' -or
   (Get-Item $bootstrap).VersionInfo.ProductName -ne 'Microsoft Edge Update') {throw 'Invalid Microsoft WebView2 bootstrapper.'}

$browser=Join-Path $root 'bin\Vela.exe'
$flags=@()
if($Sign){
    $browser=Join-Path $dist 'Vela.exe'
    $manifest=Get-Content -LiteralPath "$dist\Vela.update"
    $pub=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $root 'src\Vela.cer'))
    $key=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($pub)
    $payload=[Text.Encoding]::ASCII.GetBytes(($manifest[0..2] -join [char]10)+[char]10)
    if($manifest[2] -ne (Get-FileHash $browser).Hash -or $manifest[1] -ne (Get-Item $browser).VersionInfo.FileVersion -or
        !$key.VerifyData($payload,[Convert]::FromBase64String($manifest[3]),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){
        throw 'Vela.update does not match the signed release.'
    }
    $signer=Join-Path $root 'tools\sign-file.ps1'
    & $signer -File $helper
    $flags+=@('/DSignedBuild',('/Svela=$q'+(Join-Path $PSHOME 'pwsh.exe')+'$q -NoProfile -File $q'+$signer+'$q -File $f'))
}
$version=[version](Get-Item -LiteralPath $browser).VersionInfo.FileVersion
& $compiler /Qp "/DBrowser=$browser" "/DProductVersion=$($version.ToString(3))" $flags "$PSScriptRoot\Vela.iss"
if($LASTEXITCODE){throw 'Inno Setup compilation failed.'}
Get-FileHash "$dist\VelaSetup.exe"
