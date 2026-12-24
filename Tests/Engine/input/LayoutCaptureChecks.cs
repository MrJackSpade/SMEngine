using Engine.Input;

namespace Engine.Tests.Input;

/// <summary>
/// Checks that a controller's layout is made from the controls pressed when asked for (#4753), each taken from the
/// button or axis Godot gives for it, and that a controller is read through its layout: what the layout takes reads as
/// the control it is, and what it does not take reads as nothing.
/// </summary>
public sealed class LayoutCaptureChecks
{
    /// <summary>A controller as Godot gives it.</summary>
    private sealed class Pad : IPadState
    {
        /// <summary>The buttons down, by Godot's numbers, which a check sets.</summary>
        public HashSet<int> Pressed { get; } = [];

        /// <summary>Where each axis is, from -1 to 1, by Godot's numbers, which a check sets.</summary>
        public float[] Axes { get; } = new float[ControllerInput.Axes];

        /// <summary>Whether a button is among those down.</summary>
        /// <param name="button">The button's number.</param>
        public bool IsPressed(int button) => Pressed.Contains(button);

        /// <summary>The buttons down that come by the pad's own numbers alone, which a check sets.</summary>
        public HashSet<int> Raw { get; } = [];

        /// <summary>Whether such a button is among those down.</summary>
        /// <param name="button">The button's own number.</param>
        public bool IsRawPressed(int button) => Raw.Contains(button);

        /// <summary>Where an axis is.</summary>
        /// <param name="axis">The axis's number.</param>
        public float Axis(int axis) => Axes[axis];
    }

    /// <summary>Answers the control asked for now by pressing <paramref name="press"/>, then letting it go with <paramref name="release"/>.</summary>
    /// <param name="capture">What asks for the controls.</param>
    /// <param name="press">Presses something of the pad's.</param>
    /// <param name="release">Lets go of it, which must answer nothing.</param>
    /// <param name="what">What was pressed, for a failure's words.</param>
    private static void Answer(LayoutCapture capture, Action press, Action release, string what)
    {
        press();
        Expect.True(capture.Step(), $"{what} answers {capture.Current}");
        release();
        if (!capture.IsDone)
            Expect.True(!capture.Step(), $"letting go of {what} answers nothing");
    }

    /// <summary>
    /// Lets the control asked for now go unanswered until it is left out, <paramref name="waited"/> updates having gone
    /// since it was asked for: one after an answer, whose letting go is the next control's first update.
    /// </summary>
    /// <param name="capture">What asks for the controls.</param>
    /// <param name="waited">How many updates the control has been asked for already.</param>
    private static void Skip(LayoutCapture capture, int waited = 0)
    {
        string? control = capture.Current;
        for (int update = waited + 1; update < LayoutCapture.Wait; update++)
            Expect.True(!capture.Step(), $"{control} waits {update} updates");
        Expect.True(capture.Step(), $"{control} is left out after {LayoutCapture.Wait} updates");
    }

    /// <summary>
    /// The owner's iNNEXT pad (0079:0011) as Godot gives it, by the owner's presses (L as button 10, R as axis 5 from
    /// nothing to one, the bottom and right face buttons as 0 and 1) and Godot's own layout for it ("Retro Controller":
    /// Select 4, Start 6, the left and top face buttons 2 and 3, the D-pad 11 to 14); it has no L2, L3, R2, R3 or sticks.
    /// </summary>
    private static (Pad Pad, LayoutCapture Capture) OwnersPadLaidOut()
    {
        var pad = new Pad();
        var capture = new LayoutCapture(pad, 0.2f);
        Expect.True(!capture.Step(), "the first update notes where the axes rest");

        void Button(int button, string what) => Answer(capture, () => pad.Pressed.Add(button), () => pad.Pressed.Remove(button), what);

        Button(10, "L");
        Skip(capture, 1);
        Skip(capture);
        Answer(capture, () => pad.Axes[5] = 1, () => pad.Axes[5] = 0, "R");
        Skip(capture, 1);
        Skip(capture);
        Button(11, "up");
        Button(12, "down");
        Button(13, "left");
        Button(14, "right");
        for (int stick = 0; stick < 4; stick++)
            Skip(capture, stick == 0 ? 1 : 0);
        Button(6, "Start");
        Button(4, "Select");
        Button(0, "the bottom face button");
        Button(1, "the right face button");
        Button(2, "the left face button");
        Button(3, "the top face button");
        return (pad, capture);
    }

