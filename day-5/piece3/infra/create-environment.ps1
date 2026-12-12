# Day 5 Task 3: Azure Container Apps environment.
#
# Creates:
#   thinkschool-rg   resource group (Central India)
#   thinkschool-env  Container Apps environment (Consumption workload profile)
#                    + an auto-created Log Analytics workspace for its logs
#
# Run the commands one at a time, reading each output before the next.
# Needs the Azure CLI, signed in with 'az login'.
# Cleanup (deletes everything above): az group delete -n thinkschool-rg

# 0. Prerequisites (one-time per machine / subscription)
az account show --query "{name:name, state:state}" -o table      # right subscription, state Enabled
az extension add --name containerapp --upgrade                   # 'az containerapp' commands
az provider register --namespace Microsoft.App                   # Container Apps
az provider register --namespace Microsoft.OperationalInsights   # Log Analytics
# Registration runs in the background; repeat until both print "Registered".
az provider show -n Microsoft.App --query registrationState -o tsv
az provider show -n Microsoft.OperationalInsights --query registrationState -o tsv

# 1. Resource group: one folder for everything; deleting it removes it all.
az group create -n thinkschool-rg -l centralindia

# 2. Container Apps environment: shared network + log destination for apps.
#    Takes ~5-10 minutes. With no workspace given, it creates a Log Analytics
#    workspace in the same resource group.
#    Decided at creation only: own VNet (--infrastructure-subnet-resource-id)
#    and zone redundancy (--zone-redundant). Not used here.
az containerapp env create -n thinkschool-env -g thinkschool-rg -l centralindia

# 3. Read back its current state.
az containerapp env show -n thinkschool-env -g thinkschool-rg

# Short summary of the key fields:
az containerapp env show -n thinkschool-env -g thinkschool-rg --query "{name:name, location:location, state:properties.provisioningState, defaultDomain:properties.defaultDomain, staticIp:properties.staticIp, logs:properties.appLogsConfiguration.destination, workloadProfiles:properties.workloadProfiles[].name, zoneRedundant:properties.zoneRedundant}"

# Apps in the environment (none yet; deployed in a later task):
az containerapp list -g thinkschool-rg -o table
