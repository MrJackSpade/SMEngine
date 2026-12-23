using Engine.Json;

namespace Engine.Tests.Content;

/// <summary>
/// Checks of the JSON the shared core's generator writes into every [JsonSerializable] class (#4793): what it writes,
/// that it reads back what it wrote, and that a mistake in what it reads is named.
/// </summary>
public sealed class JsonChecks
{
    /// <summary>A class with every kind of value is written letter for letter as <see cref="SampleText"/> has it.</summary>
    [Check]
    public void AClassIsWrittenIndentedInSnakeCaseInTheOrderItDeclaresItsProperties()
    {
        Expect.Equal(SampleText.ReplaceLineEndings("\n"), Sample().Serialize());
    }

    /// <summary>That text read into a new object gives its values, and is written from it again the same.</summary>
    [Check]
    public void WhatIsWrittenReadsBackAsTheSame()
    {
        var read = new JsonSample();
        read.Deserialize(SampleText);
        Expect.Equal(SampleText.ReplaceLineEndings("\n"), read.Serialize());
        Expect.Equal(-7, read.Count);
        Expect.Equal(JsonShade.DeepBlue, read.Shade);
        Expect.Equal("b", read.ByShade[JsonShade.LightGreen]);
        Expect.Equal("tab\tand \"quotes\"\n", read.Label);
    }

    /// <summary>A null of a type that may be null is not written at all, and one of a type that may not throws.</summary>
    [Check]
    public void ANullIsLeftOutOnlyWhereItsTypeIsNullable()
    {
        string written = new JsonPart { Name = "x" }.Serialize();
        Expect.Equal("{\n  \"name\": \"x\"\n}", written);
        Expect.Throws<InvalidOperationException>(() => new JsonPart { Name = null! }.Serialize());
    }

    /// <summary>A value that may be null is null where the text leaves it out; any other left out is an error that says which, where it is within the text and on what line.</summary>
    [Check]
    public void AMissingValueFailsUnlessItsTypeIsNullable()
    {
        var part = new JsonPart();
        part.Deserialize("{ \"name\": \"x\" }");
        Expect.Equal(null, part.Note);
        Expect.Equal("The JSON has no value named \"name\" (line 1).", Failure(() => new JsonPart().Deserialize("{ \"note\": 3 }")));
        Expect.Equal("\"parts[1]\" has no value named \"name\" (line 3).",
            Failure(() => new JsonHolder().Deserialize("{\n  \"parts\": [{ \"name\": \"a\" },\n    { \"note\": 1 }],\n  \"main\": { \"name\": \"m\" }\n}")));
    }

    /// <summary>A class so marked is written with no space or line between its values, those of the classes within it too, and reads back the same.</summary>
    [Check]
    public void AClassMarkedJsonLineIsWrittenOnOneLineAndReadsBack()
    {
        var line = new JsonLinePart { Name = "a b", Parts = [new JsonPart { Name = "p", Note = 2 }], ByName = new() { ["x"] = 1 } };
        string written = line.Serialize();
        Expect.Equal("{\"name\":\"a b\",\"parts\":[{\"name\":\"p\",\"note\":2}],\"by_name\":{\"x\":1}}", written);
        var read = new JsonLinePart();
        read.Deserialize(written);
        Expect.Equal(written, read.Serialize());
    }

    /// <summary>A name the class has not is an error that says it; a class marked tolerant passes over such values, however deep, and reads its own.</summary>
    [Check]
    public void AnUnknownValueFailsUnlessTheClassIsTolerant()
    {
        Expect.Equal("\"colour\" is not a value that belongs here (line 1).",
            Failure(() => new JsonPart().Deserialize("{ \"name\": \"x\", \"colour\": [1, { \"a\": 2 }] }")));
        var tolerant = new JsonTolerantPart();
        tolerant.Deserialize("{ \"extra\": { \"deep\": [1, 2, { \"x\": null }] }, \"name\": \"x\", \"more\": true }");
        Expect.Equal("x", tolerant.Name);
    }

