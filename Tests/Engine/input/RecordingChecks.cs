using Engine.Core;
using Engine.Input;

namespace Engine.Tests.Input;

/// <summary>
/// Checks that a recording is written a line a value by the generated JSON, and that recordings written before it, by
/// System.Text.Json, still play (#4793).
/// </summary>
public sealed class RecordingChecks
{
    /// <summary>A recording of release 1.3.5 gives its updates, its screen, what was down and pressed on each, and the player's files it holds.</summary>
    [Check]
    public void ARecordingWrittenBeforeOurJsonPlays()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":2,"version":"1.3.5","started":"2026-12-08T12:00:00.0000000+00:00","files":{"options.json":"{\u0022Volume\u0022: 3}","saves/completed":"{}"}}
            {"update":1,"screen":[256,224]}
            {"update":1,"held":["jump","right"],"buttons":["pad:0"]}
            {"update":2,"held":[],"buttons":[]}
            {"update":2,"room":"rooms/surface/first_room.room","entry":"AtShip"}
            """);

        InputPlayback playback = InputPlayback.Read(file);

        Expect.Equal(2, playback.Updates);
        Expect.Equal((256, 224), playback.ScreenFor(2));
        Expect.True(playback.TakeInputsDown(game.Session.Schemes).SetEquals([GameAction.Jump.Name, GameAction.Right.Name]));
        Expect.Equal("pad:0", string.Join(",", playback.TakeButtonsPressed()));
        Expect.Equal(0, playback.TakeInputsDown(game.Session.Schemes).Count);
        string unpacked = playback.Unpack(folder.Path, Engine.Content.InstalledMods.None);
        Expect.Equal("{\"Volume\": 3}", File.ReadAllText(System.IO.Path.Combine(unpacked, "options.json")));
        Expect.Equal("{}", File.ReadAllText(System.IO.Path.Combine(unpacked, "saves", "completed")));
    }

    /// <summary>A recording that holds the options and the saves apart plays, and unpacks the saves and no options where it had none.</summary>
    [Check]
    public void ARecordingOfTheFirstFormPlays()
    {
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":1,"version":"1.2.0","started":"2026-11-01T12:00:00.0000000+00:00","options":null,"saves":{"completed":"{}"}}
            {"update":1,"held":["left"],"buttons":[]}
            """);

        InputPlayback playback = InputPlayback.Read(file);

        Expect.Equal(1, playback.Updates);
        string unpacked = playback.Unpack(folder.Path, Engine.Content.InstalledMods.None);
        Expect.False(File.Exists(System.IO.Path.Combine(unpacked, "options.json")));
        Expect.Equal("{}", File.ReadAllText(System.IO.Path.Combine(unpacked, "saves", "completed")));
    }

    /// <summary>A recording made is a line for its start, its screen and each update, letter for letter, and gives back what was down, what was pressed and the options.</summary>
    [Check]
    public void ARecordingIsWrittenAValueALineAndPlaysBack()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(System.IO.Path.Combine(player, PlayerFiles.SavesFolder));
        File.WriteAllText(System.IO.Path.Combine(player, "options.json"), "{\n  \"Volume\": 3\n}");
        string file = System.IO.Path.Combine(folder.Path, "written.jsonl");

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.3.6", []))
        {
            recording.Screen(1, 256, 224);
            recording.Played(1, InputSample.None with { Down = new HashSet<string> { GameAction.Right.Name }, ButtonsPressed = ["key:68"] });
            recording.Played(2, InputSample.None);
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal(4, lines.Length);
        Expect.Equal("{\"update\":1,\"screen\":[256,224]}", lines[1]);
        Expect.Equal("{\"update\":1,\"held\":[\"right\"],\"buttons\":[\"key:68\"]}", lines[2]);
        InputPlayback playback = InputPlayback.Read(file);
        Expect.Equal(2, playback.Updates);
        Expect.True(playback.TakeInputsDown(game.Session.Schemes).SetEquals([GameAction.Right.Name]));
        Expect.Equal("key:68", string.Join(",", playback.TakeButtonsPressed()));
        string unpacked = playback.Unpack(folder.Path, Engine.Content.InstalledMods.None);
        Expect.Equal("{\n  \"Volume\": 3\n}", File.ReadAllText(System.IO.Path.Combine(unpacked, "options.json")));
    }

    /// <summary>An input let go and pressed again between two updates is on its update's line, and played back it is pressed there as it was (#5740).</summary>
    [Check]
    public void AnInputPressedAgainIsWrittenAndPlaysBackPressed()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "again.jsonl");
        var jump = new HashSet<string> { GameAction.Jump.Name };

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "2.2.0", []))
        {
            recording.Played(1, InputSample.None with { Down = jump, Pressed = jump });
            recording.Played(2, InputSample.None with { Down = jump, Pressed = jump, PressedAgain = jump });
            recording.Played(3, InputSample.None with { Down = jump });
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[\"jump\"],\"buttons\":[]}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[\"jump\"],\"buttons\":[],\"again\":[\"jump\"]}", lines[2]);
        var sampler = new InputSampler(InputPlayback.Read(file));
        foreach (bool pressed in new[] { true, true, false, false })
            Expect.Equal(pressed, sampler.Sample(game.Session.Schemes).Pressed.Contains(GameAction.Jump.Name));
    }

    /// <summary>The pointer's place is on an update's line only where it moved, its press, back and wheel only where they are; played back it stays where it last moved to.</summary>
    [Check]
    public void ThePointerIsWrittenAsItChangesAndPlaysBackWhereItLastMoved()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "pointer.jsonl");

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.4.0", []))
        {
            recording.Played(1, InputSample.None with { Pointer = new Pointer(new Godot.Vector2I(120, 64), Moved: true, Pressed: true, Back: false, Wheel: 0) });
            recording.Played(2, InputSample.None with { Pointer = new Pointer(new Godot.Vector2I(120, 64), Moved: false, Pressed: false, Back: true, Wheel: -2) });
            recording.Played(3, InputSample.None);
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[],\"buttons\":[],\"pointer\":[120,64],\"press\":true}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[],\"buttons\":[],\"back\":true,\"wheel\":-2}", lines[2]);
        Expect.Equal("{\"update\":3,\"held\":[],\"buttons\":[]}", lines[3]);
        InputPlayback playback = InputPlayback.Read(file);
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), true, true, false, 0), playback.TakePointer());
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), false, false, true, -2), playback.TakePointer());
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), false, false, false, 0), playback.TakePointer());
    }

    /// <summary>How far the inputs on sticks are pushed is on an update's line only where it differs from the last's, by the inputs' names, and played back each update has them as they were then, none once it is over.</summary>
    [Check]
    public void ThePushesAreWrittenAsTheyChangeAndPlayBackAsTheyStand()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "pushes.jsonl");
        Push pushed = Push.To(181, -181);
        InputSample aiming = InputSample.None with { Down = new HashSet<string> { "aim" }, Pushes = new Dictionary<string, Push> { ["aim"] = pushed } };

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.4.0", []))
        {
            recording.Played(1, aiming);
            recording.Played(2, aiming);
            recording.Played(3, InputSample.None);
            recording.Played(4, aiming);
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[\"aim\"],\"buttons\":[],\"pushes\":{\"aim\":[181,-181]}}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[\"aim\"],\"buttons\":[]}", lines[2]);
        Expect.Equal("{\"update\":3,\"held\":[],\"buttons\":[],\"pushes\":{}}", lines[3]);
        var sampler = new InputSampler(InputPlayback.Read(file));
        foreach (Push stands in new[] { pushed, pushed, Push.None, pushed, Push.None })
            Expect.Equal(stands, sampler.Sample(game.Session.Schemes).Pushes.GetValueOrDefault("aim"));
    }

    /// <summary>The fingers on the screen are on an update's line only where they differ from the last's, and played back each update has those there then.</summary>
    [Check]
    public void TheFingersAreWrittenAsTheyChangeAndPlayBackAsTheyStand()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "touches.jsonl");
        Touch[] two = [new(0, new(40, 200)), new(1, new(440, 210))];

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.4.0", []))
        {
            recording.Played(1, InputSample.None with { Touches = two });
            recording.Played(2, InputSample.None with { Touches = two });
            recording.Played(3, InputSample.None);
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[],\"buttons\":[],\"touches\":[[40,200,0],[440,210,1]]}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[],\"buttons\":[]}", lines[2]);
        Expect.Equal("{\"update\":3,\"held\":[],\"buttons\":[],\"touches\":[]}", lines[3]);
        InputPlayback playback = InputPlayback.Read(file);
        foreach (int count in new[] { 2, 2, 0 })
        {
            playback.TakeInputsDown(game.Session.Schemes);
            Expect.Equal(count, playback.TakeTouches().Count);
        }
    }

    /// <summary>A pointer that tapped and one that swiped come back the same in every part.</summary>
    [Check]
    public void ATapASwipeAndTheMouseHeldPlayBackAsTheyWereRecorded()
    {
        using var game = new Core.StandInGame();
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "gestures.jsonl");
        var tap = new Pointer(new Godot.Vector2I(40, 50), Moved: true, Pressed: true, Back: false, Wheel: 0, Tapped: true);
        var swipe = tap with { Moved = false, Pressed = false, Tapped = false, Swiped = Swipe.Left };
        var held = swipe with { Swiped = Swipe.None, Down = true };

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.4.0", []))
        {
            recording.Played(1, InputSample.None with { Pointer = tap });
            recording.Played(2, InputSample.None with { Pointer = swipe });
            recording.Played(3, InputSample.None with { Pointer = held });
        }

        InputPlayback playback = InputPlayback.Read(file);
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(tap, playback.TakePointer());
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(swipe, playback.TakePointer());
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(held, playback.TakePointer());
        playback.TakeInputsDown(game.Session.Schemes);
        Expect.Equal(held with { Down = false }, playback.TakePointer(), "past its end nothing is held");
    }

    /// <summary>
    /// A recording whose last update holds a tap, and one whose last holds a swipe, give it in that update alone: past the
    /// recording's end the pointer rests where it last was, having neither tapped nor swiped (#5480).
    /// </summary>
    [Check]
    public void ARecordingThatEndsOnATapOrASwipeGivesItOnce()
    {
        using var game = new Core.StandInGame();
        var tap = new Pointer(new Godot.Vector2I(40, 50), Moved: true, Pressed: true, Back: false, Wheel: 0, Tapped: true);
        var swipe = tap with { Moved = false, Pressed = false, Tapped = false, Swiped = Swipe.Left };
        foreach (Pointer last in new[] { tap, swipe })
        {
            using var folder = new Folder();
            string player = System.IO.Path.Combine(folder.Path, "player");
            Directory.CreateDirectory(player);
            string file = System.IO.Path.Combine(folder.Path, "ends.jsonl");
            using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, PlayerFiles.SavesFolder), "1.4.0", []))
            {
                // The pointer's place is written as it moves: it is moved there first, so that the last update has one.
                recording.Played(1, InputSample.None with { Pointer = tap });
                recording.Played(2, InputSample.None with { Pointer = last });
            }

            InputPlayback playback = InputPlayback.Read(file);
            playback.TakeInputsDown(game.Session.Schemes);
            playback.TakeInputsDown(game.Session.Schemes);
            Expect.Equal(last, playback.TakePointer());
            playback.TakeInputsDown(game.Session.Schemes);
            Expect.Equal(new Pointer(new Godot.Vector2I(40, 50), Moved: false, Pressed: false, Back: false, Wheel: 0), playback.TakePointer());
        }
    }

    /// <summary>A line with a value no recording has throws as the file is read; that the error names the line is not looked at.</summary>
    [Check]
    public void ALineOfARecordingThatIsNoneIsNamed()
    {
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":2,"files":{}}
            {"update":1,"held":["left"],"buttons":[],"jumped":true}
            """);

        Expect.Throws<InvalidDataException>(() => InputPlayback.Read(file));
    }

    /// <summary>A folder of its own for one check's recording, removed after it.</summary>
    private sealed class Folder : IDisposable
    {
        /// <summary>The folder's whole path.</summary>
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));

        /// <summary>Makes the folder, with nothing in it.</summary>
        public Folder() => Directory.CreateDirectory(Path);

        /// <summary>Writes a recording in it.</summary>
        /// <param name="lines">Its lines, whatever they end in here.</param>
        /// <returns>The file's path.</returns>
        public string Write(string lines)
        {
            string file = System.IO.Path.Combine(Path, "recording.jsonl");
            File.WriteAllText(file, lines.ReplaceLineEndings("\n") + "\n");
            return file;
        }

        /// <summary>Deletes the folder and everything in it.</summary>
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
