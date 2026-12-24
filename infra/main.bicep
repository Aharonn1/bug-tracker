// תשתית מלאה של מערכת BugReports כקוד (Infrastructure as Code).
// פריסה: az deployment group create -g rg-bugtracker -f infra/main.bicep --parameters infra/main.parameters.json
//        --parameters sqlAdminPassword=<סיסמה> openAiApiKey=<מפתח> alertEmailAddress=<מייל>
// (הפרמטרים הרגישים לא נשמרים בקובץ - מועברים בזמן ה-deploy בלבד, ראה הסבר בשיחה)

targetScope = 'resourceGroup'

@description('אזור עיקרי לרוב המשאבים (App Service, SQL, App Insights)')
param location string = resourceGroup().location

@description('שם ה-App Service (Backend API)')
param appServiceName string = 'bugtracker-api-aharon'

@description('שם ה-App Service Plan')
param appServicePlanName string = 'ASP-rgbugtracker-8517'

@description('SKU של ה-App Service Plan')
param appServicePlanSku string = 'B1'

@description('שם שרת ה-SQL')
param sqlServerName string = 'sql-aharon-bugs-app'

@description('שם מסד הנתונים')
param sqlDatabaseName string = 'BugReportsDb'

@description('SKU של מסד הנתונים')
param sqlDatabaseSku string = 'Basic'

@description('שם משתמש מנהל ה-SQL')
param sqlAdminLogin string

@secure()
@description('סיסמת מנהל ה-SQL - להעביר בזמן deploy בלבד, לא לשמור בקובץ')
param sqlAdminPassword string

@description('שם ה-Static Web App')
param staticWebAppName string = 'bugtracker-web-aharon'

@description('אזור ה-Static Web App (מוגבל למספר אזורים נתמכים בלבד)')
param staticWebAppLocation string = 'centralus'

@description('שם משאב Application Insights')
param appInsightsName string = 'appi-bugtracker'

@description('שם ה-Log Analytics Workspace המקושר')
param logAnalyticsName string = 'law-bugtracker'

@description('שם ה-Action Group להתראות מייל')
param actionGroupName string = 'email-notifications'

@description('כתובת המייל שתקבל התראות')
param alertEmailAddress string

@secure()
@description('מפתח ה-API של OpenAI - להעביר בזמן deploy בלבד, לא לשמור בקובץ')
param openAiApiKey string

@description('מודל ה-OpenAI בשימוש')
param openAiModelId string = 'gpt-4o-mini'

@description('שם ה-Key Vault לניהול סודות')
param keyVaultName string = 'kv-bugtracker-aharon'

@secure()
@description('מפתח החתימה של JWT - להעביר בזמן deploy בלבד, לא לשמור בקובץ')
param jwtSecretKey string

@description('Issuer של ה-JWT')
param jwtIssuer string = 'BugReportsApi'

@description('Audience של ה-JWT')
param jwtAudience string = 'BugReportsClient'

@description('תוקף ה-JWT בדקות')
param jwtExpiryMinutes int = 480

// ==========================================
// Log Analytics Workspace
// ==========================================
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: logAnalyticsName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

// ==========================================
// Application Insights (workspace-based)
// ==========================================
resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
    IngestionMode: 'LogAnalytics'
  }
}

// ==========================================
// App Service Plan (Linux)
// ==========================================
resource appServicePlan 'Microsoft.Web/serverfarms@2022-09-01' = {
  name: appServicePlanName
  location: location
  sku: {
    name: appServicePlanSku
    tier: 'Basic'
  }
  kind: 'linux'
  properties: {
    reserved: true
  }
}

