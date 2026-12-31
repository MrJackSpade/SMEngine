using Engine.Content;
using Engine.Mods;
using Engine.Scripting;

namespace Engine.Input;

/// <summary>
/// A mod's code that says what the player asks for (#5088, #5700): once an update it is told what each of some things is doing,
/// by name, the player as they stand and one table more, and gives intents. What is kept in <c>self</c> is there on the next
/// update. Tables do not cross to code by themselves, so it is called through code of its own.
/// </summary>
public abstract class ControlCode
{
    /// <summary>
    /// What calls the code, in its own language, as tables do not cross to it: <c>input</c> notes what a named thing is doing, and
    /// <c>ask</c> has the code's own function answer, its answer written as words: each intent's name and, after a colon,
    /// <c>y</c> for true, <c>n</c> for false, and for an input's state <c>s</c> with <c>h</c> where held and <c>p</c> where pressed,
    /// and, for one pushed, how far across and down, each after a comma.
    /// </summary>
    private const string Caller = """
        --!strict
        local inputs: { [any]: any } = setmetatable({}, { __mode = "k" }) :: any
        local Caller = {}

        function Caller.input(self: any, lacks: string, name: string, held: boolean, pressed: boolean, x: number, y: number)
            if not inputs[self] then
                inputs[self] = setmetatable({}, { __index = function(_, asked)
                    error(`{lacks} "{asked}"`, 2)
                end })
            end
            rawset(inputs[self], name, { held = held, pressed = pressed, x = x, y = y })
        end

        function Caller.ask(self: any, file: string, asks: string, situation: any, more: any): string
            local answered = self[asks](self, inputs[self], situation, more)
            if type(answered) ~= "table" then
                error(`{file}:1: {asks} gives no table of intents`, 0)
            end
            local words = {}
            for name, state in answered do
                local word
                if type(state) == "boolean" then
                    word = if state then "y" else "n"
                elseif type(state) == "table" and type(state.held) == "boolean" and type(state.pressed) == "boolean" then
                    word = "s" .. (if state.held then "h" else "") .. (if state.pressed then "p" else "")
                    if state.x ~= nil or state.y ~= nil then
                        local x, y = state.x, state.y
                        if type(x) ~= "number" or type(y) ~= "number" or not (math.abs(x) <= 1 and math.abs(y) <= 1) then
                            error(`{file}:1: {asks} answers "{name}" pushed other than from -1 to 1 across and down`, 0)
                        end
                        if x ~= 0 or y ~= 0 then
                            word ..= string.format(",%.9g,%.9g", x, y)
                        end
                    end
                else
                    error(`{file}:1: {asks} answers "{name}" with neither true, false nor an input`, 0)
                end
                table.insert(words, `{name}:{word}`)
            end
            return table.concat(words, " ")
        end

        function Caller.say(self: any, file: string, says: string): string
            local told = self[says]
            if told == nil then
                return ""
            end
            local said = told(self)
            if said == nil then
                return ""
            end
            if type(said) ~= "string" then
                error(`{file}:1: {says} gives what is not a name`, 0)
            end
            return said
        end

        return Caller
        """;

    /// <summary>The caller's file, as an error in it would name it, and its functions in each mod's code it has been loaded into.</summary>
    private const string CallerFile = "the game's caller of control code";

    /// <summary>The caller's functions <c>input</c>, <c>ask</c> and <c>say</c>, in that order, in each mod's code it has been loaded into.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LuauMod, Tuple<int, int, int>> Callers = [];

    /// <summary>The file of code, as an error in what it answers names it.</summary>
    private readonly string _file;

    /// <summary>The function of the code that answers.</summary>
    private readonly string _asks;

    /// <summary>What an error says before the name of a thing the code asks after that it is not told of.</summary>
    private readonly string _lacks;

    /// <summary>The code as it runs, with the <c>self</c> it keeps its things in.</summary>
    private readonly ModPart _part;

    /// <summary>The caller's functions <c>input</c> and <c>ask</c>, in that order, in this mod's code.</summary>
    private readonly Tuple<int, int, int> _caller;

    /// <summary>What the code was last told each thing is doing, by its name: it is told again only of one that changes.</summary>
    private readonly Dictionary<string, InputState> _given = new(StringComparer.Ordinal);

    /// <summary>The intents it answers with true, which are pressed on the first update they are.</summary>
    private readonly HeldIntents _asked = new();

    /// <summary>The names of the intents there are.</summary>
    private readonly IReadOnlySet<string> _intents;

    /// <summary>The code in <paramref name="content"/>'s file <paramref name="file"/>, which may answer any of <paramref name="intents"/>.</summary>
    /// <exception cref="ModCodeException">It cannot be run, or gives no function <paramref name="asks"/>.</exception>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="file">The file's path within the content.</param>
    /// <param name="intents">The names of the intents there are: the engine's, the game's and the mods'.</param>
    /// <param name="asks">The function of the code that answers.</param>
    /// <param name="lacks">What an error says before the name of a thing the code asks after that it is not told of.</param>
    private protected ControlCode(ContentLibrary content, string file, IReadOnlySet<string> intents, string asks, string lacks)
    {
        (_file, _asks, _lacks) = (file, asks, lacks);
        _intents = intents ?? throw new ArgumentNullException(nameof(intents));
        _part = new ModPart(content, file, this, ModCodeFor.Controls);
        if (_part.Find(asks) is null)
            throw _part.Lacks(asks);
        LuauMod code = _part.Things.Code;
        if (!Callers.TryGetValue(code, out Tuple<int, int, int>? caller))
        {
            int module = code.Load(CallerFile, Caller);
            Callers.Add(code, caller = Tuple.Create(
                code.Find(module, "input") ?? throw new InvalidOperationException("The caller of control code has no \"input\"."),
                code.Find(module, "ask") ?? throw new InvalidOperationException("The caller of control code has no \"ask\"."),
                code.Find(module, "say") ?? throw new InvalidOperationException("The caller of control code has no \"say\".")));
        }
        _caller = caller;
    }

