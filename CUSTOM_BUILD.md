# Custom builds

Each mod store has its own build
They all disable the auto update but still tell the player when a new version is out
Only the GitHub build updates itself

## How to build

Set the variable of the store to `true`, then build in Release

```powershell
$env:THUNDERSTORE_BUILD="true"
dotnet build src/plugin/MegabonkTogether.Plugin.csproj -c Release
```
