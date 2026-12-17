using System;
using System.Linq;
using rowemod.Mods;

internal static class ContactTimelineChecks
{
    private static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;

    internal static void Run(Action<bool, string> check)
    {
        var variation = new StudioVariation();
        variation.SetContact(2, 0, .75f, StudioContactMode.Free);
        variation.SetContact(2, 0, .25f, StudioContactMode.Locked);
        var grip = variation.ContactKeyAt(2, 0, .5f);
        grip.UseBikeTarget = true;
        grip.TargetId = 0;
        variation.SetContact(2, 0, 1f, StudioContactMode.Auto);
        variation.SetContact(1, 0, 0f, StudioContactMode.Free);
        variation.SetContact(3, 0, .5f, StudioContactMode.Locked);
        var seat = variation.ContactKeyAt(3, 0, .5f);
        seat.HasAnchor = true;
        seat.TargetId = 1;

        var spans = variation.ContactSpans(2, 0).ToArray();
        check(spans.Length == 3 && spans[0].Start == 0f && spans[0].End == .25f && spans[0].Contact == null,
            "contact spans show an inherited lead-in before the first key");
        check(spans[1].Start == .25f && spans[1].End == .75f && spans[1].Contact == grip &&
            spans[2].Start == .75f && spans[2].End == 1f && spans[2].Label == "Free",
            "contact spans sort keys and end each state at the next key without adding an empty final span");
        check(spans[0].Label == "Inherited" && spans[1].Label == "Locked · Left grip",
            "span labels identify inherited contact and the selected hand grip");
        check(variation.ContactSpans(3, 0).First().Label == "Inherited" &&
            variation.ContactSpans(3, 0).Last().Label == "Locked · Seat",
            "Exit starts inherited and labels its own captured seat anchor");
        check(variation.ContactSpans(2, 1).Single().Label == "Inherited",
            "a hand contact cannot create spans on the opposite hand lane");

        variation.SetContact(2, 2, 0f, StudioContactMode.Locked);
        variation.ContactKeyAt(2, 2, 0f).UseBikeTarget = true;
        variation.SetContact(2, 3, 0f, StudioContactMode.Locked);
        variation.ContactKeyAt(2, 3, 0f).UseBikeTarget = true;
        check(variation.ContactSpans(2, 2).Single().Label == "Locked · Left pedal" &&
            variation.ContactSpans(2, 3).Single().Label == "Locked · Right pedal",
            "foot contact spans use the matching left and right pedal names");
        check(variation.ContactSpans(2, 2).Single().Start == 0f && variation.ContactSpans(2, 2).Single().End == 1f,
            "a contact key at the phase start fills the lane without an inherited sliver");

        var sequence = new StudioSequence(new[] { .8f, 0f, .2f, .5f });
        var visible = Enumerable.Range(0, 4).Where(phase => sequence.Length(phase) > 0f)
            .SelectMany(phase => variation.ContactSpans(phase, 0).Select(span => new
            {
                Phase = phase,
                Start = sequence.Position(phase, span.Start),
                End = sequence.Position(phase, span.End),
                span.Label
            })).ToArray();
        check(visible.Length == 6 && visible.All(span => span.Phase != 1) && visible[0].Start == 0f && visible[^1].End == 1f,
            "the full contact lane covers the sequence and skips the unavailable Loop");
        check(visible.Zip(visible.Skip(1), (left, right) => Near(left.End, right.Start)).All(contiguous => contiguous),
            "full contact spans remain contiguous across available phase boundaries");
        check(visible.First(span => span.Phase == 3).Label == "Inherited" &&
            Near(visible.First(span => span.Phase == 3).Start, 2f / 3f),
            "the full timeline resets contact at the correct Exit boundary");
        check(Near(sequence.TimeInPhase(2, sequence.Position(2, .5f)), .5f),
            "a full timeline drag maps into the original phase time");
        check(sequence.TimeInPhase(2, sequence.Position(0, .5f)) == 0f &&
            sequence.TimeInPhase(2, sequence.Position(3, .5f)) == 1f,
            "dragging a Tweak key past either edge clamps inside Tweak");
        check(Near(sequence.Position(2, 1f), sequence.Position(3, 0f)) &&
            sequence.TimeInPhase(2, sequence.Position(3, 0f)) == 1f && sequence.TimeInPhase(3, sequence.Position(3, 0f)) == 0f,
            "the shared seam retains the dragged phase endpoint while scrubbing can select the incoming start");
        check(sequence.TimeInPhase(1, .5f) == 0f && sequence.TimeInPhase(2, float.NaN) == 0f,
            "unavailable phases and invalid pointer positions produce finite drag times");
    }
}
