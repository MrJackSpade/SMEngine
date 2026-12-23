using Engine.Shared;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Steps of colours played over time on whatever they are shown on: each step shows some colours of the pictures as
/// other colours for a number of updates (<see cref="ColourChange"/>). Whoever owns one gives it its turn each
/// update; a room's <c>ColourEffect</c> plays one on the room's pictures, and a screen that is no room plays its own
/// on what it shows. The colours are changed by a shader where the pictures are drawn; no picture is kept twice.
/// </summary>
/// <remarks>
/// Its steps are data:
/// <code>
/// { "steps": [ { "updates": 8, "colours": { "tiles/caves": { "f8a800": "f8d038", "c05800/1": "e08010" } }, "sound": "room_thunder" },
///              { "updates": 8, "colours": { } } ],
///   "loops_to": 0 }
/// </code>
/// Each step lasts its "updates". A step may name a "sound", which is handed back as the step begins for its owner
/// to ask for. After the last step it goes back to the step "loops_to" names; with none it stays on its last step.
/// Its first update shows its first step.
/// </remarks>
public sealed class ColourSteps
{
    /// <summary>The steps, in order: how many updates each lasts, the colours it shows and its sound, empty for none.</summary>
    private readonly List<(int Updates, ColourChange Colours, string Sound)> _steps = [];

    /// <summary>What they are shown on, each once.</summary>
    private readonly List<IRecoloured> _shownOn = [];

    /// <summary>The place of the step the last goes back to, the first being 0; null to stay on the last.</summary>
    private readonly int? _loopsTo;

    /// <summary>The name its changes are kept under on what it is shown on.</summary>
    private readonly string _source;

    /// <summary>What <see cref="At"/> gives.</summary>
    private int _at = -1;

    /// <summary>The updates left of the step shown, this one among them.</summary>
    private int _left;

    /// <summary>Reads the steps from <paramref name="data"/>; its changes are kept under <paramref name="source"/> on what it is shown on.</summary>
    /// <param name="data">The steps as a data file writes them, one at least.</param>
    /// <param name="source">The name, which no other change of the same things' colours may have.</param>
    /// <exception cref="InvalidDataException">There is no step, one lasts no update, or they loop to a step there is not.</exception>
    public ColourSteps(ColourStepsData data, string source)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrEmpty(source);
        _source = source;
        foreach (ColourStepData step in data.Steps)
        {
            if (step.Updates < 1)
                throw new InvalidDataException($"A step of the colours of {source} lasts {step.Updates} updates, where it must last at least 1.");
            _steps.Add((step.Updates, ColourChange.From(step.Colours), step.Sound ?? ""));
        }

