<#
  NEET BEE - SMTP test. Talks to the mail server step by step, shows every reply, explains common Gmail errors,
  and sends one real test email. Nothing in the project is changed and the password is not stored.

  Run from the repository folder (PowerShell):
    powershell -ExecutionPolicy Bypass -File tools\Test-Smtp.ps1 -To hafeezdotnet@gmail.com

  Options: -SmtpHost smtp.gmail.com  -Port 587  -UserName helpdesk@neetbee.com  -From helpdesk@neetbee.com
#>
param(
    [Parameter(Mandatory = $true)][string]$To,
    [string]$SmtpHost = "smtp.gmail.com",
    [int]$Port = 587,
    [string]$UserName = "helpdesk@neetbee.com",
    [string]$From = ""
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($From)) { $From = $UserName }

function Step($text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }
function Good($text) { Write-Host "OK  $text" -ForegroundColor Green }
function Bad($text)  { Write-Host "ERR $text" -ForegroundColor Red }

function Read-Reply($reader) {
    $lines = @()
    do {
        $line = $reader.ReadLine()
        if ($null -eq $line) { throw "The server closed the connection without a reply." }
        $lines += $line
    } while ($line.Length -ge 4 -and $line[3] -eq '-')
    $text = $lines -join "`n"
    Write-Host "S: $text" -ForegroundColor Gray
    return $text
}

function Send-Line($writer, $reader, $line, $display) {
    if (-not $display) { $display = $line }
    Write-Host "C: $display" -ForegroundColor DarkGray
    $writer.Write("$line`r`n")
    $writer.Flush()
    return Read-Reply $reader
}

function Explain($reply) {
    if ($reply -match '^534[ -]5\.7\.9')  { return "Gmail needs an App Password. Turn on 2-Step Verification for $UserName, create an App Password (myaccount.google.com > Security > App passwords) and use those 16 letters." }
    if ($reply -match '^534[ -]5\.7\.14') { return "Google blocked this sign-in. Sign in to $UserName in a browser, check Security alerts, then use an App Password." }
    if ($reply -match '^535[ -]5\.7\.8')  { return "User name or password not accepted. Use an App Password (not the normal password) and check the user name." }
    if ($reply -match '^535')             { return "Login refused by the server." }
    if ($reply -match '^530')             { return "The server wants a login before sending." }
    if ($reply -match '^55[0-4]')         { return "The server refused the address or the message (check the From address is $UserName or an alias of it)." }
    if ($reply -match '^421|^45')         { return "Temporary refusal (too many attempts or a sending limit). Wait a few minutes and try again." }
    return $null
}

function Expect($reply, $code, $what) {
    if ($reply -notmatch "^$code") {
        Bad "$what failed."
        $hint = Explain $reply
        if ($hint) { Write-Host "    $hint" -ForegroundColor Yellow }
        throw "Stopped at: $what"
    }
    Good $what
}

try {
    Step "1. Network: can this PC reach $($SmtpHost):$Port ?"
    $tcp = New-Object System.Net.Sockets.TcpClient
    $connect = $tcp.BeginConnect($SmtpHost, $Port, $null, $null)
    if (-not $connect.AsyncWaitHandle.WaitOne(10000)) { throw "No connection after 10 seconds. A firewall, antivirus or network is blocking port $Port." }
    $tcp.EndConnect($connect)
    Good "Connected"

    $stream = $tcp.GetStream()
    $stream.ReadTimeout = 20000
    $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::ASCII)
    $writer = New-Object System.IO.StreamWriter($stream, [System.Text.Encoding]::ASCII)

    if ($Port -eq 465) {
        $ssl = New-Object System.Net.Security.SslStream($stream, $false)
        $ssl.AuthenticateAsClient($SmtpHost, $null, [System.Security.Authentication.SslProtocols]::Tls12, $false)
        $reader = New-Object System.IO.StreamReader($ssl, [System.Text.Encoding]::ASCII)
        $writer = New-Object System.IO.StreamWriter($ssl, [System.Text.Encoding]::ASCII)
        Good "TLS started (port 465)"
    }

    Step "2. Greeting"
    Expect (Read-Reply $reader) "220" "Server greeting"
    Expect (Send-Line $writer $reader "EHLO neetbee-test") "250" "EHLO"

    if ($Port -ne 465) {
        Step "3. Encryption (STARTTLS)"
        Expect (Send-Line $writer $reader "STARTTLS") "220" "STARTTLS accepted"
        $ssl = New-Object System.Net.Security.SslStream($stream, $false)
        $ssl.AuthenticateAsClient($SmtpHost, $null, [System.Security.Authentication.SslProtocols]::Tls12, $false)
        $reader = New-Object System.IO.StreamReader($ssl, [System.Text.Encoding]::ASCII)
        $writer = New-Object System.IO.StreamWriter($ssl, [System.Text.Encoding]::ASCII)
        Good "TLS started ($($ssl.SslProtocol))"
        Expect (Send-Line $writer $reader "EHLO neetbee-test") "250" "EHLO after TLS"
    }

    Step "4. Login as $UserName"
    $secure = Read-Host "Password (App Password) for $UserName" -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { $password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
    if ([string]::IsNullOrEmpty($password)) { throw "No password entered." }
    $b64 = { param($s) [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($s)) }

    Expect (Send-Line $writer $reader "AUTH LOGIN") "334" "AUTH LOGIN"
    Expect (Send-Line $writer $reader (& $b64 $UserName) "<user name>") "334" "User name sent"
    Expect (Send-Line $writer $reader (& $b64 $password) "<password hidden>") "235" "Login"
    $password = $null

    Step "5. Send a test email to $To"
    Expect (Send-Line $writer $reader "MAIL FROM:<$From>") "250" "Sender $From"
    Expect (Send-Line $writer $reader "RCPT TO:<$To>") "25" "Recipient $To"
    Expect (Send-Line $writer $reader "DATA") "354" "DATA"
    $now = (Get-Date).ToString("r")
    $body = @(
        "From: NEET BEE <$From>",
        "To: <$To>",
        "Subject: NEET BEE SMTP test $(Get-Date -Format 'yyyy-MM-dd HH:mm')",
        "Date: $now",
        "MIME-Version: 1.0",
        "Content-Type: text/plain; charset=utf-8",
        "",
        "This is a test email from tools\Test-Smtp.ps1.",
        "If you can read this, $SmtpHost accepted the login for $UserName and the NEET BEE email settings work.",
        "."
    ) -join "`r`n"
    Write-Host "C: <message>" -ForegroundColor DarkGray
    $writer.Write("$body`r`n"); $writer.Flush()
    Expect (Read-Reply $reader) "250" "Message accepted by the server"
    Send-Line $writer $reader "QUIT" | Out-Null

    Write-Host ""
    Write-Host "SUCCESS: the test email was sent to $To (check Inbox and Spam)." -ForegroundColor Green
    Write-Host "Use exactly these values on NEET BEE Admin > Providers > Email: host $SmtpHost, port $Port, SSL on, user $UserName, the same App Password." -ForegroundColor Green
}
catch {
    Write-Host ""
    Bad $_.Exception.Message
    $hint = Explain $_.Exception.Message
    if ($hint) { Write-Host "    $hint" -ForegroundColor Yellow }
    exit 1
}
finally {
    if ($tcp) { $tcp.Close() }
}