    /// <summary>Comments of both kinds and a comma after the last value are passed over.</summary>
    [Check]
    public void CommentsAndATrailingCommaAreRead()
    {
        var part = new JsonPart();
        part.Deserialize("""
            {
              // A comment, which a person editing the file may leave.
              "name": "x", /* and another */
              "note": 4,
            }
            """);
        Expect.Equal(4, part.Note);
    }

    /// <summary>Text where a number belongs is an error that says which value it is, by the way to it, and its line.</summary>
    [Check]
    public void AValueOfTheWrongKindIsNamedWithItsLine()
    {
        Expect.Equal("\"main.note\" is not a number (line 3).",
            Failure(() => new JsonHolder().Deserialize("{\n  \"parts\": [],\n  \"main\": { \"name\": \"m\", \"note\": \"four\" }\n}")));
    }

    /// <summary>Text held as values of no class gives each its own line, those in lists and objects among them, blank lines and comments counted.</summary>
    [Check]
    public void EachValueHeldWholeSaysTheLineItBeginsOn()
    {
        var held = (JsonObject)JsonValue.Parse("{\n\"a\": 1, \"b\": [\n2,\n\n{ \"c\":\ntrue }],\n// said\n\"d\": \"e\" }");
        var items = (JsonArray)held["b"]!;
        Expect.Equal("1 2 2 3 5 6 8", $"{held.Line} {held["a"]!.Line} {items.Line} {items.Items[0].Line} {items.Items[1].Line} {((JsonObject)items.Items[1])["c"]!.Line} {held["d"]!.Line}");
    }

    /// <summary>A word no member of an enum has is an error that gives it and lists the words there are.</summary>
    [Check]
    public void AnUnknownNameOfAnEnumIsNamedWithTheNamesItMayBe()
    {
        Expect.Equal("\"shade\" is \"red\", which is not one of: deep_blue, light_green (line 1).",
            Failure(() => new JsonShadeOnly().Deserialize("{ \"shade\": \"red\" }")));
    }

    /// <summary>One name given twice in an object is an error, and neither value wins.</summary>
    [Check]
    public void AValueGivenTwiceFails()
    {
        Expect.Equal("\"name\" is given twice (line 1).", Failure(() => new JsonPart().Deserialize("{ \"name\": \"x\", \"name\": \"y\" }")));
    }

    /// <summary>A class that derives from another is written with the other's values first, read with them in any order, and wants them as the other does.</summary>
    [Check]
    public void ADerivedClassWritesAndReadsItsBaseClassesValuesFirst()
    {
        var derived = new JsonDerivedPart { Name = "x", Extra = 2 };
        Expect.Equal("{\n  \"name\": \"x\",\n  \"extra\": 2\n}", derived.Serialize());
        var read = new JsonDerivedPart();
        read.Deserialize("{ \"extra\": 5, \"name\": \"y\" }");
        Expect.Equal("y5", read.Name + read.Extra);
        Expect.Equal("The JSON has no value named \"name\" (line 1).", Failure(() => new JsonDerivedPart().Deserialize("{ \"extra\": 5 }")));
    }

    /// <summary>A value whose type has a converter is written and read as the converter has it: three halves as 1.5, and 2.5 as five.</summary>
    [Check]
    public void ATypeWithAConverterIsWrittenByIt()
    {
        var held = new JsonConverted { Size = new JsonHalves(3) };
        Expect.Equal("{\n  \"size\": 1.5\n}", held.Serialize());
        var read = new JsonConverted();
        read.Deserialize("{ \"size\": 2.5 }");
        Expect.Equal(5, read.Size.Halves);
    }

    /// <summary>What the error of a reading says.</summary>
    /// <param name="read">The reading, which must fail.</param>
    /// <exception cref="CheckFailedException">It did not fail.</exception>
    private static string Failure(Action read)
    {
        try
        {
            read();
        }
        catch (JsonReadException exception)
        {
            return exception.Message;
        }

        throw new CheckFailedException("The JSON was read without failing.");
    }

