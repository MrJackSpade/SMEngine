using Engine.Ui;
using Godot;

namespace Engine.Tests.Ui;

/// <summary>Checks of how the visor's band lays a word's pieces (<see cref="BandLetters"/>).</summary>
public sealed class BandLettersChecks
{
    [Check]
    public void APixelLiesWhereSomethingDrawnMeetsWordsAndNoneElsewhere()
    {
        var key = new Control();
        try
        {
            BandPiece drawn = new("", key, new Vector2I(11, 8)), words = new(".");
            Expect.Equal(1, BandLetters.GapBetween(drawn, words), "a full stop after a key");
            Expect.Equal(1, BandLetters.GapBetween(words, drawn), "words before a key");
            Expect.Equal(0, BandLetters.GapBetween(words, words), "words beside words");
            Expect.Equal(0, BandLetters.GapBetween(drawn, drawn), "a key beside a key");
        }
        finally
        {
            key.Free();
        }
    }
}
