using Engine.Mods;

namespace Engine.Looks;

/// <summary>What a look is told of an enemy's death (<see cref="LookSignals.EnemyDied"/>, #5311), as it was when it died.</summary>
/// <param name="Body">The rectangle of its own body as it died; nil for one with none.</param>
/// <param name="Definition">Its definition, by its file's path, as <c>enemies/crawler.json</c>.</param>
/// <param name="Death">The death its remains play, by its file's path, as its definition gives it for what destroyed it, as <c>effects/enemy_death_big.json</c>; empty for one that plays none.</param>
/// <param name="Colours">The colours of the pictures it showed as it died, each picture's most used first, one picture after another; none where it showed none.</param>
/// <param name="Enemy">The enemy, as the room handed it to a look while it lived (<c>room:enemies()</c>): the same handle, to match with what the look kept of it; gone, it can be asked nothing.</param>
/// <param name="Frozen">Whether it was frozen as it died.</param>
/// <param name="Hit">The hit that emptied its health; nil where nothing struck it, as where an end of a boss's ends it.</param>
/// <param name="Pictures">Each picture it was showing as it died, in the order it draws them, which a pen draws as the game showed it; none where it was showing none.</param>
[ModRecord("death")]
public sealed record DeathFacts(LookRect? Body, string Definition, string Death, IReadOnlyList<LookColour> Colours, SeenEnemy Enemy, bool Frozen, KillingHit? Hit, IReadOnlyList<SeenPicture> Pictures);