    /// <summary>
    /// One update: tells the code what each of <paramref name="doing"/> is doing, the player's <paramref name="situation"/> and
    /// <paramref name="more"/>, and answers in <paramref name="intents"/> as it does.
    /// </summary>
    /// <exception cref="ModCodeException">The code failed, or answered what is no intent.</exception>
    /// <param name="doing">What each named thing is doing, the same names on every update.</param>
    /// <param name="situation">The player as they stand.</param>
    /// <param name="more">The table it is given last.</param>
    /// <param name="intents">What the player wants, which the answer is written into.</param>
    private protected void Ask(IEnumerable<(string Name, InputState State)> doing, SchemeSituation situation, IEnumerable<(string Name, ModValue Value)> more, SchemeIntents intents)
    {
        LuauMod code = _part.Things.Code;
        foreach ((string name, InputState state) in doing)
        {
            if (_given.TryGetValue(name, out InputState before) && before == state)
                continue;
            _given[name] = state;
            code.Call(_caller.Item1,
                [_part.Self, ModValue.Of(_lacks), ModValue.Of(name), ModValue.Of(state.Held), ModValue.Of(state.Pressed), ModValue.Of(state.X), ModValue.Of(state.Y)], []);
        }

        Span<ModValue> answer = new ModValue[1];
        code.Call(_caller.Item2, [_part.Self, ModValue.Of(_file), ModValue.Of(_asks), Table(Told(situation)), Table(more)], answer);
        var held = new List<GameAction>();
        foreach (string word in answer[0].Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = word.LastIndexOf(':');
            string name = word[..colon], state = word[(colon + 1)..];
            if (!_intents.Contains(name))
                throw new ModCodeException(code.Mod, $"{_file}:1: {_asks} answers \"{name}\", which is no intent");
            var intent = new GameAction(name);
            if (state == "y")
                held.Add(intent);
            else
            {
                string[] parts = state.Split(',');
                (float x, float y) = parts.Length == 1 ? (0, 0)
                    : (float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
                intents.Give(intent, new InputState(parts[0].Contains('h', StringComparison.Ordinal), parts[0].Contains('p', StringComparison.Ordinal), x, y));
            }
        }

        _asked.Give(intents, held);
    }

    /// <summary>
    /// What the code's function <paramref name="says"/> gives, given only <c>self</c>: a name, or nothing where the code has no such
    /// function or it gives nil.
    /// </summary>
    /// <exception cref="ModCodeException">The function failed, or gave what is not a name.</exception>
    /// <param name="says">The function's name.</param>
    /// <returns>The name it gave; empty for none.</returns>
    private protected string Say(string says)
    {
        Span<ModValue> answer = new ModValue[1];
        _part.Things.Code.Call(_caller.Item3, [_part.Self, ModValue.Of(_file), ModValue.Of(says)], answer);
        return answer[0].Text;
    }

    /// <summary>What the code is for is left, and what it kept with it.</summary>
    public void LetGo() => _part.LetGo();

    /// <summary>The player's situation as the code is given it: each field's name and its value.</summary>
    /// <param name="situation">The player as they stand.</param>
    protected abstract IEnumerable<(string Name, ModValue Value)> Told(SchemeSituation situation);

    /// <summary>
    /// What code is given of any player: their state, by its name without "State", a mod's code laid over it or not, in words ("spin_jumping"; ""
    /// with no one in play), their form, the way they aim and the way they face, whether they are on the ground and
    /// whether they are in another's hands.
    /// </summary>
    /// <param name="situation">The player as they stand.</param>
    protected static IEnumerable<(string Name, ModValue Value)> OfAnyPlayer(SchemeSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        return
        [
            ("state", ModValue.Of(situation.State is { } state ? Words(state.Name.EndsWith("State", StringComparison.Ordinal) ? state.Name[..^"State".Length] : state.Name) : "")),
            ("form", ModValue.Of(situation.Form)),
            ("aim", ModValue.Of(Words(situation.Aim.ToString()))),
            ("facing", ModValue.Of(Words(situation.Facing.ToString()))),
            ("on_ground", ModValue.Of(situation.OnGround)),
            ("in_anothers_hands", ModValue.Of(situation.InAnothersHands)),
        ];
    }

    /// <summary>A name written as its words are in the code, its parts in lower case parted by "_": SpinJumping is "spin_jumping".</summary>
    /// <param name="name">The name as it is in the game's code, each part begun with a capital.</param>
    protected static string Words(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return string.Concat(name.Select((letter, at) => char.IsUpper(letter) ? (at > 0 ? "_" : "") + char.ToLowerInvariant(letter) : letter.ToString()));
    }

    /// <summary>A table of the code's language with the given fields.</summary>
    /// <param name="fields">Each field's name and its value.</param>
    private static ModValue Table(IEnumerable<(string Name, ModValue Value)> fields) =>
        ModValue.Of([.. fields.Select(field => new KeyValuePair<ModValue, ModValue>(ModValue.Of(field.Name), field.Value))]);
}
