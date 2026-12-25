namespace Engine.World;

/// <summary>
/// A question of play the game asks by name, answered the plain way, which is no unless it says otherwise, unless the game answers it itself or a mod does (#4978): whether a landing holds the
/// player still, whether a dash costs energy. What asks it knows both answers; which is played is data's to say
/// (<see cref="DecisionAnswers"/>), so that a mod changes a rule and nothing is written for it in what the rule is of.
/// One may be asked about one thing at a time, its plain answer then what asks it gives for that thing.
/// </summary>
/// <param name="Name">What data calls it, in lower-case words joined by underscores.</param>
/// <param name="Plainly">Its answer where neither the game nor a mod answers it: the plain way. No, unless it says otherwise.</param>
public sealed record Decision(string Name, bool Plainly = false);
