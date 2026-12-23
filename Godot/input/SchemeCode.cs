using Engine.Configuration;
using Engine.Content;
using Engine.Mods;
using Engine.Scripting;

namespace Engine.Input;

/// <summary>
/// The code of a control scheme that is a mod's (#5088): once an update it is given what each of the scheme's inputs is
/// doing, the player as they stand and the player's settings of the controls, and gives what the player wants. What is
/// kept in <c>self</c> is there on the next update. Tables do not cross to code by themselves, so it is called through
/// code of its own.
/// </summary>
/// <remarks>
/// What code is told of the player and of the settings is the game's to say, and so is the kind code knows a scheme as:
/// a game's own class made from this one is marked as that kind (<see cref="ModKindAttribute"/>), with the types of what
/// code is given written out (<see cref="ModCodeTypesAttribute"/>), and gives the two tables.
/// </remarks>
public abstract class SchemeCode
{
    /// <summary>
    /// What calls a scheme's code, in its own language, as tables do not cross to it: <c>input</c> notes what an input is
    /// doing, and <c>step</c> has the scheme's own <c>step</c> answer, its answer written as words: each intent's name and, after
    /// a colon, <c>y</c> for true, <c>n</c> for false, and for an input's state <c>s</c> with <c>h</c> where held and <c>p</c> where pressed.
    /// </summary>
    private const string Caller = """
        --!strict
        local inputs: { [any]: any } = setmetatable({}, { __mode = "k" }) :: any
        local Caller = {}

        function Caller.input(self: any, name: string, held: boolean, pressed: boolean, x: number, y: number)
            if not inputs[self] then
                inputs[self] = setmetatable({}, { __index = function(_, asked)
                    error(`the scheme declares no input "{asked}"`, 2)
                end })
            end
            rawset(inputs[self], name, { held = held, pressed = pressed, x = x, y = y })
        end

        function Caller.step(self: any, file: string, situation: any, configuration: any): string
            local answered = self:step(inputs[self], situation, configuration)
            if type(answered) ~= "table" then
                error(`{file}:1: step gives no table of intents`, 0)
            end
            local words = {}
            for name, state in answered do
                local word
                if type(state) == "boolean" then
                    word = if state then "y" else "n"
                elseif type(state) == "table" and type(state.held) == "boolean" and type(state.pressed) == "boolean" then
                    word = "s" .. (if state.held then "h" else "") .. (if state.pressed then "p" else "")
                else
                    error(`{file}:1: step answers "{name}" with neither true, false nor an input`, 0)
                end
                table.insert(words, `{name}:{word}`)
            end
            return table.concat(words, " ")
        end

        return Caller
        """;

    /// <summary>The caller's file, as an error in it would name it, and its functions in each mod's code it has been loaded into.</summary>
    private const string CallerFile = "the game's caller of control schemes";

    /// <summary>The caller's functions <c>input</c> and <c>step</c>, in that order, in each mod's code it has been loaded into.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LuauMod, Tuple<int, int>> Callers = [];

    /// <summary>The scheme's file of code, as an error in what it answers names it.</summary>
    private readonly string _file;

    /// <summary>The scheme's code as it runs, with the <c>self</c> it keeps its things in.</summary>
    private readonly ModPart _part;

    /// <summary>The caller's functions <c>input</c> and <c>step</c>, in that order, in this mod's code.</summary>
    private readonly Tuple<int, int> _caller;

    /// <summary>What the code was last told each input is doing, by its name: it is told again only of one that changes.</summary>
    private readonly Dictionary<string, InputState> _given = new(StringComparer.Ordinal);

    /// <summary>The intents it answers with true, which are pressed on the first update they are.</summary>
    private readonly HeldIntents _asked = new();

    /// <summary>The names of the intents there are.</summary>
    private readonly IReadOnlySet<string> _intents;

