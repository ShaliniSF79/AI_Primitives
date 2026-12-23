namespace AI_Primitive;

public record ChatMessage(string Author, string Text);

public record Destination(string City, string Flight, string Hotel, string Plan)
{
    // Offline sample data. Replace with your travel and AI services.
    public static readonly Destination[] All =
    {
        new("Kyoto", "KIX return, $820", "Gion Stay, $140/night", "Day 1: Fushimi Inari and Gion\nDay 2: Arashiyama\nDay 3: Kinkaku-ji and Nishiki Market"),
        new("Paris", "CDG return, $760", "Hotel Marais, $180/night", "Day 1: Louvre and Seine walk\nDay 2: Montmartre\nDay 3: Versailles"),
        new("Goa", "GOI return, $110", "Palm Resort, $70/night", "Day 1: Old Goa\nDay 2: Palolem beach\nDay 3: Spice farm")
    };
}
