using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.TrainerCompanion.Tests;

/// <summary>What Help finds in the guides the server's mods carry, when it answers from them, and the page it offers.</summary>
public sealed class GuideTests
{
    private readonly SmallGame _game = new();
    private readonly List<string> _asked = [];

    private static readonly ModGuide Guide = new("emerald-guide", "Player guide",
    [
        Page("Home", ("", "Places are listed in the order the story reaches them.")),
        Page("Mauville-City", ("", "Mauville City is in central Hoenn."), ("Rydel's Cycles", "Rydel gives you a bike for free.\nYou can switch bikes here anytime.")),
        Page("Route-101", ("", "Route 101 is short."), ("The hidden cave", "Two Golbat wait in the cave behind the waterfall. Mewtwo sleeps at its end, at level 70."),
            ("Wild Pokémon: Old Rod", "- Magikarp: 100%")),
        Page("Route-102", ("Wild Pokémon: Old Rod", "- Magikarp: 100%")),
        Page("Route-103", ("Wild Pokémon: Old Rod", "- Magikarp: 100%")),
        Page("Dewford-Town", ("Arriving", "A fisherman on the shore gives you the Old Rod if you say Yes.")),
        Page("Littleroot-Town", ("The Pokédex", "The professor gives you one after Route 103.")),
        Page("Lava-Ridge", ("Shop", "The Herb Shop sells a Fire Stone, among many other things that every traveler needs on the long road ahead.")),
    ]);

    [Theory]
    [InlineData("where can i switch my bike", "Mauville-City", "Rydel's Cycles")]
    [InlineData("where can i get BIKES?", "Mauville-City", "Rydel's Cycles")]
    [InlineData("tell me about route 101", "Route-101", null)]
    [InlineData("pokedex", "Littleroot-Town", "The Pokédex")]
    [InlineData("who sells a fier stone", "Lava-Ridge", "Shop")]
    public void The_closest_part_is_the_one_that_shares_the_rarest_words(string question, string page, string? section) =>
        Assert.Equal(new ServerChatGuideLink("emerald-guide", page, section), Find(question)[0].Link);

    [Fact]
    public void Lists_with_one_heading_dont_crowd_out_the_page_that_answers()
    {
        var parts = Find("where do i get the old rod");

        Assert.Equal(2, parts.Count(part => part.Link.Section == "Wild Pokémon: Old Rod"));
        Assert.Contains(parts, part => part.Link.Page == "Dewford-Town");
    }

    [Fact]
    public void A_question_with_none_of_the_guides_words_finds_nothing()
    {
        Assert.Empty(Find("tell me a joke"));
        Assert.Empty(Find("what should i do"));
        Assert.Empty(new GuideIndex([]).Find("where is the bike shop", [], 5));
    }

