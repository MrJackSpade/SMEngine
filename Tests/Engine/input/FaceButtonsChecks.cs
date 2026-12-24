using Engine.Core;
using Engine.Input;
using Engine.Tests.Content;

namespace Engine.Tests.Input;

/// <summary>
/// Checks that a controller read by its letters, as Android reads it, has its face buttons read where they lie, that
/// nothing else is changed, that the menus confirm where each family's labels say, that the default stands for the
/// family the platform's reading suggests, and that a face button bound before the labels is read and kept as it was.
/// </summary>
public sealed class FaceButtonsChecks
{
    /// <summary>A controller as Godot gives it.</summary>
    private sealed class Pad : IPadState
    {
        /// <summary>The buttons down, by Godot's numbers, which a check sets.</summary>
        public HashSet<int> Pressed { get; } = [];

        /// <summary>Whether a button is among those down.</summary>
        /// <param name="button">The button's number.</param>
        public bool IsPressed(int button) => Pressed.Contains(button);

        /// <summary>None: it has no button its layout does not use.</summary>
        /// <param name="button">The button's own number.</param>
        public bool IsRawPressed(int button) => false;

        /// <summary>Half pushed for the right stick's axis across, and at rest for every other.</summary>
        /// <param name="axis">The axis's number, 2 the one pushed.</param>
        public float Axis(int axis) => axis == 2 ? 0.5f : 0;
    }

    /// <summary>Of a pad whose bottom button comes as the right one's number and its top one as the left's, both read as where they lie, and neither as its number.</summary>
    [Check]
    public void AMirroredPadsFaceButtonsAreReadWhereTheyLie()
    {
        // The AYN Thor on Android: its bottom button, labelled B, comes as Godot's 1; its top one, labelled X, as Godot's 2.
        var given = new Pad();
        given.Pressed.UnionWith([1, 2]);
        var faced = new FacedPad(given);
        Expect.True(faced.IsPressed(0), "the bottom button reads as the bottom one");
        Expect.True(faced.IsPressed(3), "the top button reads as the top one");
        Expect.False(faced.IsPressed(1));
        Expect.False(faced.IsPressed(2));
    }

    /// <summary>Start and a stick read through such a pad are as Godot gives them.</summary>
    [Check]
    public void AMirroredPadsOtherControlsAreUnchanged()
    {
        var given = new Pad();
        given.Pressed.Add(6);
        var faced = new FacedPad(given);
        Expect.True(faced.IsPressed(6), "Start is still Start");
        Expect.Equal(0.5f, faced.Axis(2));
    }

    /// <summary>A pad is taken to be mirrored where the platform reads buttons by letter, but for one whose name is Xbox's or PlayStation's.</summary>
    [Check]
    public void APadReadByLetterIsMirroredUnlessNamedAsXboxsOrPlayStations()
    {
        Expect.True(FaceButtons.Mirrored(byLetter: true, "Odin Controller"), "the AYN Thor's own controls");
        Expect.False(FaceButtons.Mirrored(byLetter: false, "Odin Controller"), "nothing is mirrored where buttons are read where they lie");
        Expect.False(FaceButtons.Mirrored(byLetter: true, "Xbox Wireless Controller"));
        Expect.False(FaceButtons.Mirrored(byLetter: true, "DualSense Wireless Controller"));
    }

