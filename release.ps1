# Builds the program and publishes it as a GitHub release; the meters find it on their next start.
param([string]$Notes = "")
# native tools write progress to stderr, which Windows PowerShell would take for an error: their exit codes are checked instead
$ErrorActionPreference = "Continue"
Set-Location $PSScriptRoot

[xml]$project = Get-Content "src/RavenDpsMeter.App/RavenDpsMeter.App.csproj"
$version = $project.Project.PropertyGroup.Version
$tag = "v$version"
if (git tag --list $tag) { throw "Тег $tag уже есть: поднимите Version в RavenDpsMeter.App.csproj" }

dotnet run --project tests/RavenDpsMeter.Tests
if ($LASTEXITCODE -ne 0) { throw "Тесты не прошли" }

$out = Join-Path ([IO.Path]::GetTempPath()) "RavenDpsMeter-$version"
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src/RavenDpsMeter.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o "$out/RavenDpsMeter"
if ($LASTEXITCODE -ne 0) { throw "Сборка не удалась" }
Copy-Item README.md, LICENSE "$out/RavenDpsMeter" -ErrorAction Stop

$exe = "$out/RavenDpsMeter/RavenDpsMeter.exe"
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower()
Copy-Item $exe "$out/RavenDpsMeter.exe"
"$hash  RavenDpsMeter.exe" | Set-Content "$out/RavenDpsMeter.exe.sha256" -Encoding ascii -NoNewline
Compress-Archive "$out/RavenDpsMeter" "$out/RavenDpsMeter.zip" -Force -ErrorAction Stop

git tag $tag
git push origin $tag
if ($LASTEXITCODE -ne 0) { throw "Не удалось отправить тег $tag" }
if ($Notes -eq "") { $Notes = "Версия $version" }
gh release create $tag "$out/RavenDpsMeter.exe" "$out/RavenDpsMeter.exe.sha256" "$out/RavenDpsMeter.zip" --title "Raven 2 DPS Meter $version" --notes $Notes
if ($LASTEXITCODE -ne 0) { throw "Не удалось создать релиз" }
