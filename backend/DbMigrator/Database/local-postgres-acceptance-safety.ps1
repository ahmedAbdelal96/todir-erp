function ConvertTo-NormalWindowsPath([string]$Path) {
    $fullPath = [IO.Path]::GetFullPath($Path)
    if ($fullPath.StartsWith('\\?\', [StringComparison]::Ordinal)) { $fullPath = $fullPath.Substring(4) }
    return $fullPath
}

function Assert-NoReparsePointInPath([string]$Path) {
    $current = ConvertTo-NormalWindowsPath $Path
    $root = [IO.Path]::GetPathRoot($current)
    while (-not [string]::IsNullOrWhiteSpace($current)) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -Force -LiteralPath $current
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Disposable acceptance path contains a reparse point and is refused: $current"
            }
        }
        if ([string]::Equals($current.TrimEnd('\'), $root.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) { break }
        $parent = Split-Path -Parent $current
        if ([string]::IsNullOrWhiteSpace($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
}