    /// <summary>The labels of no choice are those of the family a pad is named for; of no family, Nintendo's where buttons are read by letter and Xbox's where not.</summary>
    [Check]
    public void TheDefaultGoesByTheControllersNameThenByHowButtonsAreRead()
    {
        // The AYN Thor's own controls, and any pad not named as Xbox's or PlayStation's.
        Expect.Equal(FaceLabels.Nintendo, FaceButtons.Resolve(FaceLabels.Default, byLetter: true, "AYN Thor Gamepad"));
        Expect.Equal(FaceLabels.Xbox, FaceButtons.Resolve(FaceLabels.Default, byLetter: false, "AYN Thor Gamepad"));
        Expect.Equal(FaceLabels.Xbox, FaceButtons.Resolve(FaceLabels.Default, byLetter: true, "Xbox Wireless Controller"));
        Expect.Equal(FaceLabels.PlayStation, FaceButtons.Resolve(FaceLabels.Default, byLetter: true, "Wireless Controller"));
        Expect.Equal(FaceLabels.PlayStation, FaceButtons.Resolve(FaceLabels.Default, byLetter: false, "DualSense Wireless Controller"));
        Expect.Equal(FaceLabels.PlayStation, FaceButtons.Resolve(FaceLabels.Default, byLetter: true, "Sony Interactive Entertainment Wireless Controller"));
        Expect.Equal(FaceLabels.Nintendo, FaceButtons.Resolve(FaceLabels.Default, byLetter: true, "PowerA Wireless Controller for Nintendo Switch"),
            "another maker's wireless controller is not taken for Sony's");
    }

    /// <summary>A family chosen is the pad's, whatever it is named and however its buttons are read.</summary>
    [Check]
    public void AChosenFamilyOverridesTheDefault()
    {
        Expect.Equal(FaceLabels.Xbox, FaceButtons.Resolve(FaceLabels.Xbox, byLetter: true, "AYN Thor Gamepad"));
        Expect.Equal(FaceLabels.Nintendo, FaceButtons.Resolve(FaceLabels.Nintendo, byLetter: true, "Xbox Wireless Controller"));
        Expect.Equal(FaceLabels.XboxColoured, FaceButtons.Resolve(FaceLabels.XboxColoured, byLetter: false, ""));
    }

    /// <summary>The four glyphs of each family come in the order it says them, A first for Nintendo's too, though it lies elsewhere.</summary>
    [Check]
    public void EachFamilysGlyphsAreShownInTheOrderItNamesThem()
    {
        Expect.Equal("a b x y", string.Join(' ', FaceButtons.GlyphsOf(FaceLabels.Xbox)));
        Expect.Equal("a b x y", string.Join(' ', FaceButtons.GlyphsOf(FaceLabels.Nintendo)), "a Nintendo pad's A lies to the right, but is named first");
        Expect.Equal("xbox_a xbox_b xbox_x xbox_y", string.Join(' ', FaceButtons.GlyphsOf(FaceLabels.XboxColoured)));
        Expect.Equal("cross circle square triangle", string.Join(' ', FaceButtons.GlyphsOf(FaceLabels.PlayStation)));
    }

    /// <summary>The menus confirm with the right button and cancel with the bottom one by Nintendo's labels, the other way about by the rest, and pause with no face button.</summary>
    [Check]
    public void OnlyNintendosLabelsConfirmOnTheRight()
    {
        Expect.Equal("face:1", FaceButtons.MenuButton(GameAction.Confirm, FaceLabels.Nintendo));
        Expect.Equal("face:0", FaceButtons.MenuButton(GameAction.Cancel, FaceLabels.Nintendo));
        foreach (FaceLabels labels in new[] { FaceLabels.Xbox, FaceLabels.XboxColoured, FaceLabels.PlayStation })
        {
            Expect.Equal("face:0", FaceButtons.MenuButton(GameAction.Confirm, labels), $"{labels} confirms at the bottom");
            Expect.Equal("face:1", FaceButtons.MenuButton(GameAction.Cancel, labels), $"{labels} cancels on the right");
        }

        Expect.Equal(null, FaceButtons.MenuButton(GameAction.Pause, FaceLabels.Xbox));
    }

    /// <summary>Xbox's labels in colour confirm at the bottom as its plain ones do, with a glyph of their own there.</summary>
    [Check]
    public void ColouredXboxIsReadAsXbox()
    {
        Expect.Equal("face:0", FaceButtons.MenuButton(GameAction.Confirm, FaceLabels.XboxColoured));
        Expect.Equal("xbox_a", FaceButtons.GlyphOf(FaceLabels.XboxColoured, 0));
    }

