# Copy to settings.psd1, which git ignores, and fill it in. Never commit the copy: it holds passwords.
@{
    # Where everything goes. One resource group holds all of it, so deleting the group removes the demo.
    SubscriptionId      = ''                 # az account show --query id -o tsv
    ResourceGroup       = 'bullseye-demo'
    Location            = 'eastus'

    # Names. The database server name must be unique across Azure.
    ContainerAppName    = 'bullseye'
    EnvironmentName     = 'bullseye-env'
    PostgresServerName  = 'bullseye-db-CHANGE-ME'
    PostgresVersion     = '17'

    # Letters and digits only, at least 16. Generate one with:
    #   -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 32 | ForEach-Object { [char]$_ })
    PostgresAdminUser   = 'bullseye'
    PostgresPassword    = ''

    # The image the GitHub workflow publishes. Lower case. Make the package public on GitHub once
    # (Package settings > Change visibility), or fill in GhcrUser and GhcrToken below.
    Image               = 'ghcr.io/w-the-v/bullseye:main'
    GhcrUser            = ''
    GhcrToken           = ''                 # A classic token with read:packages only

    # 0 costs nothing while nobody visits, but the first visit then waits for the app to start.
    # Keep MaxReplicas at 1: rate limits are counted in each copy.
    MinReplicas         = 0
    MaxReplicas         = 1

    # Optional. Add the domain in the portal first (Container App > Custom domains), then set it here.
    CustomDomain        = ''

    # SMTP for account emails. Demo visitors do not need it, people who sign up do.
    # Brevo, Mailgun, Resend and Azure Communication Services all offer SMTP.
    EmailHost           = ''
    EmailPort           = 587
    EmailSecurity       = 'StartTls'         # StartTls for 587, Tls for 465
    EmailUserName       = ''
    EmailPassword       = ''
    EmailFromAddress    = ''

    # First admin, created at the first start. Afterwards clear AdminPassword and run setup again.
    # The admin must turn on two-step sign-in before the admin area opens.
    AdminEmail          = ''
    AdminPassword       = ''

    # For connect-github.ps1.
    GitHubRepository    = 'W-the-V/Bullseye'
}
