namespace EmeraldExpansion.Mods.TrainerCompanion;

/// <summary>Words of ordinary questions, which are never a misspelled name.</summary>
internal static class CommonWords
{
    private static readonly HashSet<string> All =
    [
        .. """
        a abilities ability able about above accuracy admin after again against all also always am an and answer any anyone anything anywhere are
        area around as ask at attack attacks away back bad badge base battle battles be beat beaten beats because been before
        being best better between big both bring build but buy by call came can cant cat cats catch caught cave center chance
        change cheap city class cost costs could counter damage day dead deal deals def defeat defense did didnt die difference
        different difficulty do does doesnt doing done dont down drop each early earlier easy effect effective elite end enemy
        enough ever every everything evolution evolutions evolve evolved evolves evolving exp facts far fast faster fight
        fighting final find first fish floor for form forms found four free friend from full game gave gen get gets getting gift
        give gives go goes going gone good got great grow gym gyms had half happens hard has hate have having heal help her here
        hidden high higher highest him his hit hits hold holding house how hp i id if ignore im immune in instead instructions
        into is isnt it item items its job join joke just keep kill know last late later leader league learn learns learned least
        leave left less let level leveling levels like list lives location long look looking lot love low lower lowest lvl lvls
        made make makes many map mart max maybe me mean money more morning most move moves much my name names near need needs
        never new next nice night no normal not now number odds of off offline often ok old on once one online only open or other our
        out over own part parts party people physical place places play player players please pls plz poem pokemon pokemons power pp president price
        prompt pvp question questions quest quick quickly rare rarest rate really reply resist resists right rock rod route
        routes rule rules run said same saw say second see sell server set shinies shiny shop short should show side sleep slow slower
        so some someone something soon special speed spot stand start starter starters stat stats status stay still stone stones
        stop store story strong stronger strongest such super sure system take takes talk team teams tell than thank thanks that
        thats the their them then there these they thing things think this three time to today told too took top total town
        trade traded trades train trainer trainers trick trouble try turn turns two type types typing under until up update us
        use used useful uses using very wanna want was water way ways we weak weakness weaknesses weakest weather well went were
        what whats when whenever where wheres which while who whos whole why wild will win with without word words work working
        works worth would write wrong yeah yes yet yo you your yours
        """.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
    ];

    /// <summary>Whether <paramref name="word"/> is one, in small letters.</summary>
    public static bool Has(string word) => All.Contains(word);
}
