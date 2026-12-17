param(
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\BMX Streets'
)

# Read-only audit of Cpp2IL's native-address metadata, including nested/generic types.
# These are original metadata assemblies, NOT MelonLoader's managed wrappers.
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameRoot 'MelonLoader\net35\Mono.Cecil.dll')
$metadataRoot = Join-Path $GameRoot 'MelonLoader\Dependencies\Il2CppAssemblyGenerator\Cpp2IL\cpp2il_out'
$originalHash = '3D304228003AEEB7E96EE7588AD92526D67EADD3C5DB530F7BC0D661399D5EF1'
$updatedHash = '2D70F57905A2F3A79A2BC75FA503F9AB251AEACFC66CC72F78670ECBFAA8EEC2'
$october21Hash = '3EBD5AB08931C3BB35E1264739975F0EB6FD2AD56EDFD99E5FA48DA7EABD6E85'
$october22Hash = 'D2B353D46A7B2E696736F4A5C39398E24DC13A66B5F956D696F553E42609C430'
$october23Hash = '6D42AEB57FA79C2C29014BD35D3693F4983F954A4108218662C6827BC340B460'
$october27Hash = 'CE09D8D744D7CFB40BF1F2101AB3768BDC973EA3CC95BA2D2FDFA66B5B2FD7EC'
$gameHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $GameRoot 'GameAssembly.dll')).Hash
if ($gameHash -notin @($originalHash, $updatedHash, $october21Hash, $october22Hash, $october23Hash, $october27Hash)) { throw 'GameAssembly changed. Regenerate Cpp2IL metadata and re-audit targets before enabling native hooks.' }

