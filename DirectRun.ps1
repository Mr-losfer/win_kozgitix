$isAdmin = (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Start-Process powershell -ArgumentList "irm https://raw.githubusercontent.com/Mr-losfer/win_kozgitix/main/DirectRun.ps1 | iex" -Verb RunAs
    Exit
}

$bytes = (Invoke-WebRequest "https://github.com/Mr-losfer/win_kozgitix/releases/latest/download/CMWTAT_Digital_Release.exe").Content
$assembly = [System.Reflection.Assembly]::Load($bytes)
$entryPointMethod = $assembly.EntryPoint
$params = $entryPointMethod.GetParameters()
if ($params.Count -eq 0) {
    $entryPointMethod.Invoke($null, @())
} else {
    $entryPointMethod.Invoke($null, @(, [string[]]@()))
}
