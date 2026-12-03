<#
Starts FreelanceLedger on this computer: the API in this window and the web app in a second one.

  .\start.ps1                    first run asks how to reach PostgreSQL
  .\start.ps1 -ChangeDatabase    ask again
  .\start.ps1 -Gmail             email sign-in codes through Gmail instead of printing them here
#>
param([switch]$ChangeDatabase, [switch]$Gmail)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

function Read-Secret([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    [Net.NetworkCredential]::new('', $secure).Password
}

function Read-WithDefault([string]$Prompt, [string]$Default) {
    $answer = Read-Host "$Prompt [$Default]"
    if ($answer.Trim()) { $answer.Trim() } else { $Default }
}

function Join-Connection([System.Collections.IDictionary]$Parts) {
    $builder = New-Object System.Data.Common.DbConnectionStringBuilder
    foreach ($key in $Parts.Keys) { $builder.Add($key, $Parts[$key]) }
    $builder.get_ConnectionString()
}

# Hosted services hand out addresses like postgresql://user:password@host/database?sslmode=require
function ConvertFrom-DatabaseUrl([string]$Url) {
    $uri = [Uri]$Url.Trim()
    $user, $password = $uri.UserInfo.Split(':', 2)
    if (-not $uri.Host -or -not $user) { throw 'That address needs a user name and a host.' }
    $database = [Uri]::UnescapeDataString($uri.AbsolutePath.Trim('/'))
    if (-not $database) { $database = 'freelanceledger' }
    $parts = [ordered]@{
        Host     = $uri.Host
        Port     = $(if ($uri.Port -gt 0) { $uri.Port } else { 5432 })
        Database = $database
        Username = [Uri]::UnescapeDataString($user)
    }
    if ($password) { $parts.Password = [Uri]::UnescapeDataString($password) }
    if ($uri.Query -match 'sslmode=verify-full') { $parts['SSL Mode'] = 'VerifyFull' }
    elseif ($uri.Host -notin 'localhost', '127.0.0.1') { $parts['SSL Mode'] = 'Require' }
    Join-Connection $parts
}

function Read-Database {
    Write-Host "`nWhere is your PostgreSQL database?"
    Write-Host '  1. Installed on this computer (user name and password)'
    Write-Host '  2. Hosted online (Neon, Supabase, Render...), including accounts you open with Google'
    $choice = Read-WithDefault 'Choose 1 or 2' '1'
    if ($choice -eq '2') {
        Write-Host 'Copy the connection address from the service dashboard. It starts with postgresql://'
        Write-Host 'Neon: turn connection pooling off. Supabase: choose "Session pooler". Replace any [YOUR-PASSWORD]'
        Write-Host 'placeholder with the real database password first. Typing stays hidden.'
        $url = Read-Secret 'Connection address'
        if ($url.Trim() -notmatch '^postgres(ql)?://') { throw 'The address must start with postgresql://' }
        return ConvertFrom-DatabaseUrl $url
    }
    Write-Host 'In pgAdmin, right-click your server > Properties > Connection to see its port and user name.'
    Write-Host 'This is a PostgreSQL user (often "postgres"), not an email address.'
    $port = Read-WithDefault 'Port' '5432'
    $user = Read-WithDefault 'PostgreSQL user' 'postgres'
    $password = Read-Secret "Password for $user"
    Join-Connection ([ordered]@{ Host = 'localhost'; Port = $port; Database = 'freelanceledger'; Username = $user; Password = $password })
}

function Test-PortFree([int]$Port) { -not (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) }

foreach ($tool in 'dotnet', 'node', 'npm') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool is not installed or not on PATH. See README.md." }
}
if (-not (Test-PortFree 5080)) { throw 'Port 5080 is in use. Is the API already running in another window?' }
$webPort = 4200, 4310, 4311, 4320 | Where-Object { Test-PortFree $_ } | Select-Object -First 1
if (-not $webPort) { throw 'Ports 4200, 4310, 4311 and 4320 are all in use.' }

if (-not $env:FL_DB) { $env:FL_DB = [Environment]::GetEnvironmentVariable('FL_DB', 'User') }
if ($ChangeDatabase -or -not $env:FL_DB) {
    $env:FL_DB = Read-Database
    if ((Read-WithDefault 'Remember this for next time, in your Windows user settings? (y/n)' 'y') -eq 'y') {
        [Environment]::SetEnvironmentVariable('FL_DB', $env:FL_DB, 'User')
    }
}

if ($Gmail) {
    Write-Host "`nGmail needs an app password, not your normal password (Google Account > Security > 2-Step Verification > App passwords)."
    $address = (Read-Host 'Your Gmail address').Trim()
    $env:Otp__Delivery = 'smtp'
    $env:Smtp__Host = 'smtp.gmail.com'
    $env:Smtp__Port = '587'
    $env:Smtp__Username = $address
    $env:Smtp__From = $address
    $env:Smtp__Password = (Read-Secret 'App password') -replace '\s', ''
}

# Receipts print this address in their QR code.
$env:App__PublicUrl = "http://localhost:$webPort"
$env:ASPNETCORE_ENVIRONMENT = 'Development'

if (-not (Test-Path (Join-Path $root 'web\node_modules'))) {
    Write-Host "`nInstalling web packages (first run only)..."
    Push-Location (Join-Path $root 'web')
    try { npm install; if ($LASTEXITCODE) { throw 'npm install failed.' } } finally { Pop-Location }
}

$web = (Join-Path $root 'web').Replace("'", "''")
Start-Process powershell -ArgumentList '-NoExit', '-Command', "Set-Location -LiteralPath '$web'; npm start -- --port $webPort --open"

Write-Host "`nWeb app: http://localhost:$webPort  (opens in your browser; give it a few seconds)"
if ($Gmail) { Write-Host 'Sign-in codes will arrive by email.' }
else { Write-Host 'Unless you set up email (see README.md), sign-in codes appear in THIS window: "DEVELOPMENT sign-in code".' }
Write-Host "Press Ctrl+C to stop the API, then close the web window.`n"

Push-Location (Join-Path $root 'api')
try {
    dotnet run --project src/FreelanceLedger.Api
    if ($LASTEXITCODE) {
        Write-Host "`nThe API stopped with an error; the reason is above." -ForegroundColor Yellow
        Write-Host '  password authentication failed -> run .\start.ps1 -ChangeDatabase'
        Write-Host '  permission denied to create database -> as the postgres user run: ALTER ROLE <your_user> CREATEDB;'
    }
}
finally { Pop-Location }
