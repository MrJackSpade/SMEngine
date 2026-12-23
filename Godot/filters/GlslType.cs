namespace Engine.Filters;

/// <summary>The kind of value a scalar, or each component of a vector, is.</summary>
public enum GlslScalar
{
    /// <summary>True or false.</summary>
    Bool,

    /// <summary>A whole number, below nothing or not.</summary>
    Int,

    /// <summary>A whole number never below nothing.</summary>
    Uint,

    /// <summary>A number with a fraction: GLSL's float.</summary>
    Float,
}

/// <summary>What shape a type is.</summary>
public enum GlslShape
{
    /// <summary>No value, as a function that returns nothing has.</summary>
    Void,

    /// <summary>One value.</summary>
    Scalar,

    /// <summary>Two to four values of one kind.</summary>
    Vector,

    /// <summary>A matrix of floats, of any number of columns and rows from two to four.</summary>
    Matrix,

    /// <summary>A 2D picture read by its coordinates.</summary>
    Sampler,

    /// <summary>A structure of the shader's own.</summary>
    Struct,
}

/// <summary>
/// A GLSL type, as far as the shaders drawn by the filters use them: a scalar, a vector or matrix, a 2D sampler or a
/// structure, any of them an array of a given length. A matrix's size is its columns, and it has its rows besides.
/// </summary>
/// <param name="Shape">What shape it is; for an array, what shape its innermost elements are.</param>
/// <param name="Scalar">The kind of its values, or of what a sampler reads; a float where it has none, as void and a structure.</param>
/// <param name="Size">1 for a scalar, a vector's components or a matrix's columns; 0 for any other shape.</param>
/// <param name="Struct">The structure it is; null for any other shape.</param>
/// <param name="ArrayLength">How many elements it has, the outermost's for an array of arrays; null for what is no array.</param>
public sealed record GlslType(GlslShape Shape, GlslScalar Scalar, int Size, GlslStructType? Struct = null, int? ArrayLength = null)
{
    /// <summary>A matrix's rows: the components of each of its columns.</summary>
    public int Rows { get; init; }

    /// <summary>
    /// For an array of arrays, the lengths of the arrays within it, outermost first. Godot's shaders have no arrays of
    /// arrays, so one is held as a single array of all their elements, row after row.
    /// </summary>
    public IReadOnlyList<int> InnerLengths { get; init; } = [];

    /// <summary>Whether it is an array of arrays.</summary>
    public bool IsArrayOfArrays => InnerLengths.Count > 0;

    /// <summary>Its lengths, outermost first: none if it is no array.</summary>
    public IEnumerable<int> Lengths => ArrayLength is { } length ? [length, .. InnerLengths] : [];

    /// <summary>How many elements the single array it is held in has.</summary>
    public int? HeldLength => IsArray ? Lengths.Aggregate(1, (all, length) => all * length) : null;

