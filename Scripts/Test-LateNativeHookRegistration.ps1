param(
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\BMX Streets',
    [string]$ModAssembly = (Join-Path $PSScriptRoot '..\bin\Release\net6.0\rowemod.dll'),
    [string]$WrapperRoot = (Join-Path $GameRoot 'MelonLoader\Il2CppAssemblies')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameRoot 'MelonLoader\net35\Mono.Cecil.dll')
$mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $ModAssembly).Path)
$wrappers = [System.Collections.Generic.List[Mono.Cecil.AssemblyDefinition]]::new()
try {
    foreach ($file in @('Assembly-CSharp.dll', 'Il2CppMashBox.Core.Runtime.dll', 'Il2CppFusion.Runtime.dll')) {
        $wrappers.Add([Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $WrapperRoot $file)))
    }
    if (-not ($mod.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'MelonLoader.HarmonyDontPatchAllAttribute' })) {
        throw 'MelonLoader automatic blanket patching is not disabled.'
    }
    foreach ($type in $mod.MainModule.GetTypes()) {
        foreach ($attribute in $type.CustomAttributes) {
            if ($attribute.AttributeType.FullName -eq 'HarmonyLib.HarmonyPatch') { throw "Unexpected automatic patch class: $($type.FullName)" }
        }
        foreach ($method in $type.Methods) {
            foreach ($instruction in $method.Body.Instructions) {
                if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                    $instruction.Operand.DeclaringType.FullName -eq 'HarmonyLib.Harmony' -and
                    $instruction.Operand.Name -eq 'PatchAll') {
                    throw "Blanket PatchAll remains in $($method.FullName)"
                }
            }
        }
    }
    $main = $mod.MainModule.GetType('rowemod.Main')
    $early = $main.Methods | Where-Object Name -eq 'OnEarlyInitializeMelon'
    if ($early.Body.Instructions | Where-Object { $_.Operand -match '::(Install|InstallNativeHooks|Patch)\(' }) {
        throw 'Native installation still reachable directly from early initialization.'
    }
    $late = $main.Methods | Where-Object Name -eq 'OnLateInitializeMelon'
    foreach ($name in @('TrickTweakGuard', 'HangFiveControl', 'LateNativeHooks')) {
        $calls = @($late.Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -eq $name
        })
        if ($calls.Count -ne 1) { throw "Expected one late registration for $name, found $($calls.Count)." }
    }

    $equipCoroutines = @($wrappers[0].MainModule.GetTypes() | Where-Object {
        $_.DeclaringType.Name -eq 'EquipSlot' -and $_.Name -in @('_EnumEquip_d__80', '_EnumEquip_d__111', '_EnumEquip_d__112')
    })
    if ($equipCoroutines.Count -ne 1) { throw 'Missing or ambiguous audited equip coroutine wrapper.' }
    $specs = @(
        @('CalibratedTrickStickPatch', 'TrickInputController', 'ConsumeInputs', 2),
        @('CalibratedTrickSlotPatch', 'TrickInputController', 'UpdateTrickInput', 0),
        @('HostPlayerLimitHostSetupPatch', 'FusionBootstrap', 'DrawServerBrowserHostMapControls', 1),
        @('HostPlayerLimitStartGamePatch', 'NetworkRunner', 'StartGame', 1),
        @('PlayerUserNameTargetSpawnPatch', 'NetworkPlayer', 'Spawned', 0),
        @('CustomHairRenderPolicyPatch', 'EquipSlot', 'ApplyRenderPolicy', 0),
        @('CustomEquipCompletionPatch', $equipCoroutines[0].Name, 'MoveNext', 0),
        @('ManualIkHumanPatch', 'HumanIK', 'OnAnimatorIK', 1),
        @('ManualIkNativeLimbPatch', 'UnityIKLimb', 'UpdateIK', 1),
        @('ManualIkPedalRigPatch', 'VehicleFootPedalAnimationRig', 'LateUpdate', 0),
        @('BikeGrindPoserInputRemapPatch', 'BikeGrindPoser', 'SetInputData', 2),
        @('OnePointOhQuaternionDrivePatch', 'QuaternionPDDrive', 'Tick', 2),
        @('DroneControllerLocalSpawnBulletPatch', 'DroneController', 'LocalSpawnBullet', @(3, 4)),
        @('DroneControllerRpcFireBulletPatch', 'DroneController', 'RPC_FireBullet', @(3, 5))
    )
    $registrar = $mod.MainModule.GetType('rowemod.Mods.LateNativeHooks')
    $install = $registrar.Methods | Where-Object Name -eq 'Install'
    $newHooks = @($install.Body.Instructions | Where-Object {
        $_.OpCode.Name -eq 'newobj' -and $_.Operand.DeclaringType.FullName -eq 'rowemod.Mods.LateNativeHooks/Hook'
    })
    if ($newHooks.Count -ne $specs.Count) { throw 'Registry target count differs from audited coverage.' }
    $studioInstall = $registrar.Methods | Where-Object Name -eq 'EnsureRagdollMotors'
    $studioSpecs = @(
        @('StudioRagdollMotorPatch', 'AnimatedRagdollJoint', 'UpdateInternal', 7),
        @('StudioRagdollPidPatch', 'AnimatedRagdollJoint', 'UpdatePID', 1),
        @('StudioRagdollReducerPatch', 'AnimatedRagdollJoint', 'MoveAndRotateTowardsReducer', 2)
    )
    if (@($studioInstall.Body.Instructions | Where-Object {
        $_.OpCode.Name -eq 'newobj' -and $_.Operand.DeclaringType.FullName -eq 'rowemod.Mods.LateNativeHooks/Hook'
    }).Count -ne $studioSpecs.Count) { throw 'Studio ragdoll registration differs from audited coverage.' }
    $patchCount = 0
    foreach ($spec in ($specs + $studioSpecs)) {
        $patch = $mod.MainModule.GetType("rowemod.Mods.$($spec[0])")
        if ($null -eq $patch) { throw "Missing patch class $($spec[0])" }
        $registration = if ($spec[1] -eq 'AnimatedRagdollJoint') { $studioInstall } else { $install }
        $references = @($registration.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'ldtoken' -and $_.Operand.FullName -eq $patch.FullName
        })
        if ($references.Count -ne 1) { throw "Patch not registered exactly once: $($patch.Name)" }
        $targets = @(
            foreach ($wrapper in $wrappers) {
                foreach ($type in $wrapper.MainModule.GetTypes()) {
                    if ($type.Name -ne $spec[1]) { continue }
                    foreach ($method in $type.Methods) {
                        if ($method.Name -eq $spec[2] -and $method.Parameters.Count -in @($spec[3])) { $method }
                    }
                }
            }
        )
        if ($targets.Count -ne 1) { throw "Ambiguous/missing target $($spec[1]).$($spec[2])" }
        $target = $targets[0]
        if ($spec[0] -eq 'CustomEquipCompletionPatch') {
            foreach ($propertySpec in @(
                @('__4__this', 'Il2CppMashBox.Character.Scripts.EquipSlot'),
                @('go', 'UnityEngine.GameObject'),
                @('__1__state', 'System.Int32')
            )) {
                $property = @($target.DeclaringType.Properties | Where-Object Name -eq $propertySpec[0])
                if ($property.Count -ne 1 -or $property[0].PropertyType.FullName -ne $propertySpec[1] -or
                    $null -eq $property[0].GetMethod -or $property[0].GetMethod.IsStatic) {
                    throw "Unsupported equip coroutine property: $($propertySpec[0])"
                }
            }
        }
        foreach ($method in $patch.Methods | Where-Object { $_.Name -in @('Prefix', 'Postfix', 'Finalizer') }) {
            $patchCount++
            if (-not $method.IsStatic) { throw "Non-static patch: $($method.FullName)" }
            foreach ($parameter in $method.Parameters) {
                $actual = $parameter.ParameterType.FullName.TrimEnd('&')
                if ($parameter.Name -eq '__instance') { $expected = $target.DeclaringType.FullName }
                elseif ($parameter.Name -eq '__runOriginal') { $expected = 'System.Boolean' }
                elseif ($parameter.Name -eq '__result') { $expected = $target.ReturnType.FullName }
                elseif ($parameter.Name -eq '__state' -and $patch.Name -eq 'StudioRagdollPidPatch') {
                    $expected = 'System.Single'
                    if ($method.Name -eq 'Prefix' -and !$parameter.IsOut) { throw 'PID prefix must capture original positional strength.' }
                }
                elseif ($parameter.Name -match '^__(\d+)$') {
                    $index = [int]$Matches[1]
                    if ($index -ge $target.Parameters.Count) { throw "Argument index out of bounds: $($method.FullName)" }
                    $expected = $target.Parameters[$index].ParameterType.FullName.TrimEnd('&')
                }
                else { throw "Fragile named argument '$($parameter.Name)' in $($method.FullName)" }
                if ($actual -ne $expected -and -not ($parameter.Name -eq '__instance' -and $actual -eq 'System.Object')) {
                    throw "Patch argument mismatch: $($method.FullName) $actual vs $expected"
                }
            }
        }
    }
    if ($mod.MainModule.GetTypeReferences() | Where-Object { $_.Name -match '^_EnumEquip_d__\d+$' }) {
        throw 'Generated equip coroutine remains a hard assembly reference; missing wrappers can abort startup during JIT compilation.'
    }
    Write-Output "PASS: no blanket/automatic/early patching; $($specs.Count) standard and $($studioSpecs.Count) Studio targets covered; $patchCount compiled signatures match wrappers."
}
finally {
    $mod.Dispose()
    foreach ($wrapper in $wrappers) { $wrapper.Dispose() }
}
