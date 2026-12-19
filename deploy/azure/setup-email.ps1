<#
.SYNOPSIS
    Sets up Azure Communication Services Email for the store's account emails, and writes the SMTP
    settings into settings.psd1.

.DESCRIPTION
    Creates, in the resource group from settings.psd1:
      - an Email Communication Service with a free Azure managed domain (xxxx.azurecomm.net)
      - a Communication Service linked to that domain
      - an app registration whose client secret is the SMTP password, with the
        "Communication and Email Service Owner" role on the Communication Service
      - an SMTP username for that app registration
    Then fills in EmailHost, EmailPort, EmailSecurity, EmailUserName, EmailPassword and EmailFromAddress
    in settings.psd1. Run it before setup.ps1, which passes those settings to the app.

    Running it again changes nothing that exists, and keeps the password, unless you pass -NewSecret.
    The client secret expires after the given number of years: run it again with -NewSecret, then
    setup.ps1, before that.

    An Azure managed domain may send 5 emails a minute and 10 an hour, which is enough for a demo.

.EXAMPLE
    ./deploy/azure/setup-email.ps1
.EXAMPLE
    ./deploy/azure/setup-email.ps1 -NewSecret
#>
[CmdletBinding()]
param(
    [string]$SettingsFile = (Join-Path $PSScriptRoot 'settings.psd1'),
    [string]$AppDisplayName = 'bullseye-smtp',
    [switch]$NewSecret,
    [ValidateRange(1, 2)][int]$SecretYears = 2
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not (Test-Path $SettingsFile)) {
    throw "Copy settings.example.psd1 to settings.psd1 next to this script and fill it in."
}
$s = Import-PowerShellDataFile $SettingsFile

function Invoke-Az {
    $output = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args[0]) $($args[1]) failed. See the message above." }
    $output
}

function Test-AzResource {
    # Windows PowerShell turns redirected error output into a terminating error under 'Stop'.
    $ErrorActionPreference = 'Continue'
    & az @args --only-show-errors 2>$null | Out-Null
    $LASTEXITCODE -eq 0
}

function Get-Setting([string]$Name, [string]$Default) {
    if ($s.ContainsKey($Name) -and $s[$Name]) { [string]$s[$Name] } else { $Default }
}

if (-not $s.SubscriptionId) { throw "Fill in SubscriptionId in $SettingsFile." }
if ([string]$s.PostgresServerName -match 'change-me|^$') { throw "Choose your own PostgresServerName first." }

$rg = $s.ResourceGroup
$emailServiceName = Get-Setting 'EmailServiceName' 'bullseye-email'
# The Communication Service gets a public address, so its name must be unique across Azure.
# The database server name already is, so it is reused.
$commServiceName = Get-Setting 'CommunicationServiceName' "$($s.PostgresServerName)-mail"
$dataLocation = 'United States'
$arm = 'https://management.azure.com'
$api = 'api-version=2023-03-31'

Invoke-Az account set --subscription $s.SubscriptionId
$tenantId = Invoke-Az account show --query tenantId -o tsv
$rgId = "/subscriptions/$($s.SubscriptionId)/resourceGroups/$rg"

Write-Host "Preparing the subscription..."
Invoke-Az extension add --name communication --upgrade --only-show-errors | Out-Null
Invoke-Az provider register --namespace Microsoft.Communication --wait | Out-Null
# The group's own location only stores its metadata, so an existing group in another region is fine.
if (-not (Test-AzResource group show --name $rg)) {
    Invoke-Az group create --name $rg --location $s.Location --only-show-errors | Out-Null
}

# Email service and its free Azure managed domain.
if (Test-AzResource communication email show -g $rg -n $emailServiceName) {
    Write-Host "Email service $emailServiceName exists."
}
else {
    Write-Host "Creating email service $emailServiceName..."
    Invoke-Az communication email create -n $emailServiceName -g $rg --location Global `
        --data-location $dataLocation --only-show-errors | Out-Null
}

if (Test-AzResource communication email domain show -g $rg --email-service-name $emailServiceName --domain-name AzureManagedDomain) {
    Write-Host "Managed domain exists."
}
else {
    Write-Host "Creating the Azure managed domain. This can take a few minutes..."
    Invoke-Az communication email domain create -g $rg --email-service-name $emailServiceName `
        --domain-name AzureManagedDomain --domain-management AzureManaged --location Global --only-show-errors | Out-Null
}
$domainId = "$rgId/providers/Microsoft.Communication/emailServices/$emailServiceName/domains/AzureManagedDomain"
$domain = Invoke-Az rest --method get --url "$arm$($domainId)?$api" | Out-String | ConvertFrom-Json
$senderDomain = $domain.properties.PSObject.Properties['mailFromSenderDomain']
if ($senderDomain) { $senderDomain = $senderDomain.Value }
if (-not $senderDomain) { throw "The managed domain has no sender domain yet. Wait a minute and run this again." }

