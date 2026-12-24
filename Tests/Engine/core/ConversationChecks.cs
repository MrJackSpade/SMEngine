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