// ==========================================
// App Service (Backend API)
// ==========================================
resource appService 'Microsoft.Web/sites@2022-09-01' = {
  name: appServiceName
  location: location
  kind: 'app,linux'
  identity: {
    // Managed Identity - כך ה-App Service "מזדהה" מול Key Vault בלי עוד סוד לנהל
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    // ברירת המחדל של Azure (true) מוסיפה עוגיית ARRAffinity לכל תגובה, כדי
    // לנתב בקשות חוזרות לאותו instance - מיותר לגמרי כאן, כי האימות הוא
    // JWT Bearer ולא session מבוסס cookie. מכבים כדי לחסוך את ה-header הזה
    // מכל בקשה בודדת, בלי שום השפעה תפקודית (אין state לשמור באף instance)
    clientAffinityEnabled: false
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|8.0'
      healthCheckPath: '/health'
      // בלי זה, Azure "מוריד" את התהליך אחרי כ-20 דקות בלי בקשות HTTP, וה-cold
      // start של הבקשה הבאה (ואז 500-ים חולפים) נופל על המשתמש האמיתי הראשון
      alwaysOn: true
      appSettings: [
        {
          // הפניה ל-Key Vault (לא הערך הגולמי) - Azure App Service מפענח את זה
          // בזמן ריצה, בתנאי שלמנוהל-identity יש הרשאת קריאה על ה-Vault
          name: 'ConnectionStrings__DefaultConnection'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=${sqlConnectionSecret.name})'
        }
        {
          name: 'OpenAI__ApiKey'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=${openAiSecret.name})'
        }
        {
          name: 'OpenAI__ModelId'
          value: openAiModelId
        }
        {
          name: 'Jwt__SecretKey'
          value: '@Microsoft.KeyVault(VaultName=${keyVaultName};SecretName=${jwtSecretKeySecret.name})'
        }
        {
          name: 'Jwt__Issuer'
          value: jwtIssuer
        }
        {
          name: 'Jwt__Audience'
          value: jwtAudience
        }
        {
          name: 'Jwt__ExpiryMinutes'
          value: string(jwtExpiryMinutes)
        }
        {
          name: 'ApplicationInsights__ConnectionString'
          value: appInsights.properties.ConnectionString
        }
        {
          name: 'WEBSITE_RUN_FROM_PACKAGE'
          value: '1'
        }
        {
          // נגזר מהמשאב עצמו, לא hardcoded - כך זה נשאר נכון גם אם ה-Static
          // Web App נפרס מחדש מאפס עם hostname אקראי חדש. משמש לבניית קישור
          // איפוס הסיסמה שנשלח במייל (ראו AuthService.ForgotPasswordAsync)
          name: 'Frontend__BaseUrl'
          value: 'https://${staticWebApp.properties.defaultHostname}'
        }
        {
          // אותו hostname בדיוק כמו Frontend__BaseUrl, רק עבור רשימת ה-CORS
          // (Program.cs קורא Cors:AllowedOrigins). עד עכשיו ה-App Setting הזה
          // לא היה מוגדר כאן בכלל - מישהו הגדיר אותו ידנית בפורטל, בלי תיעוד
          // ב-IaC, מה שסיכן שתהיה אי-התאמה שקטה בפריסה חדשה (ה-domain אמנם
          // יציב כרגע, אבל לא מובטח). עכשיו זה נגזר אוטומטית מאותו משאב
          name: 'Cors__AllowedOrigins__0'
          value: 'https://${staticWebApp.properties.defaultHostname}'
        }
      ]
    }
  }
}

// ==========================================
// Key Vault - ניהול סודות מרכזי (Standard tier, RBAC)
// ==========================================
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
  }
}

resource sqlConnectionSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'SqlConnectionString'
  properties: {
    value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${sqlDatabaseName};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=true;TrustServerCertificate=false;Connection Timeout=30;'
  }
}

resource openAiSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'OpenAiApiKey'
  properties: {
    value: openAiApiKey
  }
}

resource jwtSecretKeySecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'JwtSecretKey'
  properties: {
    value: jwtSecretKey
  }
}

// מעניק ל-Managed Identity של ה-App Service הרשאת קריאה בלבד על סודות ה-Vault
// (Role ID קבוע של Azure עבור "Key Vault Secrets User")
resource keyVaultSecretsUserRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, appService.id, 'KeyVaultSecretsUser')
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: appService.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ==========================================
// SQL Server + Database
// ==========================================
resource sqlServer 'Microsoft.Sql/servers@2022-05-01-preview' = {
  name: sqlServerName
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    version: '12.0'
  }
}

resource sqlFirewallAllowAzure 'Microsoft.Sql/servers/firewallRules@2022-05-01-preview' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource sqlDatabase 'Microsoft.Sql/servers/databases@2022-05-01-preview' = {
  parent: sqlServer
  name: sqlDatabaseName
  location: location
  sku: {
    name: sqlDatabaseSku
  }
  properties: {
    maxSizeBytes: 2147483648
  }
}

// זרימת לוגים ייעודית ל-DB - שונה מהמדדים הכלליים (DTU/Workers/Sessions):
// Deadlocks/Blocks/Errors/Timeouts הם אירועים נקודתיים, לא אחוזים לאורך
// זמן, ולא נראים בכלל במדדי ה-Monitor הרגילים. יעד "Azure diagnostics"
// (טבלה משותפת AzureDiagnostics, לא "Dedicated") כי זה הפשוט ביותר לשאילתה
resource sqlDatabaseDiagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'sql-diagnostics-to-law'
  scope: sqlDatabase
  properties: {
    workspaceId: logAnalytics.id
    logs: [
      { category: 'Errors', enabled: true }
      { category: 'Blocks', enabled: true }
      { category: 'Deadlocks', enabled: true }
      { category: 'Timeouts', enabled: true }
    ]
  }
}

// ==========================================
// Static Web App (Frontend)
// ==========================================
resource staticWebApp 'Microsoft.Web/staticSites@2022-09-01' = {
  name: staticWebAppName
  location: staticWebAppLocation
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {}
}

// ==========================================
// Action Group - התראות מייל
// ==========================================
resource actionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: actionGroupName
  location: 'global'
  properties: {
    groupShortName: 'email-alerts'
    enabled: true
    emailReceivers: [
      {
        name: 'email-alerts'
        emailAddress: alertEmailAddress
        useCommonAlertSchema: false
      }
    ]
  }
}