    /// <summary>Whether it is the same type as <paramref name="other"/>: its arrays' lengths compared one by one.</summary>
    /// <param name="other">The other type; null is never the same.</param>
    public bool Equals(GlslType? other) =>
        other is not null && Shape == other.Shape && Scalar == other.Scalar && Size == other.Size && Struct == other.Struct
        && ArrayLength == other.ArrayLength && Rows == other.Rows && InnerLengths.SequenceEqual(other.InnerLengths);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Shape, Scalar, Size, Struct, ArrayLength, Rows, InnerLengths.Count);

    /// <summary>
    /// The square a matrix is held in, in Godot's shaders, which have no other: as many columns and rows as the more of
    /// its own, the rest nought.
    /// </summary>
    public int Padded => Math.Max(Size, Rows);

    /// <summary>Whether it is a matrix with fewer columns or rows than the square it is held in.</summary>
    public bool IsPaddedMatrix => Shape == GlslShape.Matrix && Size != Rows;

    /// <summary>No value: what a function that returns nothing returns.</summary>
    public static readonly GlslType Void = new(GlslShape.Void, GlslScalar.Float, 0);

    /// <summary>One bool.</summary>
    public static readonly GlslType Bool = new(GlslShape.Scalar, GlslScalar.Bool, 1);

    /// <summary>One int.</summary>
    public static readonly GlslType Int = new(GlslShape.Scalar, GlslScalar.Int, 1);

    /// <summary>One uint.</summary>
    public static readonly GlslType Uint = new(GlslShape.Scalar, GlslScalar.Uint, 1);

    /// <summary>One float.</summary>
    public static readonly GlslType Float = new(GlslShape.Scalar, GlslScalar.Float, 1);

    /// <summary>A sampler of colours, a vec4 at each place.</summary>
    public static readonly GlslType Sampler2D = new(GlslShape.Sampler, GlslScalar.Float, 0);

    /// <summary>A sampler of 32-bit unsigned numbers: drawn as a sampler2D of the RGBA8 picture holding each number's four bytes (#4735).</summary>
    public static readonly GlslType USampler2D = new(GlslShape.Sampler, GlslScalar.Uint, 0);

    /// <summary>The scalar or vector of <paramref name="scalar"/> with <paramref name="size"/> components.</summary>
    /// <param name="scalar">What each component is, which makes it a vec, an ivec, a uvec or a bvec.</param>
    /// <param name="size">How many components, 1 for a scalar and 2 to 4 for a vector.</param>
    public static GlslType Of(GlslScalar scalar, int size) =>
        size == 1 ? new GlslType(GlslShape.Scalar, scalar, 1) : new GlslType(GlslShape.Vector, scalar, size);

    /// <summary>The square matrix of <paramref name="size"/> columns and rows.</summary>
    /// <param name="size">How many of each, 2 to 4.</param>
    public static GlslType Matrix(int size) => Matrix(size, size);

    /// <summary>The matrix of <paramref name="columns"/> columns and <paramref name="rows"/> rows.</summary>
    /// <param name="columns">How many columns, 2 to 4: the first number of its name in GLSL.</param>
    /// <param name="rows">How many rows, 2 to 4: the second.</param>
    public static GlslType Matrix(int columns, int rows) => new(GlslShape.Matrix, GlslScalar.Float, columns) { Rows = rows };

    /// <summary>The type of the name <paramref name="name"/> among GLSL's own, or null if it is none of them.</summary>
    /// <param name="name">A name as a shader writes it, as "vec3" or "mat2x4".</param>
    public static GlslType? Named(string name) => name switch
    {
        "void" => Void,
        "bool" => Bool,
        "int" => Int,
        "uint" => Uint,
        "float" => Float,
        "sampler2D" => Sampler2D,
        "usampler2D" => USampler2D,
        "vec2" or "vec3" or "vec4" => Of(GlslScalar.Float, name[3] - '0'),
        "ivec2" or "ivec3" or "ivec4" => Of(GlslScalar.Int, name[4] - '0'),
        "uvec2" or "uvec3" or "uvec4" => Of(GlslScalar.Uint, name[4] - '0'),
        "bvec2" or "bvec3" or "bvec4" => Of(GlslScalar.Bool, name[4] - '0'),
        "mat2" or "mat3" or "mat4" => Matrix(name[3] - '0'),
        "mat2x2" or "mat2x3" or "mat2x4" or "mat3x2" or "mat3x3" or "mat3x4" or "mat4x2" or "mat4x3" or "mat4x4" => Matrix(name[3] - '0', name[5] - '0'),
        _ => null,
    };

    /// <summary>The names of GLSL's types that Godot has none of, so that a shader using one is refused by name.</summary>
    /// <param name="name">A name as a shader writes it.</param>
    /// <returns>Whether the name is one of those.</returns>
    public static bool IsUnsupportedName(string name) =>
        name is "double" or "dvec2" or "dvec3" or "dvec4"
            or "sampler1D" or "sampler3D" or "samplerCube" or "sampler2DShadow" or "sampler2DArray" or "isampler2D"
            or "sampler2DRect" or "samplerExternalOES" or "image2D" or "atomic_uint";

    /// <summary>Whether it is an array.</summary>
    public bool IsArray => ArrayLength is not null;

    /// <summary>The type of one of its elements, if it is an array.</summary>
    public GlslType Element => IsArrayOfArrays ? this with { ArrayLength = InnerLengths[0], InnerLengths = [.. InnerLengths.Skip(1)] } : this with { ArrayLength = null };

    /// <summary>The type of the elements of its innermost arrays, if it is an array.</summary>
    public GlslType Innermost => this with { ArrayLength = null, InnerLengths = [] };

    /// <summary>The array of <paramref name="lengths"/> of this type's innermost elements, outermost first.</summary>
    /// <param name="lengths">The length of each array within the last; none for the innermost elements' type itself.</param>
    public GlslType ArrayOf(IReadOnlyList<int> lengths) =>
        lengths.Count == 0 ? Innermost : Innermost with { ArrayLength = lengths[0], InnerLengths = [.. lengths.Skip(1)] };

    /// <summary>Whether it is a scalar or vector of numbers, which arithmetic takes.</summary>
    public bool IsNumeric => !IsArray && Shape is GlslShape.Scalar or GlslShape.Vector && Scalar != GlslScalar.Bool;

    /// <summary>Whether it is a scalar or vector of whole numbers.</summary>
    public bool IsInteger => !IsArray && Shape is GlslShape.Scalar or GlslShape.Vector && Scalar is GlslScalar.Int or GlslScalar.Uint;

    /// <summary>Whether it is a scalar or a vector.</summary>
    public bool IsScalarOrVector => !IsArray && Shape is GlslShape.Scalar or GlslShape.Vector;

    /// <summary>How many components it holds, as a constructor counts them.</summary>
    public int Components => Shape switch
    {
        GlslShape.Scalar => 1,
        GlslShape.Vector => Size,
        GlslShape.Matrix => Size * Rows,
        _ => 0,
    };

    /// <summary>The same shape with its components of <paramref name="scalar"/>.</summary>
    /// <param name="scalar">What each component becomes, the size and any array left as they are.</param>
    public GlslType WithScalar(GlslScalar scalar) => this with { Scalar = scalar };

    /// <summary>Whether a value of it converts to <paramref name="to"/> where GLSL converts on its own: whole numbers to floats, and ints to uints.</summary>
    /// <param name="to">The type wanted; the same type always holds, and otherwise only one of the same shape and size may.</param>
    public bool ConvertsTo(GlslType to)
    {
        if (this == to)
            return true;
        if (IsArray || to.IsArray || !IsScalarOrVector || Shape != to.Shape || Size != to.Size)
            return false;
        return (Scalar, to.Scalar) is (GlslScalar.Int, GlslScalar.Float) or (GlslScalar.Uint, GlslScalar.Float) or (GlslScalar.Int, GlslScalar.Uint);
    }

    /// <summary>Its name as Godot writes it, with no array size: a matrix by the square it is held in.</summary>
    public string Name => Shape switch
    {
        GlslShape.Void => "void",
        GlslShape.Sampler => "sampler2D",
        GlslShape.Struct => Struct!.Name,
        GlslShape.Matrix => $"mat{Padded}",
        GlslShape.Scalar => Scalar switch { GlslScalar.Bool => "bool", GlslScalar.Int => "int", GlslScalar.Uint => "uint", _ => "float" },
        _ => Scalar switch { GlslScalar.Bool => "bvec", GlslScalar.Int => "ivec", GlslScalar.Uint => "uvec", _ => "vec" } + Size,
    };

    /// <inheritdoc/>
    public override string ToString()
    {
        string name = IsPaddedMatrix ? $"mat{Size}x{Rows}" : Name;
        return name + string.Concat(Lengths.Select(length => $"[{length}]"));
    }
}

