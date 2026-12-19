<#
.SYNOPSIS
    Lets the GitHub workflow deploy to the container app, without storing any Azure password in GitHub.

.DESCRIPTION
    Creates an app registration that trusts GitHub's sign-in tokens (OpenID Connect) for jobs of this
    repository that run in its "production" environment, and allows it to change the resource group.
    Prints the repository variables to set on GitHub. Run setup.ps1 first.

.EXAMPLE
    ./deploy/azure/connect-github.ps1
#>
[CmdletBinding()]
param(
    [string]$SettingsFile = (Join-Path $PSScriptRoot 'settings.psd1'),
    [string]$DisplayName = 'bullseye-github-deploy'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$s = Import-PowerShellDataFile $SettingsFile
if ($s.GitHubRepository -notmatch '^[\w.-]+/[\w.-]+$') { throw "Fill in GitHubRepository as owner/name." }

function Invoke-Az {
    $output = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args[0]) $($args[1]) failed. See the message above." }
    $output
}

Invoke-Az account set --subscription $s.SubscriptionId
$tenantId = Invoke-Az account show --query tenantId -o tsv
$scope = "/subscriptions/$($s.SubscriptionId)/resourceGroups/$($s.ResourceGroup)"

$clientId = Invoke-Az ad app list --display-name $DisplayName --query '[0].appId' -o tsv
if (-not $clientId) {
    Write-Host "Creating app registration $DisplayName..."
    $clientId = Invoke-Az ad app create --display-name $DisplayName --query appId -o tsv
}
if (-not (Invoke-Az ad sp list --filter "appId eq '$clientId'" --query '[0].id' -o tsv)) {
    Invoke-Az ad sp create --id $clientId --only-show-errors | Out-Null
}

# Only jobs in the "production" environment of this repository get a token Azure accepts.
$subject = "repo:$($s.GitHubRepository):environment:production"
$existing = Invoke-Az ad app federated-credential list --id $clientId --query "[?subject=='$subject'].name" -o tsv
if (-not $existing) {
    $credentialFile = Join-Path ([System.IO.Path]::GetTempPath()) "bullseye-credential-$([guid]::NewGuid()).json"
    try {
        $credential = @{
            name      = 'github-production'
            issuer    = 'https://token.actions.githubusercontent.com'
            subject   = $subject
            audiences = @('api://AzureADTokenExchange')
        }
        [System.IO.File]::WriteAllText($credentialFile, ($credential | ConvertTo-Json))
        Invoke-Az ad app federated-credential create --id $clientId --parameters "@$credentialFile" --only-show-errors | Out-Null
    }
    finally {
        Remove-Item $credentialFile -ErrorAction SilentlyContinue
    }
}

# Contributor on this resource group only: it can update the app, and nothing outside the group.
Write-Host "Allowing it to change resource group $($s.ResourceGroup)..."
Invoke-Az role assignment create --assignee $clientId --role Contributor --scope $scope --only-show-errors | Out-Null

$environment = Invoke-Az containerapp env show -g $s.ResourceGroup -n $s.EnvironmentName --query properties.defaultDomain -o tsv
$appUrl = if ($s.CustomDomain) { "https://$($s.CustomDomain)" } else { "https://$($s.ContainerAppName).$environment" }

Write-Host ""
Write-Host "On GitHub, open the repository > Settings > Secrets and variables > Actions > Variables,"
Write-Host "and add these repository variables. None of them is a secret."
Write-Host ""
$variables = [ordered]@{
    AZURE_CLIENT_ID       = $clientId
    AZURE_TENANT_ID       = $tenantId
    AZURE_SUBSCRIPTION_ID = $s.SubscriptionId
    AZURE_RESOURCE_GROUP  = $s.ResourceGroup
    AZURE_CONTAINER_APP   = $s.ContainerAppName
    APP_URL               = $appUrl
}
$variables.GetEnumerator() | ForEach-Object { Write-Host ("  {0,-22} {1}" -f $_.Key, $_.Value) }
Write-Host ""
Write-Host "Then create the environment 'production' under Settings > Environments, limited to the main branch."