    /// <summary>The layout has a source for each control the pad was pressed for, the button or axis Godot gave, and none for those left out.</summary>
    [Check]
    public void TheOwnersPadIsLaidOutFromWhatGodotGivesForIt()
    {
        (_, LayoutCapture capture) = OwnersPadLaidOut();
        Expect.True(capture.IsDone, "every control has been asked for");
        string made = string.Join(",", capture.Layout.Select(each => $"{each.Key}={each.Value.Input}@{each.Value.Rest}"));
        Expect.Equal(
            "pad:9=pad:10@0,pad:10=axis:5+@0,pad:11=pad:11@0,pad:12=pad:12@0,pad:13=pad:13@0,pad:14=pad:14@0,"
            + "pad:6=pad:6@0,pad:4=pad:4@0,pad:0=pad:0@0,pad:1=pad:1@0,pad:2=pad:2@0,pad:3=pad:3@0",
            made);
    }

    /// <summary>Read through that layout the pad's button 10 is L alone, and its axis 5 pushed past the deadzone is R and no longer a trigger.</summary>
    [Check]
    public void ThroughItsLayoutTheOwnersLIsLAndItsRIsR()
    {
        (Pad pad, LayoutCapture capture) = OwnersPadLaidOut();
        var read = new LaidOutPad(pad, capture.Layout, 0.2f);
        Expect.True(!read.IsPressed(9) && !read.IsPressed(10), "nothing is pressed at rest");

        pad.Pressed.Add(10);
        Expect.True(read.IsPressed(9), "the pad's button 10 is L");
        Expect.True(!read.IsPressed(10), "and not R");
        pad.Pressed.Remove(10);

        pad.Axes[5] = 1;
        Expect.True(read.IsPressed(10), "the pad's axis 5 pushed is R");
        Expect.Equal(0f, read.Axis(5), "and no trigger, which the layout does not take");
        pad.Axes[5] = 0.1f;
        Expect.True(!read.IsPressed(10), "short of the deadzone, R is not pressed");

        pad.Pressed.Add(0);
        Expect.True(read.IsPressed(0), "the bottom face button is still itself");
    }

    /// <summary>A button down as the asking begins answers nothing, held or let go, and answers once it is pressed again.</summary>
    [Check]
    public void WhatIsHeldAsAControlIsAskedForAnswersItOnlyOnceLetGo()
    {
        // The button CONTINUE was chosen by is still held as L1 is asked for.
        var pad = new Pad();
        pad.Pressed.Add(1);
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        Expect.True(!capture.Step(), "the button held is no answer");
        pad.Pressed.Remove(1);
        Expect.True(!capture.Step(), "nor letting it go");
        pad.Pressed.Add(1);
        Expect.True(capture.Step(), "pressed again it answers L1");
        Expect.Equal("pad:1", capture.Layout["pad:9"].Input);
    }

    /// <summary>A stick knocked before, during and after its click answers neither L3 nor the control after it: the click alone answers the one, and a press of its own the next.</summary>
    [Check]
    public void AStickClickedForL3AnswersL3AloneThoughTheStickIsKnocked()
    {
        // #4877: one press of L3 answered several controls in turn, each taking the stick knocked by the click.
        var pad = new Pad();
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        Skip(capture);
        Skip(capture);
        Expect.Equal("pad:7", capture.Current);

        pad.Axes[0] = 0.3f;
        Expect.True(!capture.Step(), "the stick knocked past the deadzone before the click closes answers nothing");
        pad.Pressed.Add(7);
        pad.Axes[1] = 0.25f;
        Expect.True(capture.Step(), "the click answers L3");
        pad.Axes[0] = 0.7f;
        pad.Axes[1] = -0.6f;
        for (int update = 0; update < 10; update++)
            Expect.True(!capture.Step(), $"while the click is held, the stick knocked further answers nothing ({update})");
        pad.Pressed.Remove(7);
        Expect.True(!capture.Step(), "let go, the stick still knocked answers nothing");
        pad.Axes[0] = 0;
        pad.Axes[1] = 0;
        Expect.True(!capture.Step(), "nor the stick come back to rest");
        Expect.Equal("pad:10", capture.Current, "R1 is still asked for");
        Expect.Equal("pad:7=pad:7", string.Join(",", capture.Layout.Select(each => $"{each.Key}={each.Value.Input}")), "L3 alone is taken, from the click");

        pad.Pressed.Add(5);
        Expect.True(capture.Step(), "R1 is answered by its own press");
        Expect.Equal("pad:5", capture.Layout["pad:10"].Input);
    }

