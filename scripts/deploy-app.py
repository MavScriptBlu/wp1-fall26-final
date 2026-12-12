"""
==========================================================
DEPLOY APP
Pushes the new image and its settings onto the class API container app
==========================================================
Based on the class reference helper. It sends the WHOLE container app config in one PUT,
so every setting the app needs lives right here.
"""
import json
import os
import subprocess
import tempfile
from pathlib import Path

REQUIRED_SETTINGS = [
    "AZURE_SUBSCRIPTION_ID", "RESOURCE_GROUP", "CONTAINER_ENVIRONMENT", "API_APP",
    "ACR_SERVER", "RUNTIME_IDENTITY_ID", "RUNTIME_CLIENT_ID", "BLOB_SERVICE_URI", "BLOB_CONTAINER", "IMAGE_NAME",
]


def main():
    """Builds the whole container app config (image, identity, settings, scale) and PUTs it with az rest."""
    settings = os.environ
    missing = [name for name in REQUIRED_SETTINGS if not settings.get(name)]
    if missing:
        raise SystemExit("Missing settings: " + ", ".join(missing))

    base = f'/subscriptions/{settings["AZURE_SUBSCRIPTION_ID"]}/resourceGroups/{settings["RESOURCE_GROUP"]}'
    identity = settings["RUNTIME_IDENTITY_ID"]

    # no secrets here at all: the runtime identity signs in to the uploads container on its own
    # (it only has blob access in the class subscription, so the app runs on the Blob repository)
    environment = [
        {"name": "ASPNETCORE_HTTP_PORTS", "value": "8080"},
        {"name": "AZURE_CLIENT_ID", "value": settings["RUNTIME_CLIENT_ID"]},
        {"name": "Storage__Provider", "value": "Blob"},
        {"name": "BlobStorage__ServiceUri", "value": settings["BLOB_SERVICE_URI"]},
        {"name": "BlobStorage__ContainerName", "value": settings["BLOB_CONTAINER"]},
    ]

    document = {
        "location": "eastus2",
        "identity": {"type": "UserAssigned", "userAssignedIdentities": {identity: {}}},
        "properties": {
            "environmentId": base + "/providers/Microsoft.App/managedEnvironments/" + settings["CONTAINER_ENVIRONMENT"],
            "workloadProfileName": "Consumption",
            "configuration": {
                "activeRevisionsMode": "Single",
                "maxInactiveRevisions": 10,
                "secrets": [],
                "registries": [{"server": settings["ACR_SERVER"], "identity": identity}],
                "ingress": {"external": True, "targetPort": 8080, "transport": "auto", "allowInsecure": False},
            },
            "template": {
                "containers": [{
                    "name": "api",
                    "image": settings["IMAGE_NAME"],
                    "resources": {"cpu": 0.25, "memory": "0.5Gi"},
                    "env": environment,
                }],
                # class limits: scale to zero when idle, one replica max
                "scale": {"minReplicas": 0, "maxReplicas": 1},
            },
        },
    }

    url = ("https://management.azure.com" + base + "/providers/Microsoft.App/containerApps/"
           + settings["API_APP"] + "?api-version=2025-07-01")

    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "app.json"
        path.write_text(json.dumps(document))
        path.chmod(0o600)
        result = subprocess.run(
            ["az", "rest", "--method", "PUT", "--url", url, "--body", "@" + str(path), "--only-show-errors", "--output", "none"],
            capture_output=True, text=True)
        if result.returncode:
            raise SystemExit(result.stderr)

    print("Deployment submitted for " + settings["API_APP"])


if __name__ == "__main__":
    main()
