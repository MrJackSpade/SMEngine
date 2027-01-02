using Engine.Core;
using Engine.Input;

namespace Engine.Tests.Core;

/// <summary>Checks of a conversation (<see cref="ConversationMode"/>), had in the stand-in game.</summary>
public sealed class ConversationChecks
{
    /// <summary>The conversation's file: what is said once the two have met, and before it what is said the first time, which records that they have.</summary>
    private const string Smith = """
        {
          "again": { "when": { "fact_recorded": "met_smith" }, "lines": ["ask"] },
          "first": { "lines": ["hello", "tagged"], "portrait": "", "records": ["met_smith"] }
        }
        """;

    /// <summary>A stand-in game with a style for conversations, the conversation, and words with a tag among them.</summary>
    private static StandInGame Game()
    {
        var game = new StandInGame();
        game.Assets.With("ui/conversation.json", """
            {
              "font": "", "box_x": 8, "box_y": 8, "box_width": 200, "box_height": 48, "box_colour": "#000000",
              "portrait_x": 12, "portrait_y": 12, "words_x": 64, "words_y": 16,
              "updates_per_letter": 2, "letter_sound": "", "letters_per_sound": 1
            }
            """);
        game.Assets.With("conversations/smith.json", Smith);
        game.Assets.With("languages/english.json", """{ "hello": "HELLO", "ask": "REALLY?", "tagged": "SO[wait 5] IT IS" }""");
        game.Definition.ConversationFile = "ui/conversation.json";
        return game;
    }

    /// <summary>Asked for, it takes control after the update, says the first part whose condition holds line by line, records its facts and hands back to play.</summary>
    [Check]
    public void AConversationIsSaidLineByLineAndRecordsItsFacts()
    {
        using StandInGame game = Game();
        game.Step(2);
        GameMode play = game.Mode;

        game.Session.RequestConversation("conversations/smith.json");
        game.Step(1);
        var said = game.Mode as ConversationMode;
        Expect.True(said is not null, $"the mode is {game.Mode.GetType().Name}");
        Expect.Equal("hello", said!.Line);
        Expect.False(said.LineIsShown);

        game.Press(GameAction.Confirm);
        Expect.True(said.LineIsShown, "a press shows the line whole");
        Expect.Equal("hello", said.Line);

        game.Press(GameAction.Confirm);
        Expect.Equal("tagged", said.Line);
        game.Press(GameAction.Confirm);
        Expect.False(game.Session.Progress.Has("met_smith"), "nothing is recorded before the last line is gone on from");

        game.Press(GameAction.Confirm);
        Expect.True(ReferenceEquals(play, game.Mode), $"the mode is {game.Mode.GetType().Name}");
        Expect.True(game.Session.Progress.Has("met_smith"));
    }

    /// <summary>What is said is chosen by the parts' conditions as the conversation opens.</summary>
    [Check]
    public void WhatIsSaidIsChosenByACondition()
    {
        using StandInGame game = Game();
        game.Step(2);
        game.Session.Progress.Record("met_smith");

        game.Session.RequestConversation("conversations/smith.json");
        game.Step(1);

        Expect.Equal("ask", (game.Mode as ConversationMode)?.Line);
    }

    /// <summary>A shopkeeper who asks: one part that ends in three answers, of which one is offered only once a fact is recorded.</summary>
    private const string Keeper = """
        {
          "ask":    { "lines": ["hello"], "answers": ["buy", "secret", "leave"] },
          "buy":    { "answer": "yes", "lines": ["ask"], "tells": "shop" },
          "secret": { "answer": "psst", "when": { "fact_recorded": "knows_secret" }, "lines": ["ask"] },
          "leave":  { "answer": "no", "lines": ["ask"], "does": "effects/gift.json", "then": "after" },
          "after":  { "answer": "unused", "lines": ["hello"], "records": ["left_politely"] }
        }
        """;