    /// <summary>A button Godot's layout for the pad leaves out, as a Vinik's R is, answers R1 and is R through the layout made (#5679).</summary>
    [Check]
    public void AButtonThatComesByItsOwnNumberAloneAnswersAControl()
    {
        var pad = new Pad();
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        for (int control = 0; control < 3; control++)
            Skip(capture);
        Expect.Equal("pad:10", capture.Current);
        Answer(capture, () => pad.Raw.Add(7), () => pad.Raw.Remove(7), "the pad's own button 7");
        Expect.Equal("raw:7", capture.Layout["pad:10"].Input);

        var read = new LaidOutPad(pad, capture.Layout, 0.2f);
        Expect.True(!read.IsPressed(10), "R is not pressed at rest");
        pad.Raw.Add(7);
        Expect.True(read.IsPressed(10), "the pad's own button 7 is R");
        Expect.True(!read.IsPressed(7) && !read.IsRawPressed(7), "and nothing else");
    }

    /// <summary>A trigger that gives a button as well as its axis answers L2 alone, the button clicking after the axis has answered and let go after it (#5679).</summary>
    [Check]
    public void ATriggerThatIsAButtonAsWellAnswersOneControl()
    {
        var pad = new Pad();
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        Skip(capture);
        pad.Axes[4] = 0.6f;
        Expect.True(capture.Step(), "the axis answers L2");
        pad.Axes[4] = 1;
        pad.Raw.Add(6);
        Expect.True(!capture.Step(), "its button clicking answers nothing");
        pad.Axes[4] = 0.1f;
        Expect.True(!capture.Step(), "nor does the button held yet as the axis is let go");
        pad.Axes[4] = 0;
        pad.Raw.Remove(6);
        Expect.True(!capture.Step(), "nor letting it go");
        Expect.Equal("pad:7", capture.Current, "L3 is still asked for");
        Expect.Equal("axis:4=axis:4+", string.Join(",", capture.Layout.Select(each => $"{each.Key}={each.Value.Input}")));
    }

    /// <summary>A stick asked for is answered by no button; the axis pushed under 0 for its right reads right when so pushed, and left the other way.</summary>
    [Check]
    public void AStickIsAnsweredByAnAxisAloneAndReadTheWayItWasPushed()
    {
        var pad = new Pad();
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        for (int control = 0; control < 10; control++)
            Skip(capture);
        Expect.Equal("axis:0", capture.Current);
        pad.Pressed.Add(3);
        Expect.True(!capture.Step(), "a button is no stick");
        pad.Axes[2] = -0.9f;
        Expect.True(capture.Step(), "the axis pushed answers it");
        Expect.Equal("axis:2-", capture.Layout["axis:0"].Input);

        // Pushed its minus way the controller's axis 2 reads as the left stick pushed right.
        var read = new LaidOutPad(pad, capture.Layout, 0.2f);
        Expect.Equal(0.9f, read.Axis(0), "the stick reads right");
        pad.Axes[2] = 0.5f;
        Expect.Equal(-0.5f, read.Axis(0), "and left the other way");
    }

    /// <summary>A trigger whose axis rests at -1 reads 0 there, half at the axis's middle and whole at its other end.</summary>
    [Check]
    public void ATriggerIsReadFromWhereItsAxisRests()
    {
        // An axis resting at its minus end, pushed to its plus end, gives L2 over its whole reach.
        var pad = new Pad();
        pad.Axes[6] = -1;
        var capture = new LayoutCapture(pad, 0.2f);
        capture.Step();
        Skip(capture);
        pad.Axes[6] = 1;
        Expect.True(capture.Step(), "axis 6 pushed answers L2");
        Expect.Equal(new PadSource("axis:6+", -1), capture.Layout["axis:4"]);

        var read = new LaidOutPad(pad, capture.Layout, 0.2f);
        Expect.Equal(1f, read.Axis(4), "pushed to its end, L2 is whole");
        pad.Axes[6] = 0;
        Expect.Equal(0.5f, read.Axis(4), "at its middle, L2 is half");
        pad.Axes[6] = -1;
        Expect.Equal(0f, read.Axis(4), "at rest, L2 is nothing");
    }

    /// <summary>A control nothing is pressed for has its whole wait, is then passed over for the next, and is not in the layout.</summary>
    [Check]
    public void AControlIsLeftOutAfterFiveSeconds()
    {
        var capture = new LayoutCapture(new Pad(), 0.2f);
        capture.Step();
        Expect.Equal(LayoutCapture.Wait, capture.UpdatesLeft);
        Skip(capture);
        Expect.Equal("axis:4", capture.Current);
        Expect.Equal(0, capture.Layout.Count);
    }
}