    /// <summary>The code in <paramref name="content"/>'s file <paramref name="file"/>, which may answer any of <paramref name="intents"/>.</summary>
    /// <exception cref="ModCodeException">It cannot be run, or gives no <c>step</c>.</exception>
    /// <param name="content">The game's content, with the mods laid over it.</param>
    /// <param name="file">The file's path within the content.</param>
    /// <param name="intents">The names of the intents there are: the engine's and the game's.</param>
    protected SchemeCode(ContentLibrary content, string file, IReadOnlySet<string> intents)
    {
        _file = file;
        _intents = intents ?? throw new ArgumentNullException(nameof(intents));
        _part = new ModPart(content, file, this, ModCodeFor.Controls);
        if (_part.Find("step") is null)
            throw _part.Lacks("step");
        LuauMod code = _part.Things.Code;
        if (!Callers.TryGetValue(code, out Tuple<int, int>? caller))
        {
            int module = code.Load(CallerFile, Caller);
            Callers.Add(code, caller = Tuple.Create(
                code.Find(module, "input") ?? throw new InvalidOperationException("The caller of control schemes has no \"input\"."),
                code.Find(module, "step") ?? throw new InvalidOperationException("The caller of control schemes has no \"step\".")));
        }
        _caller = caller;
    }

    /// <summary>
    /// One update: gives the code what each of <paramref name="declared"/> is doing, the player's <paramref name="situation"/> and
    /// the player's settings of the controls in <paramref name="configuration"/>, and answers in <paramref name="intents"/> as it does.
    /// </summary>
    /// <exception cref="ModCodeException">The code failed, or answered what is no intent.</exception>
    /// <param name="declared">The inputs the scheme's data declares.</param>
    /// <param name="inputs">What each input is doing on this update.</param>
    /// <param name="situation">The player as they stand.</param>
    /// <param name="configuration">The player's settings, of which it is given those of the controls.</param>
    /// <param name="intents">What the player wants, which the answer is written into.</param>
    public void Step(IReadOnlyList<SchemeInput> declared, SchemeInputs inputs, SchemeSituation situation, IConfiguration configuration, SchemeIntents intents)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(intents);
        LuauMod code = _part.Things.Code;
        foreach (SchemeInput input in declared)
        {
            InputState state = inputs[input.Name];
            if (_given.TryGetValue(input.Name, out InputState before) && before == state)
                continue;
            _given[input.Name] = state;
            code.Call(_caller.Item1, [_part.Self, ModValue.Of(input.Name), ModValue.Of(state.Held), ModValue.Of(state.Pressed), ModValue.Of(state.X), ModValue.Of(state.Y)], []);
        }

        Span<ModValue> answer = new ModValue[1];
        code.Call(_caller.Item2, [_part.Self, ModValue.Of(_file), Table(Told(situation)), Table(Told(configuration))], answer);
        var held = new List<GameAction>();
        foreach (string word in answer[0].Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = word.LastIndexOf(':');
            string name = word[..colon], state = word[(colon + 1)..];
            if (!_intents.Contains(name))
                throw new ModCodeException(code.Mod, $"{_file}:1: step answers \"{name}\", which is none of the game's intents");
            var intent = new GameAction(name);
            if (state == "y")
                held.Add(intent);
            else
                intents.Give(intent, new InputState(state.Contains('h', StringComparison.Ordinal), state.Contains('p', StringComparison.Ordinal)));
        }

        _asked.Give(intents, held);
    }

    /// <summary>The scheme is left, and what its code kept with it.</summary>
    public void LetGo() => _part.LetGo();

    /// <summary>The player's situation as the code is given it: each field's name and its value.</summary>
    /// <param name="situation">The player as they stand.</param>
    protected abstract IEnumerable<(string Name, ModValue Value)> Told(SchemeSituation situation);

    /// <summary>The player's settings of the controls as the code is given them: each field's name and its value.</summary>
    /// <param name="configuration">The player's settings as they stand on this update.</param>
    protected abstract IEnumerable<(string Name, ModValue Value)> Told(IConfiguration configuration);

    /// <summary>
    /// What code is given of any player: their state, by its class's name without "State", in words ("spin_jumping"; ""
    /// with no one in play), their form, the way they aim and the way they face, whether they are on the ground and
    /// whether they are in another's hands.
    /// </summary>
    /// <param name="situation">The player as they stand.</param>
    protected static IEnumerable<(string Name, ModValue Value)> OfAnyPlayer(SchemeSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        return
        [
            ("state", ModValue.Of(situation.State is { } state ? Words(state.GetType().Name.EndsWith("State", StringComparison.Ordinal) ? state.GetType().Name[..^"State".Length] : state.GetType().Name) : "")),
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
