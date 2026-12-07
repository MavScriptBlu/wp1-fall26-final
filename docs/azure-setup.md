# Azure Setup

Run these in PowerShell, top to bottom. They make a brand new resource group so nothing touches CCOS.

**Cost:** the App Service plan is Free (F1). The storage account is pay per use, which for this app is pennies on the student credit.

## 0. Names

The storage account name has to be lowercase letters and numbers only, 3 to 24 long, and unique across all of Azure. Same idea for the app name. If either one says it's taken, add a couple digits and keep going. If you change the app name, also add a repo variable called `AZURE_WEBAPP_NAME` with the new name (GitHub repo > Settings > Secrets and variables > Actions > Variables).

```powershell
$rg       = "wp1-final-rg"
$location = "centralus"
$storage  = "stshopfloorblu26"
$plan     = "wp1-final-plan"
$app      = "shopfloor-telemetry-blu"

az login
az account show --query "{name:name, id:id}" -o table
```

## 1. Resource group and storage

```powershell
az group create --name $rg --location $location

az storage account create --name $storage --resource-group $rg --location $location --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 --allow-blob-public-access false
```

The app makes its own tables (`Machines` and `Readings`) the first time it starts.

## 2. App Service plan and web app

```powershell
az appservice plan create --name $plan --resource-group $rg --location $location --is-linux --sku F1

# make sure .NET 10 is offered, you should see DOTNETCORE:10.0
az webapp list-runtimes --os linux --query "[?contains(@, 'DOTNETCORE')]" -o tsv

az webapp create --name $app --resource-group $rg --plan $plan --runtime "DOTNETCORE:10.0"
az webapp update --name $app --resource-group $rg --https-only true
```

If the F1 plan errors out, stop and tell me. Don't jump to B1 without thinking about it, B1 costs real money every month.

## 3. App Settings (the connection string lives here, never in the repo)

```powershell
$conn = az storage account show-connection-string --name $storage --resource-group $rg --query connectionString -o tsv

az webapp config appsettings set --name $app --resource-group $rg --settings "TableStorage__ConnectionString=$conn" "ASPNETCORE_ENVIRONMENT=Production" "WEBSITE_WEBDEPLOY_USE_SCM=true" --output none

Remove-Variable conn
```

`--output none` keeps the connection string from printing back into your terminal.

## 4. Turn on logs for Log Stream

```powershell
az webapp log config --name $app --resource-group $rg --docker-container-logging filesystem
```

## 5. Publish profile into GitHub

```powershell
# publish profiles need basic auth turned on for the deploy site
az resource update --resource-group $rg --name scm --namespace Microsoft.Web --resource-type basicPublishingCredentialsPolicies --parent "sites/$app" --set properties.allow=true

# straight into the repo secret, no file left lying around
az webapp deployment list-publishing-profiles --name $app --resource-group $rg --xml | gh secret set AZURE_WEBAPP_PUBLISH_PROFILE --repo MavScriptBlu/wp1-fall26-final
```

No `gh`? Run the `list-publishing-profiles` line without the pipe, copy the whole XML, and paste it into GitHub repo > Settings > Secrets and variables > Actions > New repository secret, named `AZURE_WEBAPP_PUBLISH_PROFILE`.

## 6. Deploy

```powershell
gh workflow run deploy.yml --repo MavScriptBlu/wp1-fall26-final
```

Or in GitHub: Actions > Build, Test & Deploy to Azure > Run workflow. Every push to main deploys from now on.

## 7. Check it

```powershell
Invoke-RestMethod "https://$app.azurewebsites.net/health"
Start-Process "https://$app.azurewebsites.net"

# live logs, Ctrl+C to stop
az webapp log tail --name $app --resource-group $rg
```

## Bonus: managed identity (no secret at all)

Swaps the connection string for the app's own Azure identity. Totally optional.

```powershell
az webapp identity assign --name $app --resource-group $rg
$principal = az webapp identity show --name $app --resource-group $rg --query principalId -o tsv
$storageId = az storage account show --name $storage --resource-group $rg --query id -o tsv

az role assignment create --assignee-object-id $principal --assignee-principal-type ServicePrincipal --role "Storage Table Data Contributor" --scope $storageId

az webapp config appsettings set --name $app --resource-group $rg --settings "TableStorage__ServiceUri=https://$storage.table.core.windows.net/" --output none
az webapp config appsettings delete --name $app --resource-group $rg --setting-names TableStorage__ConnectionString --output none
```

## Cleanup after grading

```powershell
az group delete --name $rg --yes --no-wait
```
