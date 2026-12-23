# Tests a signed build using a throwaway folder and the logged-in user's uninstall entry.
# No Microsoft installers or elevated registration should be run during this test.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtS3rg.Vela.Browser_is1'
if(Test-Path -LiteralPath $key){throw 'An installed Vela already exists. Run this check on a clean account.'}
$runtime='HKLM:\Software\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}'
if([version](Get-ItemPropertyValue $runtime pv) -le [version]'0.0.0.0' -or
   (Get-ItemPropertyValue 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\NET Framework Setup\NDP\v4\Full' Release) -lt 528040){
    throw 'Install prerequisites before this test.'
}
$case=New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('setup-'+[guid]::NewGuid().ToString('N')))
$app=Join-Path $case.FullName 'Тест Vela'
$exe=Join-Path $app 'Vela.exe'
$uninstall=Join-Path $app 'unins000.exe'
$setup=Join-Path $dist 'VelaSetup.exe'
$webHash=(Get-FileHash "$dist\Vela.exe").Hash
$thumb=([Security.Cryptography.X509Certificates.X509Certificate2]::new("$root\src\Vela.cer")).Thumbprint
$tasks=@('!grouping')
$links=@()
foreach($pair in @(@('DesktopDirectory','desktopicon'),@('Programs','startmenu'))) {
    $link=Join-Path ([Environment]::GetFolderPath($pair[0])) 'Vela.lnk'
    if(Test-Path -LiteralPath $link) {$tasks+=('!'+$pair[1])} else {$links+=$link;$tasks+=$pair[1]}
}
function Invoke-SetupCheck([string]$File,[string]$Arguments,[string]$StepName) {
    $log=Join-Path $case.FullName "$StepName.log"
    $params='/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG="'+$log+'" '+$Arguments
    $p=Start-Process -FilePath $File -ArgumentList $params -WindowStyle Hidden -PassThru -Wait
    if($p.ExitCode -ne 0) {Get-Content $log -Tail 10;throw "$StepName exit: $($p.ExitCode)"}
}
function Test-VelaSetupSignature([string]$Path) {
    $sig=Get-AuthenticodeSignature -LiteralPath $Path
    if($sig.SignerCertificate.Thumbprint -ne $thumb -or $sig.Status -notin @('Valid','NotTrusted','UnknownError')){throw "Unexpected signature: $Path"}
}
Write-Output $case.FullName
Test-VelaSetupSignature $setup
$arguments='/DIR="'+$app+'" /TASKS="'+($tasks -join ',')+'"'
try {
    foreach($phase in @('install','repair')){
        Invoke-SetupCheck $setup $arguments $phase
        $entry=Get-ItemProperty -LiteralPath $key
        if($entry.InstallLocation.TrimEnd('\') -ne $app -or $entry.UninstallString.Trim('"') -ne $uninstall){throw 'Wrong uninstall entry'}
        if((Get-FileHash $exe).Hash -ne $webHash){throw 'Browser payload mismatch'}
        if(@(Get-ChildItem "$app\Assets" -Filter '*.png').Count -ne 48 -or !(Test-Path "$app\resources.pri")){throw 'Missing Windows icon variants'}
        foreach($file in @($uninstall,$exe,"$app\Vela.Identity.exe")) {Test-VelaSetupSignature $file}
        if(Test-Path "$app\Vela.registration"){throw 'Unexpected registration'}
        foreach($link in $links) {
            $item=(New-Object -ComObject Shell.Application).NameSpace((Split-Path -Parent $link)).ParseName('Vela.lnk')
            $target=$item.GetLink().Path
            if($target -ne $exe){throw "Shortcut target mismatch: $target, expected $exe"}
        }
        Write-Output "PASS $phase Vela $($entry.DisplayVersion), signatures, app, 48 icons, shortcuts ($($links.Count)), uninstall entry"
        if($phase -eq 'install'){Remove-Item -LiteralPath "$app\Assets\Square44x44Logo.png"}
    }
    $p=Start-Process -FilePath $exe -ArgumentList '--portable' -PassThru -WindowStyle Hidden
    try {
        Start-Sleep -Seconds 3
        if($p.HasExited -or $p.Path -ne $exe -or !(Test-Path "$app\VelaData\active.lock")){throw 'Portable launch failed'}
        Write-Output 'PASS browser launched with isolated profile'
        $check=Start-Process -FilePath $uninstall -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -WindowStyle Hidden -PassThru -Wait
        if($check.ExitCode -eq 0 -or !(Test-Path $key) -or !(Test-Path "$app\resources.pri")){
            throw "Removal while running was not blocked"
        }
        Write-Output 'PASS browser must exit before uninstall'
    } finally {
        if(!$p.HasExited -and $p.Path -eq $exe) {
            # Hidden Windows Forms have no MainWindowHandle. Target only the test UI thread.
            if(-not ('VelaSmoke' -as [type])) {
                Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class VelaSmoke {
    delegate bool Callback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(int tid,Callback visit,IntPtr arg);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int length);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
    public static void CloseTestWindow(int tid) {
        EnumThreadWindows(tid,(window,data)=>{
            var text=new StringBuilder(128);
            GetWindowText(window,text,text.Capacity);
            if(text.ToString()=="Vela")PostMessage(window,16,IntPtr.Zero,IntPtr.Zero);
            return true;
        },IntPtr.Zero);
    }
}
"@
            }
            foreach($thread in $p.Threads){[VelaSmoke]::CloseTestWindow($thread.Id)}
            if(!$p.WaitForExit(15000)){throw 'Isolated app did not close'}
        }
    }
} finally {
    if((Test-Path -LiteralPath $uninstall) -and (Get-ItemPropertyValue -LiteralPath $key -Name InstallLocation).TrimEnd('\') -eq $app) {
        Invoke-SetupCheck $uninstall '' 'remove'
    }
}
foreach($file in @($key,$exe,$uninstall,"$app\Assets","$app\resources.pri","$app\Vela.Identity.exe","$app\Vela.Identity.msix")+$links){
    if(Test-Path -LiteralPath $file){throw "Remains: $file"}
}
if(!(Test-Path "$app\VelaData")){throw 'User profile removed'}
Write-Output 'PASS uninstalled, kept portable data'
