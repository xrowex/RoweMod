using Il2CppMashBox.BMX_Physics_Development.Animancer_Test.Trick_System;
using Il2CppMashBox.BMX_Physics_Development.Animancer_Test.Trick_System.v2;
using rowemod.Utils;
using UnityEngine;

namespace rowemod.Mods
{
    internal static class TrickCalibrationRuntime
    {
        private static GameObject rider;
        private static TrickSystemBrainV2 brain;
        private static TrickInputController input;
        private static float retryAt;
        private static bool failed;

        internal static bool Available => LateNativeHooks.CalibrationReady && !failed;
        internal static bool Bound => input != null;
        internal static void Clear()
        {
            input = null;
            brain = null;
            rider = null;
            retryAt = 0;
        }

        internal static void Tick()
        {
            if (!Available || !Main.playableSceneLoaded || Memory.rMbCharacter == null ||
                (!Config.trickCalibration.enabled && !TrickMods.CalibrationOpen))
            {
                Clear();
                return;
            }
            try
            {
                if (rider != Memory.rMbCharacter)
                {
                    Clear();
                    rider = Memory.rMbCharacter;
                }
                if (brain == null)
                {
                    if (Time.unscaledTime < retryAt) return;
                    retryAt = Time.unscaledTime + 1f;
                    brain = rider.GetComponentInChildren<TrickSystemBrainV2>(true);
                }
                input = brain == null ? null : brain._trickInputController;
            }
            catch (System.Exception ex) { Disable(ex); }
        }

        internal static bool Applies(TrickInputController controller) =>
            Config.trickCalibration.enabled && Available && Main.IsGameplayInputActive &&
            Main.playableSceneLoaded && !Menu.isOpen && !RuntimeAnimationStudio.IsOpen &&
            !PieMenu.IsOpen && !RuntimeVehicleTuneResetSupport.IsOpen &&
            input != null && input == controller && rider == Memory.rMbCharacter;

        internal static void Disable(System.Exception error)
        {
            failed = true;
            Clear();
            Log.Warning("[Calibration] Reverting to game input. " + error.Message);
        }
    }

    // Override only the trick controller's radial cutoff. Keep the real stick angle
    // for the game's continuous tweak calculation, even when directions are widened.
    internal static class CalibratedTrickStickPatch
    {
        internal static void Postfix(TrickInputController __instance, Vector2 __0)
        {
            try
            {
                if (!TrickCalibrationRuntime.Applies(__instance)) return;
                // Streets tests innerDeadzone a second time in ZeroStickInput.
                // Lift accepted partial throws past that gate without rotating the input
                // or mutating the component's threshold (also used by other systems).
                float cutoff = __instance.innerDeadzone;
                if (Config.trickCalibration.Current.Neutral(__0.x, __0.y))
                    __instance._stickInput = Vector2.zero;
                else if (__0.sqrMagnitude < cutoff * cutoff)
                    __instance._stickInput = __0.normalized * (cutoff + .0001f);
            }
            catch (System.Exception ex) { TrickCalibrationRuntime.Disable(ex); }
        }
    }

    internal static class CalibratedTrickSlotPatch
    {
        internal static void Postfix(TrickInputController __instance)
        {
            try
            {
                // Retain native neutral gates, trick set selection and frame locking.
                if (!TrickCalibrationRuntime.Applies(__instance) || __instance._trickSlotID < 0 ||
                    __instance._requireZeroOut) return;
                var stick = __instance._stickInput;
                __instance._trickSlotID = Config.trickCalibration.Current.Direction(stick.x, stick.y);
            }
            catch (System.Exception ex) { TrickCalibrationRuntime.Disable(ex); }
        }
    }
}
