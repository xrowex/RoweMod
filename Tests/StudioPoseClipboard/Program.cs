using System.Reflection;
using Newtonsoft.Json;
using rowemod.Mods;
using UnityEngine;
using UnityEngine.InputSystem;

internal static class Program
{
    private static int checks;
    private const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        checks++;
    }
    private static bool Near(Vector3 a, Vector3 b) => (a - b).magnitude < .0001f;
    private static bool Near(Quaternion a, Quaternion b) => Near(a * Vector3.up, b * Vector3.up) && Near(a * Vector3.forward, b * Vector3.forward);
    private static StudioVariation NewVariation() => new() { Name = "Clipboard fixture", TrickKey = "trick" };
    private static StudioSource NewSource(string key, float offset = 0)
    {
        var source = new StudioSource { Key = key, Name = key };
        for (int phase = 0; phase < 4; phase++)
        {
            float n = phase + offset;
            source.Native[(phase, "Hips")] = (new Vector3(.02f * n, .03f * n, 0), Quaternion.Euler(3 * n, 2 * n, -n));
            source.Native[(phase, "LeftHand")] = (new Vector3(.2f, .1f + .02f * n, .3f), Quaternion.Euler(-2 * n, n, 0));
            source.Native[(phase, "Bike:Frame")] = (new Vector3(0, .02f * n, .01f * n), Quaternion.Euler(4 * n, -3 * n, n));
            source.Native[(phase, "Bike:Bars")] = (new Vector3(0, .02f * n, .02f + .01f * n), Quaternion.Euler(n, n, -n));
        }
        return source;
    }
    private static StudioPreviewStage NewStage()
    {
        var stage = new StudioPreviewStage();
        var root = new Transform { localPosition = new Vector3(4, -2, 6), localRotation = Quaternion.Euler(11, 37, -16) };
        stage.Nodes["Hips"] = new Transform { parent = root };
        stage.Nodes["LeftHand"] = new Transform { parent = stage.Nodes["Hips"] };
        stage.Nodes["Bike:Frame"] = new Transform { parent = root };
        stage.Nodes["Bike:Bars"] = new Transform { parent = root };
        stage.SetGeometry();
        return stage;
    }
    private static bool Matches(StudioPreviewStage stage, StudioPreviewStage.PoseFrame frame) => frame.Poses.All(pose =>
        Near(stage.Target(pose.target).localPosition, pose.position) && Near(stage.Target(pose.target).localRotation, pose.rotation));
    private static void Set(string name, object value) => typeof(RuntimeAnimationStudio).GetField(name, Private).SetValue(null, value);
    private static void SetProperty(string name, object value) => typeof(RuntimeAnimationStudio).GetProperty(name, Private).SetValue(null, value);
    private static void Call(string name) => typeof(RuntimeAnimationStudio).GetMethod(name, Private).Invoke(null, null);
    private static void Key(char key, bool textFocus = false, bool redo = false)
    {
        Set("textInputFocused", textFocus);
        Keyboard.current = new Keyboard();
        Keyboard.current.leftCtrlKey.isPressed = true;
        Keyboard.current.leftShiftKey.isPressed = redo;
        if (key == 'c') Keyboard.current.cKey.wasPressedThisFrame = true;
        if (key == 'v') Keyboard.current.vKey.wasPressedThisFrame = true;
        if (key == 'z') Keyboard.current.zKey.wasPressedThisFrame = true;
        RuntimeAnimationStudio.Update();
    }
    private static void Main()
    {
        var source = NewSource("trick");
        var variation = NewVariation();
        variation.SetKey(2, "Bike:Frame", .4f, new StudioPose(new StudioVector(14, -7, 9), new StudioVector(.03f, -.01f, .06f)));
        variation.SetContact(2, 1, 0, StudioContactMode.Free);
        for (int from = 0; from < 4; from++)
            for (int to = 0; to < 4; to++)
            {
                var stage = NewStage();
                var frame = stage.CaptureFrame(source, variation, from, .4f);
                var destination = variation.Copy();
                stage.PasteFrame(source, destination, to, .3f, frame, .33333334f);
                stage.Sample(source, destination, to, .3f, null, null);
                Check(Matches(stage, frame), $"phase {from} to {to} rebases the whole pose onto the destination clip");
                Check(destination.Validate() == null && destination.Contact(to, 1, .3f) == frame.Contacts[1].Mode,
                    $"phase {from} to {to} produces valid keys and copies hand contact");
            }

        var original = JsonConvert.SerializeObject(variation);
        var clipboardStage = NewStage();
        var clipboard = clipboardStage.CaptureFrame(source, variation, 2, .4f);
        var savedPositions = clipboard.Poses.ToArray();
        var otherSource = NewSource("different trick", 3);
        var otherStage = NewStage();
        var otherVariation = NewVariation();
        foreach (float time in new[] { 0f, .3f, 1f })
        {
            otherStage.PasteFrame(otherSource, otherVariation, 0, time, clipboard, Math.Min(1, time + 1f / 30));
            otherStage.Sample(otherSource, otherVariation, 0, time, null, null);
            Check(Matches(otherStage, clipboard) && otherVariation.Validate() == null,
                "copied values survive a different stage and trick at start, middle and end");
        }
        Check(clipboard.Poses.SequenceEqual(savedPositions) && JsonConvert.SerializeObject(variation) == original,
            "copy and repeated paste preserve the clipboard and source variation");
        var exitVariation = variation.Copy();
        var exitStage = NewStage();
        var endFrame = exitStage.CaptureFrame(source, variation, 2, 1);
        exitStage.CopyEndToExit(source, exitVariation, 2, 1f / 30);
        exitStage.Sample(source, exitVariation, 3, 0, null, null);
        Check(Matches(exitStage, endFrame), "the existing Copy end to Exit command retains the copied end pose");

        var blend = new StudioPhaseBlend { FromPhase = 0, Phase = 2, Duration = .8f };
        blend.Offsets.Add(new StudioBlendOffset { Target = "Hips", Rotation = new StudioVector(7, -5, 2), Position = new StudioVector(.04f, 0, .02f) });
        blend.Offsets.Add(new StudioBlendOffset { Target = "Bike:Frame", Rotation = new StudioVector(-11, 4, 8), Position = new StudioVector(.02f, .01f, -.01f) });
        blend.Offsets.Add(new StudioBlendOffset { Target = "Bike:Bars", Rotation = new StudioVector(8, 6, -3), Position = new StudioVector(0, -.01f, .03f) });
        otherVariation.SetBlend(2, blend);
        var blendJson = JsonConvert.SerializeObject(blend);
        foreach (float time in new[] { 0f, .2f, .8f, 1f })
        {
            otherStage.PasteFrame(otherSource, otherVariation, 2, time, clipboard, Math.Min(1, time + 1f / 30));
            otherStage.Sample(otherSource, otherVariation, 2, time, null, null);
            Check(Matches(otherStage, clipboard), "destination blend is subtracted when baking the key, including coupled frame and bar edits");
        }
        Check(JsonConvert.SerializeObject(otherVariation.BlendInto(2)) == blendJson && clipboard.Poses.SequenceEqual(savedPositions),
            "pasting preserves phase blends and immutable copied values");

        var contacts = NewVariation();
        contacts.SetContact(0, 1, .1f, StudioContactMode.Locked);
        var previous = contacts.ContactKeyAt(0, 1, .1f);
        previous.HasAnchor = true; previous.TargetId = 1; previous.AnchorPosition = new StudioVector(.1f, .2f, .3f);
        otherStage.PasteFrame(otherSource, contacts, 0, .3f, clipboard, .33333334f);
        Check(contacts.Contact(0, 1, .3f) == StudioContactMode.Free && contacts.Contact(0, 1, .34f) == StudioContactMode.Locked,
            "a pasted Free hand restores the previous contact on the next destination frame");
        var restored = contacts.ContactKeyAt(0, 1, .34f);
        Check(restored.HasAnchor && restored.TargetId == 1 && restored.AnchorPosition.Y == .2f, "restored contacts retain their anchors");
        contacts.SetContact(0, 1, .32f, StudioContactMode.Auto);
        otherStage.PasteFrame(otherSource, contacts, 0, .3f, clipboard, .33333334f);
        Check(contacts.Contact(0, 1, .32f) == StudioContactMode.Auto, "existing contact keys inside the next frame retain priority");

        RuntimeAnimationStudio.Sources.Add(source);
        RuntimeAnimationStudio.Sources.Add(otherSource);
        SetProperty("Library", new StudioLibrary(Path.Combine(Path.GetTempPath(), "StudioClipboardFixture")));
        SetProperty("Stage", clipboardStage);
        SetProperty("IsOpen", true);
        RuntimeAnimationStudio.SelectSource(source.Key);
        SetProperty("Working", variation.Copy());
        RuntimeAnimationStudio.Phase = 2; RuntimeAnimationStudio.Time = .4f;
        Call("SyncDraft");
        Key('c');
        RuntimeAnimationStudio.SelectSource(otherSource.Key);
        RuntimeAnimationStudio.Phase = 0; RuntimeAnimationStudio.Time = .3f;
        Call("SyncDraft");
        string beforePaste = JsonConvert.SerializeObject(RuntimeAnimationStudio.Working);
        Key('v', textFocus: true);
        Check(JsonConvert.SerializeObject(RuntimeAnimationStudio.Working) == beforePaste, "Ctrl+V in a text field does not paste pose keys");
        Key('v');
        string afterPaste = JsonConvert.SerializeObject(RuntimeAnimationStudio.Working);
        Check(afterPaste != beforePaste && RuntimeAnimationStudio.Working.Keys.All(key => key.Phase == 0 && Math.Abs(key.Time - .3f) < .0001f),
            "Ctrl+C in Tweak then Ctrl+V in another trick's Enter keys the playhead");
        Check(RuntimeAnimationStudio.Working.Contact(0, 1, .4f) == StudioContactMode.Free && RuntimeAnimationStudio.Working.Contacts.Count == 4,
            "pasted contacts hold like normal contact keys until the next authored key");
        Key('z');
        Check(JsonConvert.SerializeObject(RuntimeAnimationStudio.Working) == beforePaste, "one Ctrl+Z restores the entire pre-paste variation");
        Key('z');
        Check(JsonConvert.SerializeObject(RuntimeAnimationStudio.Working) == beforePaste, "copy created no extra undo entry");
        Key('z', redo: true);
        Check(JsonConvert.SerializeObject(RuntimeAnimationStudio.Working) == afterPaste, "Ctrl+Shift+Z restores the complete pasted pose");
        Call("PastePose");
        string beforeFailure = JsonConvert.SerializeObject(RuntimeAnimationStudio.Working);
        clipboardStage.FailPaste = true;
        Key('v');
        Check(JsonConvert.SerializeObject(RuntimeAnimationStudio.Working) == beforeFailure && RuntimeAnimationStudio.Status.StartsWith("Could not paste pose"),
            "a failing native sample leaves the working variation intact");
        clipboardStage.FailPaste = false;
        RuntimeAnimationStudio.CloseNow();
        SetProperty("Stage", NewStage());
        SetProperty("IsOpen", true);
        rowemod.Menu.isOpen = true;
        RuntimeAnimationStudio.SelectSource(otherSource.Key);
        Key('v');
        Check(RuntimeAnimationStudio.Working.Keys.Count == clipboard.Poses.Count && RuntimeAnimationStudio.Working.Validate() == null,
            "the clipboard holds values after the source stage is destroyed and Studio is reopened");
        Set("poseClipboard", null);
        Key('v');
        Check(RuntimeAnimationStudio.Status == "Copy a pose with Ctrl+C first.", "empty clipboard reports how to copy a pose");
        Console.WriteLine($"PASS: {checks} pose-copy, rebasing, blend, contact, keyboard, focus and undo checks with synthetic clips. Native preview is separate.");
    }
}
