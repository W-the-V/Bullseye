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

    # Optional, such as bullseye-demo.com (www. is allowed too). Bind it first (README, "Your own domain"),
    # then set it here and run setup.ps1.
    CustomDomain        = ''

    # SMTP for account emails. The app does not start without EmailHost and EmailFromAddress.
    # setup-email.ps1 creates Azure Communication Services Email and fills these in for you.
    # Or use another SMTP service, such as Brevo, Mailgun or Resend.
    EmailHost           = ''
    EmailPort           = 587
    EmailSecurity       = 'StartTls'         # StartTls for 587, Tls for 465
    EmailUserName       = ''
    EmailPassword       = ''
    EmailFromAddress    = ''

    # Names for setup-email.ps1. Leave CommunicationServiceName blank to use <PostgresServerName>-mail,
    # which is unique across Azure as it must be.
    EmailServiceName         = 'bullseye-email'
    CommunicationServiceName = ''

    # First admin, created at the first start. Afterwards clear AdminPassword and run setup again.
    # The admin must turn on two-step sign-in before the admin area opens.
    # At least 12 characters, and not one found in a known data breach: the app checks both.
    AdminEmail          = ''
    AdminPassword       = ''

    # For connect-github.ps1.
    GitHubRepository    = 'W-the-V/Bullseye'
}
