# Windows PowerShell or pwsh on Windows. The private key stays in CurrentUser\My.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$pub=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $root 'src\Vela.cer'))
$cert=Get-Item -LiteralPath ("Cert:\CurrentUser\My\"+$pub.Thumbprint)
if(!$cert.HasPrivateKey -or $cert.NotAfter -lt (Get-Date)){throw 'Missing or expired release key.'}
$dir=New-Item -ItemType Directory -Force -Path (Join-Path $root 'dist')
$file=Join-Path $dir.FullName 'Vela.exe'
Copy-Item -LiteralPath (Join-Path $root 'bin\Vela.exe') -Destination $file -Force
$signature=Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -IncludeChain Signer
$check=Get-AuthenticodeSignature -LiteralPath $file
if($check.SignerCertificate.Thumbprint -ne $pub.Thumbprint -or $check.Status -notin @('Valid','NotTrusted','UnknownError')) {throw $check.StatusMessage}
# A self-signed certificate can yield an untrusted chain. Also validate the embedded CMS proof.
$bytes=[IO.File]::ReadAllBytes($file)
$pe=[BitConverter]::ToInt32($bytes,60)
$table=$pe+24+112+32
$ptr=[BitConverter]::ToInt32($bytes,$table)
$len=[BitConverter]::ToInt32($bytes,$ptr)-8
$cms=[Security.Cryptography.Pkcs.SignedCms]::new()
$cms.Decode([byte[]]$bytes[($ptr+8)..($ptr+7+$len)])
$cms.CheckSignature($true)
if($cms.SignerInfos[0].Certificate.Thumbprint -ne $pub.Thumbprint){throw 'Unexpected Authenticode signer.'}
$check | Select-Object Status,StatusMessage
$version=[version](Get-Item -LiteralPath $file).VersionInfo.FileVersion
$sha=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
$ascii=[Text.Encoding]::ASCII
$payload="artS3rg/Vela win-x64 v1"+[char]10+$version.ToString(4)+[char]10+$sha+[char]10
$key=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
try {
    $proof=$key.SignData($ascii.GetBytes($payload),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    if(!$key.VerifyData($ascii.GetBytes($payload),$proof,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){throw 'Invalid release signature.'}
} finally { $key.Dispose() }
[IO.File]::WriteAllText((Join-Path $dir.FullName 'Vela.update'),$payload+[Convert]::ToBase64String($proof),$ascii)
Write-Output "Vela $version SHA256 $sha"
