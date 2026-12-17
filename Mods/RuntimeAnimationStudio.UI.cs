using System;
using System.Linq;
using UnityEngine;

namespace rowemod.Mods
{
    internal static partial class RuntimeAnimationStudio
    {
        private static GUIStyle title, text, muted, small, button, active, field, tutorialBody;
        private static readonly Color Ink = new(.055f, .065f, .085f), Panel = new(.085f, .10f, .125f), Line = new(.16f, .19f, .23f), Blue = new(.29f, .61f, 1);
        private static readonly string[] fieldText = new string[6];
        private static int dragMode;
        private static StudioPose dragPose;
        private static float keyFrom;
        private static string keyTarget;
        private static int contactDragLimb;
        private static bool compareLastRide;
        private static bool inspectReleasedContact;
        private static int tutorialStep = -1;
        private static readonly (string Title, string Instruction)[] tutorial =
        {
            ("Choose a trick", "Open Game tricks and pick Superman, or open your own under My variations. Give your edit a name at the top."),
            ("Pose a frame", "Choose Tweak and click a time on the timeline. Select a joint, drag a rotation ring, then press K to set the pose. Space plays the preview."),
            ("Choose what a hand holds", "Click the Right Hand track. In Bike Contact, choose Free to release it or pick Right grip or Seat to lock it there. The choice starts at the playhead."),
            ("Let a knee swing (optional)", "Select a lower leg under Joints and turn on Ragdoll. Key strength at 0%, move forward, then key 100%. The shin and foot can swing within their joint limits."),
            ("Try it on your bike", "Save keeps your edit in My variations. Apply to game saves and equips it. Ride the trick, then reopen that variation and turn on Compare last ride.")
        };
        private static void ContactIcon(Rect rect, StudioContactMode mode, float weight)
        {
            var color = mode == StudioContactMode.Free ? new Color(1, .65f, .35f) : weight >= .95f ? Blue : new Color(.65f, .7f, .75f);
            Fill(rect, Ink);
            float x = rect.x + 4, y = rect.y + 3;
            Fill(new Rect(x, y + 7, 13, 10), color);
            float open = weight >= .95f ? 0 : 4;
            Fill(new Rect(x + 2 + open, y, 2, 8), color); Fill(new Rect(x + 2 + open, y, 9, 2), color);
            Fill(new Rect(x + 9 + open, y, 2, 5), color);
            if (mode == StudioContactMode.Auto) GUI.Label(new Rect(rect.x + 22, rect.y, 18, 22), "G", small);
        }
        private static void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            title.normal.textColor = Color.white;
            text = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0) }; text.normal.textColor = new Color(.9f, .93f, .97f);
            muted = new GUIStyle(text) { fontSize = 12, wordWrap = true }; muted.normal.textColor = new Color(.55f, .61f, .69f);
            small = new GUIStyle(text) { fontSize = 11 };
            tutorialBody = new GUIStyle(text) { fontSize = 13, wordWrap = true, alignment = TextAnchor.UpperLeft };
            button = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleCenter, border = new RectOffset(0, 0, 0, 0), padding = new RectOffset(8, 8, 4, 4) };
            button.normal.background = Texture2D.whiteTexture; button.normal.textColor = Color.white;
            button.hover.background = Texture2D.whiteTexture; button.hover.textColor = Color.white;
            active = new GUIStyle(button) { fontStyle = FontStyle.Bold };
            field = new GUIStyle(GUI.skin.textField) { fontSize = 14, padding = new RectOffset(8, 8, 6, 4) };
        }
        private static void Fill(Rect rect, Color color)
        { var old = GUI.color; GUI.color = color; GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = old; }
        private static bool Button(Rect rect, string label, bool chosen = false)
        {
            var old = GUI.backgroundColor; GUI.backgroundColor = chosen ? Blue : new Color(.17f, .20f, .25f);
            bool clicked = GUI.Button(rect, label, chosen ? active : button); GUI.backgroundColor = old;
            if (clicked) GUI.FocusControl("");
            return clicked;
        }
        internal static void Draw()
        {
            if (!IsOpen) return; Styles();
            var matrix = GUI.matrix; var color = GUI.color; var background = GUI.backgroundColor;
            bool pointerReleased = Event.current.rawType == EventType.MouseUp;
            const float height = 975f;
            float scale = Screen.height / height, width = Screen.width / scale;
            try
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)); GUI.color = Color.white;
                GUI.enabled = !confirmDiscard;
                Fill(new Rect(0, 0, width, height), Ink);
                GUI.Label(new Rect(24, 12, 300, 34), "ANIMATION STUDIO", title);
                GUI.Label(new Rect(25, 49, 500, 20), "ROWE  /  Make the trick your own", muted);
                if (Working != null)
                {
                    GUI.SetNextControlName("studio_text_name");
                    string next = GUI.TextField(new Rect(330, 23, Mathf.Max(170, width - 930), 34), Working.Name ?? "", 100, field);
                    if (next != Working.Name) { Working.Name = next; dirty = true; }
                }
                GUI.enabled = !confirmDiscard && undo.Count > 0; if (Button(new Rect(width - 560, 23, 60, 34), "Undo")) Undo(false);
                GUI.enabled = !confirmDiscard && redo.Count > 0; if (Button(new Rect(width - 492, 23, 60, 34), "Redo")) Undo(true); GUI.enabled = !confirmDiscard;
                if (Button(new Rect(width - 412, 23, 100, 34), dirty ? "Save *" : "Save")) Save();
                if (Button(new Rect(width - 304, 23, 172, 34), "Apply to game", true)) Apply();
                if (Button(new Rect(width - 120, 23, 96, 34), "Close")) RequestClose();
                Fill(new Rect(16, 77, width - 32, 1), Line);
                var library = new Rect(16, 90, 280, 837); var viewport = new Rect(312, 90, width - 624, 574);
                var inspector = new Rect(width - 296, 90, 280, 574); var timeline = new Rect(312, 680, width - 328, 247);
                DrawLibrary(library); DrawViewport(viewport, scale); DrawInspector(inspector); DrawTimeline(timeline);
                if (tutorialStep >= 0 && !confirmDiscard && Event.current.type == EventType.Repaint)
                {
                    Rect focus = tutorialStep switch
                    {
                        0 => new Rect(library.x + 12, library.y + 45 + tutorialHeight, 256, 31),
                        1 => new Rect(timeline.x + 88, timeline.y + 12, 293, 30),
                        2 => new Rect(timeline.x + 13, ContactTrackY(timeline, 1) - 11, timeline.width - 38, 22),
                        3 => new Rect(inspector.x + 12, inspector.y + 85, 256, 163),
                        _ => new Rect(width - 412, 23, 280, 34)
                    };
                    var accent = new Color(1f, .78f, .36f);
                    Fill(new Rect(focus.x - 3, focus.y - 3, focus.width + 6, 2), accent);
                    Fill(new Rect(focus.x - 3, focus.yMax + 1, focus.width + 6, 2), accent);
                    Fill(new Rect(focus.x - 3, focus.y - 1, 2, focus.height + 2), accent);
                    Fill(new Rect(focus.xMax + 1, focus.y - 1, 2, focus.height + 2), accent);
                }
                GUI.Label(new Rect(24, 937, width - 48, 26), Status, muted);
                if (confirmDiscard) { GUI.enabled = true; DrawConfirmation(width); }
                textInputFocused = GUI.GetNameOfFocusedControl().StartsWith("studio_text_", StringComparison.Ordinal);
                if (pointerReleased) { gesture = false; dragMode = 0; }
            }
            finally { GUI.enabled = true; GUI.matrix = matrix; GUI.color = color; GUI.backgroundColor = background; }
        }
        private static float tutorialHeight;
        private static void DrawLibrary(Rect rect)
        {
            Fill(rect, Panel); GUI.Label(new Rect(rect.x + 16, rect.y + 12, 135, 24), "ANIMATIONS", text);
            if (Button(new Rect(rect.xMax - 108, rect.y + 9, 96, 28), tutorialStep < 0 ? "Tutorial" : "Hide tutorial", tutorialStep >= 0))
                tutorialStep = tutorialStep < 0 ? 0 : -1;
            tutorialHeight = tutorialStep >= 0
                ? Mathf.Max(158f, 89f + tutorialBody.CalcHeight(new GUIContent(tutorial[tutorialStep].Instruction), rect.width - 44)) : 0f;
            if (tutorialStep >= 0) DrawTutorial(new Rect(rect.x + 12, rect.y + 45, rect.width - 24, tutorialHeight - 8));
            float listY = rect.y + tutorialHeight;
            if (Button(new Rect(rect.x + 12, listY + 45, 124, 31), "Game tricks", libraryTab == 0)) { libraryTab = 0; libraryScroll = Vector2.zero; }
            if (Button(new Rect(rect.x + 144, listY + 45, 124, 31), "My variations", libraryTab == 1)) { libraryTab = 1; libraryScroll = Vector2.zero; }
            GUI.SetNextControlName("studio_text_search");
            search = GUI.TextField(new Rect(rect.x + 12, listY + 88, 256, 31), search, field);
            var entries = libraryTab == 0 ? Sources.Where(s => s.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).Select(s => (Key: s.Key, s.Name, saved: (StudioVariation)null)).ToArray() :
                Library.Variations.Where(v => v.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(v => v.Name).Select(v => (Key: v.TrickKey, v.Name, saved: v)).ToArray();
            Rect scroll = new(rect.x + 8, listY + 132, rect.width - 16, rect.height - 286 - tutorialHeight);
            libraryScroll = GUI.BeginScrollView(scroll, libraryScroll, new Rect(0, 0, scroll.width - 18, entries.Length * 52));
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i]; bool selected = entry.saved != null ? Working?.Id == entry.saved.Id : Source?.Key == entry.Key && libraryTab == 0;
                if (Button(new Rect(0, i * 52, scroll.width - 21, 46), entry.Name, selected))
                {
                    GUI.FocusControl(""); RequestAction(() => { if (entry.saved == null) SelectSource(entry.Key); else OpenVariation(entry.saved); });
                }
            }
            GUI.EndScrollView();
            string applied = Source == null ? null : Library.Active(Source.Key)?.Name;
            GUI.Label(new Rect(rect.x + 16, rect.yMax - 144, 246, 42), applied == null ? "In game: original animation" : "In game: " + applied, muted);
            if (Button(new Rect(rect.x + 12, rect.yMax - 94, 256, 32), "Save as a new variation")) SaveCopy();
            if (Button(new Rect(rect.x + 12, rect.yMax - 48, 256, 32), "Use original")) UseOriginal();
        }
        private static void DrawTutorial(Rect rect)
        {
            var step = tutorial[tutorialStep];
            Fill(rect, Ink);
            GUI.Label(new Rect(rect.x + 10, rect.y + 6, rect.width - 20, 25), step.Title, text);
            GUI.Label(new Rect(rect.x + 10, rect.y + 34, rect.width - 20, rect.height - 78), step.Instruction, tutorialBody);
            float y = rect.yMax - 37;
            GUI.Label(new Rect(rect.x + 10, y, 54, 27), $"{tutorialStep + 1} of {tutorial.Length}", small);
            if (tutorialStep > 0 && Button(new Rect(rect.xMax - 158, y, 68, 27), "Back")) tutorialStep--;
            bool last = tutorialStep == tutorial.Length - 1;
            if (Button(new Rect(rect.xMax - 82, y, 72, 27), last ? "Done" : "Next"))
                tutorialStep = last ? -1 : tutorialStep + 1;
        }
        private static void DrawViewport(Rect rect, float scale)
        {
            Fill(rect, new Color(.07f, .085f, .11f));
            if (Stage?.Image != null)
            {
                if (Event.current.type == EventType.Repaint) Stage.Resize(Mathf.RoundToInt(rect.width * scale), Mathf.RoundToInt(rect.height * scale));
                GUI.DrawTexture(rect, Stage.Image, ScaleMode.StretchToFill, false);
            }
            if (Source == null) return;
            GUI.Label(new Rect(rect.x + 18, rect.y + 12, rect.width - 36, 25), Source.Name, text);
            GUI.Label(new Rect(rect.x + 18, rect.y + 36, rect.width - 36, 24), Phases[Phase] + "  /  " + (Time * Duration).ToString("0.00") + " s", muted);
            GUI.Label(new Rect(rect.x + 18, rect.y + 62, rect.width - 36, 20), "Rider: " + (Source.Clip(Phase, false)?.name ?? "No clip"), small);
            GUI.Label(new Rect(rect.x + 18, rect.y + 84, rect.width - 36, 20), "Bike: " + (Source.Clip(Phase, true)?.name ?? "No clip"), small);
            if (Button(new Rect(rect.xMax - 155, rect.y + 12, 140, 28), "Compare last ride", compareLastRide))
                compareLastRide = !compareLastRide;
            if (compareLastRide && Stage?.Camera != null && Event.current.type == EventType.Repaint)
                DrawRideComparison(rect);
            GUI.Label(new Rect(rect.x + 18, rect.yMax - 31, rect.width - 36, 22), "Drag rotation rings · Right drag to orbit · Scroll to zoom · Ctrl+C copy pose · Ctrl+V paste", muted);
            if (Stage?.Camera == null || confirmDiscard) return;
            for (int i = 0; i < 4; i++)
            {
                var end = Stage.Target(StudioTargets.Effectors[i]); if (end == null) continue;
                var p = Stage.Camera.WorldToViewportPoint(end.position); if (p.z <= 0) continue;
                var icon = new Rect(rect.x + p.x * rect.width + 13, rect.y + (1 - p.y) * rect.height - 24, 40, 24);
                if (!rect.Contains(icon.center)) continue;
                if (Working.RagdollStrength(Phase, i, Time) > .0001f)
                {
                    GUI.Label(new Rect(icon.x, icon.y, 66, 24), "Ragdoll", small);
                    continue;
                }
                var mode = Working.Contact(Phase, i, Time); ContactIcon(icon, mode, Stage.ContactWeights[i]);
                if (Stage.ContactWeights[i] > .95f && Stage.ContactGaps[i] > .025f) GUI.Label(new Rect(icon.x + 25, icon.y + 8, 12, 18), "!", small);
                if (GUI.Button(icon, "", GUIStyle.none))
                { SetContact(i, (StudioContactMode)(((int)mode + 1) % 3)); SelectTarget(StudioTargets.Effectors[i]); }
            }
            DrawRotationGizmo(rect);
            foreach (string target in StudioTargets.Rider.Concat(StudioTargets.Bike))
            {
                if ((targetTab == 0) != !target.StartsWith("Bike:", StringComparison.Ordinal)) continue;
                var node = Stage.Target(target); if (node == null) continue;
                Vector3 p = Stage.Camera.WorldToViewportPoint(node.position); if (p.z <= 0) continue;
                Vector2 point = new(rect.x + p.x * rect.width, rect.y + (1 - p.y) * rect.height);
                if (!rect.Contains(point)) continue;
                float size = SelectedTarget == target ? 10 : 6;
                Fill(new Rect(point.x - size / 2, point.y - size / 2, size, size), SelectedTarget == target ? Color.white : Blue);
                if (SelectedTarget == target) GUI.Label(new Rect(point.x + 12, point.y - 12, 170, 24), NiceTarget(target), small);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && Vector2.Distance(Event.current.mousePosition, point) < 13)
                {
                    SelectTarget(target); Event.current.Use(); break;
                }
            }
            var e = Event.current;
            if (rect.Contains(e.mousePosition))
            {
                if (e.type == EventType.ScrollWheel) { Stage.Distance = Mathf.Clamp(Stage.Distance + e.delta.y * .15f, 1.2f, 8); Stage.Orbit(); e.Use(); }
                if (e.type == EventType.MouseDown && e.button == 1 && dragMode == 0) { dragMode = 2; e.Use(); }
            }
            if (e.type == EventType.MouseDrag && dragMode == 2)
            {
                Stage.Yaw -= e.delta.x * .45f; Stage.Pitch = Mathf.Clamp(Stage.Pitch + e.delta.y * .4f, -35, 65); Stage.Orbit();
                e.Use();
            }
        }
        // Recorded bodies are drawn over the authored rig in the same bike space.
        // Some equipped rigs omit intermediate bodies such as the neck or shoulders.
        private static readonly string[][] rideChains =
        {
            new[] { "Hips", "Spine", "Chest", "Neck", "Head" },
            new[] { "Chest", "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand" },
            new[] { "Chest", "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand" },
            new[] { "Hips", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes" },
            new[] { "Hips", "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes" }
        };
        private static readonly Color rideRiderColor = new(.34f, 1f, .85f);
        private static readonly Color rideBikeColor = new(1f, .74f, .32f);
        private static Vector2[] rideScreen;
        private static bool[] rideVisible;
        private static void DrawRideComparison(Rect rect)
        {
            var bikeFrame = Stage.ComparisonFrame;
            string caption;
            if (Working == null || !StudioRideComparison.HasTake(Working.Id))
                caption = "Ride this applied variation to record a comparison.";
            else if (bikeFrame == null)
                caption = "The equipped bike has no matching chassis frame.";
            else if (!StudioRideComparison.TrySample(Working.Id, Phase, Time, false, out var sample))
                caption = "No ride sample at this point in " + Phases[Phase] + ".";
            else
            {
                var targets = StudioRideComparison.Targets;
                rideScreen ??= new Vector2[targets.Length];
                rideVisible ??= new bool[targets.Length];
                caption = "Last ride   ·   Mint: rider   ·   Gold: bike";
                for (int i = 0; i < targets.Length; i++)
                {
                    rideVisible[i] = false;
                    if (!sample.Valid[i]) continue;
                    var point = StudioRideComparison.Project(sample, i, bikeFrame);
                    rideScreen[i] = GizmoScreen(rect, point, out rideVisible[i]);
                    if (targets[i] == SelectedTarget && Stage.ComparisonPoint(SelectedTarget) is { } joint)
                    {
                        caption += $"   ·   {NiceTarget(SelectedTarget).Trim()} difference {100f * Vector3.Distance(joint.position, point):0.0} cm";
                        var authored = GizmoScreen(rect, joint.position, out bool onScreen);
                        if (onScreen && rideVisible[i]) GizmoLine(authored, rideScreen[i], Color.white, 1.5f);
                    }
                }
                foreach (var chain in rideChains)
                {
                    int last = -1;
                    foreach (var name in chain)
                    {
                        int index = Array.IndexOf(targets, name);
                        if (index < 0 || !sample.Valid[index]) continue;
                        if (last >= 0 && rideVisible[last] && rideVisible[index])
                            GizmoLine(rideScreen[last], rideScreen[index], rideRiderColor, 2f);
                        last = index;
                    }
                }
                for (int i = 0; i < targets.Length; i++)
                    if (rideVisible[i])
                        Fill(new Rect(rideScreen[i].x - 3f, rideScreen[i].y - 3f, 6f, 6f),
                            Array.IndexOf(StudioTargets.Rider, targets[i]) < 0 ? rideBikeColor : rideRiderColor);
            }
            var legend = new Rect(rect.x + 10, rect.yMax - 62, Mathf.Min(rect.width - 20, small.CalcSize(new GUIContent(caption)).x + 18), 24);
            Fill(legend, Ink);
            GUI.Label(new Rect(legend.x + 8, legend.y, legend.width - 8, legend.height), caption, small);
        }
        private static string NiceTarget(string target) => target.Replace("Bike:", "").Replace("Upper", " upper ").Replace("Lower", " lower ").Replace("Left", "Left ").Replace("Right", "Right ");
        private static void SelectTarget(string target)
        {
            if (draftChanged) { Status = "Set a key or discard your unkeyed pose first."; return; }
            if (SelectedTarget != target) inspectReleasedContact = false;
            SelectedTarget = target; targetTab = target.StartsWith("Bike:", StringComparison.Ordinal) ? 1 : 0;
            SyncDraft(); GUI.FocusControl("");
        }
        private static void SelectTargetGroup(int tab)
        {
            if (draftChanged) { Status = "Set a key or discard your unkeyed pose first."; return; }
            targetTab = tab; targetScroll = Vector2.zero;
            if ((tab == 1) != SelectedTarget.StartsWith("Bike:", StringComparison.Ordinal))
                SelectTarget(tab == 1 ? StudioTargets.Bike[0] : StudioTargets.Rider[0]);
        }
        private static void DrawInspector(Rect rect)
        {
            Fill(rect, Panel); GUI.Label(new Rect(rect.x + 16, rect.y + 12, 240, 24), "JOINTS", text);
            if (Button(new Rect(rect.x + 12, rect.y + 45, 124, 30), "Rider", targetTab == 0)) SelectTargetGroup(0);
            if (Button(new Rect(rect.x + 144, rect.y + 45, 124, 30), "Bike", targetTab == 1)) SelectTargetGroup(1);
            var targets = targetTab == 0 ? StudioTargets.Rider : StudioTargets.Bike;
            targetScroll = GUI.BeginScrollView(new Rect(rect.x + 12, rect.y + 85, 256, 125), targetScroll, new Rect(0, 0, 234, targets.Length * 30));
            for (int i = 0; i < targets.Length; i++) if (Button(new Rect(0, i * 30, 232, 27), NiceTarget(targets[i]), targets[i] == SelectedTarget)) SelectTarget(targets[i]);
            GUI.EndScrollView();
            GUI.Label(new Rect(rect.x + 16, rect.y + 222, 148, 24), NiceTarget(SelectedTarget), text);
            int branchLimb = StudioTargets.BranchLimb(SelectedTarget);
            string root = Working?.RagdollRoot(Phase, branchLimb);
            bool released = StudioTargets.InBranch(root, SelectedTarget);
            int limb = Array.IndexOf(StudioTargets.Effectors, SelectedTarget);
            if (Working != null && branchLimb >= 0)
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && !draftChanged && (!released || root == SelectedTarget);
                if (Button(new Rect(rect.x + 161, rect.y + 218, 106, 29), "Ragdoll", released))
                {
                    if (LateNativeHooks.EnsureRagdollMotors())
                    {
                        Remember();
                        Working.SetRagdollBranch(Phase, SelectedTarget, !released);
                        playing = false;
                        dirty = true;
                        Status = NiceTarget(SelectedTarget) + " and its children " +
                            (released ? "follow animation in " : "use riding physics in ") + Phases[Phase] + ".";
                    }
                    else Status = "Ragdoll controls are unavailable on this game build.";
                }
                GUI.enabled = enabled;
            }
            GUI.Label(new Rect(rect.x + 16, rect.y + 248, 244, 20), "ROTATION OFFSET", muted);
            Axis(rect.x + 16, rect.y + 274, 0, "X", -180, 180); Axis(rect.x + 16, rect.y + 308, 1, "Y", -180, 180); Axis(rect.x + 16, rect.y + 342, 2, "Z", -180, 180);
            if (released && limb >= 0 && Button(new Rect(rect.x + 165, rect.y + 376, 102, 25),
                inspectReleasedContact ? "Show strength" : "Show contact"))
                inspectReleasedContact = !inspectReleasedContact;
            if (SelectedTarget == "Hips" || SelectedTarget.StartsWith("Bike:", StringComparison.Ordinal))
            {
                GUI.Label(new Rect(rect.x + 16, rect.y + 379, 244, 20), "POSITION OFFSET · METRES", muted);
                Axis(rect.x + 16, rect.y + 405, 3, "X", -.5f, .5f); Axis(rect.x + 16, rect.y + 439, 4, "Y", -.5f, .5f); Axis(rect.x + 16, rect.y + 473, 5, "Z", -.5f, .5f);
            }
            else if (released && (limb < 0 || !inspectReleasedContact))
                DrawRagdollStrength(rect, root, branchLimb);
            else if (limb >= 0)
            {
                GUI.Label(new Rect(rect.x + 16, rect.y + 379, 244, 22), "BIKE CONTACT", muted);
                var contact = Working.ContactKeyAt(Phase, limb, Time);
                var mode = contact?.Mode ?? StudioContactMode.Auto;
                for (int c = 0; c < 3; c++) if (Button(new Rect(rect.x + 12 + c * 86, rect.y + 407, 82, 30), c == 0 ? "Inherited" : ((StudioContactMode)c).ToString(), (int)mode == c)) SetContact(limb, (StudioContactMode)c);
                int currentId = contact != null && (contact.HasAnchor || contact.UseBikeTarget) ? contact.TargetId : Stage.SampledContactTarget(limb);
                bool enabled = GUI.enabled;
                for (int id = 0; id < 4; id++)
                {
                    string label = StudioTargets.ContactTargetName(limb, id);
                    if (label == null) break;
                    GUI.enabled = enabled && !draftChanged && Stage.HasContactTarget(limb, id);
                    if (Button(new Rect(rect.x + 12 + id % 2 * 129, rect.y + 444 + id / 2 * 28, 124, 24), label,
                        contact?.UseBikeTarget == true && contact.TargetId == id))
                        SetBikeContactTarget(limb, id);
                }
                GUI.enabled = enabled;
                string target = StudioTargets.ContactTargetName(limb, currentId) ?? "Game target";
                string contactStatus = mode == StudioContactMode.Free ? "Free at this frame" :
                    Stage.ContactWeights[limb] > .95f && Stage.ContactGaps[limb] > .025f ? target + " is out of reach" :
                    mode == StudioContactMode.Auto ? "Game target: " + target : "Locked to " + target;
                if (released && Working.RagdollStrength(Phase, limb, Time) > .0001f)
                    contactStatus = "Contact resumes at 0% ragdoll.";
                GUI.Label(new Rect(rect.x + 16, rect.y + 498, 244, 24), contactStatus, muted);
            }
            else GUI.Label(new Rect(rect.x + 16, rect.y + 390, 242, 72), "Rotate each joint to pose the limb. Hips and bike joints also support movement.", muted);
            if (Button(new Rect(rect.x + 12, rect.yMax - 46, 120, 32), "Set key  K", true)) KeyPose();
            if (Button(new Rect(rect.x + 140, rect.yMax - 46, 128, 32), "Reset pose")) { ChangePose(default); SyncFields(); }
        }
        private static void DrawRagdollStrength(Rect rect, string root, int limb)
        {
            float strength = Working.RagdollStrength(Phase, limb, Time);
            var previous = Working.RagdollKeyAt(Phase, limb, Time);
            bool keyed = previous != null && Mathf.Abs(previous.Time - Time) < .00001f;
            GUI.Label(new Rect(rect.x + 16, rect.y + 379, 149, 22),
                $"RAGDOLL STRENGTH   {strength:P0}", muted);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !draftChanged;
            float next = GUI.HorizontalSlider(new Rect(rect.x + 16, rect.y + 410, 248, 20), strength, 0f, 1f);
            if (Mathf.Abs(next - strength) > .0001f)
            {
                if (!gesture) { Remember(); gesture = true; }
                Working.SetRagdollKey(Phase, root, Time, next);
                dirty = true; playing = false;
            }
            if (Button(new Rect(rect.x + 12, rect.y + 438, 124, 27), "Key strength"))
            {
                Remember(); Working.SetRagdollKey(Phase, root, Time, strength);
                dirty = true; playing = false;
            }
            GUI.enabled &= keyed;
            if (Button(new Rect(rect.x + 144, rect.y + 438, 124, 27), "Remove key"))
            {
                Remember(); Working.RemoveRagdollKey(Phase, limb, Time);
                dirty = true; playing = false;
            }
            GUI.enabled = enabled;
            GUI.Label(new Rect(rect.x + 16, rect.y + 470, 248, 50),
                NiceTarget(root) + " and its children. At 0% they follow the pose. At 100% they swing within the joint limits.", muted);
        }
        private static void SyncFields()
        {
            float[] values = { draft.Rotation.X, draft.Rotation.Y, draft.Rotation.Z, draft.Position.X, draft.Position.Y, draft.Position.Z };
            for (int i = 0; i < 6; i++) fieldText[i] = values[i].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
        private static void Axis(float x, float y, int axis, string label, float min, float max)
        {
            float[] values = { draft.Rotation.X, draft.Rotation.Y, draft.Rotation.Z, draft.Position.X, draft.Position.Y, draft.Position.Z };
            GUI.Label(new Rect(x, y, 18, 26), label, muted);
            bool changed = GUI.changed; GUI.changed = false;
            float slider = GUI.HorizontalSlider(new Rect(x + 25, y + 8, 134, 18), Mathf.Clamp(values[axis], min, max), min, max);
            bool moved = GUI.changed; GUI.changed |= changed;
            float value = moved ? slider : values[axis];
            GUI.SetNextControlName("studio_text_axis_" + axis);
            string next = GUI.TextField(new Rect(x + 168, y, 76, 27), fieldText[axis] ?? "0", field);
            if (next != fieldText[axis])
            { fieldText[axis] = next; if (!float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value)) return; value = Mathf.Clamp(value, min, max); }
            if (Mathf.Abs(value - values[axis]) < .00001f) return;
            values[axis] = value;
            ChangePose(new StudioPose(new StudioVector(values[0], values[1], values[2]), new StudioVector(values[3], values[4], values[5])));
            fieldText[axis] = value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
        private static void DrawTimeline(Rect rect)
        {
            Fill(rect, Panel);
            if (Source == null || sequence == null || sequence.Total <= 0f) return;
            if (Button(new Rect(rect.x + 12, rect.y + 12, 64, 30), playing ? "Pause" : "Play", playing))
                TogglePreview();
            for (int p = 0; p < 4; p++)
            {
                GUI.enabled = !confirmDiscard && !draftChanged && sequence.Length(p) > 0f;
                if (Button(new Rect(rect.x + 88 + p * 75, rect.y + 12, 68, 30), Phases[p], Phase == p))
                { playing = false; Phase = p; Time = 0; SyncDraft(); }
            }
            GUI.enabled = !confirmDiscard && !draftChanged;
            if (Button(new Rect(rect.x + 392, rect.y + 12, 94, 30), "Full trick", fullTrick))
            { fullTrick = !fullTrick; playing = false; }
            GUI.enabled = !confirmDiscard;
            autoKey = GUI.Toggle(new Rect(rect.x + 502, rect.y + 17, 94, 24), autoKey, "Auto key");
            previewSpeed = GUI.HorizontalSlider(new Rect(rect.x + 598, rect.y + 22, 74, 15), previewSpeed, .1f, 2f);
            GUI.Label(new Rect(rect.x + 680, rect.y + 14, 68, 28), previewSpeed.ToString("0.0") + "x", muted);
            if (!fullTrick && Button(new Rect(rect.xMax - 110, rect.y + 12, 96, 30), "Delete key")) DeleteKey();
            float start = rect.x + 106, width = rect.width - 131;
            GUI.Label(new Rect(rect.x + 13, rect.y + 69, 65, 22), "Rider", muted); GUI.Label(new Rect(rect.x + 13, rect.y + 94, 65, 22), "Bike", muted);
            if (fullTrick) DrawPhaseStrip(rect, start, width);
            else for (int i = 0; i <= 10; i++)
            {
                float px = start + i * width / 10;
                Fill(new Rect(px, rect.y + 62, 1, 152), Line);
                GUI.Label(new Rect(px - 10, rect.y + 43, 60, 18), (i * Duration / 10).ToString("0.00"), small);
            }
            Fill(new Rect(start, rect.y + 79, width, 1), Line); Fill(new Rect(start, rect.y + 104, width, 1), Line);
            for (int limb = 0; limb < StudioTargets.Effectors.Length; limb++) DrawContactTrack(rect, start, width, limb);
            if (Working != null)
                foreach (var key in Working.Keys.Where(k => (k.Phase == Phase || (fullTrick && sequence.Length(k.Phase) > 0f)) && (!selectedKeysOnly || k.Target == SelectedTarget)))
                {
                    float px = start + TimelinePosition(key.Phase, key.Time) * width, py = rect.y + (key.Target.StartsWith("Bike:", StringComparison.Ordinal) ? 104 : 79);
                    var diamond = new Rect(px - 6, py - 7, 12, 14); Fill(diamond, key.Target == SelectedTarget ? Color.white : Blue);
                    if (!confirmDiscard && !draftChanged && Event.current.type == EventType.MouseDown && diamond.Contains(Event.current.mousePosition))
                    { Remember(); playing = false; Phase = key.Phase; SelectTarget(key.Target); Time = key.Time; SyncDraft(); keyFrom = key.Time; keyTarget = key.Target; dragMode = 3; Event.current.Use(); break; }
                }
            if (Working != null)
                foreach (var key in Working.Contacts.Where(k => k.Phase == Phase || (fullTrick && sequence.Length(k.Phase) > 0f)))
                {
                    var mark = new Rect(start + TimelinePosition(key.Phase, key.Time) * width - 5, ContactTrackY(rect, key.Limb) - 7, 10, 12);
                    Fill(mark, key.Mode == StudioContactMode.Free ? new Color(1, .65f, .35f) : Blue);
                    if (!confirmDiscard && !draftChanged && Event.current.type == EventType.MouseDown && mark.Contains(Event.current.mousePosition))
                    { Remember(); playing = false; Phase = key.Phase; SelectTarget(StudioTargets.Effectors[key.Limb]); Time = key.Time; SyncDraft(); keyFrom = key.Time; contactDragLimb = key.Limb; dragMode = 5; Event.current.Use(); break; }
                }
            DrawRagdollKeys(rect, start, width);
            var e = Event.current;
            if (!confirmDiscard && e.type == EventType.MouseDrag && dragMode == 5)
            {
                float next = TimelineDragTime((e.mousePosition.x - start) / width);
                var key = Working.Contacts.FirstOrDefault(k => k.Phase == Phase && k.Limb == contactDragLimb && Mathf.Abs(k.Time - keyFrom) < .00001f);
                if (key != null && !Working.Contacts.Any(k => k != key && k.Phase == Phase && k.Limb == key.Limb && Mathf.Abs(k.Time - next) < .00001f))
                { key.Time = keyFrom = Time = next; dirty = true; SyncDraft(); } e.Use();
            }
            if (!confirmDiscard && e.type == EventType.MouseDrag && dragMode == 3)
            {
                float next = TimelineDragTime((e.mousePosition.x - start) / width);
                if (Working.MoveKey(Phase, keyTarget, keyFrom, next)) { keyFrom = Time = next; dirty = true; SyncDraft(); } e.Use();
            }
            if (!confirmDiscard && e.type == EventType.MouseDown && new Rect(start, rect.y + 44, width, 170).Contains(e.mousePosition))
            {
                playing = false;
                SeekTimeline((e.mousePosition.x - start) / width);
                for (int limb = 0; limb < StudioTargets.Effectors.Length; limb++)
                    if (Mathf.Abs(e.mousePosition.y - ContactTrackY(rect, limb)) <= 11f) SelectTarget(StudioTargets.Effectors[limb]);
                dragMode = 4;
                e.Use();
            }
            if (!confirmDiscard && e.type == EventType.MouseDrag && dragMode == 4) { SeekTimeline((e.mousePosition.x - start) / width); e.Use(); }
            Fill(new Rect(start + TimelinePosition(Phase, Time) * width, rect.y + 59, 2, 155), Blue);
            if (draftChanged)
            {
                GUI.Label(new Rect(rect.x + 12, rect.yMax - 33, rect.width - 170, 24), "Unkeyed pose · Set a key to keep it", text);
                if (Button(new Rect(rect.xMax - 145, rect.yMax - 37, 130, 28), "Discard pose")) SyncDraft();
            }
            else if (fullTrick) DrawFullTimelineFooter(rect);
            else
            {
                float y = rect.yMax - 29, x = rect.x + 12;
                if (Button(new Rect(x, y, 76, 24), "< Key")) JumpKey(-1);
                if (Button(new Rect(x + 82, y, 76, 24), "Key >")) JumpKey(1);
                if (Button(new Rect(x + 168, y, 38, 24), "< F")) StepFrame(-1);
                if (Button(new Rect(x + 212, y, 38, 24), "F >")) StepFrame(1);
                if (Button(new Rect(x + 260, y, 52, 24), "Start")) { playing = false; Seek(0); }
                if (Button(new Rect(x + 318, y, 52, 24), "End")) { playing = false; Seek(1); }
                if (Button(new Rect(x + 382, y, 120, 24), selectedKeysOnly ? "Selected joint" : "All keys")) selectedKeysOnly = !selectedKeysOnly;
                float frameLabelWidth = rect.width - 696;
                if (frameLabelWidth > 100)
                {
                    string frameLabel = "Frame " + Mathf.RoundToInt(Time * Duration * FrameRate) + " / " + Mathf.RoundToInt(Duration * FrameRate);
                    if (frameLabelWidth > 430) frameLabel += "  |  Arrows: frame  Ctrl+Arrows: key  Home/End";
                    GUI.Label(new Rect(x + 516, y, frameLabelWidth, 24), frameLabel, muted);
                }
                GUI.enabled = CanCopyEndToExit;
                if (Button(new Rect(rect.xMax - 168, y, 154, 24), "Copy end to Exit")) CopyEndToExit();
                GUI.enabled = !confirmDiscard;
            }
            DrawTimelineTooltip(rect);
        }
        private static float TimelinePosition(int phase, float normalized) => fullTrick ?
            sequence.Position(phase, normalized) : normalized;

        private static float TimelineDragTime(float normalized)
        {
            if (!fullTrick) return Snap(normalized);
            return Snap(sequence.TimeInPhase(Phase, normalized));
        }

        private static float ContactTrackY(Rect rect, int limb) => rect.y + 129f + limb * 24f;

        private static void DrawContactTrack(Rect rect, float start, float width, int limb)
        {
            float y = ContactTrackY(rect, limb);
            bool selected = StudioTargets.BranchLimb(SelectedTarget) == limb;
            var labelRect = new Rect(rect.x + 13, y - 11, 88, 22);
            GUI.Label(labelRect, NiceTarget(StudioTargets.Effectors[limb]), selected ? text : muted);
            Fill(new Rect(start, y, width, 1), Line);
            if (Working == null) return;

            for (int phase = 0; phase < Phases.Length; phase++)
            {
                if ((!fullTrick && phase != Phase) || sequence.Length(phase) <= 0f) continue;
                foreach (var span in Working.ContactSpans(phase, limb))
                    DrawContactSpan(start, width, y, phase, span, selected);
            }

            var e = Event.current;
            if (!confirmDiscard && !draftChanged && e.type == EventType.MouseDown && labelRect.Contains(e.mousePosition))
            {
                playing = false;
                SelectTarget(StudioTargets.Effectors[limb]);
                e.Use();
            }
        }

        private static void DrawContactSpan(float start, float width, float y, int phase, StudioContactSpan contactSpan, bool selected)
        {
            float x = start + TimelinePosition(phase, contactSpan.Start) * width;
            float length = (TimelinePosition(phase, contactSpan.End) - TimelinePosition(phase, contactSpan.Start)) * width;
            if (length < 1f) return;
            var contact = contactSpan.Contact;
            var mode = contact?.Mode ?? StudioContactMode.Auto;
            var color = mode switch
            {
                StudioContactMode.Free => new Color(.35f, .23f, .16f),
                StudioContactMode.Locked => new Color(.13f, .26f, .38f),
                _ => new Color(.15f, .18f, .22f)
            };
            var span = new Rect(x + 1f, y - 9f, Mathf.Max(0f, length - 2f), 16f);
            Fill(span, color);
            if (selected) Fill(new Rect(span.x, span.yMax - 1f, span.width, 1f), Blue);
            string label = contactSpan.Label;
            if (length >= 44f) GUI.Label(new Rect(x + 7f, y - 11f, Mathf.Max(0f, length - 10f), 20f), label, small);
            GUI.Label(span, new GUIContent("", null, label), small);
        }

        private static void DrawRagdollKeys(Rect rect, float start, float width)
        {
            if (Working?.RagdollKeys == null) return;
            foreach (var key in Working.RagdollKeys)
            {
                int limb = StudioTargets.BranchLimb(key.Target);
                if (limb < 0 || (!fullTrick && key.Phase != Phase) || sequence.Length(key.Phase) <= 0f) continue;
                var mark = new Rect(start + TimelinePosition(key.Phase, key.Time) * width - 4f, ContactTrackY(rect, limb) + 8f, 8f, 5f);
                Fill(mark, new Color(1f, .8f, .3f));
                var hit = new Rect(mark.x - 2f, mark.y - 2f, mark.width + 4f, mark.height + 4f);
                GUI.Label(hit, new GUIContent("", null, NiceTarget(key.Target) + " ragdoll strength " + (key.Strength * 100f).ToString("0") + "%"), small);
                var e = Event.current;
                if (!confirmDiscard && !draftChanged && e.type == EventType.MouseDown && hit.Contains(e.mousePosition))
                {
                    playing = false;
                    Phase = key.Phase;
                    Time = key.Time;
                    SelectTarget(key.Target);
                    SyncDraft();
                    e.Use();
                    break;
                }
            }
        }

        private static void DrawTimelineTooltip(Rect rect)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(GUI.tooltip) || !rect.Contains(Event.current.mousePosition)) return;
            var content = new GUIContent(GUI.tooltip);
            float width = Mathf.Min(420f, small.CalcSize(content).x + 20f);
            float x = Mathf.Clamp(Event.current.mousePosition.x + 12f, rect.x + 8f, rect.xMax - width - 8f);
            float y = Event.current.mousePosition.y - 34f;
            var box = new Rect(x, Mathf.Max(rect.y + 43f, y), width, 27f);
            Fill(box, Ink);
            Fill(new Rect(box.x, box.yMax - 1f, box.width, 1f), Blue);
            GUI.Label(new Rect(box.x + 10f, box.y + 3f, box.width - 20f, 21f), content, small);
        }

        private static void SeekTimeline(float normalized)
        {
            if (fullTrick) SeekFull(normalized * sequence.Total, true);
            else Seek(normalized);
        }

        private static void DrawPhaseStrip(Rect rect, float start, float width)
        {
            for (int phase = 0; phase < Phases.Length; phase++)
            {
                if (sequence.Length(phase) <= 0f) continue;
                float x = start + TimelinePosition(phase, 0f) * width;
                float length = sequence.Length(phase) / sequence.Total * width;
                Fill(new Rect(x, rect.y + 46, length, 20), Phase == phase ? new Color(.18f, .32f, .50f) : Line);
                Fill(new Rect(x, rect.y + 46, 1, 168), new Color(.31f, .36f, .45f));
                var blend = Working?.BlendInto(phase);
                if (blend != null) Fill(new Rect(x, rect.y + 64, length * blend.Duration, 3), new Color(.45f, .80f, .71f));
                if (length >= 38f) GUI.Label(new Rect(x + 4, rect.y + 46, length - 4, 19), Phases[phase], small);
            }
        }

        private static void DrawFullTimelineFooter(Rect rect)
        {
            float y = rect.yMax - 29, x = rect.x + 12;
            if (Button(new Rect(x, y, 54, 24), "Start")) SeekEnd(false);
            if (Button(new Rect(x + 60, y, 54, 24), "End")) SeekEnd(true);
            if (Button(new Rect(x + 122, y, 120, 24), selectedKeysOnly ? "Selected joint" : "All keys")) selectedKeysOnly = !selectedKeysOnly;
            GUI.Label(new Rect(x + 254, y, 124, 24), $"{FullTime:0.00} / {sequence.Total:0.00} s", muted);
            if (!CanBlendIntoPhase) return;

            var blend = Working.BlendInto(Phase);
            float maximum = Mathf.Min(.5f, Duration);
            float minimum = Mathf.Min(.02f, maximum);
            if (blendSliderPhase != Phase)
            {
                blendSliderPhase = Phase;
                blendSeconds = blend == null ? .12f : blend.Duration * Duration;
            }
            float seconds = Mathf.Clamp(blendSeconds, minimum, maximum);
            float blendControls = rect.xMax - 404;
            if (maximum > minimum)
            {
                float next = GUI.HorizontalSlider(new Rect(blendControls, y + 7, 84, 15), seconds, minimum, maximum);
                if (Mathf.Abs(next - seconds) > .00001f) blendSeconds = next;
            }
            GUI.Label(new Rect(blendControls + 92, y, 60, 24), $"{seconds:0.00} s", muted);
            if (Button(new Rect(blendControls + 146, y, 146, 24), blend == null ? "Blend into " + Phases[Phase] : "Rebuild blend", blend != null)) SetPhaseBlend(false);
            if (blend != null && Button(new Rect(blendControls + 298, y, 92, 24), "Remove blend")) SetPhaseBlend(true);
        }
        private static void DrawConfirmation(float width)
        {
            Fill(new Rect(0, 0, width, 975), new Color(0, 0, 0, .75f));
            Rect box = new(width / 2 - 265, 330, 530, 200); Fill(box, Panel);
            GUI.Label(new Rect(box.x + 24, box.y + 20, 480, 35), "Keep your changes?", title);
            GUI.Label(new Rect(box.x + 24, box.y + 65, 480, 45), "Save this variation before leaving. Applying it in game is a separate step.", muted);
            if (Button(new Rect(box.x + 24, box.y + 135, 145, 38), "Save", true))
            { if (Save()) { var action = pendingAction; confirmDiscard = false; pendingAction = null; action?.Invoke(); } }
            if (Button(new Rect(box.x + 185, box.y + 135, 145, 38), "Discard changes"))
            { dirty = draftChanged = false; var action = pendingAction; confirmDiscard = false; pendingAction = null; action?.Invoke(); }
            if (Button(new Rect(box.x + 346, box.y + 135, 160, 38), "Keep editing")) { confirmDiscard = false; pendingAction = null; }
        }
    }
}
