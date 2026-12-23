# MakePRI must only index the Vela assets. Never scan the application directory.
param([Parameter(Mandatory=$true)][string]$SdkBin)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$pri=(Get-Item -LiteralPath (Join-Path $SdkBin 'makepri.exe')).FullName
if((Get-AuthenticodeSignature -LiteralPath $pri).Status -ne 'Valid'){throw 'Check the Windows SDK MakePRI signature.'}
$manifest=Join-Path $PSScriptRoot 'identity/AppxManifest.xml'
$work=New-Item -ItemType Directory -Path (Join-Path $root ('dist/icons-'+[guid]::NewGuid().ToString('N'))) -Force
$layout=New-Item -ItemType Directory -Path "$work/layout"
$assets=New-Item -ItemType Directory -Path "$layout/Assets"
Add-Type -AssemblyName System.Drawing
$source=Join-Path $root 'src/Vela.ico'

function Write-VelaIcon([int]$Size,[string]$Name,[int]$SourceSize) {
    $ico=[System.Drawing.Icon]::new($source,$SourceSize,$SourceSize)
    $img=$ico.ToBitmap()
    $resized=[System.Drawing.Bitmap]::new($img,$Size,$Size)
    try {
        $resized.Save((Join-Path $assets.FullName $Name),[System.Drawing.Imaging.ImageFormat]::Png)
    } finally {$resized.Dispose();$img.Dispose();$ico.Dispose()}
}

# Keep the original three manifest paths as fallbacks even without a resource index.
Write-VelaIcon 44 'Square44x44Logo.png' 44
Write-VelaIcon 50 'StoreLogo.png' 50
Write-VelaIcon 150 'Square150x150Logo.png' 150
$sizes=16,20,24,30,32,36,40,44,48,60,64,72,80,96,256
foreach($n in $sizes){
    $base="Square44x44Logo.targetsize-$n"
    $src=if($n -in 16,24,32,48,64,256){$n}else{256}
    Write-VelaIcon $n "$base.png" $src
    foreach($form in 'unplated','lightunplated'){
        Copy-Item -LiteralPath "$assets/$base.png" -Destination "$assets/${base}_altform-$form.png"
    }
}

& $pri createconfig /cf "$work/pri.xml" /dq en-US /pv 10.0.0 /o | Out-Null
if($LASTEXITCODE){throw 'MakePRI createconfig failed.'}
& $pri new /pr $layout.FullName /mn $manifest /cf "$work/pri.xml" /of "$layout/resources.pri" /o | ForEach-Object {Write-Verbose ($_ -replace "\x00","")}
if($LASTEXITCODE){throw 'MakePRI new failed.'}
& $pri dump /if "$layout/resources.pri" /of "$work/dump.xml" /o | Out-Null
if($LASTEXITCODE){throw 'MakePRI dump failed.'}
[xml]$map=Get-Content -LiteralPath "$work/dump.xml" -Raw
[xml]$app=Get-Content -LiteralPath $manifest -Raw
if($map.PriInfo.ResourceMap.name -cne $app.Package.Identity.Name){throw 'Unexpected resource map name.'}
$logo=$map.SelectSingleNode("//NamedResource[@name='Square44x44Logo.png']")
foreach($n in $sizes){
    foreach($form in 'unplated','lightunplated'){
        $expected="Assets\Square44x44Logo.targetsize-${n}_altform-$form.png"
        $match=$logo.Candidate | Where-Object {$_.Value -eq $expected}
        if(!$match -or $match.qualifiers -notmatch "TargetSize-$n, AlternateForm-${form}$"){
            throw "Missing unplated variant in resources.pri: $expected"
        }
    }
}
$layout.FullName
