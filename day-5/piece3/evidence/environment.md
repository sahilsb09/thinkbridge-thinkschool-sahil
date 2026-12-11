# Day 5 Task 3: Azure Container Apps environment

Subscription ID and user email are masked (`<subscription-id>`, `<user>`).
Script with all commands: `day-5/piece3/infra/create-environment.ps1`.

## 1. Commands

```powershell
# Prerequisites
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights

# Resource group
az group create -n thinkschool-rg -l centralindia

# Container Apps environment
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia

# Show it
az containerapp env show -n thinkschool-env -g thinkschool-rg
```

Tooling: Azure CLI with the `containerapp` extension **1.3.0b6** (preview; no
stable version of the extension is compatible with the installed CLI).

Provider registration: `Microsoft.OperationalInsights` was already registered;
`Microsoft.App` went from `Registering` to `Registered` in about a minute.

## 2. Resource group output

```json
{
  "id": "/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg",
  "location": "centralindia",
  "managedBy": null,
  "name": "thinkschool-rg",
  "properties": {
    "provisioningState": "Succeeded"
  },
  "tags": null,
  "type": "Microsoft.Resources/resourceGroups"
}
```

## 3. `az containerapp env show` output

```json
{
  "id": "/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/providers/Microsoft.App/managedEnvironments/thinkschool-env",
  "location": "Central India",
  "name": "thinkschool-env",
  "properties": {
    "appInsightsConfiguration": null,
    "appLogsConfiguration": {
      "destination": "log-analytics",
      "logAnalyticsConfiguration": {
        "customerId": "ef356676-5461-4ac7-a77b-bd4bf99c3c08",
        "dynamicJsonColumns": false,
        "sharedKey": null
      }
    },
    "availabilityZones": null,
    "customDomainConfiguration": {
      "certificateKeyVaultProperties": null,
      "certificatePassword": null,
      "certificateValue": null,
      "customDomainVerificationId": "8F5DB49F4F9F32244462FEA212030E39AAF7F2EA970B432CEF014BD6B4FD4B5C",
      "dnsSuffix": null,
      "expirationDate": null,
      "subjectName": null,
      "thumbprint": null
    },
    "daprAIConnectionString": null,
    "daprAIInstrumentationKey": null,
    "daprConfiguration": {
      "version": "1.16.4-msft.15"
    },
    "defaultDomain": "wittysky-c3ed2bf4.centralindia.azurecontainerapps.io",
    "diskEncryptionConfiguration": null,
    "environmentMode": "WorkloadProfiles",
    "eventStreamEndpoint": "https://centralindia.azurecontainerapps.dev/subscriptions/<subscription-id>/resourceGroups/thinkschool-rg/managedEnvironments/thinkschool-env/eventstream",
    "infrastructureResourceGroup": null,
    "ingressConfiguration": null,
    "kedaConfiguration": {
      "version": "2.20.2"
    },
    "openTelemetryConfiguration": null,
    "peerAuthentication": {
      "mtls": {
        "enabled": false
      }
    },
    "peerTrafficConfiguration": {
      "encryption": {
        "enabled": false
      }
    },
    "provisioningState": "Succeeded",
    "publicNetworkAccess": "Enabled",
    "staticIp": "20.204.228.22",
    "vnetConfiguration": null,
    "workloadProfiles": [
      {
        "enableFips": false,
        "name": "Consumption",
        "workloadProfileType": "Consumption"
      }
    ],
    "zoneRedundant": false
  },
  "resourceGroup": "thinkschool-rg",
  "systemData": {
    "createdAt": "2026-12-11T07:04:50.8654461",
    "createdBy": "<user>",
    "createdByType": "User",
    "lastModifiedAt": "2026-12-11T07:04:50.8654461",
    "lastModifiedBy": "<user>",
    "lastModifiedByType": "User"
  },
  "type": "Microsoft.App/managedEnvironments"
}
```

## 4. What the key fields mean

| Field | Value | Meaning |
|---|---|---|
| `provisioningState` | `Succeeded` | Ready to host apps |
| `environmentMode` / `workloadProfiles` | `WorkloadProfiles` / `Consumption` | Serverless, billed per use; nothing to pay with no apps |
| `defaultDomain` | `wittysky-c3ed2bf4.centralindia.azurecontainerapps.io` | Apps get `https://<app>.<defaultDomain>` |
| `staticIp` | `20.204.228.22` | Public entry point shared by the environment's external apps |
| `appLogsConfiguration` | `log-analytics`, workspace `ef35…3c08` | Container console output goes to the auto-created Log Analytics workspace |
| `sharedKey` | `null` | The workspace key is not returned: no secret in this output |
| `kedaConfiguration` | `2.20.2` | KEDA, the autoscaler behind `--scale-rule-*` |
| `daprConfiguration` | `1.16.4-msft.15` | Dapr available as an optional sidecar |
| `vnetConfiguration` | `null` | Azure-managed network. An own VNet can only be chosen at creation |
| `zoneRedundant` | `false` | Single zone. Zone redundancy is also a creation-time choice |
| `publicNetworkAccess` | `Enabled` | External-ingress apps are reachable from the internet |

## 5. Portal

Resource group `thinkschool-rg` contains:

| Resource | Type |
|---|---|
| `thinkschool-env` | Container Apps Environment |
| `workspace-thinkschoolrg…` (generated name) | Log Analytics workspace |

No container apps yet: the app is deployed in a later task.
