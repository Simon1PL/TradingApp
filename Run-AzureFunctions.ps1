# RUN: powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Run-AzureFunctions.ps1
$ErrorActionPreference = 'Stop'

function Install-Prerequisite($PackageId) {
    if (-not (Get-Command winget.exe -ErrorAction SilentlyContinue)) {
        throw 'WinGet is required to install missing prerequisites. Install or update App Installer from the Microsoft Store.'
    }

    Write-Host "Installing $PackageId..."
    winget.exe install --id $PackageId --exact --source winget --accept-package-agreements --accept-source-agreements
    if ($LASTEXITCODE -ne 0) {
        throw "WinGet failed to install $PackageId (exit code $LASTEXITCODE)."
    }
}

function Test-LocalPort($Port) {
    $client = [System.Net.Sockets.TcpClient]::new()
    try {
        $client.Connect('127.0.0.1', $Port)
        return $true
    } catch [System.Net.Sockets.SocketException] {
        return $false
    } finally {
        $client.Dispose()
    }
}

$originalPath = $env:Path
$azuriteProcess = $null
$project = Join-Path $PSScriptRoot 'AzureFunctions'
$settings = Get-Content -LiteralPath (Join-Path $project 'local.settings.json') -Raw | ConvertFrom-Json

try {
    if (Test-LocalPort 7137) {
        throw 'Port 7137 is already in use. Stop the existing listener before starting the Functions host.'
    }

    # Include the MSI install paths immediately, even in terminals opened before installation.
    $dotnetDirectory = Join-Path $env:ProgramFiles 'dotnet'
    $functionsDirectory = Join-Path $env:ProgramFiles 'Microsoft\Azure Functions Core Tools'
    $env:Path = "$dotnetDirectory;$functionsDirectory;$originalPath"
    $dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if (-not $dotnet -or -not ((& $dotnet.Source --list-sdks) -match '^9\.0\.')) {
        Install-Prerequisite 'Microsoft.DotNet.SDK.9'
        $dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
        if (-not $dotnet -or -not ((& $dotnet.Source --list-sdks) -match '^9\.0\.')) {
            throw 'The .NET 9 SDK is still unavailable after installation.'
        }
    }

    # Resolve the native executable directly to bypass an incomplete npm func shim.
    $func = Get-Command func.exe -ErrorAction SilentlyContinue
    if (-not $func -or -not ((& $func.Source --version) -match '^4\.')) {
        Install-Prerequisite 'Microsoft.Azure.FunctionsCoreTools'
        $func = Get-Command func.exe -ErrorAction SilentlyContinue
        if (-not $func -or -not ((& $func.Source --version) -match '^4\.')) {
            throw 'Azure Functions Core Tools v4 is still unavailable after installation.'
        }
    }

    if ($settings.Values.AzureWebJobsStorage -eq 'UseDevelopmentStorage=true') {
        $storagePorts = 10000, 10001, 10002
        $openPorts = @($storagePorts | Where-Object { Test-LocalPort $_ })
        if ($openPorts.Count -eq $storagePorts.Count) {
            Write-Host 'Using the storage emulator already listening on ports 10000-10002.'
        } elseif ($openPorts.Count -gt 0) {
            throw "Azurite needs ports 10000-10002. These ports are already in use: $($openPorts -join ', ')."
        } else {
            $cache = Join-Path $env:LOCALAPPDATA 'TradingApp\Azurite'
            $azuriteEntry = Join-Path $cache 'node_modules\azurite\dist\src\azurite.js'
            $nodeDirectory = Join-Path $env:ProgramFiles 'nodejs'
            $env:Path = "$env:Path;$nodeDirectory"
            $node = Get-Command node.exe -ErrorAction SilentlyContinue
            # fnm installs Node per user and may not have initialized this shell.
            if (-not $node) {
                $fnmVersions = Join-Path $env:APPDATA 'fnm\node-versions'
                $fnmNode = Get-ChildItem -LiteralPath $fnmVersions -Directory -ErrorAction SilentlyContinue |
                    Sort-Object LastWriteTime -Descending |
                    ForEach-Object { Join-Path $_.FullName 'installation\node.exe' } |
                    Where-Object { Test-Path -LiteralPath $_ } |
                    Select-Object -First 1
                if ($fnmNode) {
                    $node = Get-Command $fnmNode
                }
            }
            if (-not $node) {
                Install-Prerequisite 'OpenJS.NodeJS.LTS'
                $node = Get-Command (Join-Path $nodeDirectory 'node.exe')
            }

            if (-not (Test-Path -LiteralPath $azuriteEntry)) {
                $npmEntry = Join-Path (Split-Path $node.Source) 'node_modules\npm\bin\npm-cli.js'
                if (-not (Test-Path -LiteralPath $npmEntry)) {
                    throw "npm was not found alongside $($node.Source). Install Node.js with npm and rerun this script."
                }
                New-Item -ItemType Directory -Path $cache -Force | Out-Null
                Write-Host 'Installing Azurite...'
                & $node.Source $npmEntry install --prefix $cache --no-audit --no-fund azurite@3
                if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $azuriteEntry)) {
                    throw 'Azurite installation failed.'
                }
            }

            $log = Join-Path $cache 'azurite.log'
            $errorLog = Join-Path $cache 'azurite-error.log'
            $data = Join-Path $cache 'data'
            $azuriteProcess = Start-Process -FilePath $node.Source -ArgumentList ('"{0}" --location "{1}"' -f $azuriteEntry, $data) `
                -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError $errorLog

            $deadline = (Get-Date).AddSeconds(30)
            do {
                if ($azuriteProcess.HasExited -or (Get-Date) -ge $deadline) {
                    throw "Azurite did not start. Check $log and $errorLog."
                }
                Start-Sleep -Milliseconds 250
                $closedPorts = @($storagePorts | Where-Object { -not (Test-LocalPort $_) })
            } while ($closedPorts.Count -gt 0)
        }
    }

    Write-Host 'Starting Azure Functions at http://localhost:7137/api/ ...'
    Push-Location -LiteralPath $project
    try {
        & $dotnet.Source run --framework net9.0 -- --port 7137
        if ($LASTEXITCODE -ne 0) {
            throw "The Azure Functions host exited with code $LASTEXITCODE."
        }
    } finally {
        Pop-Location
    }
} finally {
    if ($azuriteProcess -and -not $azuriteProcess.HasExited) {
        Stop-Process -InputObject $azuriteProcess -ErrorAction SilentlyContinue
    }
    $env:Path = $originalPath
}
