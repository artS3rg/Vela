# Copy the icon layout next to the executable, without registering a package or changing trust.
param(
    [Parameter(Mandatory=$true)][string]$Directory,
    [Parameter(Mandatory=$true)][string]$Layout
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $Directory).FullName
$source=(Get-Item -LiteralPath $Layout).FullName
if(!(Test-Path -LiteralPath (Join-Path $root 'Vela.exe') -PathType Leaf)){
    throw 'Select the folder containing Vela.exe.'
}
$folder=Join-Path $root 'Assets'
[void][IO.Directory]::CreateDirectory($folder)
if([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint){throw 'Assets must not be a link.'}
$files=@('Assets/Square44x44Logo.png','Assets/Square150x150Logo.png','Assets/StoreLogo.png')
foreach($n in 16,20,24,30,32,36,40,44,48,60,64,72,80,96,256){
    foreach($suffix in '','_altform-unplated','_altform-lightunplated'){
        $files+="Assets/Square44x44Logo.targetsize-$n$suffix.png"
    }
}
# The PRI is published last, after all variants exist. Never replace another application's resources.
$files+='resources.pri'
$missing=foreach($name in $files){
    $from=Join-Path $source $name
    $to=Join-Path $root $name
    if(!(Test-Path -LiteralPath $from -PathType Leaf)){throw "Missing icon package file: $name"}
    if(Test-Path -LiteralPath $to){
        if(!(Test-Path -LiteralPath $to -PathType Leaf) -or
           (Get-FileHash -LiteralPath $from).Hash -ne (Get-FileHash -LiteralPath $to).Hash){
            throw "A different file already exists: $to"
        }
    } else {$name}
}
foreach($name in $missing){
    $dest=Join-Path $root $name
    $temp=Join-Path (Split-Path -Parent $dest) ([IO.Path]::GetRandomFileName())
    [IO.File]::Copy((Join-Path $source $name),$temp,$false)
    try {[IO.File]::Move($temp,$dest)}
    finally {if([IO.File]::Exists($temp)){[IO.File]::Delete($temp)}}
}
