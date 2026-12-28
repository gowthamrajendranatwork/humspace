namespace Api.Movies;

/// <summary>A movie on the main list, which the game picks from when a team has nothing better in mind.</summary>
public class Movie
{
    public const int MaxTitle = 120;

    public Guid Id { get; init; }

    /// <summary>In Tamil script, as players see it.</summary>
    public string Title { get; init; } = "";

    /// <summary>The same title in English letters, for searching.</summary>
    public string Letters { get; init; } = "";
    public int Year { get; init; }

    /// <summary>False for a movie that was taken off the list. The row stays, because old games point to it.</summary>
    public bool Listed { get; set; }
}
