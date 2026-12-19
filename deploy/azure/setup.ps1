<#
.SYNOPSIS
    Creates or updates the Azure resources for the Bullseye demo: a PostgreSQL server, a Container Apps
    environment and the container app with its settings.

.DESCRIPTION
    Run it again after changing settings.psd1; it updates what exists. The GitHub workflow only swaps
    the image, so settings changes go through this script.

    Needs the Azure CLI, signed in with "az login".

.EXAMPLE
    ./deploy/azure/setup.ps1
#>
[CmdletBinding()]
param(
    [string]$SettingsFile = (Join-Path $PSScriptRoot 'settings.psd1')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not (Test-Path $SettingsFile)) {
    throw "Copy settings.example.psd1 to settings.psd1 next to this script and fill it in."
}
$s = Import-PowerShellDataFile $SettingsFile

# The Azure CLI is a batch file on Windows, which mangles ; & ^ and % in arguments. Passwords therefore
# go to Azure only inside a JSON file, never on the command line, except the database password, which is
# restricted to letters and digits for that reason.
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

function Assert-Setting([string]$Name, [string]$Pattern = '.') {
    if ([string]$s[$Name] -notmatch $Pattern) { throw "Fill in $Name in $SettingsFile." }
}

Assert-Setting SubscriptionId
Assert-Setting PostgresServerName '^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$'
Assert-Setting PostgresPassword '^[A-Za-z0-9]{16,}$'
Assert-Setting EmailHost
Assert-Setting EmailFromAddress '@'
# The app checks the same rules at startup, and does not start when the admin cannot be created.
if ($s.AdminPassword -and $s.AdminPassword.Length -lt 12) { throw "AdminPassword needs at least 12 characters." }
if ($s.PostgresServerName -match 'change-me') { throw "Choose your own PostgresServerName." }
if ($s.MaxReplicas -gt 1) { Write-Warning "Rate limits are counted in each copy. Keep MaxReplicas at 1." }

$rg = $s.ResourceGroup
Invoke-Az account set --subscription $s.SubscriptionId

Write-Host "Preparing the subscription..."
Invoke-Az extension add --name containerapp --upgrade --only-show-errors | Out-Null
foreach ($provider in 'Microsoft.App', 'Microsoft.OperationalInsights', 'Microsoft.DBforPostgreSQL') {
    Invoke-Az provider register --namespace $provider --wait | Out-Null
}
# The group's own location only stores its metadata, so an existing group in another region is fine.
if (-not (Test-AzResource group show --name $rg)) {
    Invoke-Az group create --name $rg --location $s.Location --only-show-errors | Out-Null
}