/// <summary>A structure's type: its name and its fields' names and types, in order.</summary>
/// <param name="name">The name it was declared with, or the one it was given for having none.</param>
/// <param name="fields">Its fields, in the order they were declared.</param>
public sealed class GlslStructType(string name, IReadOnlyList<(string Name, GlslType Type)> fields)
{
    /// <summary>Its name in the shader as it was read.</summary>
    public string Name { get; } = name;

    /// <summary>Its fields, in the order they were declared, which is the order its constructor takes them in.</summary>
    public IReadOnlyList<(string Name, GlslType Type)> Fields { get; } = fields;

    /// <summary>The name the structure is written by in Godot's shader, set as it is written.</summary>
    public string? WrittenAs { get; set; }
}

/// <summary>Where a variable lives, which decides how the Godot shader holds it.</summary>
public enum GlslStorage
{
    /// <summary>A variable of a function, or one of its parameters.</summary>
    Local,

    /// <summary>A constant declared at the top level.</summary>
    GlobalConstant,

    /// <summary>A variable declared at the top level that is not constant: Godot has none, so it is passed to what uses it.</summary>
    Global,

    /// <summary>A uniform, plain or a member of a block.</summary>
    Uniform,

    /// <summary>A vertex stage's input: the vertex's position, its texture coordinate or another of RetroArch's attributes.</summary>
    Attribute,