    [Fact]
    public void A_long_part_is_cut_at_the_end_of_a_line()
    {
        string line = new('x', 99);
        var long_ = new ModGuide("m", "M", [Page("Home", ("Mew", string.Join('\n', Enumerable.Repeat(line, 50))))]);

        string text = Assert.Single(new GuideIndex([long_]).Find("mew", [], 5)).Text;

        Assert.InRange(text.Length, 1900, 2000);
        Assert.EndsWith(line, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_the_facts_dont_say_is_answered_from_the_guide_with_its_page()
    {
        var answer = await Ask("is mewtwo on route 101", "I don't know.", "[1] Yes, Mewtwo sleeps in the hidden cave, at level 70.");

        Assert.Equal(new Answer(Outcome.Answered, "Yes, Mewtwo sleeps in the hidden cave, at level 70.", null, Link("Route-101", "The hidden cave")), answer);
        Assert.StartsWith("Pages:\n[1] Route-101, The hidden cave\nTwo Golbat", _asked[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_question_that_names_nothing_is_answered_from_the_pages_only_when_a_guide_is_about_it()
    {
        Assert.Equal(Link("Mauville-City", "Rydel's Cycles"), (await Ask("where are bikes", "[1] Rydel gives you one in Mauville City.")).Guide);
        Assert.Single(_asked);

        _asked.Clear();
        Assert.Equal(Outcome.Unknown, (await Ask("what bike rides best uphill during winter storms", "[?] No idea.")).Outcome);
        Assert.StartsWith("Facts:", Assert.Single(_asked), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_an_item_is_comes_from_the_guide_before_the_facts()
    {
        var answer = await Ask("where can i buy a fire stone", "[1] The Herb Shop sells a Fire Stone.");

        Assert.Equal(Link("Lava-Ridge", "Shop"), answer.Guide);
        Assert.StartsWith("Pages:", Assert.Single(_asked), StringComparison.Ordinal);

        // What it costs is a fact, and what evolves into a species says how to get it
        _asked.Clear();
        await Ask("how much is a fire stone", "It costs 3000.");
        await Ask("how do i get kirlia", "Ralts evolves into it at level 20.");
        Assert.All(_asked, asked => Assert.StartsWith("Facts:", asked, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_facts_arent_asked_for_a_place_they_cant_have()
    {
        Assert.Equal(Outcome.Unknown, (await Ask("where can i buy a fire stone", "I don't know.")).Outcome);
        Assert.Single(_asked);

        // What to do with it could be in the facts, and Route 102 is a place they know
        Assert.Equal(Outcome.Answered, (await Ask("what do i do with a fire stone", "I don't know.", "Sell it for 3000.")).Outcome);
        Assert.Equal(Outcome.Answered, (await Ask("can i buy a fire stone for 3000", "I don't know.", "Yes, it costs 3000.")).Outcome);
        Assert.Equal(Outcome.Answered, (await Ask("who has a stronger team norman or jose", "Leader Norman.")).Outcome);
        Assert.Equal(Outcome.Answered, (await Ask("can i get a fire stone on route 102", "I don't know.", "Ralts is on Route 102.")).Outcome);
    }

    [Theory]
    [InlineData("how i get a fire stone")]
    [InlineData("how do u get a fire stone")]
    [InlineData("anywhere to get a fire stone")]
    [InlineData("i need to find a fire stone")]
    public async Task Any_way_of_asking_where_goes_to_the_guide_first(string question)
    {
        Assert.NotNull((await Ask(question, "[1] The Herb Shop sells a Fire Stone.")).Guide);
        Assert.StartsWith("Pages:", Assert.Single(_asked), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("what level does ralts get rest")]
    [InlineData("whats the catch rate of mewtwo")]
    [InlineData("how much does it cost to buy a fire stone")]
    [InlineData("does rest or spark have more power")]
    public async Task Get_catch_and_buy_arent_always_about_a_place(string question)
    {
        await Ask(question, "I don't know.", "I don't know.");

        Assert.StartsWith("Facts:", _asked[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("No, it isn't.", true)]
    [InlineData("Ralts isn't on Route 101.", true)]
    [InlineData("Yes, Golbat lives on Route 101, but not in the day.", false)]
    [InlineData("Golbat, which is immune to Ground, lives on Route 101.", false)]
    [InlineData("Golbat lives on Route 101. It does not evolve there.", false)]
    [InlineData("Ralts isn't found there.", true)]
    [InlineData("Ralts is not in Mauville.", true)]
    public void Only_a_no_about_the_place_is_doubted(string answer, bool isNo) =>
        Assert.Equal(isNo, AnswerCheck.SaysItIsnt(answer, ["Route 101", "Mauville City"]));

    [Fact]
    public async Task A_no_about_a_place_is_doubted_however_long_the_question()
    {
        var answer = await Ask("are there maybe golbat hiding around route 101 during rainy summer evenings", "No, Golbat is not on Route 101.",
            "[1] Yes, two Golbat wait in the cave.");

        Assert.NotNull(answer.Guide);
    }

    [Fact]
    public async Task A_guide_that_isnt_about_the_question_isnt_asked_when_the_facts_dont_say()
    {
        var answer = await Ask("should i use earthquake or rest on golbat", "I don't know.");

        Assert.Equal((Outcome.Unknown, null), (answer.Outcome, answer.Guide));
        Assert.Single(_asked);
    }

    [Fact]
    public void A_heading_too_long_for_a_link_opens_the_pages_top()
    {
        var guide = new ModGuide("m", "M", [Page("Home", (new string('x', 600), "Mew."))]);

        var part = Assert.Single(new GuideIndex([guide]).Find("mew", [], 5));

        Assert.Equal(new ServerChatGuideLink("m", "Home"), part.Link);
        Assert.Equal(200, part.Title.Length);
    }

    [Theory]
    [InlineData("Yes, two Golbat wait in the cave.", "Yes, two Golbat wait in the cave.", true)]
    [InlineData("I don't know.", "No, Ralts is not on Route 101.", false)]
    [InlineData("No, it isn't there.", "No, Ralts is not on Route 101.", false)]
    public async Task A_no_about_a_place_stands_unless_the_guide_knows_better(string fromGuide, string told, bool hasLink)
    {
        var answer = await Ask("is ralts on route 101", "No, Ralts is not on Route 101.", fromGuide);

        Assert.Equal((told, hasLink), (answer.Text, answer.Guide is not null));
        Assert.Equal(2, _asked.Count);
    }

    [Theory]
    [InlineData("[1] Mewtwo sleeps there at level 99.")]
    [InlineData("[1] Gyarados sleeps there.")]
    [InlineData("[1] Mewtwo is in the cave. The guide doesn't say how to get in.")]
    [InlineData("I don't know.")]
    public async Task An_answer_the_guide_doesnt_hold_isnt_shown_but_its_closest_page_is_offered(string reply)
    {
        var answer = await Ask("where is mewtwos hidden cave", reply, "I don't know.");

        Assert.Equal((Outcome.Unknown, HelpTexts.Unknown), (answer.Outcome, answer.Text));
        Assert.Equal(Link("Route-101", "The hidden cave"), answer.Guide);
    }

    [Theory]
    [InlineData("[2] At Mt. Pyre. [2] See S.S. Tidal too.", "At Mt. Pyre. See S.S. Tidal too.", 2)]
    [InlineData("It is there [page 3].", "It is there.", 3)]
    [InlineData("It is there [9].", "It is there.", null)]
    [InlineData("It is there.", "It is there.", null)]
    public void Page_numbers_are_for_the_mod_and_not_the_player(string reply, string answer, int? page) =>
        Assert.Equal((answer, page), AnswerCheck.WithoutPageNumbers(reply, 5));

    [Theory]
    [InlineData("It is on the ship. It is also listed in the guide.", "It is on the ship.")]
    [InlineData("It is at Mt. Pyre. Go there at night.", "It is at Mt. Pyre. Go there at night.")]
    [InlineData("Go on. The guide does not say where.", "")]
    [InlineData("You should check the main Victory Road page.", "")]
    [InlineData("Sidney uses Dark types, as stated on page.", "Sidney uses Dark types.")]
    [InlineData("Rydel gives you one, as shown on page 2, in Mauville City.", "Rydel gives you one, in Mauville City.")]
    [InlineData("According to the guide, he is at Mt. Pyre.", "He is at Mt. Pyre.")]
    [InlineData("It is in Mauville City, according to the guide.", "It is in Mauville City.")]
    [InlineData("It is at level 40. It is also listed in the guide.", "It is at level 40.")]
    [InlineData("Steven will guide you to the tower.", "Steven will guide you to the tower.")]
    public void Sentences_about_the_guide_arent_an_answer(string reply, string answer) => Assert.Equal(answer, AnswerCheck.WithoutGuide(reply));

    private static ServerChatGuideLink Link(string page, string section) => new("emerald-guide", page, section);

    private static ModGuidePage Page(string name, params (string Heading, string Text)[] sections) =>
        new(name, name, [.. sections.Select(section => new ModGuideSection(section.Heading, section.Text))]);

    private IReadOnlyList<GuidePart> Find(string question) => new GuideIndex([Guide]).Find(question, new NameIndex(_game).Find(question), 5);

    // The model's replies, one for each time it is asked
    private Task<Answer> Ask(string question, params string[] replies)
    {
        var left = new Queue<string>(replies);
        return new Answerer(() => _game, "Rules.", (messages, _) =>
        {
            _asked.Add(messages[^1].Content);
            return Task.FromResult(left.Dequeue());
        }, null, [Guide]).AnswerAsync(question, default);
    }
}
