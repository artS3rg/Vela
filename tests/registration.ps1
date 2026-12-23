$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$compiler=(Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll"|Sort-Object LastWriteTime -Descending|Select-Object -First 1).FullName
$out=Join-Path $PSScriptRoot 'RegistrationChecks.exe'
& dotnet $compiler /noconfig /nostdlib+ /nologo /target:exe /platform:x64 /langversion:latest /codepage:65001 "/out:$out" "/reference:$fx\mscorlib.dll" "/reference:$fx\System.dll" "$root\setup\Registration.cs" "$PSScriptRoot\RegistrationChecks.cs"
if($LASTEXITCODE){throw 'Build failed.'}
& $out
if($LASTEXITCODE){throw 'Registration tests failed.'}