    /// <summary>An object with a value of every kind, a null, an empty list and one that is not written among them.</summary>
    private static JsonSample Sample() => new()
    {
        Count = -7,
        Big = 5_000_000_000,
        Small = 200,
        On = true,
        Speed = 1.25,
        Exact = 0.1m,
        Label = "tab\tand \"quotes\"\n",
        Shade = JsonShade.DeepBlue,
        Maybe = null,
        MaybeNumber = 3,
        Numbers = [1, 2, 3],
        Words = ["a", "b"],
        Empty = [],
        ByName = new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 },
        ByShade = new Dictionary<JsonShade, string> { [JsonShade.LightGreen] = "b" },
        ByNumber = new Dictionary<int, bool> { [4] = false },
        Main = new JsonPart { Name = "m", Note = 1 },
        Parts = [new JsonPart { Name = "p" }],
        Spaced = "s",
        Ignored = "never written",
    };

    /// <summary>What <see cref="Sample"/> is written as.</summary>
    private const string SampleText = """
        {
          "count": -7,
          "big": 5000000000,
          "small": 200,
          "on": true,
          "speed": 1.25,
          "exact": 0.1,
          "label": "tab\tand \"quotes\"\n",
          "shade": "deep_blue",
          "maybe_number": 3,
          "numbers": [
            1,
            2,
            3
          ],
          "words": [
            "a",
            "b"
          ],
          "empty": [],
          "by_name": {
            "one": 1,
            "two": 2
          },
          "by_shade": {
            "light_green": "b"
          },
          "by_number": {
            "4": false
          },
          "main": {
            "name": "m",
            "note": 1
          },
          "parts": [
            {
              "name": "p"
            }
          ],
          "used by": "s"
        }
        """;
}

/// <summary>A class of every kind of value, for <see cref="JsonChecks"/>.</summary>
[JsonSerializable]
public sealed partial class JsonSample
{
    /// <summary>A whole number, which the sample has under 0.</summary>
    public int Count { get; set; }

    /// <summary>A whole number too great for an <c>int</c>.</summary>
    public long Big { get; set; }

    /// <summary>A whole number of one byte.</summary>
    public byte Small { get; set; }

    /// <summary>True or false.</summary>
    public bool On { get; set; }

    /// <summary>A number with a fraction.</summary>
    public double Speed { get; set; }

    /// <summary>A number whose tenths are kept exactly.</summary>
    public decimal Exact { get; set; }

    /// <summary>Text, which the sample has with a tab, quotes and a line's end in it.</summary>
    public string Label { get; set; } = "";

    /// <summary>A member of an enum, written as its name.</summary>
    public JsonShade Shade { get; set; }

    /// <summary>Text that may be null, which the sample leaves so.</summary>
    public string? Maybe { get; set; }

    /// <summary>A number that may be null, which the sample gives.</summary>
    public int? MaybeNumber { get; set; }

    /// <summary>A list of numbers.</summary>
    public List<int> Numbers { get; set; } = [];

    /// <summary>An array of text.</summary>
    public string[] Words { get; set; } = [];

    /// <summary>A list known only by its interface, which the sample leaves empty.</summary>
    public IReadOnlyList<string> Empty { get; set; } = [];

    /// <summary>A dictionary by text, whose keys are written as they are.</summary>
    public Dictionary<string, int> ByName { get; set; } = [];

    /// <summary>A dictionary by an enum, known only by its interface.</summary>
    public IReadOnlyDictionary<JsonShade, string> ByShade { get; set; } = new Dictionary<JsonShade, string>();

    /// <summary>A dictionary by a number, which is written as text.</summary>
    public Dictionary<int, bool> ByNumber { get; set; } = [];

    /// <summary>Another class so written.</summary>
    public JsonPart Main { get; set; } = new();