    /// <summary>The stand-in game with the shopkeeper's conversation, opened and its one line gone on from, so that its answers are listed.</summary>
    private static StandInGame Asked(out ConversationMode said)
    {
        StandInGame game = Game();
        game.Assets.With("conversations/keeper.json", Keeper);
        game.Assets.With("effects/gift.json", """{ "expands": { "coins": 50 }, "adds": { "coins": 5 } }""");
        game.Assets.With("languages/english.json", """{ "hello": "HELLO", "ask": "REALLY?", "yes": "YES", "no": "NO", "psst": "PSST", "unused": "-" }""");
        game.Step(2);
        game.Session.RequestConversation("conversations/keeper.json");
        game.Step(1);
        said = game.Mode as ConversationMode ?? throw new CheckFailedException($"the mode is {game.Mode.GetType().Name}");
        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);
        return game;
    }

    /// <summary>A part that ends in answers lists those whose conditions hold; up and down move among them, and the one confirmed is said.</summary>
    [Check]
    public void APartThatEndsInAnswersOffersThemAndSaysTheOneChosen()
    {
        using StandInGame game = Asked(out ConversationMode said);
        Expect.True(said.Answers.SequenceEqual(["yes", "no"]), $"the answers are {string.Join(", ", said.Answers)}");
        Expect.Equal(0, said.Chosen);

        game.Press(GameAction.Down);
        Expect.Equal(1, said.Chosen);
        game.Press(GameAction.Down);
        Expect.Equal(0, said.Chosen);
        game.Press(GameAction.Up);
        Expect.Equal(1, said.Chosen);

        game.Press(GameAction.Confirm);
        Expect.Equal(0, said.Answers.Count);
        Expect.Equal("ask", said.Line);
        Expect.True(ReferenceEquals(said, game.Mode));
    }

    /// <summary>A part does an item's effect as it ends, and goes on to the part it names, whose facts are recorded as that one ends.</summary>
    [Check]
    public void APartDoesItsEffectAsItEndsAndGoesOnToThePartItNames()
    {
        using StandInGame game = Asked(out ConversationMode said);
        GameMode play = said.Keeps ?? throw new CheckFailedException("the conversation keeps no play");
        game.Press(GameAction.Down);
        game.Press(GameAction.Confirm);
        Expect.Equal(0, game.Session.Player.Inventory.Amount("coins"));

        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);
        Expect.Equal(5, game.Session.Player.Inventory.Amount("coins"));
        Expect.Equal("hello", said.Line);
        Expect.False(game.Session.Progress.Has("left_politely"));

        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);
        Expect.True(game.Session.Progress.Has("left_politely"));
        Expect.True(ReferenceEquals(play, game.Mode), $"the mode is {game.Mode.GetType().Name}");
    }

    /// <summary>A part tells the game its word as it ends, and the mode the game gives for it takes control when the conversation is over.</summary>
    [Check]
    public void APartTellsTheGameItsWordAndTheGamesModeFollowsTheConversation()
    {
        using StandInGame game = Asked(out ConversationMode said);
        var shop = new StandInMode();
        game.Definition.WhenTold = (_, word) => word == "shop" ? shop : null;

        game.Press(GameAction.Confirm);
        Expect.Equal(0, game.Definition.Told.Count);
        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);

        Expect.True(game.Definition.Told.SequenceEqual(["shop"]));
        Expect.True(ReferenceEquals(shop, game.Mode), $"the mode is {game.Mode.GetType().Name}");
    }

    /// <summary>An answer offered once a fact is recorded is listed with the others then.</summary>
    [Check]
    public void AnAnswerIsOfferedOnlyWhileItsConditionHolds()
    {
        using StandInGame game = Game();
        game.Assets.With("conversations/keeper.json", Keeper);
        game.Assets.With("languages/english.json", """{ "hello": "HELLO", "ask": "REALLY?", "yes": "YES", "no": "NO", "psst": "PSST", "unused": "-" }""");
        game.Step(2);
        game.Session.Progress.Record("knows_secret");
        game.Session.RequestConversation("conversations/keeper.json");
        game.Step(1);
        var said = game.Mode as ConversationMode ?? throw new CheckFailedException($"the mode is {game.Mode.GetType().Name}");
        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);

        Expect.True(said.Answers.SequenceEqual(["yes", "psst", "no"]), $"the answers are {string.Join(", ", said.Answers)}");
    }

    /// <summary>Two who meet: what they say the first time, and what is said to one who comes back.</summary>
    private const string Meeting = """
        {
          "again": { "when": { "conversation_had": "conversations/meeting.json" }, "lines": ["ask"], "said_by": ["smith"] },
          "first": { "lines": ["hello", "tagged", "ask"], "said_by": ["smith", "guest", "smith angry"], "records": ["met_smith"] }
        }
        """;

    /// <summary>The stand-in game with a style that seats two speakers, and their meeting asked for.</summary>
    /// <param name="meeting">The meeting's file.</param>
    private static StandInGame Seated(string meeting = Meeting)
    {
        StandInGame game = Game();
        byte[] picture = Godot.Image.CreateEmpty(20, 40, false, Godot.Image.Format.Rgba8).SavePngToBuffer();
        foreach (string name in new[] { "smith", "angry", "guest" })
            game.Assets.WithBytes($"portraits/{name}.png", picture);
        game.Assets.With("ui/conversation.json", """
            {
              "font": "", "box_x": 8, "box_y": 8, "box_width": 200, "box_height": 48, "box_colour": "#000000",
              "portrait_x": 12, "portrait_y": 12, "words_x": 64, "words_y": 16,
              "updates_per_letter": 2, "letter_sound": "", "letters_per_sound": 1,
              "seating": {
                "shade_colour": "", "name_font": "", "name_x": 0, "name_y": 0, "listener_tint": "#808080", "seated_over": 10, "more_x": 0, "more_y": 0,
                "seats": {
                  "left": { "x": 60, "foot": 150, "height": 100, "comes_from": -40 },
                  "right": { "x": 190, "foot": 150, "height": 100, "comes_from": 40 }
                },
                "speakers": {
                  "smith": { "name": "ask", "seat": "right", "portraits": { "neutral": "portraits/smith.png", "angry": "portraits/angry.png" } },
                  "guest": { "name": "hello", "seat": "left", "portraits": { "neutral": "portraits/guest.png" } }
                }
              }
            }
            """);
        game.Assets.With("conversations/meeting.json", meeting);
        game.Step(2);
        game.Session.RequestConversation("conversations/meeting.json");
        game.Step(1);
        return game;
    }

    /// <summary>The conversation in control.</summary>
    private static ConversationMode Said(StandInGame game) =>
        game.Mode as ConversationMode ?? throw new CheckFailedException($"the mode is {game.Mode.GetType().Name}");

    /// <summary>Each who speaks is seated at their own place as they first do and stays, pictured as each line says, and comes to their place.</summary>
    [Check]
    public void ThoseWhoSpeakAreSeatedAtTheirPlacesAndPicturedAsEachLineSays()
    {
        using StandInGame game = Seated();
        ConversationMode said = Said(game);
        var seats = said.GetNode<Engine.Ui.SpeakerSeats>("Conversation/Seats");
        Expect.Equal("portraits/smith.png", said.Portrait);
        Expect.Equal(1, seats.Taken.Count);
        var smith = seats.GetNode<Godot.TextureRect>("right");
        Expect.Equal(new Godot.Vector2(50, 100), smith.Size);
        Expect.True(smith.Position.X > 165, $"the smith comes in from the right, at {smith.Position.X}");
        game.Step(12);
        Expect.Equal(new Godot.Vector2(165, 50), smith.Position);

        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);
        Expect.Equal("portraits/guest.png", said.Portrait);
        Expect.Equal(2, seats.Taken.Count);
        Expect.True(smith.Modulate != Godot.Colors.White, "the one listening is dimmed");

        game.Press(GameAction.Confirm);
        game.Press(GameAction.Confirm);
        Expect.Equal("portraits/angry.png", said.Portrait);
        Expect.Equal("portraits/angry.png", seats.Taken["right"]);
        Expect.True(smith.Modulate == Godot.Colors.White, "the one speaking is not");
    }

    /// <summary>Pause goes past all that is left to be said, everything its parts do done.</summary>
    [Check]
    public void PauseGoesPastWhatIsLeftToBeSaidAndDoesWhatItDoes()
    {
        using StandInGame game = Seated();
        GameMode? play = Said(game).Keeps;

        game.Press(GameAction.Pause);

        Expect.True(ReferenceEquals(play, game.Mode), $"the mode is {game.Mode.GetType().Name}");
        Expect.True(game.Session.Progress.Has("met_smith"));
    }

    /// <summary>A conversation had is remembered through the game beginning again, as after a death, which forgets every fact.</summary>
    [Check]
    public void AConversationHadIsRememberedWhenTheGameBeginsAgain()
    {
        using StandInGame game = Seated();
        Expect.False(game.Session.HasHad("conversations/meeting.json"), "it is not had until it ends");
        game.Press(GameAction.Pause);
        game.Session.Progress.Record("other");
        Expect.True(game.Session.HasHad("conversations/meeting.json"));

        game.Session.RequestConversation("conversations/meeting.json");
        game.Step(1);
        Expect.Equal(0, Said(game).Answers.Count);
        Expect.Equal("ask", Said(game).Line);

        game.Session.BeginAgain();
        Expect.True(game.Session.HasHad("conversations/meeting.json"), "a game begun again keeps it");
    }

    /// <summary>A part whose lines and those who say them are not as many is refused.</summary>
    [Check]
    public void APartWithMoreLinesThanSpeakersIsRefused() =>
        Expect.Throws<Engine.Content.ContentException>(static () => Seated("""{ "first": { "lines": ["hello", "ask"], "said_by": ["smith"] } }""").Dispose());

    /// <summary>A game that names no style for conversations refuses one asked for.</summary>
    [Check]
    public void AConversationWithNoStyleNamedIsRefused()
    {
        using StandInGame game = Game();
        game.Definition.ConversationFile = "";
        game.Step(2);

        game.Session.RequestConversation("conversations/smith.json");

        Expect.Throws<InvalidOperationException>(() => game.Step(1));
    }
}
