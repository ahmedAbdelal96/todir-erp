[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [string]$PlaywrightSpec = 'tests/e2e/purchasing-approval-real-stack.spec.ts',
    [string]$PlaywrightGrep,
    [switch]$UseExistingDevelopmentServices,
    [string]$ApiAddress = $env:TODIR_ACCEPTANCE_API_URL,
    [string]$WebAddress = $env:TODIR_ACCEPTANCE_WEB_URL
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$frontendRoot = Join-Path $repositoryRoot 'frontend'
$apiAddress = if ($UseExistingDevelopmentServices) { $ApiAddress } else { 'http://127.0.0.1:5081' }
$webAddress = if ($UseExistingDevelopmentServices) { $WebAddress } else { 'http://127.0.0.1:5174' }
$apiLog = Join-Path $ArtifactDirectory 'api.stdout.log'
$apiError = Join-Path $ArtifactDirectory 'api.stderr.log'
$workerLog = Join-Path $ArtifactDirectory 'worker.stdout.log'
$workerError = Join-Path $ArtifactDirectory 'worker.stderr.log'
$viteLog = Join-Path $ArtifactDirectory 'vite.stdout.log'
$viteError = Join-Path $ArtifactDirectory 'vite.stderr.log'
$bundleLog = Join-Path $ArtifactDirectory 'frontend-build.stdout.log'
$bundleError = Join-Path $ArtifactDirectory 'frontend-build.stderr.log'
$playwrightLog = Join-Path $ArtifactDirectory 'playwright.stdout.log'
$playwrightError = Join-Path $ArtifactDirectory 'playwright.stderr.log'
$resultPath = Join-Path $ArtifactDirectory 'browser-result.json'
$nodePath = (Get-Command 'node.exe' -ErrorAction Stop).Source
$viteEntry = Join-Path $frontendRoot 'node_modules/vite/bin/vite.js'
$playwrightEntry = Join-Path $frontendRoot 'node_modules/@playwright/test/cli.js'
$resolvedSpec = [IO.Path]::GetFullPath((Join-Path $frontendRoot $PlaywrightSpec))
if (-not $resolvedSpec.StartsWith([IO.Path]::GetFullPath((Join-Path $frontendRoot 'tests/e2e')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    -not (Test-Path -LiteralPath $resolvedSpec -PathType Leaf)) { throw 'Playwright acceptance spec must be an existing file under frontend/tests/e2e.' }
$workerAssembly = Join-Path $repositoryRoot 'backend/Worker/bin/Release/net10.0/Worker.dll'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$envKeys = @('ASPNETCORE_ENVIRONMENT','TODIR_CORS_ORIGINS','VITE_API_PROXY_TARGET','VITE_API_URL','PLAYWRIGHT_BASE_URL')
$previousEnvironment = @{}
foreach ($key in $envKeys) { $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }

function Test-PortInUse([int]$Port) {
    $client = [Net.Sockets.TcpClient]::new()
    try {
        $pending = $client.BeginConnect('127.0.0.1', $Port, $null, $null)
        if (-not $pending.AsyncWaitHandle.WaitOne(300)) { return $false }
        $client.EndConnect($pending)
        return $true
    } catch { return $false } finally { $client.Dispose() }
}

function Wait-HttpReady([string]$Uri, [int]$TimeoutSeconds) {
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        try {
            $response = Invoke-WebRequest -Uri $Uri -Method Get -TimeoutSec 2 -SkipHttpErrorCheck
            if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500) { return }
        } catch { }
        Start-Sleep -Milliseconds 300
    } while ([DateTimeOffset]::UtcNow -lt $deadline)
    throw "Service readiness timed out: $Uri"
}

function Get-ConnectionParts([string]$Connection) {
    $parts = @{}
    foreach ($part in ($Connection -split ';')) {
        if ($part -match '^\s*(?<key>[^=]+)\s*=\s*(?<value>.*)\s*$') { $parts[$Matches.key.Trim().ToLowerInvariant()] = $Matches.value.Trim() }
    }
    return $parts
}

function Assert-CanonicalDevelopmentConnections {
    if ($env:DOTNET_ENVIRONMENT -ne 'Development' -and $env:ASPNETCORE_ENVIRONMENT -ne 'Development') { throw 'Existing browser services require an explicit Development environment.' }
    $settings = Get-Content -Raw -LiteralPath (Join-Path $repositoryRoot 'backend/appsettings.Development.json') | ConvertFrom-Json
    $canonical = Get-ConnectionParts ([string]$settings.ConnectionStrings.Todir)
    $runtime = Get-ConnectionParts $env:TODIR_DATABASE_CONNECTION
    $admin = Get-ConnectionParts $env:TODIR_P04_ADMIN_CONNECTION
    foreach ($candidate in @($runtime)) {
        $hostName=$candidate['host'];if(-not $hostName){$hostName=$candidate['server']}
        $database=$candidate['database'];if(-not $database){$database=$candidate['initial catalog']}
        $port=$candidate['port'];if(-not $port){$port='5432'}
        $expectedHost=$canonical['host'];if(-not $expectedHost){$expectedHost=$canonical['server']}
        $expectedDatabase=$canonical['database'];if(-not $expectedDatabase){$expectedDatabase=$canonical['initial catalog']}
        $expectedPort=$canonical['port'];if(-not $expectedPort){$expectedPort='5432'}
        if ($hostName -notin @('localhost','127.0.0.1','::1') -or $hostName -ne $expectedHost -or $port -ne $expectedPort -or $database -ne $expectedDatabase) {
            throw 'Browser database credentials must target the canonical local Development database.'
        }
    }
}

function Get-FrontendSourceFingerprint {
    $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    try {
        $trackedPaths = @(& git -C $repositoryRoot ls-files --cached --others --exclude-standard -- frontend)
        if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate frontend source inputs for build validation.' }
        $paths = @($trackedPaths | Where-Object { $_ -match '^frontend/(app|core|components|modules|public)/' -or $_ -match '^frontend/(index\.html|styles\.css|package\.json|.*\.(config\.[cm]?[jt]s|json|yaml|yml))$' } |
            ForEach-Object { Join-Path $repositoryRoot $_ })
        foreach ($rootName in @('pnpm-lock.yaml','pnpm-workspace.yaml','package.json')) {
            $rootPath = Join-Path $repositoryRoot $rootName
            if (Test-Path -LiteralPath $rootPath -PathType Leaf) { $paths += $rootPath }
        }
        $sortedPaths = @($paths | Sort-Object -Unique)
        $relativePaths = @($sortedPaths | ForEach-Object { [IO.Path]::GetRelativePath($repositoryRoot, $_).Replace('\','/') })
        $blobHashes = @($relativePaths | & git -C $repositoryRoot hash-object --stdin-paths)
        if ($LASTEXITCODE -ne 0 -or $blobHashes.Count -ne $relativePaths.Count) { throw 'Cannot hash all frontend build inputs.' }
        for ($index=0; $index -lt $relativePaths.Count; $index++) {
            $hash.AppendData([Text.Encoding]::UTF8.GetBytes($relativePaths[$index] + "`n" + $blobHashes[$index] + "`n"))
        }
        foreach ($key in @('VITE_API_PROXY_TARGET','VITE_API_URL','NODE_ENV')) {
            $hash.AppendData([Text.Encoding]::UTF8.GetBytes("$key=$([Environment]::GetEnvironmentVariable($key,'Process'))`n"))
        }
        return [Convert]::ToHexString($hash.GetHashAndReset()).ToLowerInvariant()
    } finally { $hash.Dispose() }
}

function Wait-LogText([string]$Path, [string]$Pattern, [Diagnostics.Process]$Process, [int]$TimeoutSeconds) {
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        if ($Process.HasExited) { throw "Acceptance Worker exited before readiness; inspect $workerError." }
        if ((Test-Path -LiteralPath $Path) -and (Select-String -LiteralPath $Path -Pattern $Pattern -Quiet -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Milliseconds 300
    } while ([DateTimeOffset]::UtcNow -lt $deadline)
    throw "Acceptance Worker readiness timed out; inspect $workerLog and $workerError."
}

function Stop-ProcessTree([Diagnostics.Process]$Process) {
    if ($null -eq $Process -or $Process.HasExited) { return }
    try { $Process.Kill($true) } catch { }
    if (-not $Process.WaitForExit(30000)) { throw "Acceptance service process did not terminate within the bounded 30-second cleanup window: $($Process.Id)" }
}

function Quote-WindowsArgument([string]$Argument) {
    $builder = [Text.StringBuilder]::new()
    $null = $builder.Append('"')
    $slashes = 0
    foreach ($character in $Argument.ToCharArray()) {
        if ($character -eq '\') { $slashes++; continue }
        if ($character -eq '"') { $null = $builder.Append('\', (2 * $slashes) + 1).Append('"'); $slashes = 0; continue }
        if ($slashes -gt 0) { $null = $builder.Append('\', $slashes); $slashes = 0 }
        $null = $builder.Append($character)
    }
    if ($slashes -gt 0) { $null = $builder.Append('\', 2 * $slashes) }
    $null = $builder.Append('"')
    return $builder.ToString()
}

try {
    $requiresPurchasingContext = [IO.Path]::GetFileName($resolvedSpec) -eq 'purchasing-approval-real-stack.spec.ts'
    if ([string]::IsNullOrWhiteSpace($env:TODIR_DATABASE_CONNECTION) -or
        ($requiresPurchasingContext -and ([string]::IsNullOrWhiteSpace($env:TODIR_P04_ADMIN_CONNECTION) -or -not (Test-Path -LiteralPath $env:TODIR_EOE_BROWSER_CONTEXT_PATH)))) {
        throw 'The disposable acceptance database or browser recovery context is unavailable.'
    }
    if ($UseExistingDevelopmentServices) {
        if ([string]::IsNullOrWhiteSpace($env:TODIR_DATABASE_CONNECTION) -or ($requiresPurchasingContext -and [string]::IsNullOrWhiteSpace($env:TODIR_P04_ADMIN_CONNECTION))) { throw 'Existing Development mode requires the canonical database and any admin configuration required by the selected browser journey.' }
        Assert-CanonicalDevelopmentConnections
        foreach ($address in @($apiAddress,$webAddress)) {
            $uri = $null
            if (-not [Uri]::TryCreate($address,[UriKind]::Absolute,[ref]$uri) -or $uri.Scheme -ne 'http' -or $uri.Host -notin @('localhost','127.0.0.1','::1')) { throw 'Existing service addresses must be explicit local HTTP URLs.' }
        }
    } else {
        if ((Test-PortInUse 5081) -or (Test-PortInUse 5174)) { throw 'A required browser acceptance port is already in use; no existing service was changed.' }
        if (-not (Test-Path -LiteralPath $viteEntry) -or -not (Test-Path -LiteralPath $playwrightEntry) -or -not (Test-Path -LiteralPath $workerAssembly)) { throw 'A local API, Worker, Vite, or Playwright entrypoint is unavailable.' }
    }
    if (-not (Test-Path -LiteralPath $playwrightEntry)) { throw 'The local Playwright entrypoint is unavailable.' }
    $null = New-Item -ItemType Directory -Path $ArtifactDirectory -Force

    if ($UseExistingDevelopmentServices) {
        $env:PLAYWRIGHT_BASE_URL = $webAddress
    } else {
        $env:ASPNETCORE_ENVIRONMENT = 'Development'
        $env:TODIR_CORS_ORIGINS = $webAddress
        $api = Start-Process -FilePath 'dotnet' -ArgumentList @('backend/Api/bin/Release/net10.0/Api.dll','--urls',$apiAddress) `
            -WorkingDirectory $repositoryRoot -PassThru -WindowStyle Hidden -RedirectStandardOutput $apiLog -RedirectStandardError $apiError
        $processes.Add($api)
        Wait-HttpReady "$apiAddress/api/v1/auth/csrf" 90

        $worker = Start-Process -FilePath 'dotnet' -ArgumentList @($workerAssembly) -WorkingDirectory $repositoryRoot `
            -PassThru -WindowStyle Hidden -RedirectStandardOutput $workerLog -RedirectStandardError $workerError
        $processes.Add($worker)
        Wait-LogText $workerLog 'Bus started: rabbitmq://' $worker 90

        $env:VITE_API_PROXY_TARGET = $apiAddress
        $env:VITE_API_URL = ''
        $env:PLAYWRIGHT_BASE_URL = $webAddress
        $buildClock=[Diagnostics.Stopwatch]::StartNew()
        $frontendBuildFingerprint=Get-FrontendSourceFingerprint
        $frontendBuildManifest=Join-Path $repositoryRoot 'artifacts/test-results/eoe-p101/frontend-build.json'
        $frontendBuildOutput=Join-Path $frontendRoot 'dist/index.html'
        $frontendBuildCacheHit=$false
        if (Test-Path -LiteralPath $frontendBuildManifest -PathType Leaf) {
            try { $savedFrontendBuild=Get-Content -Raw -LiteralPath $frontendBuildManifest|ConvertFrom-Json; $frontendBuildCacheHit=($savedFrontendBuild.sourceFingerprint -eq $frontendBuildFingerprint -and (Test-Path -LiteralPath $frontendBuildOutput -PathType Leaf)) } catch { $frontendBuildCacheHit=$false }
        }
        if ($frontendBuildCacheHit) {
            [IO.File]::WriteAllText($bundleLog,'Skipped build because the source fingerprint matches the validated frontend output.'+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
            [IO.File]::WriteAllText($bundleError,'',[Text.UTF8Encoding]::new($false))
        } else {
            & pnpm --dir $frontendRoot build -- --manifest *> $bundleLog
            if ($LASTEXITCODE -ne 0) { throw "Production frontend build failed; inspect $bundleLog and $bundleError." }
            $null=New-Item -ItemType Directory -Path (Split-Path -Parent $frontendBuildManifest) -Force
            [IO.File]::WriteAllText($frontendBuildManifest,(@{sourceFingerprint=$frontendBuildFingerprint;builtAt=[DateTimeOffset]::UtcNow.ToString('O');output='frontend/dist/index.html'}|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
        }
        $buildClock.Stop()
        $frontendBuildSeconds=[Math]::Round($buildClock.Elapsed.TotalSeconds,3)
        $vite = Start-Process -FilePath $nodePath -ArgumentList @($viteEntry,'preview','--host','127.0.0.1','--port','5174','--strictPort') `
            -WorkingDirectory $frontendRoot -PassThru -WindowStyle Hidden -RedirectStandardOutput $viteLog -RedirectStandardError $viteError
        $processes.Add($vite)
    }
    Wait-HttpReady "$webAddress/" 120
    Wait-HttpReady "$apiAddress/api/v1/auth/csrf" 90

    $testDirectory = Join-Path $frontendRoot 'tests/e2e'
    $playwrightTestPattern = [IO.Path]::GetRelativePath($testDirectory, $resolvedSpec).Replace('\','/')
    $playwrightArguments = @($playwrightEntry,'test',$playwrightTestPattern,'--config','playwright.config.ts','--project','chromium','--reporter=line')
    if (-not [string]::IsNullOrWhiteSpace($PlaywrightGrep)) { $playwrightArguments += @('--grep',$PlaywrightGrep) }
    $quotedPlaywrightArguments = @($playwrightArguments | ForEach-Object { Quote-WindowsArgument $_ }) -join ' '
    $playwright = Start-Process -FilePath $nodePath -ArgumentList $quotedPlaywrightArguments `
        -WorkingDirectory $frontendRoot -PassThru -WindowStyle Hidden -RedirectStandardOutput $playwrightLog -RedirectStandardError $playwrightError
    $testExit = if ($playwright.WaitForExit(300000)) { $playwright.ExitCode } else {
        try { $playwright.Kill($true) } catch { }
        if ($playwright.WaitForExit(10000)) { 124 } else { 125 }
    }
    if ($testExit -ne 0) { throw "Purchasing browser acceptance exited $testExit; inspect $ArtifactDirectory." }
    [IO.File]::WriteAllText($resultPath, (@{ state='PASSED'; exitCode=0; apiAddress=$apiAddress; webAddress=$webAddress; playwrightSpec=$PlaywrightSpec;
        runtimeMode=$(if($UseExistingDevelopmentServices){'DevelopmentReuse'}else{'OwnedAcceptanceRuntime'}); buildCacheHit=$(if($UseExistingDevelopmentServices){$null}else{$frontendBuildCacheHit}); buildSeconds=$(if($UseExistingDevelopmentServices){$null}else{$frontendBuildSeconds}); servicesProvisioned=$(if($UseExistingDevelopmentServices){0}else{3}); screenshots=@(Get-ChildItem -LiteralPath $ArtifactDirectory -File -Filter '*.png' | Select-Object -ExpandProperty Name);
        playwrightLog='playwright.stdout.log'; completedAt=[DateTimeOffset]::UtcNow.ToString('O') } | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Write-Output "Purchasing browser acceptance passed. Evidence: $ArtifactDirectory"
} catch {
    [IO.File]::WriteAllText($resultPath, (@{ state='FAILED'; message=$_.Exception.Message; completedAt=[DateTimeOffset]::UtcNow.ToString('O') } | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    throw
} finally {
    if (-not $UseExistingDevelopmentServices) { for ($index = $processes.Count - 1; $index -ge 0; $index--) { Stop-ProcessTree $processes[$index] } }
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process') }
    if (-not $UseExistingDevelopmentServices -and ((Test-PortInUse 5081) -or (Test-PortInUse 5174))) { throw 'A browser acceptance service remains bound to an owned port after cleanup.' }
}
