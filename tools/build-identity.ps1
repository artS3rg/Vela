# Builds the optional external-location identity package. No registration or certificate store changes.
param(
    [Parameter(Mandatory=$true)][string]$SdkBin,
    [switch]$Sign
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$make=Join-Path $SdkBin 'makeappx.exe'
$signer=Join-Path $SdkBin 'signtool.exe'
$source=Join-Path $PSScriptRoot 'identity/AppxManifest.xml'
[xml]$package=Get-Content -LiteralPath $source -Raw -Encoding utf8
[xml]$app=Get-Content -LiteralPath "$root/src/app.manifest" -Raw -Encoding utf8
$id=$app.assembly.msix
$entry=$package.Package.Applications.Application
$pub=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $root 'src/Vela.cer'))
if(!$id -or $id.packageName -cne $package.Package.Identity.Name -or
   $id.applicationId -cne $entry.Id -or $entry.Executable -cne 'Vela.exe' -or
   $id.publisher -cne $package.Package.Identity.Publisher -or $id.publisher -cne $pub.Subject){
    throw 'Package, executable manifest and signer must agree.'
}
if((Get-AuthenticodeSignature -LiteralPath $make).Status -ne 'Valid'){throw 'Check Windows SDK MakeAppx signature.'}
$dir=New-Item -ItemType Directory -Force -Path "$root/dist"
$stage=New-Item -ItemType Directory -Path (Join-Path $dir.FullName ("identity-"+[guid]::NewGuid().ToString('N')))
Copy-Item -LiteralPath $source -Destination $stage.FullName
$assets=New-Item -ItemType Directory -Path "$stage/Assets"
Add-Type -AssemblyName System.Drawing
foreach($n in 44,50,150) {
    $file=if($n -eq 50){'StoreLogo.png'}else{"Square${n}x${n}Logo.png"}
    $ico=[System.Drawing.Icon]::new((Join-Path $root 'src/Vela.ico'),$n,$n)
    $img=$ico.ToBitmap()
    $resized=[System.Drawing.Bitmap]::new($img,$n,$n)
    try {$resized.Save((Join-Path $assets.FullName $file),[System.Drawing.Imaging.ImageFormat]::Png)}
    finally {$resized.Dispose();$img.Dispose();$ico.Dispose()}
}
# Windows SDK requires /nv because the referenced Vela.exe is outside the package.
$target=Join-Path $dir.FullName 'Vela.Identity.msix'
& $make pack /o /d $stage.FullName /nv /p $target
if($LASTEXITCODE){throw 'MakeAppx failed.'}
if($Sign){
    if((Get-AuthenticodeSignature -LiteralPath $signer).Status -ne 'Valid'){throw 'Check Windows SDK SignTool signature.'}
    & $signer sign /fd SHA256 /sha1 $pub.Thumbprint $target
    if($LASTEXITCODE -or (Get-AuthenticodeSignature -LiteralPath $target).SignerCertificate.Thumbprint -ne $pub.Thumbprint){
        throw 'Package signing failed.'
    }
}
Get-FileHash -LiteralPath $target
