namespace Engine.Shared;

/// <summary>What kind of thing an input of a control scheme is.</summary>
public enum SchemeInputKind
{
    /// <summary>Held or not.</summary>
    Button,

    /// <summary>Pulled some way from its middle, and so far: a stick laid over a touch screen, or the whole of one of a controller's.</summary>
    Stick,
}
