#requires -Version 5.1
# Functions only. Registration is requested explicitly after installation commits.
function Test-AuralisStartupAccount {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    try {
        $principal = New-Object Security.Principal.WindowsPrincipal($identity)
        if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { return $true }
        if (!('Auralis.StartupAccountToken' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace Auralis {
    public static class StartupAccountToken {
        [DllImport("advapi32.dll", SetLastError=true)]
        private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int length, out int returned);
        public static bool IsSplitAdministrator(IntPtr token) {
            int value, returned;
            return GetTokenInformation(token, 18, out value, sizeof(int), out returned) && value == 3;
        }
    }
}
'@
        }
        return [Auralis.StartupAccountToken]::IsSplitAdministrator($identity.Token)
    } finally { $identity.Dispose() }
}
function Get-AuralisStartupUserState([string]$UserSid) {
    $user = [Microsoft.Win32.Registry]::Users.OpenSubKey($UserSid)
    if ($null -eq $user) { throw 'The requesting Windows user is no longer signed in. Administrator startup was not changed.' }
    try {
        $state = [ordered]@{ UserSid=$UserSid; Run=$null; Marker=$null; RunKind='String'; MarkerKind='String' }
        foreach ($entry in @(
            @{Path='Software\Microsoft\Windows\CurrentVersion\Run';Name='Auralis';Field='Run'},
            @{Path='Software\Auralis';Name='ElevatedStartupTask';Field='Marker'}
        )) {
            $key = $user.OpenSubKey($entry.Path)
            if ($null -eq $key) { continue }
            try {
                $value = $key.GetValue($entry.Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                $state[$entry.Field] = $value
                if ($null -ne $value) { $state[$entry.Field + 'Kind'] = [string]$key.GetValueKind($entry.Name) }
            } finally { $key.Dispose() }
        }
        return [pscustomobject]$state
    } finally { $user.Dispose() }
}
function Set-AuralisStartupUserState($State) {
    $user = [Microsoft.Win32.Registry]::Users.OpenSubKey([string]$State.UserSid, $true)
    if ($null -eq $user) { throw 'The requesting Windows user is no longer signed in.' }
    try {
        foreach ($entry in @(
            @{Path='Software\Microsoft\Windows\CurrentVersion\Run';Name='Auralis';Field='Run'},
            @{Path='Software\Auralis';Name='ElevatedStartupTask';Field='Marker'}
        )) {
            $value = $State.($entry.Field)
            $key = if ($null -eq $value) { $user.OpenSubKey($entry.Path, $true) } else { $user.CreateSubKey($entry.Path) }
            if ($null -eq $key) { continue }
            try {
                if ($null -eq $value) { $key.DeleteValue($entry.Name, $false) }
                else { $key.SetValue($entry.Name, $value, [Microsoft.Win32.RegistryValueKind]::($State.($entry.Field + 'Kind'))) }
            } finally { $key.Dispose() }
        }
    } finally { $user.Dispose() }
}
function Assert-AuralisStartupInstallation([string]$InstallPath) {
    if (![IO.Path]::IsPathRooted($InstallPath) -or $InstallPath.StartsWith('\\')) { throw 'Administrator startup requires a local absolute installation path.' }
    foreach ($relative in @('.auralis-installation.json','app/Auralis.exe','app/Auralis.dll','app/Auralis.runtimeconfig.json')) {
        if (!(Test-Path -LiteralPath (Join-Path $InstallPath $relative) -PathType Leaf)) { throw "Installed Auralis file is missing: $relative" }
    }
    $trusted = @('S-1-5-18','S-1-5-32-544','S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464')
    $write = ([int][Security.AccessControl.FileSystemRights]'WriteData,AppendData,WriteAttributes,WriteExtendedAttributes,ChangePermissions,TakeOwnership,Delete,DeleteSubdirectoriesAndFiles') -bor 0x10000000 -bor 0x40000000
    $items = @((Get-Item -LiteralPath $InstallPath -Force)) + @(Get-ChildItem -LiteralPath $InstallPath -Recurse -Force)
    foreach ($item in $items) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Administrator startup cannot target linked files: $($item.FullName)" }
        $acl = Get-Acl -LiteralPath $item.FullName
        if ($trusted -notcontains $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value) { throw "Administrator startup requires an administrator-owned installation: $($item.FullName)" }
        foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
            if ($rule.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) { continue }
            if ($rule.AccessControlType -eq [Security.AccessControl.AccessControlType]::Allow -and ($rule.FileSystemRights -band $write) -and $trusted -notcontains $rule.IdentityReference.Value) {
                throw "Administrator startup requires an installation protected from ordinary writes: $($item.FullName)"
            }
        }
    }
    # A writable parent could replace the protected installation by renaming
    # its containing folder. Inspect ancestors before authorizing this task.
    $replace = ([int][Security.AccessControl.FileSystemRights]'Delete,DeleteSubdirectoriesAndFiles,ChangePermissions,TakeOwnership') -bor 0x10000000
    for ($parent = [IO.Directory]::GetParent($InstallPath); $null -ne $parent; $parent = $parent.Parent) {
        if ((Get-Item -LiteralPath $parent.FullName -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Administrator startup cannot use a linked parent directory.' }
        $acl = Get-Acl -LiteralPath $parent.FullName
        if ($trusted -notcontains $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value) { throw "Administrator startup requires a protected parent directory: $($parent.FullName)" }
        foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
            if ($rule.PropagationFlags -band [Security.AccessControl.PropagationFlags]::InheritOnly) { continue }
            if ($rule.AccessControlType -eq [Security.AccessControl.AccessControlType]::Allow -and ($rule.FileSystemRights -band $replace) -and $trusted -notcontains $rule.IdentityReference.Value) {
                throw "Administrator startup cannot use an installation replaceable by ordinary users: $($parent.FullName)"
            }
        }
    }
}
function Assert-AuralisStartupTask($Task,[string]$Executable,[string]$UserSid) {
    if ($null -eq $Task) { return }
    $actions = @($Task.Actions)
    $principal = [string]$Task.Principal.UserId
    if ($principal -notmatch '^S-1-') { $principal = (New-Object Security.Principal.NTAccount($principal)).Translate([Security.Principal.SecurityIdentifier]).Value }
    if ($actions.Count -ne 1 -or $actions[0].Execute -ine $Executable -or
        ($actions[0].Arguments -and $actions[0].Arguments -cne '--startup') -or $principal -ine $UserSid) {
        throw 'An existing startup task belongs to another action or user. It was preserved.'
    }
}
function New-AuralisStartupTask([string]$Executable,[string]$UserSid) {
    $action = New-ScheduledTaskAction -Execute $Executable -Argument '--startup' -WorkingDirectory (Split-Path $Executable -Parent)
    $principal = New-ScheduledTaskPrincipal -UserId $UserSid -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
    return New-ScheduledTask -Action $action -Principal $principal -Settings $settings -Description 'Auralis login startup for the authorizing Windows user.'
}
function Register-AuralisInstallationStartup([string]$InstallPath,[string]$UserSid) {
    $sid = New-Object Security.Principal.SecurityIdentifier($UserSid)
    $null = $sid.Translate([Security.Principal.NTAccount])
    $root = [IO.Path]::GetFullPath($InstallPath).TrimEnd('\')
    Assert-AuralisStartupInstallation $root
    $executable = Join-Path $root 'app/Auralis.exe'
    $name = 'Auralis-ConsoleStartup-' + $sid.Value
    $legacyCommand = '"' + (Join-Path ([Environment]::SystemDirectory) 'schtasks.exe') + '" /Run /TN "' + $name + '"'
    $direct = '"' + $executable + '"'
    $command = $direct + ' --startup-task'
    if ($command.Length -gt 260) { throw 'The login command exceeds the Windows Run key limit.' }
    $previous = Get-AuralisStartupUserState $sid.Value
    if (@($null,'',$direct,($direct + ' --startup'),$legacyCommand,$command) -notcontains $previous.Run -or
        ($previous.Marker -and $previous.Marker -ine $name)) { throw 'Another Auralis startup registration is present. It was preserved.' }
    $task = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction SilentlyContinue
    Assert-AuralisStartupTask $task $executable $sid.Value
    $oldXml = if ($null -ne $task) { Export-ScheduledTask -TaskName $name -TaskPath '\' } else { $null }
    # A known registration with an absent Run value represents the console's
    # disabled startup preference. Re-registering must not turn it back on.
    $enabled = !($previous.Marker -ieq $name -and [string]::IsNullOrEmpty([string]$previous.Run))
    $next = [pscustomobject]@{UserSid=$sid.Value;Run=$(if ($enabled) {$command} else {$previous.Run});Marker=$name;RunKind='String';MarkerKind='String'}
    try {
        $definition = New-AuralisStartupTask $executable $sid.Value
        Register-ScheduledTask -TaskName $name -TaskPath '\' -InputObject $definition -Force | Out-Null
        Set-AuralisStartupUserState $next
    } catch {
        $failure = $_
        $rollback = New-Object 'System.Collections.Generic.List[string]'
        try {
            if ($oldXml) { Register-ScheduledTask -TaskName $name -TaskPath '\' -Xml $oldXml -Force | Out-Null }
            else { Unregister-ScheduledTask -TaskName $name -TaskPath '\' -Confirm:$false -ErrorAction SilentlyContinue }
        } catch { $rollback.Add($_.Exception.Message) }
        try { Set-AuralisStartupUserState $previous } catch { $rollback.Add($_.Exception.Message) }
        if ($rollback.Count) { throw ($failure.Exception.Message + ' Startup rollback needs attention: ' + ($rollback -join ' | ')) }
        throw $failure
    }
    return [pscustomobject]@{TaskName=$name;UserSid=$sid.Value;StartupEnabled=$enabled;Executable=$executable}
}
function Complete-AuralisStartupRegistration([string]$InstallPath,[string]$UserSid) {
    Write-Output 'AURALIS_PROGRESS|startup|Registering the requested administrator login startup.'
    try {
        $result = Register-AuralisInstallationStartup $InstallPath $UserSid
        Write-Output ('AURALIS_STARTUP|registered|' + $result.TaskName)
    } catch {
        # The application transaction has committed. This optional registration
        # has its own rollback and cannot turn a successful update into uninstall.
        $detail = $_.Exception.Message -replace '[\r\n]+',' '
        Write-Output ('AURALIS_STARTUP|warning|' + $detail)
        Write-Warning ('Auralis is installed, but administrator startup could not be registered. ' + $detail)
    }
}
function Remove-AuralisInstallationStartup([string]$InstallPath) {
    $executable = Join-Path ([IO.Path]::GetFullPath($InstallPath).TrimEnd('\')) 'app/Auralis.exe'
    foreach ($task in @(Get-ScheduledTask -TaskName 'Auralis-ConsoleStartup-*' -TaskPath '\' -ErrorAction SilentlyContinue)) {
        if ($task.TaskName -notmatch '^Auralis-ConsoleStartup-(S-1-(?:5-21|12-1)-[0-9-]+)$') { continue }
        $sid = $Matches[1]
        try { Assert-AuralisStartupTask $task $executable $sid } catch { continue }
        # Only this product's exact action is removed. Other tasks stay intact.
        $command = '"' + (Join-Path ([Environment]::SystemDirectory) 'schtasks.exe') + '" /Run /TN "' + $task.TaskName + '"'
        $state = $null
        try { $state = Get-AuralisStartupUserState $sid } catch { }
        if ($null -ne $state) {
            if ($state.Run -ieq $command -or $state.Run -ieq ('"' + $executable + '" --startup-task') -or $state.Run -ieq ('"' + $executable + '" --startup')) { $state.Run=$null }
            if ($state.Marker -ieq $task.TaskName) { $state.Marker=$null }
            Set-AuralisStartupUserState $state
        }
        Unregister-ScheduledTask -TaskName $task.TaskName -TaskPath '\' -Confirm:$false
    }
}
