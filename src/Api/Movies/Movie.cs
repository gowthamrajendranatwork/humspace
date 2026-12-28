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
    public int Year { get; init; } // 0 when a player typed it.

    /// <summary>
    /// False for a movie that players typed in, or that was taken off the list. The row stays, because games point to it.
    /// </summary>
    public bool Listed { get; set; }

    /// <summary>How often players typed this title. The owner can later pick good ones for the main list.</summary>
    public int TimesTyped { get; init; }
}