$targets = @{
    '0x8B0A50' = 'System.Void MashBox.BMX_Physics_Development.Animancer_Test.Trick_System.v2.TrickControllerV2::RequestTweak()'
    '0x8B0E30' = 'System.Void MashBox.BMX_Physics_Development.Animancer_Test.Trick_System.v2.TrickControllerV2::Tweak()'
    '0x85BE70' = 'System.Void MashBox.BMX_Physics_Development.VehicleAnimationInputHandler::SetInteger(System.String,System.Int32)'
    '0xA61F70' = 'System.Void MashBox.Netorking.FusionBootstrap::DrawServerBrowserHostMapControls(System.Single)'
    '0xD53AA0' = 'System.Threading.Tasks.Task`1<Fusion.StartGameResult> Fusion.NetworkRunner::StartGame(Fusion.StartGameArgs)'
    '0x9F47C0' = 'System.Void MashBox.Addons.NetworkingFusion.NetworkPlayer::Spawned()'
    '0x7DE910' = 'System.Void MashBox.Character.Scripts.EquipSlot::ApplyRenderPolicy()'
    '0x7F15C0' = 'System.Boolean MashBox.Character.Scripts.EquipSlot/<EnumEquip>d__80::MoveNext()'
    '0x2983750' = 'System.Void MashBox.Core.Runtime.InverseKinematics.HumanIK::OnAnimatorIK(System.Int32)'
    '0x298C9E0' = 'System.Void MashBox.Core.Runtime.InverseKinematics.UnityIKLimb::UpdateIK(System.Boolean)'
    '0x89A960' = 'System.Void MashBox.BMX_Physics_Development.VehicleFootPedalAnimationRig::LateUpdate()'
    '0x8077B0' = 'System.Void MashBox.BMX_Physics_Development.BikeGrindPoser::SetInputData(System.Int32,MashBoxBridge.Common.Interfaces.HookGrind)'
    '0x837760' = 'System.Void MashBox.BMX_Physics_Development.QuaternionPDDrive::Tick(UnityEngine.Rigidbody,UnityEngine.Quaternion)'
    '0x90DA80' = 'System.Void MashBox.Addons.ProtoDrone.DroneController::LocalSpawnBullet(UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3)'
    '0x90E100' = 'System.Void MashBox.Addons.ProtoDrone.DroneController::RPC_FireBullet(UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3)'
    '0x8544D0' = 'System.Void MashBox.BMX_Physics_Development.TrickDetection::RecordTrickToHistory(System.String)'
    '0x9F3220' = 'System.Void MashBox.Addons.NetworkingFusion.NetworkPlayer::Despawned(Fusion.NetworkRunner,System.Boolean)'
}
# Calibration and joint motor methods are only registered on the October 27 build.
if ($gameHash -eq $october27Hash) {
    $targets['0x9EAE10'] = 'System.Void MashBox.Addons.PhysicsDrivenAnimation.AnimatedRagdollJoint::UpdateInternal(MashBox.Addons.PhysicsDrivenAnimation.PhysicsJointUpdateSettings,System.Single,System.Single,System.Boolean,System.Single,System.Single,System.Boolean)'
    $targets['0x9EB580'] = 'System.Void MashBox.Addons.PhysicsDrivenAnimation.AnimatedRagdollJoint::UpdatePID(System.Single)'
    $targets['0x9E9500'] = 'System.Void MashBox.Addons.PhysicsDrivenAnimation.AnimatedRagdollJoint::MoveAndRotateTowardsReducer(System.Single,System.Single)'
    $targets['0x9A84F0'] = 'System.Void MashBox.BMX_Physics_Development.Animancer_Test.Trick_System.TrickInputController::ConsumeInputs(UnityEngine.Vector2,System.Int32)'
    $targets['0x9A8890'] = 'System.Void MashBox.BMX_Physics_Development.Animancer_Test.Trick_System.TrickInputController::UpdateTrickInput()'
}
$sharedGetterRva = '0x66E640'
if ($gameHash -ne $originalHash) {
    # Audit the exact production profile against fresh metadata; do not maintain a
    # separate unchecked list of replacement addresses in this script.
    $profileSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\Mods\NativeHookBuilds.cs') -Raw
    $profileName = if ($gameHash -eq $october27Hash) { 'October27Rvas' } elseif ($gameHash -eq $october23Hash) { 'October23Rvas' } elseif ($gameHash -eq $october22Hash) { 'October22Rvas' } elseif ($gameHash -eq $october21Hash) { 'October21Rvas' } else { 'UpdatedRvas' }
    $profileBody = [regex]::Match($profileSource, "(?s)$profileName\s*=.*?\{(.*?)\};")
    if (-not $profileBody.Success) { throw "Missing production profile $profileName" }
    $map = @{}
    foreach ($entry in [regex]::Matches($profileBody.Groups[1].Value, '\[(0x[0-9A-F]+)\]\s*=\s*(0x[0-9A-F]+)')) {
        $map[$entry.Groups[1].Value] = $entry.Groups[2].Value
    }
    if ($map.Count -ne $targets.Count) { throw 'Production profile target coverage differs from this audit.' }
    $updatedTargets = @{}
    foreach ($originalRva in $targets.Keys) {
        if (-not $map.ContainsKey($originalRva)) { throw "Missing production profile target $originalRva" }
        $coroutineName = if ($gameHash -eq $october27Hash) { '<EnumEquip>d__112' } else { '<EnumEquip>d__111' }
        $signature = $targets[$originalRva].Replace('<EnumEquip>d__80', $coroutineName)
        if ($originalRva -eq '0x90DA80') {
            $signature = 'System.Void MashBox.Addons.ProtoDrone.DroneController::LocalSpawnBullet(UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3,System.Single)'
        }
        if ($originalRva -eq '0x90E100') {
            $signature = 'System.Void MashBox.Addons.ProtoDrone.DroneController::RPC_FireBullet(System.Int32,System.Double,UnityEngine.Vector3,UnityEngine.Quaternion,UnityEngine.Vector3)'
        }
        $updatedTargets[$map[$originalRva]] = $signature
    }
    $targets = $updatedTargets
    $sharedGetterRva = if ($gameHash -eq $october27Hash) { '0x6CF680' } elseif ($gameHash -eq $october23Hash) { '0x6BC680' } elseif ($gameHash -in @($october21Hash, $october22Hash)) { '0x6BE680' } else { '0x6AE680' }
}
$matches = @{}
foreach ($rva in $targets.Keys) { $matches[$rva] = [System.Collections.Generic.List[string]]::new() }
$unsafeAliases = [System.Collections.Generic.List[string]]::new()
$assemblyCount = 0
$methodCount = 0
foreach ($file in Get-ChildItem -LiteralPath $metadataRoot -Filter '*.dll') {
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($file.FullName)
    try {
        $assemblyCount++
        foreach ($type in $assembly.MainModule.GetTypes()) {
            foreach ($method in $type.Methods) {
                $methodCount++
                foreach ($attribute in $method.CustomAttributes) {
                    if ($attribute.AttributeType.FullName -ne 'Cpp2ILInjected.AddressAttribute') { continue }
                    foreach ($field in $attribute.Fields) {
                        if ($field.Name -ne 'RVA') { continue }
                        $rva = [string]$field.Argument.Value
                        if ($matches.ContainsKey($rva)) { $matches[$rva].Add($method.FullName) }
                        if ($rva -eq $sharedGetterRva) { $unsafeAliases.Add($method.FullName) }
                    }
                }
            }
        }
    }
    finally { $assembly.Dispose() }
}

Write-Output "Audited $methodCount methods in $assemblyCount assemblies. GameAssembly SHA256=$gameHash"
foreach ($rva in $targets.Keys | Sort-Object) {
    $owners = $matches[$rva]
    if ($owners.Count -ne 1 -or $owners[0] -cne $targets[$rva]) {
        throw "Unsafe or missing target at ${rva}: $($owners -join '; ')"
    }
    Write-Output "PASS unique native target ${rva}: $($owners[0])"
}
if (-not ($unsafeAliases | Where-Object { $_ -like '*TweakState::get_CanEnterState()*' }) -or
    -not ($unsafeAliases | Where-Object { $_ -like '*NetworkAssetSourceStatic*::get_IsCompleted()*' })) {
    throw 'Expected shared-function regression evidence missing; confirm metadata is current.'
}
Write-Output "Confirmed rejected RVA $sharedGetterRva has $($unsafeAliases.Count) aliases, including the tweak-state and prefab-completion checks."
