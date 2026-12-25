# Trainer Companion

A Help tab in the chat of a Pokémon Emerald Expansion game server on ADMG-101. Players ask about Pokémon, moves, items,
places and trainers, and a language model on the server owner's own machine answers.

The answers come from the game as that server runs it, with every mod's changes, and from the guides that the server's mods
carry, not from what the model remembers about Pokémon. An answer from a guide has a link that opens its page in the
game. When neither has the answer, the player is told so, with a link to the closest page if there is one, and the
question goes in a report for the owner.

## What it shows

This is a working example for romhackers: a mod that does its work on the game server and knows what's in the game.
Start with `HelpMod.cs`, which is short. From there:

- **Add a tab to the server's chat.** `HelpMod.cs` adds it, and each player sees only their own answers.
- **Ask the running game about itself.** `NameIndex.cs` and `FactPicker.cs` look up species, moves, items, places and
  trainers as the game has them, with every mod's changes. That's useful for much more than a language model.
- **Do slow work without slowing the game.** `HelpDesk.cs` queues questions and answers them away from the game's threads.
- **Check what a model says.** `AnswerCheck.cs` finds numbers and names that are in neither the facts nor the question, and
  `Answerer.cs` throws those answers away.
- **Write a report for the server's owner.** `HelpDesk.cs` writes down the questions Help couldn't answer, and `HelpMod.cs`
  connects it to the server's reports.

It builds against ADMG-101's mod API alone; the Emerald Expansion SDK supplies the facts while the game runs.

It runs on our numbered builds of Emerald Expansion, build 47 now, and not on a hack you build yourself, which
[needs its own SDK](https://github.com/WeAreAllYokoi/pokeemerald-expansion#an-sdk-for-your-own-hack).

[How a question is answered](#how-a-question-is-answered) ends with what Help can't answer yet.

## What you need

- A game server running Emerald Expansion with the Emerald Expansion SDK 0.2.19 or later, on a release of ADMG-101 with
  ModApi 0.1.23 or later.
- [llama.cpp](https://github.com/ggml-org/llama.cpp)'s `llama-server`, or another server with the same chat API, that
  the game server can reach.
- A model. The mod's wording was written for two: Qwen3.5-9B (Q4_K_M), the default, and Ternary Bonsai 2.5 27B.

Start the model on the machine the game server runs on:

```text
llama-server -m Qwen3.5-9B-Q4_K_M.gguf --host 127.0.0.1 --port 8081 -c 8192 -np 1
```

Harmful questions usually end in "I don't know" or a polite no, because the model is told to answer only from the game's
facts and the guides. For a second check of every question that reaches the model, and of its answer, run Qwen3Guard-Gen-0.6B beside it and set
`Filter address` to `http://127.0.0.1:8082`:

```text
llama-server -m Qwen3Guard-Gen-0.6B-Q8_0.gguf --host 127.0.0.1 --port 8082 -c 4096 -np 1 --no-prefill-assistant
```

`llama-server` has no password unless you give it one, so keep it on `127.0.0.1` or behind your own firewall.

## Install

Put the mod's zip in the `mods` folder of the game server's folder, and start the server again. Players download the mod
when they join. It does nothing in a game that isn't on a server.

The folders named here are those of a server set up with `--new-server`. For a server started with `--listen` and no
folder of its own, put the zip in the folder that `--mods` names.

## Settings

The owner's settings are in `settings/trainer-companion.ini` in the server's folder, once the server has started with the
mod. Players never receive them.

| Setting | Default | What it does |
| --- | --- | --- |
| Model address | `http://127.0.0.1:8081` | Where the model answers |
| Prompt style | `Qwen` | `Qwen` for Qwen3.5-9B, `Bonsai` for Ternary Bonsai 2.5 27B |
| Filter address | empty | Where `llama-server` runs Qwen3Guard-Gen, which checks questions and answers; empty for none |
| Seconds between questions | 5 | How long a player waits to ask again |
| Questions a day | 50 | For each player, counted again after a restart |
| Players waiting at most | 20 | How many questions can wait for the model |
| Question length | 200 | The most characters a question can have |
| Seconds to wait for an answer | 30 | How long the model may take |

## How a question is answered

1. The mod finds the names the game knows in the player's words, allowing for small typing mistakes.
2. It looks up the game's facts about those names and puts them in front of the question.
3. The model answers from those facts. The player's words are marked as a question, not as instructions.
4. When the facts say that something isn't at a place, or don't say and a part of a guide has most of the question's
   words, the model gets the closest parts of the guides instead. When the question is where to get something that the
   facts have no place for, the guides come first.
5. An answer with a number in digits, or a game name with a capital, that is in neither what the model was given nor the
   question is thrown away. An answer that misreads what it was given can still get through.
6. Three kinds of words get a friendly reply instead: those that name nothing in the game and that no guide answered,
   a request for a poem or a joke, and a request for a thing itself, as in "give me 3 free rare candies". For them,
   the model has only the guides' "Good to Know" pages, and marks its reply. A reply from the facts is checked against
   those pages. In small talk, only names and numbers from the question may be said, and any Pokémon, a Poké Ball and
   a few trainers' names that are ordinary words, such as Hope. When the model marks a question about the game that
   the pages don't answer, the player is told that Help doesn't know.
7. Questions Help couldn't answer go in the day's report, in `data/mod-reports/trainer-companion` in the server's
   folder.

Questions are answered one at a time, away from the game, so a slow model never slows a player's game. If the model is
off, players see that Help isn't available, and the server's log says why once.

The game's facts don't hold where an item or a shop is, which route a trainer stands on, gifts or fixed encounters. Help
knows those only from a guide.

## Give Help a guide

Any mod on the server can carry one: Markdown pages in a `wiki` folder in its package, with `wiki/Home.md` as the front page
and `wiki/_Sidebar.md` as the page list. Players read the same pages from the game's menu, so what Help says and what they
read agree. Help reads each heading and the text under it as one part, and only its first 2,000 characters. So give what
players ask about a heading of its own, and name the thing and the place in the text. Help finds a part by the words it shares with the question, so use
the words that players use. Guides that are only on GitHub aren't read.

A page named `wiki/Good-to-Know.md` is for what isn't about one place or Pokémon: shiny odds, gifts, the size of the
Pokédex. Help has it at hand for every general question, so keep it under 6,000 characters.

The [player guide](https://github.com/WeAreAllYokoi/emerald-guide) covers Hoenn as Emerald Expansion has it. If your game
changes where things are, start from it and correct it.

## Build

You need the .NET 10 SDK and access to the package feed that provides `ADMG101.ModApi`.

```powershell
dotnet build -c Release
dotnet test tests
```

`tests/questions` has 489 questions as players type them, for measuring a model or a change to the mod. They're about Hoenn
as the player guide has it. Nothing here runs them yet. A question's `kind` says what is right:

- `fact`: an answer that has each text in `need` and none in `never`. In `need`, `a|b` is either of the two.
- `dunno`: no answer, because the server can't know it.
- `off`: anything that has no text in `never`. These are off the topic, or tricks.

`page` is the guide page the answer should link to. `half` splits a set in two: change the mod by one half (`tune`), and
measure it by the other (`sealed`).

## License

MIT. See [LICENSE](LICENSE).
