param([Parameter(Mandatory)][string]$File)
# Windows PowerShell or pwsh on Windows. The private key stays in CurrentUser\My.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$pub=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $root 'src\Vela.cer'))
$cert=Get-Item -LiteralPath ("Cert:\CurrentUser\My\"+$pub.Thumbprint)
if(!$cert.HasPrivateKey -or $cert.NotAfter -lt (Get-Date)){throw 'Missing or expired release key.'}
$file=(Resolve-Path -LiteralPath $File).Path
$signature=Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -IncludeChain Signer
$check=Get-AuthenticodeSignature -LiteralPath $file
if($check.SignerCertificate.Thumbprint -ne $pub.Thumbprint -or $check.Status -notin @('Valid','NotTrusted','UnknownError')) {throw $check.StatusMessage}
# A self-signed certificate can yield an untrusted chain. Also validate the embedded CMS proof.
$bytes=[IO.File]::ReadAllBytes($file)
$pe=[BitConverter]::ToInt32($bytes,60)
$offset=switch([BitConverter]::ToUInt16($bytes,$pe+24)) {
    0x10b {96}
    0x20b {112}
    default {throw 'Expected PE32 or PE32+.'}
}
$table=$pe+24+$offset+32
$ptr=[BitConverter]::ToInt32($bytes,$table)
$len=[BitConverter]::ToInt32($bytes,$ptr)-8
$cms=[Security.Cryptography.Pkcs.SignedCms]::new()
$cms.Decode([byte[]]$bytes[($ptr+8)..($ptr+7+$len)])
$cms.CheckSignature($true)
if($cms.SignerInfos[0].Certificate.Thumbprint -ne $pub.Thumbprint){throw 'Unexpected Authenticode signer.'}
$check | Select-Object Status,StatusMessage