    /// <summary>A list of another class so written.</summary>
    public List<JsonPart> Parts { get; set; } = [];

    /// <summary>Text under a name of its own, with a space in it.</summary>
    [JsonName("used by")]
    public string Spaced { get; set; } = "";

    /// <summary>Not written: it is marked so.</summary>
    [JsonIgnore]
    public string Ignored { get; set; } = "";

    /// <summary>Not written: it has no setter.</summary>
    public int Computed => Count * 2;
}

/// <summary>An enum whose members' names are two words each, for <see cref="JsonChecks"/>.</summary>
public enum JsonShade
{
    /// <summary>Written as "deep_blue".</summary>
    DeepBlue,

    /// <summary>Written as "light_green".</summary>
    LightGreen
}

/// <summary>A class with one value that must be given and one that need not.</summary>
[JsonSerializable]
public partial class JsonPart
{
    /// <summary>The value that must be given.</summary>
    public string Name { get; set; } = "";

    /// <summary>The value that need not; null where it is left out.</summary>
    public int? Note { get; set; }
}

/// <summary>A class that adds a value to those of the class it derives from.</summary>
[JsonSerializable]
public sealed partial class JsonDerivedPart : JsonPart
{
    /// <summary>The value it adds, which must be given.</summary>
    public int Extra { get; set; }
}

/// <summary>A class that passes over the values it does not know.</summary>
[JsonSerializable]
[JsonTolerant]
public sealed partial class JsonTolerantPart
{
    /// <summary>The one value it knows.</summary>
    public string Name { get; set; } = "";
}

/// <summary>A class written on one line, with a class, a list and a dictionary in it.</summary>
[JsonSerializable]
[JsonLine]
public sealed partial class JsonLinePart
{
    /// <summary>Text, whose own spaces are kept.</summary>
    public string Name { get; set; } = "";

    /// <summary>A list of a class not itself marked so, written on the line all the same.</summary>
    public List<JsonPart> Parts { get; set; } = [];

    /// <summary>A dictionary, on the line too.</summary>
    public Dictionary<string, int> ByName { get; set; } = [];
}

/// <summary>A class of others, by which an error's way to its value is checked.</summary>
[JsonSerializable]
public sealed partial class JsonHolder
{
    /// <summary>Others in a list, "parts[0]" and on in an error.</summary>
    public List<JsonPart> Parts { get; set; } = [];

    /// <summary>Another by itself, "main" in an error.</summary>
    public JsonPart Main { get; set; } = new();
}

/// <summary>A class of an enum's value alone.</summary>
[JsonSerializable]
public sealed partial class JsonShadeOnly
{
    /// <summary>One of the shades, read from its name; a word that names none is refused.</summary>
    public JsonShade Shade { get; set; }
}

/// <summary>A class of one value whose type has a converter.</summary>
[JsonSerializable]
public sealed partial class JsonConverted
{
    /// <summary>The value, written as its converter has it.</summary>
    public JsonHalves Size { get; set; }
}

/// <summary>A count of halves, written as a number such as 1.5: a type with a converter of its own.</summary>
/// <param name="Halves">How many halves.</param>
[JsonConverter(typeof(JsonHalvesConverter))]
public readonly record struct JsonHalves(int Halves);

/// <summary>Writes a count of halves as the number they come to.</summary>
public sealed class JsonHalvesConverter : IJsonConverter<JsonHalves>
{
    /// <summary>Writes the number: half as much as there are halves.</summary>
    /// <param name="writer">What it is written to.</param>
    /// <param name="value">The count, 3 being written as 1.5.</param>
    public static void Write(JsonWriter writer, JsonHalves value) => writer.Number(value.Halves / 2m);

    /// <summary>Reads the number, and gives twice as many halves, any fraction of one dropped.</summary>
    /// <param name="reader">What it is read from.</param>
    public static JsonHalves Read(JsonReader reader) => new((int)(reader.ReadDecimal() * 2));
}
