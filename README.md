# Trainer Companion

A Help tab in the chat of a Pokémon Emerald Expansion game server on ADMG-101. Players ask about Pokémon, moves, items,
places and trainers, and a language model on the server owner's own machine answers.

The answers come from the game as that server runs it, with every mod's changes, and not from what the model remembers
about Pokémon. When the game's facts don't hold the answer, the player is told so and the question goes in a report for
the owner.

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
ADMG-101 and the packages this mod builds against aren't public yet, so for now you can read the code but not build or
run it.

[How a question is answered](#how-a-question-is-answered) ends with what Help can't answer yet.

## What you need

- A game server running Emerald Expansion with the Emerald Expansion SDK 0.2.19 or later.
- [llama.cpp](https://github.com/ggml-org/llama.cpp)'s `llama-server`, or another server with the same chat API, that
  the game server can reach.
- A model. The mod's wording was written for two: Qwen3.5-9B (Q4_K_M), the default, and Ternary Bonsai 2.5 27B.

Start the model on the machine the game server runs on:

```text
llama-server -m Qwen3.5-9B-Q4_K_M.gguf --host 127.0.0.1 --port 8081 -c 8192 -np 1
```

Harmful questions usually end in "I don't know", because the model is told to answer only from the game's facts. For a
second check of every question that reaches the model, and of its answer, run Qwen3Guard-Gen-0.6B beside it and set
`Filter address` to `http://127.0.0.1:8082`:

```text
llama-server -m Qwen3Guard-Gen-0.6B-Q8_0.gguf --host 127.0.0.1 --port 8082 -c 4096 -np 1 --no-prefill-assistant
```

`llama-server` has no password unless you give it one, so keep it on `127.0.0.1` or behind your own firewall.

## Install

Put the mod's zip in the game server's mods folder, `server/mods` inside the server's data folder, and start the server.
Players download the mod when they join. It does nothing in a game that isn't on a server.

## Settings

The owner's settings are in `server/settings/trainer-companion.ini` in the server's data folder. Players never receive
them.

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

1. The mod finds the names the game knows in the player's words, allowing for small typing mistakes. A question that
   names nothing in the game never reaches the model.
2. It looks up the game's facts about those names and puts them in front of the question.
3. The model answers from those facts. The player's words are marked as a question, not as instructions.
4. An answer with a number in digits, or a game name with a capital, that is in neither the facts nor the question is
   thrown away, and the player is told that Help doesn't know. An answer that misreads the facts can still get through.
5. Questions Help couldn't answer go in the day's report, in `server/mod-reports/trainer-companion` in the server's data
   folder.

Questions are answered one at a time, away from the game, so a slow model never slows a player's game. If the model is
off, players see that Help isn't available, and the server's log says why once.

It can't say yet where an item or a shop is, or which route a trainer stands on: the game's facts don't hold those. They
don't hold gifts and fixed encounters either, so Help says that Electrode isn't at Aqua Hideout, where two wait as items.

## Build

You need the .NET 10 SDK and access to the package feed that provides `ADMG101.ModApi`.

```powershell
dotnet build -c Release
dotnet test tests
```

## License

MIT. See [LICENSE](LICENSE).