# Communication Service, linked to the domain. The same request creates it or updates the link.
$commId = "$rgId/providers/Microsoft.Communication/communicationServices/$commServiceName"
Write-Host "Creating or updating communication service $commServiceName..."
$bodyFile = Join-Path ([System.IO.Path]::GetTempPath()) "bullseye-comm-$([guid]::NewGuid()).json"
try {
    $body = @{ location = 'global'; properties = @{ dataLocation = $dataLocation; linkedDomains = @($domainId) } }
    [System.IO.File]::WriteAllText($bodyFile, ($body | ConvertTo-Json -Depth 5))
    Invoke-Az rest --method put --url "$arm$($commId)?$api" --body "@$bodyFile" --only-show-errors | Out-Null
}
finally {
    Remove-Item $bodyFile -ErrorAction SilentlyContinue
}
for ($i = 0; $i -lt 30; $i++) {
    $state = Invoke-Az rest --method get --url "$arm$($commId)?$api" --query properties.provisioningState -o tsv
    if ($state -eq 'Succeeded') { break }
    if ($state -eq 'Failed') { throw "Creating $commServiceName failed. See the resource in the portal." }
    Start-Sleep -Seconds 10
}

# App registration that signs in to SMTP. Its client secret is the password.
$appId = Invoke-Az ad app list --display-name $AppDisplayName --query '[0].appId' -o tsv
if (-not $appId) {
    Write-Host "Creating app registration $AppDisplayName..."
    $appId = Invoke-Az ad app create --display-name $AppDisplayName --query appId -o tsv
}
$principalId = Invoke-Az ad sp list --filter "appId eq '$appId'" --query '[0].id' -o tsv
if (-not $principalId) {
    $principalId = Invoke-Az ad sp create --id $appId --query id -o tsv --only-show-errors
}

$role = 'Communication and Email Service Owner'
$assigned = Invoke-Az role assignment list --assignee $principalId --scope $commId --role $role --query '[0].id' -o tsv
if (-not $assigned) {
    Write-Host "Allowing $AppDisplayName to send email..."
    # A new service principal can take a moment to be visible to role assignments.
    for ($i = 1; ; $i++) {
        $ErrorActionPreference = 'Continue'
        & az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal `
            --role $role --scope $commId --only-show-errors 2>$null | Out-Null
        $ok = $LASTEXITCODE -eq 0
        $ErrorActionPreference = 'Stop'
        if ($ok) { break }
        if ($i -ge 6) { throw "Could not assign the role $role. Run this script again in a few minutes." }
        Start-Sleep -Seconds 10
    }
}

# SMTP username. Azure refuses one equal to the Communication Service's name, but building it from that
# unique name keeps it unique.
$smtpUser = "$commServiceName-smtp"
$smtpResource = 'smtp'
if (Test-AzResource communication smtp-username show -g $rg --comm-service-name $commServiceName -n $smtpResource) {
    Write-Host "SMTP username $smtpUser exists."
}
else {
    Write-Host "Creating SMTP username $smtpUser..."
    Invoke-Az communication smtp-username create -g $rg --comm-service-name $commServiceName -n $smtpResource `
        --username $smtpUser --entra-application-id $appId --tenant-id $tenantId --only-show-errors | Out-Null
}

$password = $null
if ($NewSecret -or -not $s.EmailPassword) {
    Write-Host "Creating a client secret that lasts $SecretYears years..."
    $password = Invoke-Az ad app credential reset --id $appId --append --display-name 'smtp' `
        --years $SecretYears --query password -o tsv --only-show-errors
}

# Write the settings into settings.psd1, so the password never shows on screen.
$values = [ordered]@{
    EmailHost        = 'smtp.azurecomm.net'
    EmailPort        = 587
    EmailSecurity    = 'StartTls'
    EmailUserName    = $smtpUser
    EmailFromAddress = "DoNotReply@$senderDomain"
}
if ($password) { $values.EmailPassword = $password }

$text = [System.IO.File]::ReadAllText($SettingsFile)
foreach ($entry in $values.GetEnumerator()) {
    $value = if ($entry.Value -is [int]) { [string]$entry.Value } else { "'" + ([string]$entry.Value).Replace("'", "''") + "'" }
    $pattern = "(?m)^(\s*$($entry.Key)\s*=\s*)('(?:[^']|'')*'|\d+)"
    if ($text -notmatch $pattern) { throw "$($entry.Key) is missing from $SettingsFile. Copy it from settings.example.psd1." }
    $text = [regex]::Replace($text, $pattern, { param($m) $m.Groups[1].Value + $value }, 'None')
}
[System.IO.File]::WriteAllText($SettingsFile, $text)

Write-Host ""
Write-Host "Done. Wrote these to $(Split-Path $SettingsFile -Leaf):"
$values.GetEnumerator() | Where-Object Key -ne 'EmailPassword' |
    ForEach-Object { Write-Host ("  {0,-17} {1}" -f $_.Key, $_.Value) }
if ($password) { Write-Host "  EmailPassword     (the new client secret)" }
Write-Host ""
Write-Host "The SMTP username can take a few minutes to become ready. Run setup.ps1 next."