# Database. Burstable B1ms is the smallest size, and free for 12 months on a new Azure account.
# "0.0.0.0" allows connections from Azure services only, which includes the container app.
if (Test-AzResource postgres flexible-server show -g $rg -n $s.PostgresServerName) {
    Write-Host "Database server $($s.PostgresServerName) exists."
}
else {
    Write-Host "Creating database server $($s.PostgresServerName). This takes 5 to 10 minutes..."
    Invoke-Az postgres flexible-server create -g $rg -n $s.PostgresServerName -l $s.Location `
        --tier Burstable --sku-name Standard_B1ms --storage-size 32 --version $s.PostgresVersion `
        --admin-user $s.PostgresAdminUser --admin-password $s.PostgresPassword `
        --public-access 0.0.0.0 --yes --only-show-errors | Out-Null
}
# Azure allows only listed extensions. Product search uses pg_trgm, which the first migration creates.
$extensions = Invoke-Az postgres flexible-server parameter show --resource-group $rg --server-name $s.PostgresServerName `
    --name azure.extensions --query value -o tsv
if (($extensions -split ',') -notcontains 'PG_TRGM') {
    Write-Host "Allowing the pg_trgm extension..."
    $value = (@(($extensions -split ',') | Where-Object { $_ }) + 'PG_TRGM') -join ','
    Invoke-Az postgres flexible-server parameter set --resource-group $rg --server-name $s.PostgresServerName `
        --name azure.extensions --value $value --only-show-errors | Out-Null
}
# Newer Azure CLI versions take --database-name on "create" only for elastic clusters, so the database
# is made on its own.
if (-not (Test-AzResource postgres flexible-server db show --resource-group $rg --server-name $s.PostgresServerName --name bullseye)) {
    Write-Host "Creating database bullseye..."
    Invoke-Az postgres flexible-server db create --resource-group $rg --server-name $s.PostgresServerName --name bullseye --only-show-errors | Out-Null
}

# Container Apps environment, with a Log Analytics workspace for the app's logs.
if (Test-AzResource containerapp env show -g $rg -n $s.EnvironmentName) {
    Write-Host "Environment $($s.EnvironmentName) exists."
}
else {
    Write-Host "Creating environment $($s.EnvironmentName)..."
    Invoke-Az containerapp env create -g $rg -n $s.EnvironmentName -l $s.Location --only-show-errors | Out-Null
}
$environment = Invoke-Az containerapp env show -g $rg -n $s.EnvironmentName -o json | Out-String | ConvertFrom-Json

$defaultHost = "$($s.ContainerAppName).$($environment.properties.defaultDomain)"
$publicHost = if ($s.CustomDomain) { $s.CustomDomain } else { $defaultHost }
# A root domain (example.com) usually has www.example.com in front of it as well.
$wwwHost = if ($s.CustomDomain -and ($s.CustomDomain.Split('.').Count -eq 2)) { "www.$($s.CustomDomain)" } else { $null }
$allowedHosts = (@($defaultHost, $s.CustomDomain, $wwwHost, 'localhost') | Where-Object { $_ }) -join ';'

$connectionString = "Host=$($s.PostgresServerName).postgres.database.azure.com;Database=bullseye;" +
    "Username=$($s.PostgresAdminUser);Password=$($s.PostgresPassword);SSL Mode=Require"

$secrets = [System.Collections.Generic.List[object]]::new()
$settings = [System.Collections.Generic.List[object]]::new()
function Add-Setting([string]$Name, $Value) { $settings.Add(@{ name = $Name; value = [string]$Value }) }
function Add-Secret([string]$Name, [string]$SecretName, [string]$Value) {
    $secrets.Add(@{ name = $SecretName; value = $Value })
    $settings.Add(@{ name = $Name; secretRef = $SecretName })
}

Add-Secret 'ConnectionStrings__Default' 'database' $connectionString
Add-Setting 'Site__PublicBaseUrl' "https://$publicHost"
Add-Setting 'AllowedHosts' $allowedHosts
# Only the platform's proxy can reach the container, and its addresses change, so all are trusted.
Add-Setting 'Site__TrustedProxyNetworks__0' '0.0.0.0/0'
Add-Setting 'Site__TrustedProxyNetworks__1' '::/0'
Add-Setting 'Database__MigrateOnStartup' 'true'
Add-Setting 'Database__SeedCatalog' 'true'
Add-Setting 'Demo__Enabled' 'true'
Add-Setting 'Demo__AdminTour' 'true'
Add-Setting 'Fulfillment__Automatic' 'true'
Add-Setting 'Email__Host' $s.EmailHost
Add-Setting 'Email__Port' $s.EmailPort
Add-Setting 'Email__Security' $s.EmailSecurity
Add-Setting 'Email__FromAddress' $s.EmailFromAddress
if ($s.EmailUserName) {
    Add-Setting 'Email__UserName' $s.EmailUserName
    Add-Secret 'Email__Password' 'smtp-password' $s.EmailPassword
}
if ($s.AdminEmail -and $s.AdminPassword) {
    Add-Setting 'Admin__Email' $s.AdminEmail
    Add-Secret 'Admin__Password' 'admin-password' $s.AdminPassword
}

# Changed secrets alone do not restart the app, so a fingerprint of them is part of the settings.
$sha = [System.Security.Cryptography.SHA256]::Create()
$secretText = ($secrets | ForEach-Object { "$($_.name)=$($_.value)" }) -join "`n"
$fingerprint = -join ($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($secretText))[0..5] | ForEach-Object { $_.ToString('x2') })
Add-Setting 'SECRETS_FINGERPRINT' $fingerprint

$registries = @()
if ($s.GhcrUser -and $s.GhcrToken) {
    $secrets.Add(@{ name = 'ghcr-token'; value = $s.GhcrToken })
    $registries = @(@{ server = 'ghcr.io'; username = $s.GhcrUser; passwordSecretRef = 'ghcr-token' })
}

# The app answers only to the names in AllowedHosts, so the probes say they are "localhost".
function New-Probe([string]$Type, [string]$Path, [int]$Delay, [int]$Period, [int]$Failures) {
    @{
        type = $Type; initialDelaySeconds = $Delay; periodSeconds = $Period; failureThreshold = $Failures
        httpGet = @{ path = $Path; port = 8080; httpHeaders = @(@{ name = 'Host'; value = 'localhost' }) }
    }
}

# Keep the image the workflow last deployed, so running this script does not roll the app back.
$appId = "/subscriptions/$($s.SubscriptionId)/resourceGroups/$rg/providers/Microsoft.App/containerApps/$($s.ContainerAppName)"
# Keep the custom domains bound to it too: this request replaces the whole ingress configuration.
$image = $s.Image
$customDomains = @()
if (Test-AzResource containerapp show -g $rg -n $s.ContainerAppName) {
    $existing = Invoke-Az containerapp show -g $rg -n $s.ContainerAppName -o json | Out-String | ConvertFrom-Json
    $image = $existing.properties.template.containers[0].image
    $bound = $existing.properties.configuration.ingress.PSObject.Properties['customDomains']
    if ($bound -and $bound.Value) { $customDomains = @($bound.Value) }
}

$body = @{
    location   = $environment.location
    properties = @{
        managedEnvironmentId = $environment.id
        configuration = @{
            activeRevisionsMode = 'Single'
            ingress             = @{ external = $true; targetPort = 8080; transport = 'auto'; allowInsecure = $false; customDomains = $customDomains }
            secrets             = $secrets
            registries          = $registries
        }
        template      = @{
            containers = @(@{
                    name      = 'web'
                    image     = $image
                    resources = @{ cpu = 0.5; memory = '1Gi' }
                    env       = $settings
                    probes    = @(
                        # Migrating and loading the sample data on a new database takes a while.
                        (New-Probe 'Startup' '/health/live' 10 10 10),
                        (New-Probe 'Liveness' '/health/live' 0 30 3),
                        (New-Probe 'Readiness' '/health/ready' 0 15 3)
                    )
                })
            scale      = @{ minReplicas = $s.MinReplicas; maxReplicas = $s.MaxReplicas }
        }
    }
}

$bodyFile = Join-Path ([System.IO.Path]::GetTempPath()) "bullseye-$([guid]::NewGuid()).json"
try {
    # Without a byte order mark, which the Azure CLI does not accept.
    [System.IO.File]::WriteAllText($bodyFile, ($body | ConvertTo-Json -Depth 20))
    Write-Host "Creating or updating container app $($s.ContainerAppName) with $image..."
    Invoke-Az rest --method put --url "https://management.azure.com$($appId)?api-version=2024-03-01" `
        --body "@$bodyFile" --only-show-errors | Out-Null
}
finally {
    Remove-Item $bodyFile -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "Done. The store will be at https://$publicHost once the new revision has started."
Write-Host "Watch it start:  az containerapp logs show -g $rg -n $($s.ContainerAppName) --follow"
if ($s.AdminPassword) {
    Write-Host "After the first start, clear AdminPassword in settings.psd1 and run this script again."
}