    /// <summary>Stepped either way the choice goes round all five and back to the default; and a word kept that names none is the default.</summary>
    [Check]
    public void LabelsStepRoundFromTheDefault()
    {
        Expect.Equal(FaceLabels.Xbox, FaceButtons.Step(FaceLabels.Default, 1));
        Expect.Equal(FaceLabels.XboxColoured, FaceButtons.Step(FaceLabels.Xbox, 1));
        Expect.Equal(FaceLabels.Nintendo, FaceButtons.Step(FaceLabels.XboxColoured, 1));
        Expect.Equal(FaceLabels.PlayStation, FaceButtons.Step(FaceLabels.Default, -1));
        Expect.Equal(FaceLabels.Default, FaceButtons.Step(FaceLabels.PlayStation, 1));
        Expect.Equal(FaceLabels.Default, FaceButtons.Parse(null));
        Expect.Equal(FaceLabels.Default, FaceButtons.Parse("Sega"));
        Expect.Equal(FaceLabels.Default, FaceButtons.Parse("7"));
        Expect.Equal(FaceLabels.Nintendo, FaceButtons.Parse("Nintendo"));
    }

    /// <summary>Labels chosen for one kind of controller are not another's, and the default chosen again leaves nothing kept.</summary>
    [Check]
    public void LabelsAreKeptByKindOfControllerAndTheDefaultIsKeptAsNothing()
    {
        var options = new Options();
        options.Label("thor", FaceLabels.Xbox);
        Expect.Equal(FaceLabels.Xbox, options.ChosenLabels("thor"));
        Expect.True(options.LabelsByKind.ContainsKey("thor"), "Xbox, no longer the default, is kept");
        Expect.Equal(FaceLabels.Default, options.ChosenLabels("other"));
        options.Label("thor", FaceLabels.Default);
        Expect.False(options.LabelsByKind.ContainsKey("thor"));
    }

    /// <summary>A binding of a face button names its place and gives it back; those of old, pad buttons 0 to 3, are told from every other binding and name none.</summary>
    [Check]
    public void AFaceButtonIsBoundWhereItLiesAndOneBoundBeforeIsKnownByItsNumber()
    {
        Expect.Equal("face:2", Options.FaceButton(2));
        Expect.Equal(2, Options.FacePlaceOf("face:2"));
        Expect.Equal(null, Options.FacePlaceOf("pad:2"), "a face button bound before names no place");
        foreach (string old in new[] { "pad:0", "pad:1", "pad:2", "pad:3" })
            Expect.True(Options.IsOldFaceButton(old), $"{old} is a face button bound before");
        foreach (string other in new[] { "pad:4", "pad:13", "face:0", "key:X", "axis:5+" })
            Expect.False(Options.IsOldFaceButton(other), $"{other} is not a face button bound before");
    }

    /// <summary>Face buttons bound by number come back from the options' file as they were bound, and again once it is read and saved.</summary>
    [Check]
    public void AnOlderFilesBindingsAreReadAndKeptAsTheyAre()
    {
        using var assets = new TempAssets();
        string file = Path.Combine(assets.Folder, "options.json");
        Options older = Options.Load(file, new Dictionary<string, List<string>>());
        older.Bindings[GameAction.Jump.Name] = ["key:X", "pad:1"];
        older.Bindings[GameAction.Confirm.Name] = ["key:V", "pad:0"];
        older.Save(file);

        Options read = Options.Load(file, new Dictionary<string, List<string>>());
        Expect.Equal("key:X pad:1", string.Join(' ', read.Bindings[GameAction.Jump.Name]), "a face button bound before is kept as it was bound");
        Expect.Equal("key:V pad:0", string.Join(' ', read.Bindings[GameAction.Confirm.Name]), "Confirm's keys and buttons are kept");
        read.Save(file);
        Expect.Equal("key:X pad:1", string.Join(' ', Options.Load(file, new Dictionary<string, List<string>>()).Bindings[GameAction.Jump.Name]), "saving again keeps it");
    }
}