    /// <summary>A value the vertex stage hands the fragment stage.</summary>
    Varying,

    /// <summary>The fragment stage's colour.</summary>
    Output,

    /// <summary>One of GLSL's own variables: the vertex's position out, or the fragment's place on the target.</summary>
    Builtin,
}

/// <summary>A variable: its name as declared, its type and where it lives, and the layout it was declared with.</summary>
/// <param name="name">What the shader calls it, which for a uniform is what RetroArch knows it by.</param>
/// <param name="type">What it holds, its array sizes counted in.</param>
/// <param name="storage">Whether it is a function's own, a uniform, a stage's input or output, and so on.</param>
public sealed class GlslVariable(string name, GlslType type, GlslStorage storage)
{
    /// <summary>Its name in the shader as it was read.</summary>
    public string Name { get; } = name;

    /// <summary>Its type, its array sizes with it.</summary>
    public GlslType Type { get; set; } = type;

    /// <summary>Whether it is a function's own, a uniform, a stage's input or output, and so on.</summary>
    public GlslStorage Storage { get; } = storage;

    /// <summary>The location a varying or attribute was declared at, for the slang format's linking by location.</summary>
    public int? Location { get; init; }

    /// <summary>Whether it is declared flat: interpolated by no means.</summary>
    public bool Flat { get; init; }

    /// <summary>What it starts as, for a variable declared at the top level.</summary>
    public GlslExpr? Initial { get; set; }

    /// <summary>The name it is written by in Godot's shader, set as it is written.</summary>
    public string? WrittenAs { get; set; }
}

/// <summary>One of the shader's own functions: its signature and the declaration that defines it.</summary>
/// <param name="name">The name it was declared with, which others with other parameters may have too.</param>
/// <param name="returns">The type it returns, void for nothing.</param>
/// <param name="parameters">The type of each of its parameters, in order.</param>
/// <param name="directions">For each parameter, "in", "out" or "inout".</param>
public sealed class GlslFunctionSymbol(string name, GlslType returns, IReadOnlyList<GlslType> parameters, IReadOnlyList<string> directions)
{
    /// <summary>Its name in the shader as it was read.</summary>
    public string Name { get; } = name;

    /// <summary>The type it returns, void for nothing.</summary>
    public GlslType Returns { get; } = returns;

    /// <summary>The type of each of its parameters, in order.</summary>
    public IReadOnlyList<GlslType> Parameters { get; } = parameters;

    /// <summary>Each parameter's direction: "in", "out" or "inout".</summary>
    public IReadOnlyList<string> Directions { get; } = directions;

    /// <summary>The declaration with its body.</summary>
    public GlslFunction? Definition { get; set; }

    /// <summary>The functions it calls.</summary>
    public HashSet<GlslFunctionSymbol> Calls { get; } = [];

    /// <summary>The variables of the top level it reads or writes itself, which are not uniforms or constants.</summary>
    public HashSet<GlslVariable> Uses { get; } = [];

    /// <summary>The uniforms it reads itself.</summary>
    public HashSet<GlslVariable> UniformsRead { get; } = [];

    /// <summary>The name it is written by in Godot's shader, set as it is written.</summary>
    public string? WrittenAs { get; set; }
}
