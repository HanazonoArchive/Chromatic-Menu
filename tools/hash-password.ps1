param (
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Password
)

if ([string]::IsNullOrWhiteSpace($Password)) {
    throw "Password cannot be empty or whitespace only."
}

$iterations = 100000
$salt = New-Object byte[] 16
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($salt)
}
finally {
    $rng.Dispose()
}

$passwordBytes = [System.Text.Encoding]::UTF8.GetBytes($Password)
$kdf = New-Object System.Security.Cryptography.Rfc2898DeriveBytes(
    $passwordBytes,
    $salt,
    $iterations,
    [System.Security.Cryptography.HashAlgorithmName]::SHA256
)
try {
    $hashBytes = $kdf.GetBytes(32)
}
finally {
    $kdf.Dispose()
}

$saltB64 = [Convert]::ToBase64String($salt)
$hashB64 = [Convert]::ToBase64String($hashBytes)

Write-Output ("pbkdf2-sha256$" + $iterations + "$" + $saltB64 + "$" + $hashB64)