        if (_steps.Count == 0)
            throw new InvalidDataException($"The colours of {source} list no step.");
        _loopsTo = data.LoopsTo;
        if (_loopsTo is { } loop && (loop < 0 || loop >= _steps.Count))
            throw new InvalidDataException($"The colours of {source} loop to {loop}, which names no step of them.");
    }

    private ColourSteps(IReadOnlyList<ColourChange> levels, int updatesEach, string source)
    {
        _source = source;
        _steps.AddRange(levels.Select(level => (updatesEach, level, "")));
        _loopsTo = 0;
    }

    /// <summary>
    /// Steps that go round through <paramref name="levels"/>, each shown for <paramref name="updatesEach"/>, as a
    /// glow's levels are; its changes are kept under <paramref name="source"/> on what it is shown on.
    /// </summary>
    /// <exception cref="InvalidDataException">There is no level, or each lasts less than one update.</exception>
    public static ColourSteps Round(IReadOnlyList<ColourChange> levels, int updatesEach, string source)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentException.ThrowIfNullOrEmpty(source);
        if (levels.Count == 0)
            throw new InvalidDataException($"The colours of {source} list no step.");
        if (updatesEach < 1)
            throw new InvalidDataException($"A step of the colours of {source} lasts {updatesEach} updates, where it must last at least 1.");
        return new ColourSteps(levels, updatesEach, source);
    }

    /// <summary>The colours of the step shown now, for an owner that shows them itself on what comes and goes.</summary>
    /// <exception cref="InvalidOperationException">It has not begun.</exception>
    public ColourChange Now => _at >= 0 ? _steps[_at].Colours : throw new InvalidOperationException($"The colours of {_source} have not begun.");

    /// <summary>Whether its last update (<see cref="Step"/>) or move (<see cref="GoTo"/>) began a step.</summary>
    public bool BeganStepNow { get; private set; }

    /// <summary>Whether its first step has been shown since it was made or last stopped.</summary>
    public bool HasBegun => _at >= 0;

    /// <summary>The step shown now, counted from the first; -1 before it has begun.</summary>
    public int At => _at;

    /// <summary>Whether it shows its last step.</summary>
    public bool IsOnLastStep => _at == _steps.Count - 1;

    /// <summary>Whether steps that do not go round have been played to the end of the last of them, where they stay.</summary>
    public bool HasPlayedThrough => _loopsTo is null && IsOnLastStep && _left <= 1;

    /// <summary>Shows the steps on <paramref name="target"/> as well, from the next step begun on.</summary>
    /// <param name="target">What it is shown on; one it is shown on already changes nothing.</param>
    public void ShowOn(IRecoloured target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!_shownOn.Contains(target))
            _shownOn.Add(target);
    }

    /// <summary>
    /// Plays one update: the first shows the first step, and each later one counts the step shown down and begins
    /// the next when it is over. Returns the sound of a step begun on this update; empty when none began or it names none.
    /// </summary>
    public string Step()
    {
        BeganStepNow = false;
        if (_at < 0)
            return Begin(0);
        if (--_left > 0)
            return "";
        int next = _at + 1;
        if (next == _steps.Count)
        {
            // With nowhere to go back to, it stays on its last step.
            if (_loopsTo is not { } loop)
            {
                _left = 1;
                return "";
            }

            next = loop;
        }

        return Begin(next);
    }

    /// <summary>
    /// Shows its first step's colours on what it is shown on, before it has begun: for one whose pictures are shown
    /// before its first update, which still begins that step as it would have (#4604). Asks for nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">It has begun.</exception>
    public void ShowFirst()
    {
        if (HasBegun)
            throw new InvalidOperationException("Its first step is shown before it begins, not after.");
        foreach (IRecoloured target in _shownOn)
            ShowAtOnce(target, 0);
    }

    /// <summary>Begins again at the first step, and returns its sound.</summary>
    public string Restart() => Begin(0);

    /// <summary>Takes its colours back from everything it is shown on; played again, it begins at its first step.</summary>
    public void Stop()
    {
        foreach (IRecoloured target in _shownOn)
            target.Recolour(_source, []);
        _at = -1;
        (_shownAtOnce, _steadied) = (-1, null);
    }

    /// <summary>
    /// Goes to the step that <paramref name="elapsed"/> updates of going round from its first step come to: for steps
    /// timed by a count of their owner's, where <see cref="Step"/> keeps its own. The step is begun where it is
    /// another than the one shown. Returns whether one was.
    /// </summary>
    /// <exception cref="InvalidOperationException">Its steps do not go round from the last to the first.</exception>
    public bool GoTo(int elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsed);
        if (_loopsTo != 0)
            throw new InvalidOperationException($"The colours of {_source} do not go round from their last step to their first, so a count of updates names no step of them.");
        BeganStepNow = false;
        int within = elapsed % _steps.Sum(step => step.Updates), at = 0;
        while (within >= _steps[at].Updates)
            within -= _steps[at++].Updates;
        if (at == _at)
            return false;
        Begin(at);
        return true;
    }

    /// <summary>
    /// Whether its steps are steadied (SOFT FLASHES, <see cref="World.WorldLight.SoftensFlashes"/>): a step's colours are not
    /// shown at once as it begins, but neared once an update by <see cref="Steady"/>, every channel of every colour moving a
    /// fifth of a full one at most (<see cref="World.SoftFlashes"/>), so a lightning's flash rises and falls over several
    /// updates. Only what is shown changes: its steps, their timing and their sounds are as they are.
    /// </summary>
    public bool Steadies { get; set; }

    /// <summary>The step whose colours were last shown at once, which a steadying begins from; -1 for none.</summary>
    private int _shownAtOnce = -1;

    /// <summary>
    /// While it is steadied, for each thing it is shown on, what each colour it changes there shows now, by the colour and
    /// its region; none while it is not steadied.
    /// </summary>
    private Dictionary<IRecoloured, Dictionary<(Color From, int Region), Color>>? _steadied;

    /// <summary>
    /// Once an update, after it has stepped: while it is steadied, moves the colours shown on everything toward the step it
    /// is on, and the colours that step leaves as they are back to them as gradually. Let go of steadying, it shows the step
    /// it is on at once.
    /// </summary>
    public void Steady()
    {
        if (!Steadies)
        {
            if (_steadied is null)
                return;
            _steadied = null;
            if (_at >= 0)
            {
                foreach (IRecoloured target in _shownOn)
                    ShowAtOnce(target, _at);
            }

            return;
        }

        if (_at < 0)
            return;
        _steadied ??= [];
        foreach (IRecoloured target in _shownOn)
        {
            if (!_steadied.TryGetValue(target, out Dictionary<(Color From, int Region), Color>? shown))
                _steadied[target] = shown = _shownAtOnce >= 0 ? Keyed(_steps[_shownAtOnce].Colours.On(target)) : [];
            Dictionary<(Color From, int Region), Color> wanted = Keyed(_steps[_at].Colours.On(target));
            bool moved = false;
            foreach ((Color From, int Region) key in wanted.Keys.Union(shown.Keys).ToList())
            {
                Color to = wanted.GetValueOrDefault(key, key.From);
                Color now = World.SoftFlashes.Steadied(shown.GetValueOrDefault(key, key.From), to);
                if (!wanted.ContainsKey(key) && now == key.From)
                    moved |= shown.Remove(key);
                else if (!shown.TryGetValue(key, out Color was) || was != now)
                    (shown[key], moved) = (now, true);
            }

            if (moved)
                target.Recolour(_source, [.. shown.Select(swap => new ColourSwap(swap.Key.From, swap.Value, swap.Key.Region))]);
        }
    }

    /// <summary>Begins a step: its colours are shown, unless they are steadied (<see cref="Steady"/>), and its sound returned.</summary>
    /// <param name="step">The step's place, the first being 0.</param>
    private string Begin(int step)
    {
        BeganStepNow = true;
        _at = step;
        _left = _steps[step].Updates;
        if (!Steadies)
        {
            foreach (IRecoloured target in _shownOn)
                ShowAtOnce(target, step);
        }

        return _steps[step].Sound;
    }

    /// <summary>Shows step <paramref name="step"/> on <paramref name="target"/> at once.</summary>
    /// <param name="target">What it is shown on.</param>
    /// <param name="step">The step's place, the first being 0.</param>
    private void ShowAtOnce(IRecoloured target, int step)
    {
        _steps[step].Colours.ShowOn(target, _source);
        _shownAtOnce = step;
    }

    /// <summary>The colours <paramref name="swaps"/> shows, by the colour and region each changes: the first of a colour, as the shader shows it.</summary>
    /// <param name="swaps">The colours a step changes on one thing, in the order the shader looks through them.</param>
    private static Dictionary<(Color From, int Region), Color> Keyed(IReadOnlyList<ColourSwap> swaps)
    {
        var keyed = new Dictionary<(Color From, int Region), Color>();
        foreach (ColourSwap swap in swaps)
            keyed.TryAdd((swap.From, swap.Region), swap.To);
        return keyed;
    }
}
