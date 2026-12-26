# اكسر الملل: Features and how they work

What each feature does, how it is built, and which files to open when you want to change it.
[ARCHITECTURE.md](ARCHITECTURE.md) holds the decisions and the reasons behind them, and how to run and host the game.

**Contents**

- [How one action travels through the code](#how-one-action-travels-through-the-code)
- Getting in: [opening a room](#opening-a-room), [joining](#joining-a-room), [player identity](#player-identity-without-accounts)
- Playing: [one phone](#one-phone-pass--play), [a phone each](#a-phone-each-multi-device), [question types and voting](#question-types-and-voting),
  [vote privacy](#vote-privacy), [timer and reveal](#timer-and-reveal), [host tools](#host-tools), [results](#points-titles-and-the-results-page)
- Questions: [building the deck](#building-the-deck), [own questions](#own-questions), [import and export](#import-and-export),
  [adding one in a room](#adding-a-question-in-a-room)
- Behind the scenes: [protection](#protection-against-abuse), [cleanup](#cleanup), [local network](#playing-on-a-local-network), [tests](#tests)
- [How to add things](#how-to-add-things)
- [Known limits](#known-limits)

## How one action travels through the code

Every action in both modes takes the same path. Here is a vote:

1. The player taps «سجّل صوتي». [room.js](src/EksarElmalal.Web/wwwroot/js/room.js) sends `POST /api/rooms/{code}/votes` through
   [api.js](src/EksarElmalal.Web/wwwroot/js/api.js), with the round number, the player and the choice.
2. [RoomApiController](src/EksarElmalal.Web/Controllers/RoomApiController.cs) reads the visitor from the cookie and calls `GameService.VoteAsync`.
3. [GameService](src/EksarElmalal.Application/Sessions/GameService.cs) waits for the room's turn in
   [SessionGate](src/EksarElmalal.Application/Sessions/SessionGate.cs), loads the session, and checks that this device controls that player.
4. [Session](src/EksarElmalal.Domain/Sessions/Session.cs) checks the game rules in `SubmitVote` and records the vote.
5. `GameService` saves, then pushes the new state to every phone in the room. The caller also gets it as the response.
6. Each phone redraws its screen if something on it changed.

Three things follow from this:

- **The server decides everything.** The browser only draws the state it receives, which is defined in
  [SessionState](src/EksarElmalal.Contracts/Sessions/SessionState.cs).
- **A refused action changes nothing.** `Session` throws a `GameRuleException` with a `GameError`. The API returns it as a stable code plus an
  Egyptian Arabic message from [GameMessages](src/EksarElmalal.Web/Models/GameMessages.cs).
- **Commands for one room never overlap**, so two votes, or a vote and a reveal, cannot collide.
- **A tap is never lost while an earlier one waits for its reply.** The live update often brings the next screen first, so `run` in `room.js` sends
  every command at once and ignores only an exact repeat. The button stays down until its reply arrives. A tap on a bottom button within 0.3
  seconds of a new screen is ignored, because it is the second half of a double tap.

## Opening a room

**What it does.** The host enters a name and picks the mode, the group (صحاب, عيلة, مخطوبين, مكس or مخصص), the boldness and the number of
questions. Two options are off by default: a timer, and showing names in «مواقف واختيارات».

**How it works**

- [NewGameForm](src/EksarElmalal.Web/Models/NewGameForm.cs) turns the form into
  [SessionSettings](src/EksarElmalal.Domain/Sessions/SessionSettings.cs), whose `AreValid` method checks the combination.
  It refuses «جريء أوي» for a family, and a timer on a shared phone.
- The page blocks both choices early, only as a convenience: [new-game.js](src/EksarElmalal.Web/wwwroot/js/new-game.js) disables «جريء أوي», and
  `site.css` hides the timer.
- `GameService.CreateAsync` picks a random 6-character [RoomCode](src/EksarElmalal.Domain/Sessions/RoomCode.cs). A code must be unique among open
  rooms only, so if the database reports a clash, it tries another.
- The creator joins at once as the first player, which makes them the host.
- If this browser is still in an open room, the home page offers «كمّل اللعبة».

**Tests:** [LobbyTests](tests/EksarElmalal.Domain.Tests/LobbyTests.cs), [PassAndPlayTests](tests/EksarElmalal.Integration.Tests/PassAndPlayTests.cs)

## Joining a room

**What it does.** There are three ways in: scan the QR code, open the link, or type the code on the home page.

**How it works**

- All three lead to `/r/{code}` in [RoomController](src/EksarElmalal.Web/Controllers/RoomController.cs). It shows the game to people in the room
  and the join form to everyone else.
- The lobby shows the code in separate cells with a copy button. The clipboard needs HTTPS, so on a local network `copy` in `room.js` falls back to
  the browser's older copy command.
- `RoomCode.Clean` forgives lower case, spaces, dashes, and O, I or L typed for 0 and 1.
- The QR code is drawn on the server as an SVG at `/r/{code}/qr.svg`. It uses the address the page was opened with, which is why the host should
  not open the game as `localhost` when other phones will scan it.
- [Nickname](src/EksarElmalal.Domain/Sessions/Nickname.cs) removes invisible characters and treats look-alikes such as أحمد and احمد as the same name.
- Someone who joins during a game plays from the next round (`Player.FirstRoundNo`).
- A one-phone room cannot be joined from outside. It looks exactly like a room that does not exist.

**Tests:** [MultiDeviceTests](tests/EksarElmalal.Integration.Tests/MultiDeviceTests.cs), [LobbyTests](tests/EksarElmalal.Domain.Tests/LobbyTests.cs)

## Player identity without accounts

**What it does.** Nobody signs up. A phone that closes the browser or reloads comes back to the same seat.

**How it works**

- [VisitorIdentity](src/EksarElmalal.Web/Identity/VisitorIdentity.cs) issues an encrypted, signed cookie that holds a random visitor id and nothing else.
  It lasts 180 days and renews itself.
- Each player has a `ControllerVisitorId`, the device that acts for them. One device can control several players. That is how one phone runs a whole
  Pass & Play game, and how two people can share a phone in a multi-device room.
- The server compares the cookie with `ControllerVisitorId` on every command, so knowing another player's id gives no power over them.
- Clients only ever see a [PublicId](src/EksarElmalal.Domain/Common/PublicId.cs) such as `K7M2QX9WTB4H`, never a database key.

**Tests:** [ContractTests](tests/EksarElmalal.Integration.Tests/ContractTests.cs) fails if a database key could reach a client,
[PublicIdTests](tests/EksarElmalal.Domain.Tests/PublicIdTests.cs)

## One phone (Pass & Play)

**What it does.** The phone goes around. Before each vote a cloth curtain names the next player, who presses and holds to open it. When everyone has
voted, the group puts the phone in the middle and reveals together.

**How it works**

- `Session.GetPendingVoters` gives the order. In «مين يعرف التاني أكتر؟» the player being asked about goes first.
- [curtain.js](src/EksarElmalal.Web/wwwroot/js/curtain.js) needs a 650 ms hold, shown by a ring that fills, and closes again if released early. Space or Enter works from a
  keyboard, and a screen reader can open it with a normal click.
- Which player opened the curtain is kept only in the page's memory (`openedFor` in `room.js`). A reload, or switching to another app, therefore
  always returns to a closed curtain with nothing selected.
- «عدّي لغيره دلوقتي» moves a player who is away to the end of the queue. This too is only in the page.
- The server never reveals automatically in this mode, because the last voter would see the result alone.

**Tests:** [PassAndPlayTests](tests/EksarElmalal.Integration.Tests/PassAndPlayTests.cs)

## A phone each (Multi-Device)

**What it does.** Joins, votes and results appear on every phone without refreshing. A phone that loses its connection finds its place again.

**How it works**

- [GameHub](src/EksarElmalal.Web/Realtime/GameHub.cs) is a SignalR hub that only sends: `State` with the whole room, and `Removed` when a device is no
  longer part of it. It accepts no commands.
- Every push is complete and has an increasing `Version`. A phone that missed ten updates is correct after the next one, and ignores anything older
  than what it already has.
- [live.js](src/EksarElmalal.Web/wwwroot/js/live.js) keeps reconnecting, waiting up to 8 seconds between attempts. When a locked phone wakes up, it
  retries at once. The «النت قطع» banner appears only after 1.5 seconds.
- [RoomRegistry](src/EksarElmalal.Application/Sessions/RoomRegistry.cs) remembers in memory who is connected. A drop shorter than 8 seconds is ignored.
  After that the player shows as «مش متصل», and the round no longer waits for them.
- `RoomMonitor` in [RealtimeSetup](src/EksarElmalal.Web/Realtime/RealtimeSetup.cs) checks twice a second for things nobody sent a command for: time ran
  out, someone dropped, or the host has gone.
- `render` in `room.js` gives each screen a key made of everything it shows, and redraws only when the key changes. Otherwise an update would clear a
  choice someone is about to send.

**Tests:** [MultiDeviceTests](tests/EksarElmalal.Integration.Tests/MultiDeviceTests.cs)

## Question types and voting

| Type | In code | What a player sends | What is special |
|---|---|---|---|
| مين فيكم؟ | `WhoAmongYou` | A player, possibly themselves | Feeds two of the titles |
| مين يعرف التاني أكتر؟ | `WhoKnowsBest` | An option | One player answers about themselves and the others guess. The only type that gives points. |
| مواقف واختيارات | `Scenario` | An option | The host can choose to show names |
| أه ولا لأ | `YesNo` | 0 for أه, 1 for لأ | |
| كسر رتم | `Icebreaker` | Nothing | Opens already revealed, so the host can move on |

**How it works**

- `Session.OpenRound` prepares the round. For `WhoKnowsBest` it picks whoever has been the subject least often, so the role rotates.
- `Session.IsValidChoice` checks that the choice fits the type, whatever the client sent.
- [Round](src/EksarElmalal.Domain/Sessions/Round.cs) holds its own copy of the question, so deleting or editing the original never changes a game.
- **One vote per player per round** is protected twice: `SubmitVote` refuses a second vote, and a unique index in the database blocks it even if the code
  is wrong.
- Each command names the round it is for, so a double tap on «السؤال اللي بعده» cannot skip a question.

**Tests:** [RoundTests](tests/EksarElmalal.Domain.Tests/RoundTests.cs), [DatabaseTests](tests/EksarElmalal.Integration.Tests/DatabaseTests.cs)

## Vote privacy

**What it does.** Players are told, before they vote, whether names will be shown. That promise is then kept.

**How it works**

- [VoteVisibilityPolicy](src/EksarElmalal.Domain/Sessions/VoteVisibilityPolicy.cs) decides once, when voting opens, and the answer is stored on the
  round. If the host changes the setting later, it applies from the next round.

  | Result | When | What players see at reveal |
  |---|---|---|
  | `None` | كسر رتم | Nothing to show |
  | `Named` | مين يعرف التاني أكتر؟, or مواقف واختيارات with the host option on | Counts and names |
  | `Anonymous` | Everything else, with 4 or more players | Counts only |
  | `AnonymousSmallGroup` | Everything else, with fewer than 4 | Counts only, with a warning before voting that choices can be guessed |

- While voting is open, the state says **who** has voted and never **what** they chose. Raw votes are `internal` to the Domain project, and
  `Round.GetResult` throws until the round is revealed.
- [RoundResult](src/EksarElmalal.Domain/Sessions/RoundResult.cs) hides the counts of an `Anonymous` round that closes with fewer than 4 votes. Without
  this, a host could reveal after one vote and learn what that person chose.

**Tests:** [VoteVisibilityPolicyTests](tests/EksarElmalal.Domain.Tests/VoteVisibilityPolicyTests.cs), [RoundTests](tests/EksarElmalal.Domain.Tests/RoundTests.cs)

## Timer and reveal

**What it does.** With a phone each, a round is revealed as soon as every connected player has voted. The host can reveal sooner, and an optional
30-second timer can end the round.

**How it works**

- `Session.TryAutoReveal` runs after every command and whenever `RoomMonitor` finds a room that needs attention. If nobody has voted and nobody is
  connected, it waits instead of skipping the question.
- The end time is stored on the round, and the server decides when time is up. Phones receive the milliseconds left, not a clock time, so a phone with
  a wrong clock still counts down correctly. The bar is measured against `Game:VoteSeconds`, which the room page passes to the script.
- The result shows its final numbers at once. Only the bars and the winner move, for about a third of a second, so nobody waits for a number.

**Tests:** [RoundTests](tests/EksarElmalal.Domain.Tests/RoundTests.cs), [MultiDeviceTests](tests/EksarElmalal.Integration.Tests/MultiDeviceTests.cs)

## Host tools

**What it does.** The host starts the game, moves to the next question, reveals early, removes players, changes the names setting and ends the game.

**How it works**

- The host is a seat number, `Session.HostSeat`. Every host command goes through `RequireHost`.
- **Handover:** if the host leaves, the next player takes over at once. If the host's phone disconnects, that happens after 60 seconds.
- **Leaving:** someone who leaves during a game can return to the same seat, with the same name, from the same device.
- **Removing:** a removed phone is cut off from updates immediately and cannot rejoin that room under another name.
- If fewer than 2 players are left, the game ends with the results so far.

**Tests:** [LobbyTests](tests/EksarElmalal.Domain.Tests/LobbyTests.cs), [MultiDeviceTests](tests/EksarElmalal.Integration.Tests/MultiDeviceTests.cs)

## Points, titles and the results page

**What it does.** The game ends with titles, points for correct guesses, and a link to share.

| Title | Who gets it |
|---|---|
| نجم السهرة | Most votes received in «مين فيكم؟» |
| تحت الرادار | Fewest votes received there, among players who were in from the first round to the end |
| فاهم الكل | Most correct guesses |
| كتاب مفتوح | The easiest player to guess |
| صندوق أسرار | The hardest player to guess |

**How it works**

- [Scoreboard](src/EksarElmalal.Domain/Sessions/Scoreboard.cs) uses only revealed rounds, and skips those whose counts were hidden. Points come from
  correct guesses alone, because rewarding any other choice would give away a secret vote.
- Ties share a title. If everyone ties, nobody gets it.
- When the game finishes, `GameService` saves the final card as JSON in `SessionSummaries`. The page at `/results/{publicId}` reads only that, so it
  still works after the votes are deleted.
- Anyone with the link can open the page, so it holds only names, points and titles.
- It is laid out as a film poster that fits one phone screen in most games, so a screenshot can be shared as well as the link.

**Tests:** [ScoreboardTests](tests/EksarElmalal.Domain.Tests/ScoreboardTests.cs), [FullGameTests](tests/EksarElmalal.Integration.Tests/FullGameTests.cs)

## Building the deck

**What it does.** Pressing «ابدأوا اللعب» picks questions that suit the group, avoids ones they have already played, and starts light before getting bolder.

**How it works**

1. `DeckBuilder` in [QuestionSources](src/EksarElmalal.Application/Questions/QuestionSources.cs) collects from every source:

   | Source | Gives | Priority |
   |---|---|---|
   | `RoomQuestions` | Questions added inside this room | `Required`: always in |
   | `HostQuestions` | The creator's own questions, if chosen at setup | `Preferred`: first pick of half the remaining places, then equal to the bank |
   | `BankQuestions` | The shared bank | `Normal` |

2. It looks up when anyone in the room last saw each question, from `SeenQuestions`.
3. [DeckComposer](src/EksarElmalal.Domain/Questions/DeckComposer.cs) filters by group and boldness, merges duplicates, and prefers unseen questions, then
   the ones seen longest ago.
4. It balances the types, avoids the same type twice in a row where possible, orders by rising boldness, and adds about one كسر رتم card for every
   5 questions.

If too few questions match, the game is shorter.

**The bank** has 112 questions in [bank.ar-EG.json](src/EksarElmalal.Infrastructure/Seeding/bank.ar-EG.json). On every start,
[QuestionBankSeeder](src/EksarElmalal.Infrastructure/Seeding/QuestionBankSeeder.cs) makes the database match that file: it adds new questions, updates
changed ones and retires removed ones. It never touches questions written by players.

**Tests:** [DeckComposerTests](tests/EksarElmalal.Domain.Tests/DeckComposerTests.cs), [OwnQuestionTests](tests/EksarElmalal.Integration.Tests/OwnQuestionTests.cs)

## Own questions

**What it does.** «أسئلتي» at `/questions` lets anyone write questions and delete them. Only their writer can list them. When opening a room, someone who
has questions chooses between the game's, their own, or both.

**How it works**

- [QuestionDraft](src/EksarElmalal.Domain/Questions/QuestionDraft.cs) tidies the text and checks it against
  [QuestionRules](src/EksarElmalal.Domain/Questions/QuestionRules.cs). The bank, the form, imported files and questions added in a room all go through it,
  so there is one set of rules.
- [ArabicText](src/EksarElmalal.Domain/Questions/ArabicText.cs) compares questions without tashkeel, punctuation or spelling variants, so the same
  question written two ways counts as a duplicate.
- In «مين يعرف التاني أكتر؟», people type `{الاسم}` where the player's name goes. It is stored as `{player}`.
- [QuestionLibrary](src/EksarElmalal.Application/Questions/QuestionLibrary.cs) always filters by the owner from the cookie. The limit is 500 per person.

**Tests:** [OwnQuestionTests](tests/EksarElmalal.Integration.Tests/OwnQuestionTests.cs), [QuestionTests](tests/EksarElmalal.Domain.Tests/QuestionTests.cs)

## Import and export

**What it does.** Players can download their questions as a JSON file and upload one from someone else.

```json
{
  "format": "eksar-elmalal.questions",
  "version": 1,
  "questions": [
    {
      "type": "scenario",
      "text": "العربية عطلت بيكم في نص الطريق، تعمل إيه؟",
      "vibes": ["friends", "family"],
      "boldness": 1,
      "options": ["أزقها لوحدي", "أتصل بحد كبير", "أتصور معاها"]
    }
  ]
}
```

| Field | Values |
|---|---|
| `type` | `whoAmongYou`, `whoKnowsBest`, `scenario`, `yesNo`, `icebreaker` |
| `text` | Up to 300 characters. `whoKnowsBest` must contain `{player}` or `{الاسم}`, and no other type may contain either. |
| `vibes` | At least one of `friends`, `family`, `engaged` |
| `boldness` | 1, 2 or 3. 3 is not allowed with `family`. |
| `options` | 2 to 4 different texts of up to 100 characters. Only for `scenario` and `whoKnowsBest`. |

**How it works**

- [QuestionPackReader](src/EksarElmalal.Application/Questions/QuestionPackReader.cs) is strict. An unknown field, a bad value or a repeated question refuses
  the whole file, and the message says which question is wrong.
- An import adds everything or nothing. Questions the person already has are skipped and counted.
- The bank uses the same format. A [sample file](src/EksarElmalal.Web/wwwroot/samples/questions.example.json) can be downloaded from «أسئلتي».
- Files can be up to 2 MB.

**Tests:** [QuestionPackReaderTests](tests/EksarElmalal.Integration.Tests/QuestionPackReaderTests.cs), [OwnQuestionTests](tests/EksarElmalal.Integration.Tests/OwnQuestionTests.cs)

## Adding a question in a room

**What it does.** Any player can add a question from the lobby or during the game. The others see how many were added, not what they say.

**How it works** (`Session.AddQuestion`)

- **In the lobby**, the question is kept for the deck and always gets in. The room accepts as many as the number of questions the host chose.
- **During the game**, it replaces a random question nobody has seen yet. If all that are left were also added by players, it goes at the end and the game
  gets one question longer, up to 30.
- A question that already appeared, or that a player already added, is refused. If the same question is waiting in the deck from another source, the
  player gets no hint of that: theirs simply takes its place.
- It gets the room's group and boldness, and is also saved in the writer's «أسئلتي».

**Tests:** [AddedQuestionTests](tests/EksarElmalal.Domain.Tests/AddedQuestionTests.cs), [OwnQuestionTests](tests/EksarElmalal.Integration.Tests/OwnQuestionTests.cs)

## Protection against abuse

The full list of threats and defences is in [ARCHITECTURE.md](ARCHITECTURE.md#security). These are the files behind it:

| File | Does |
|---|---|
| [RateLimits](src/EksarElmalal.Web/Security/RateLimits.cs) | Limits requests per visitor and per address, new rooms and questions, live connections, and wrong room codes (`RoomCodeGuard`) |
| [SecurityHeaders](src/EksarElmalal.Web/Security/SecurityHeaders.cs) | Allows only our own files. No inline script or style can run. |
| [ProxySetup](src/EksarElmalal.Web/Security/ProxySetup.cs) | Believes a forwarded address only from a proxy you listed |
| [dom.js](src/EksarElmalal.Web/wwwroot/js/dom.js) | `h()` inserts names and questions as text, never as HTML |
| [Program.cs](src/EksarElmalal.Web/Program.cs) | Anti-forgery on every form and command that changes something, cookie rules, request size limits |

**Tests:** [HardeningTests](tests/EksarElmalal.Integration.Tests/HardeningTests.cs)

## Cleanup

**What it does.** Forgotten rooms close by themselves, and old data is deleted. The time limits are in [ARCHITECTURE.md](ARCHITECTURE.md#cleanup).

**How it works.** [CleanupWorker](src/EksarElmalal.Web/CleanupWorker.cs) runs [DataCleanup](src/EksarElmalal.Infrastructure/Cleanup/DataCleanup.cs) a minute
after the start and then every hour. It closes idle rooms through `GameService`, so a phone still showing one is told. It deletes in batches of 1,000 so
that running games are not blocked.

**Tests:** [HardeningTests](tests/EksarElmalal.Integration.Tests/HardeningTests.cs)

## Playing on a local network

**What it does.** The game runs on a laptop, and phones on the same Wi-Fi or on the laptop's hotspot open it without internet or hosting.

```
dotnet run --project src/EksarElmalal.Web --launch-profile hotspot
```

**How it works**

- The `hotspot` profile in [launchSettings.json](src/EksarElmalal.Web/Properties/launchSettings.json) listens on every network address, not only `localhost`.
- [Hotspot](src/EksarElmalal.Web/Security/Hotspot.cs) finds the laptop's address and writes it to the log. Opening `localhost` on the laptop redirects to that
  address, so the QR code works on other phones.
- It allows plain HTTP, and in return refuses anyone outside the local network.

**If a phone cannot open it:** check that both are on the same network (a guest Wi-Fi often separates devices), that the address starts with `http://`, and
that Windows Firewall allows the app on the network type you are using, private or public.

## Tests

```
dotnet test
```

Stop the running game first if it was started with `dotnet run`, because it locks the files the build has to replace.

| Project | Checks |
|---|---|
| [EksarElmalal.Domain.Tests](tests/EksarElmalal.Domain.Tests) | The rules alone, without a database. [RandomPlayTests](tests/EksarElmalal.Domain.Tests/RandomPlayTests.cs) plays 500 random games looking for a sequence that breaks them. |
| [EksarElmalal.Integration.Tests](tests/EksarElmalal.Integration.Tests) | The whole site with a real database and real live connections. It creates its own database and drops it afterwards. |
| [EksarElmalal.LoadTest](tests/EksarElmalal.LoadTest) | Not part of `dotnet test`. It simulates many rooms and phones. See [Performance](ARCHITECTURE.md#performance). |

## How to add things

**Questions to the bank.** Edit [bank.ar-EG.json](src/EksarElmalal.Infrastructure/Seeding/bank.ar-EG.json) and restart. A mistake in the file stops the
start with a message that names the question.

**A source of questions**, such as AI. Implement `IQuestionSourceProvider` from [QuestionSources](src/EksarElmalal.Application/Questions/QuestionSources.cs)
and register it in [InfrastructureSetup](src/EksarElmalal.Infrastructure/InfrastructureSetup.cs). Filtering, duplicates, balance and order already work for it.
Create every question through `QuestionDraft`, and save it before the game starts. An unsaved one can be played, but the game cannot remember that the
group has seen it.

**A reason to refuse an action.** Add it to `GameError` in [GameRuleException.cs](src/EksarElmalal.Domain/Sessions/GameRuleException.cs), and its message to
[GameMessages](src/EksarElmalal.Web/Models/GameMessages.cs). Without a message, players see a general «جرّب تاني».

**A title.** Add it to `Title` and to the list in [Scoreboard](src/EksarElmalal.Domain/Sessions/Scoreboard.cs), then add its name to
[Results.cshtml](src/EksarElmalal.Web/Views/Home/Results.cshtml). Use only what players saw at reveal.

**Something on the room screen.** Add it to [SessionState](src/EksarElmalal.Contracts/Sessions/SessionState.cs) and
[SessionStateMapper](src/EksarElmalal.Application/Sessions/SessionStateMapper.cs), then draw it in `room.js`. **Add it to the screen's key as well**, or the
screen will not update. The state goes to everyone in the room, so never put anything secret in it.

**A question type.** This touches the most places:

1. `QuestionType` in [QuestionEnums](src/EksarElmalal.Domain/Questions/QuestionEnums.cs). The numbers are stored, so add a new one and never renumber.
2. [QuestionRules](src/EksarElmalal.Domain/Questions/QuestionRules.cs): what a valid question looks like.
3. `IsValidChoice` in [Session](src/EksarElmalal.Domain/Sessions/Session.cs): what a player may send.
4. [VoteVisibilityPolicy](src/EksarElmalal.Domain/Sessions/VoteVisibilityPolicy.cs): it is anonymous unless you say otherwise.
5. [QuestionLabels](src/EksarElmalal.Web/Models/QuestionLabels.cs), [QuestionForm](src/EksarElmalal.Web/Models/QuestionForm.cs),
   [_QuestionFields](src/EksarElmalal.Web/Views/Shared/_QuestionFields.cshtml) and
   [question-form.js](src/EksarElmalal.Web/wwwroot/js/question-form.js): writing one.
6. `TYPES`, `ballot` and `outcome` in [room.js](src/EksarElmalal.Web/wwwroot/js/room.js), and its colour and shape under `[data-type]` in
   [site.css](src/EksarElmalal.Web/wwwroot/css/site.css).
7. Some questions in the bank, and tests.

**A column in the database.** Change the class and [Configurations](src/EksarElmalal.Infrastructure/Persistence/Configurations.cs), then run the command below.
A test fails if you forget.

```
dotnet ef migrations add <Name> -p src/EksarElmalal.Infrastructure -s src/EksarElmalal.Web -o Persistence/Migrations
```

## Known limits

- A seat belongs to the browser it was taken from. Clearing its data, or moving to another browser, means joining as a new player.
- Own questions belong to the browser too. Exporting them is the only backup.
- The host cannot see or remove a question another player added.
- The site must run on a single server. More than one needs the changes described under [Performance](ARCHITECTURE.md#performance).
- Over a local network the buttons that send a link are missing and the screen can turn off, because browsers allow both only over HTTPS.
- It has not been tested yet on a public host or on Safari on an iPhone.
- AI questions are not built yet.
