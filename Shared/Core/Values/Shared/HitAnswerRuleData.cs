namespace Engine.Values;

/// <summary>One rule of how something answers a hit: the hits it is for, and what becomes of them.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class HitAnswerRuleData
{
    /// <summary>The kinds of hit the rule is for: a hit that carries any of them. Every hit when not given.</summary>
    public List<string>? Kinds { get; set; }

    /// <summary>Kinds the hit must carry besides, every one of them; none when not given.</summary>
    public List<string>? With { get; set; }

    /// <summary>
    /// What becomes of the hit: "passes" (it takes no notice), "swallowed" (it is spent with nothing shown), "turned"
    /// (it is turned back), "nothing" (it lands and does no harm), or "reactions" (as the reactions say).
    /// </summary>
    public string Outcome { get; set; } = "";

    /// <summary>Whether a hit that would do harm is answered as the reactions say after all; no when not given.</summary>
    public bool? UnlessHarmed { get; set; }
}