// ==========================================
// Metric Alert Rule - Health Check
// ==========================================
resource healthCheckAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'backend-health-check-alert'
  location: 'global'
  properties: {
    severity: 3
    enabled: true
    scopes: [
      appService.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'HealthCheckStatusCriterion'
          metricName: 'HealthCheckStatus'
          operator: 'LessThan'
          threshold: 100
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
    ]
  }
}

// ==========================================
// Action Group קיים (webhook) - נוצר ידנית ב-Portal יחד עם Service Health/
// Resource Health Alert Rules, "existing" כאן רק כדי שה-metric alerts
// למטה יוכלו להפנות אליו ב-IaC - לא חושף את ה-webhook URL/secret שלו,
// שנשארים רק בפועל ב-Azure, בדיוק כמו שאר הסודות בפרויקט הזה
resource webhookActionGroup 'Microsoft.Insights/actionGroups@2023-01-01' existing = {
  name: 'ag-bugtracker-servicehealth'
}

// ==========================================
// Metric Alerts - ביצועים (CPU / Memory / זמן תגובה / SQL DTU)
// ==========================================
// שונה מ-healthCheckAlert למעלה: זה תופס קריסה מוחלטת (health check נכשל).
// האלה תופסים "עוד חי אבל נחנק" - משאב שעדיין עונה אך עם ביצועים גרועים,
// מצב ש-Resource Health של Azure לא מסמן בכלל כ-Unavailable/Degraded כי
// מבחינת Azure המשאב "עובד" - רק לאט מדי למשתמשים האמיתיים.
// severity 2=Warning, 1=Error (בסולם של Azure: 0 Critical/1 Error/2 Warning/
// 3 Informational/4 Verbose - זמן תגובה גולש פוגע במשתמשים ישירות, לכן חמור
// יותר מ-CPU/Memory/DTU גבוהים שעדיין "רק" מתקרבים לבעיה)
resource cpuHighAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'backend-cpu-high-alert'
  location: 'global'
  properties: {
    severity: 2
    enabled: true
    scopes: [
      appServicePlan.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT10M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'CpuHighCriterion'
          metricName: 'CpuPercentage'
          operator: 'GreaterThan'
          threshold: 80
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
      {
        actionGroupId: webhookActionGroup.id
      }
    ]
  }
}

resource memoryHighAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'backend-memory-high-alert'
  location: 'global'
  properties: {
    severity: 2
    enabled: true
    scopes: [
      appServicePlan.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT10M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'MemoryHighCriterion'
          metricName: 'MemoryPercentage'
          operator: 'GreaterThan'
          threshold: 85
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
      {
        actionGroupId: webhookActionGroup.id
      }
    ]
  }
}

resource responseTimeHighAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'backend-response-time-high-alert'
  location: 'global'
  properties: {
    severity: 1
    enabled: true
    scopes: [
      appService.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'ResponseTimeHighCriterion'
          metricName: 'AverageResponseTime'
          operator: 'GreaterThan'
          threshold: 3
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
      {
        actionGroupId: webhookActionGroup.id
      }
    ]
  }
}

// שגיאות 5xx, גם כאלה שהקוד שלנו לא מספיק לדווח עליהן (קריסה, זיכרון, אתחול).
// מייל בלבד, בלי ה-webhook: 500 רגיל כבר נרשם כתקרית באתר (GlobalExceptionHandler)
resource serverErrorsAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'backend-5xx-alert'
  location: 'global'
  properties: {
    description: 'השרת החזיר 5 שגיאות (5xx) או יותר בתוך 5 דקות'
    severity: 1
    enabled: true
    scopes: [
      appService.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'Http5xxCriterion'
          metricName: 'Http5xx'
          operator: 'GreaterThanOrEqual'
          threshold: 5
          timeAggregation: 'Total'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
    ]
  }
}

resource sqlDtuHighAlert 'Microsoft.Insights/metricAlerts@2018-03-01' = {
  name: 'sql-dtu-high-alert'
  location: 'global'
  properties: {
    severity: 2
    enabled: true
    scopes: [
      sqlDatabase.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT10M'
    criteria: {
      'odata.type': 'Microsoft.Azure.Monitor.SingleResourceMultipleMetricCriteria'
      allOf: [
        {
          criterionType: 'StaticThresholdCriterion'
          name: 'SqlDtuHighCriterion'
          metricName: 'dtu_consumption_percent'
          operator: 'GreaterThan'
          threshold: 80
          timeAggregation: 'Average'
        }
      ]
    }
    actions: [
      {
        actionGroupId: actionGroup.id
      }
      {
        actionGroupId: webhookActionGroup.id
      }
    ]
  }
}

output appServiceHostName string = appService.properties.defaultHostName
output staticWebAppHostName string = staticWebApp.properties.defaultHostname
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
