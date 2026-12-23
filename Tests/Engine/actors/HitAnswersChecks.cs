using Engine.Actors;
using Engine.Shared;
using Engine.Values;

namespace Engine.Tests.Actors;

/// <summary>Checks of the answers a part may give a hit in place of its reactions.</summary>
public sealed class HitAnswersChecks
{
    private static readonly HitKind Beam = new("beam"), Piercing = new("piercing"), Bomb = new("bomb"), Rocket = new("rocket");

    private static Hit HitOf(params HitKind[] kinds) => new(10, HitSide.Player, kinds);

    [Check]
    public void TheFirstRuleAHitMatchesSaysWhatBecomesOfIt()
    {
        HitAnswers answers = HitAnswers.From(new Dictionary<string, List<HitAnswerRuleData>>
        {
            ["shell"] =
            [
                new HitAnswerRuleData { Kinds = ["bomb"], Outcome = "swallowed" },
                new HitAnswerRuleData { Kinds = ["beam", "rocket"], With = ["piercing"], Outcome = "passes" },
                new HitAnswerRuleData { Kinds = ["beam", "rocket"], Outcome = "turned", UnlessHarmed = true },
            ],
            ["soft"] = [],
        });

        Expect.Equal((HitOutcome.Swallowed, false), answers.To("shell", HitOf(Bomb)));
        Expect.Equal((HitOutcome.Passes, false), answers.To("shell", HitOf(Beam, Piercing)));
        Expect.Equal((HitOutcome.Turned, true), answers.To("shell", HitOf(Rocket)));

        // A hit that carries what a rule asks besides, and none of its kinds, is not the rule's.
        Expect.Equal((HitOutcome.AsReactions, false), answers.To("shell", HitOf(Piercing)));

        // An answer with no rules, and a part with no answer, leave every hit to the reactions.
        Expect.Equal((HitOutcome.AsReactions, false), answers.To("soft", HitOf(Beam)));
        Expect.Equal((HitOutcome.AsReactions, false), answers.To("", HitOf(Beam)));
        Expect.True(answers.Has("soft"));
        Expect.False(answers.Has("armour"));
    }

    [Check]
    public void TakingNothingAndTurningAreAlwaysThere()
    {
        Expect.Equal((HitOutcome.Nothing, false), HitAnswers.None.To(HitAnswers.Nothing, HitOf(Beam)));
        Expect.Equal((HitOutcome.Turned, false), HitAnswers.None.To(HitAnswers.Turns, HitOf(Bomb)));

        HitAnswers answers = HitAnswers.From(new Dictionary<string, List<HitAnswerRuleData>> { ["soft"] = [] });
        Expect.True(answers.Has(HitAnswers.Nothing));
        Expect.True(answers.Has(HitAnswers.Turns));
    }

    [Check]
    public void AnOutcomeThatIsNoneOfTheFiveIsAnError()
    {
        Expect.Throws<InvalidDataException>(() => HitAnswers.From(new Dictionary<string, List<HitAnswerRuleData>>
        {
            ["shell"] = [new HitAnswerRuleData { Outcome = "bounces" }],
        }));
    }
}
