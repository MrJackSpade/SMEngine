using Engine.Ui;

namespace Engine.Tests.Ui;

/// <summary>Checks of words with tags in them (<see cref="TaggedWords"/>) and of their typing (<see cref="TypedText"/>).</summary>
public sealed class TaggedWordsChecks
{
    /// <summary>Tags are taken out of the words, each kept with where it stood; two brackets are one shown.</summary>
    [Check]
    public void TagsAreTakenOutOfTheWords()
    {
        (string text, IReadOnlyList<TypingMark> marks) = TaggedWords.Parse("AB[wait 3]C[[D[portrait a/b.png]");

        Expect.Equal("ABC[D", text);
        Expect.Equal("2 wait 3, 5 portrait a/b.png", string.Join(", ", marks.Select(mark => $"{mark.At} {mark.Tag} {mark.Value}")));
        Expect.Throws<FormatException>(() => TaggedWords.Parse("AB[wait 3"));
    }

    /// <summary>A wait holds the typing for its updates, and a pace sets how long each character after it takes.</summary>
    [Check]
    public void AWaitHoldsTheTypingAndAPaceSetsItsSpeed()
    {
        var typed = new TypedText { UpdatesPerCharacter = 1 };
        (string text, IReadOnlyList<TypingMark> marks) = TaggedWords.Parse("AB[wait 3]C[pace 2]DE");
        typed.Type(text, marks);

        var shown = new List<int>();
        for (int update = 0; update < 11; update++)
        {
            typed.Step(null);
            shown.Add(typed.Shown);
        }

        // A, B, three updates of waiting, C, then D and E two updates each.
        Expect.Equal("1 2 2 2 2 3 4 4 5 5 5", string.Join(" ", shown));
        Expect.True(typed.IsOver);
        typed.Free();
    }

    /// <summary>Shown all at once, the words are whole and every tag that is not typing's own has been given out.</summary>
    [Check]
    public void ShownAllAtOnceEveryOtherTagIsGivenOut()
    {
        var given = new List<string>();
        var typed = new TypedText { Marked = mark => given.Add($"{mark.Tag} {mark.Value}") };
        (string text, IReadOnlyList<TypingMark> marks) = TaggedWords.Parse("A[wait 600]B[portrait x.png]C");
        typed.Type(text, marks);
        typed.Step(null);

        typed.ShowAll();

        Expect.True(typed.IsOver);
        Expect.Equal(3, typed.Shown);
        Expect.Equal("portrait x.png", string.Join(", ", given));
        typed.Free();
    }

    /// <summary>Words with no tags are typed as they always were.</summary>
    [Check]
    public void WordsWithNoTagsAreTypedAsBefore()
    {
        var plain = new TypedText { UpdatesPerCharacter = 2 };
        var tagged = new TypedText { UpdatesPerCharacter = 2 };
        plain.Type("AB CD");
        tagged.Type("AB CD", []);

        for (int update = 0; update < 12; update++)
        {
            plain.Step(null);
            tagged.Step(null);
            Expect.Equal(plain.Shown, tagged.Shown);
            Expect.Equal(plain.IsOver, tagged.IsOver);
        }

        plain.Free();
        tagged.Free();
    }
}
