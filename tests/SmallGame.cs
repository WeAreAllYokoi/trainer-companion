using ADMG101.ModApi.Knowledge;

namespace EmeraldExpansion.Mods.TrainerCompanion.Tests;

/// <summary>A few of a game's facts, worded as the Emerald Expansion SDK words them.</summary>
internal sealed class SmallGame : IGameKnowledge
{
    private static readonly KnowledgeEntry[] All =
    [
        Entry(KnowledgeKinds.Species, "Ralts", "Type: Psychic, Fairy", "Base Speed: 40", "Evolves into: Kirlia — at level 20",
            "Found at: Route 102, Grass, any time, Lv 4, 4% of encounters"),
        Entry(KnowledgeKinds.Species, "Kirlia", "Type: Psychic, Fairy", "Base Speed: 50"),
        Entry(KnowledgeKinds.Species, "Gyarados", "Type: Water, Flying", "Base Speed: 81"),
        Entry(KnowledgeKinds.Species, "Raichu (Alola)", "Type: Electric, Psychic", "Form of: Raichu"),
        Entry(KnowledgeKinds.Species, "Raichu", "Type: Electric"),
        Entry(KnowledgeKinds.Species, "Mew", "Type: Psychic", "Base Speed: 100",
            "Found at: Route 101, Grass, night, Lv 5, 5% of encounters", "Found at: Route 102, Surfing, any time, Lv 5–9, 20% of encounters"),
        Entry(KnowledgeKinds.Species, "Golbat", "Type: Poison, Flying", "Found at: Route 102, Grass, night, Lv 20, 10% of encounters",
            "Found at: Route 101, Grass, night, Lv 22, 30% of encounters", "Found at: Shoal Cave, Grass, any time, Lv 26–32"),
        Entry(KnowledgeKinds.Species, "Mewtwo", "Type: Psychic", "Base Speed: 130"),
        Entry(KnowledgeKinds.Species, "Jolteon", "Type: Electric", "Base Speed: 130"),
        Entry(KnowledgeKinds.Move, "Earthquake", "Type: Ground", "Power: 100"),
        Entry(KnowledgeKinds.Move, "Rest", "Type: Psychic", "Power: —"),
        Entry(KnowledgeKinds.Move, "Thunder Wave", "Type: Electric", "Category: Status", "Power: —"),
        Entry(KnowledgeKinds.Move, "Spark", "Type: Electric", "Power: 65"),
        Entry(KnowledgeKinds.Move, "Thunderbolt", "Type: Electric", "Power: 90"),
        Entry(KnowledgeKinds.Move, "Fire Blast", "Type: Fire", "Power: 110"),
        Entry(KnowledgeKinds.Move, "Electro Ball", "Type: Electric", "Power: 1"),
        Entry(KnowledgeKinds.Item, "Ultra Ball", "Price: 1,800"),
        Entry(KnowledgeKinds.Species, "Flabébé", "Type: Fairy"),
        Entry(KnowledgeKinds.Move, "Perish Song", "Type: Normal"),
        Entry(KnowledgeKinds.Move, "Sing", "Type: Normal"),
        Entry(KnowledgeKinds.Item, "Fire Stone", "Price: 3000"),
        Entry(KnowledgeKinds.Type, "Fire", "Super effective against: Grass"),
        Entry(KnowledgeKinds.Type, "Ground", "No effect on: Flying"),
        Entry(KnowledgeKinds.Type, "Electric", "Super effective against: Water, Flying"),
        Entry("matchup", "Ground vs Flying/Water", "Damage: 0× (no effect)"),
        Entry("matchup", "Fire vs Ground", "Damage: 1× (normal damage)"),
        Entry("matchup", "Electric vs Flying/Water", "Damage: 4× (super effective)"),
        Entry("matchup", "Fire vs Electric", "Damage: 1× (normal damage)"),
        Entry("matchup", "Electric vs Electric", "Damage: ½× (not very effective)"),
        Entry("matchup", "Fire vs Flying/Water", "Damage: ½× (not very effective)"),
        Entry(KnowledgeKinds.Place, "Route 101", "Wild encounters: Grass, any time"),
        Entry(KnowledgeKinds.Place, "Route 102", "Wild encounters: Grass, any time"),
        Entry(KnowledgeKinds.Place, "Petalburg City"),
        Entry(KnowledgeKinds.Trainer, "Leader Norman", "Pokémon: Lv 31 Slaking", "Battle: first battle"),
        Entry(KnowledgeKinds.Trainer, "Leader Norman", "Pokémon: Lv 57 Blissey", "Battle: rematch 4"),
        Entry(KnowledgeKinds.Trainer, "Cooltrainer Hope", "Pokémon: Lv 40 Raichu"),
        Entry(KnowledgeKinds.Trainer, "Trainer May", "Pokémon: Lv 5 Ralts"),
        Entry(KnowledgeKinds.Trainer, "Bug Catcher Jose", "Pokémon: Lv 8 Wurmple"),
    ];

    public IReadOnlyList<string> Kinds { get; } =
    [
        KnowledgeKinds.Species, KnowledgeKinds.Move, KnowledgeKinds.Item, KnowledgeKinds.Type, "matchup", KnowledgeKinds.Place,
        KnowledgeKinds.Trainer,
    ];

    public bool IsReady { get; set; } = true;

    public IReadOnlyList<string> Names(string kind) => [.. All.Where(entry => entry.Kind == kind).Select(entry => entry.Name)];

    public IReadOnlyList<KnowledgeEntry> Find(string name) =>
        [.. All.Where(entry => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase))];

    public IReadOnlyList<KnowledgeEntry> At(string place) => place == "Route 102"
        ? [Entry(KnowledgeKinds.Place, "Grass, any time", "Encounter: Ralts Lv 4, 4%", "Encounter: Poochyena Lv 3–4, 30%")]
        : [];

    public IReadOnlyList<KnowledgeEntry> Settings() => [];

    private static KnowledgeEntry Entry(string kind, string name, params string[] facts) => new(kind, name,
        [.. facts.Select(fact => fact.Split(": ", 2)).Select(fact => new KnowledgeFact(fact[0], fact[1]))], "the game's tables");
}
