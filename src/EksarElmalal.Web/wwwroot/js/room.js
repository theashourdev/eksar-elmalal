import { createApi } from "./api.js";
import { createCurtain } from "./curtain.js";
import { h } from "./dom.js";
import { connectLive } from "./live.js";
import { readQuestion, setUpQuestionForm } from "./question-form.js";

const root = document.getElementById("room");
const menu = document.getElementById("menu");
const { code, csrf } = root.dataset;
const voteMilliseconds = Number(root.dataset.voteSeconds) * 1000;
const api = createApi(code, csrf);

const TYPES = {
    whoAmongYou: { tone: "blue", name: "مين فيكم؟" },
    whoKnowsBest: { tone: "red", name: "مين يعرف التاني أكتر؟" },
    scenario: { tone: "green", name: "مواقف واختيارات" },
    yesNo: { tone: "saffron", name: "أه ولا لأ" },
    icebreaker: { tone: "lilac", name: "كسر رتم" },
};
const VOTES = { one: "صوت واحد", two: "صوتين", few: "أصوات", many: "صوت", other: "صوت", zero: "صوت" };
const DOUBLE_TAP_MS = 300;
const plural = new Intl.PluralRules("ar-EG");

const initial = JSON.parse(document.getElementById("initial-view").textContent);
const onePhone = initial.state.mode === "passAndPlay";
let state = initial.state;
let mine = initial.myPlayerIds;
let deadline = null;

// The last command sent to each path, while it waits for its reply.
const inFlight = new Map();
let tapped = null;
let leaving = false;
let drawnKey = null;
let drawnScreen = null;
let drawnAt = 0;
let menuPage = drawMenu;
let live = null;

// Which player has opened the curtain. Only kept in memory: after a refresh the curtain is always closed.
let openedFor = null;
let skipped = [];

// Players already drawn, so that only someone who has just come in is animated.
let known = null;

const player = id => state.players.find(p => p.id === id);
const nameOf = id => player(id)?.name ?? "";
const activePlayers = () => state.players.filter(p => p.isActive);
const host = () => state.players.find(p => p.isHost);
const amHost = () => mine.includes(host()?.id);
const names = ids => ids.map(nameOf).join("، ");
const optionsOf = round => round.type === "yesNo" ? ["أه", "لأ"] : round.options;
const link = () => `${location.origin}/r/${code}`;

function countVotes(count) {
    const form = plural.select(count);
    return form === "one" || form === "two" ? VOTES[form] : `${count} ${VOTES[form]}`;
}

/* State */

/**
 * Sends a command and shows the state that comes back. A live update can bring the next screen before the reply to
 * the last tap arrives, so a tap there is sent as well. Only a repeat of the same command is ignored.
 */
function run(path, body) {
    const key = JSON.stringify(body);
    const last = inFlight.get(path);
    if (last && last.key === key) return Promise.resolve(false);

    // Commands to the same path keep their order, so the last change to a setting wins.
    const command = { key };
    command.reply = Promise.resolve(last?.reply).then(() => send(path, body)).finally(() => {
        if (inFlight.get(path) === command) inFlight.delete(path);
    });
    inFlight.set(path, command);
    showBusy(tapped, command.reply);
    return command.reply;
}

async function send(path, body) {
    try {
        const view = await api.send(path, body);
        accept(view.state, view.myPlayerIds);
        return true;
    } catch (error) {
        if (error.code === "notFound") location.reload();
        // If the game moved on without us, show where it is now along with the reason.
        else if (error.code !== "offline") await reload();
        showProblem(error.message);
        return false;
    }
}

/** Keeps the button down until the reply arrives, so a tap is seen at once even on a slow network. */
function showBusy(button, reply) {
    button?.setAttribute("aria-busy", "true");
    reply.finally(() => button?.removeAttribute("aria-busy"));
}

document.addEventListener("click", event => {
    tapped = event.target.closest("button");
    // The second half of a double tap must not press what the new screen put in the same place.
    if (tapped?.closest(".dock") && performance.now() - drawnAt < DOUBLE_TAP_MS) {
        event.preventDefault();
        event.stopPropagation();
    }
}, true);

async function reload() {
    try {
        const view = await api.load();
        accept(view.state, view.myPlayerIds);
    } catch (error) {
        if (error.code === "notFound") location.reload();
    }
}

function accept(next, nextMine = mine) {
    mine = nextMine;
    if (next.version < state.version) return;
    if (next.round?.no !== state.round?.no) {
        skipped = [];
        openedFor = null;
    }

    state = next;
    setDeadline();
    if (state.phase === "finished") location.replace(`/results/${encodeURIComponent(state.resultsId)}`);
    else if (state.phase === "abandoned" || mine.length === 0) location.replace("/");
    else render();
}

const setDeadline = () => {
    const left = state.round?.millisecondsLeft;
    deadline = typeof left === "number" ? performance.now() + left : null;
};

/**
 * Draws the current screen, but only if something on it changed. Updates arrive while people are choosing or
 * typing, and redrawing would throw their selection away.
 */
function render() {
    const { key, tone, build } = screen();
    if (key !== drawnKey) {
        drawnKey = key;
        const name = `${JSON.parse(key)[0]} ${state.round?.no}`;
        if (name !== drawnScreen) drawnAt = performance.now();
        drawnScreen = name;
        document.body.dataset.tone = tone;
        redraw(root, build());
    }

    // An added question can make the game longer in the middle of a vote, which must not redraw the ballot.
    const position = root.querySelector(".progress");
    if (position) position.textContent = progress(state.round);
    document.body.style.setProperty("--evening", evening());
    if (menu.open) menuPage();
    tick();
}

/** The sky starts at sunset and is dark by the last question. */
const evening = () => state.round ? (state.round.no - 1) / Math.max(1, state.roundCount - 1) : 0;

/** Replaces the content but keeps typed text and focus. A new screen moves focus to its heading. */
function redraw(container, content) {
    const typed = [...container.querySelectorAll("input[id]:not([type=checkbox])")].map(input => [input.id, input.value]);
    const heading = container.querySelector("h1")?.textContent;
    const focusedId = container.contains(document.activeElement) ? document.activeElement.id : "";

    container.replaceChildren(...[content].flat().filter(Boolean));
    for (const [id, value] of typed) {
        const input = document.getElementById(id);
        if (input) input.value = value;
    }

    const focused = focusedId && document.getElementById(focusedId);
    const newHeading = container.querySelector("h1");
    if (focused) focused.focus({ preventScroll: true });
    else if (newHeading && newHeading.textContent !== heading && !menu.open) newHeading.focus({ preventScroll: true });
}

/** Adds a message without redrawing, so whatever the player picked or typed is still there to send again. */
function showProblem(message) {
    document.querySelector(".notice-error")?.remove();
    const notice = h("p", { class: "notice notice-error", role: "alert" }, message);
    const place = menu.open ? menu.querySelector(".menu-body") : root.querySelector(".screen-body, .plate");
    place?.prepend(notice);
    notice.scrollIntoView({ block: "nearest" });
}

/** The current screen. The key must cover everything the screen shows, or it will not update. */
function screen() {
    const everyone = activePlayers();
    if (state.phase === "lobby") {
        return { key: JSON.stringify(["lobby", everyone, mine, state.addedQuestionCount]), tone: "cotton", build: onePhone ? sharedLobby : lobby };
    }

    const round = state.round;
    const { tone } = TYPES[round.type];
    if (round.type === "icebreaker") {
        return { key: JSON.stringify(["card", round.no, host(), state.roundCount]), tone, build: () => [h("div", { class: "trim" }), icebreaker(round)] };
    }
    if (round.isRevealed) return { key: JSON.stringify(["result", round.no, host(), state.roundCount]), tone, build: () => result(round) };

    const pending = round.pendingVoterIds.filter(id => mine.includes(id));
    if (pending.length === 0) {
        return onePhone
            ? { key: JSON.stringify(["voted", round.no]), tone, build: () => everyoneVoted(round) }
            : { key: JSON.stringify(["waiting", round.no, round.pendingVoterIds, everyone, mine]), tone, build: () => waiting(round) };
    }

    const voterId = pending.find(id => !skipped.includes(id)) ?? pending[0];
    if (mine.length === 1 || openedFor === voterId) {
        return { key: JSON.stringify(["ballot", round.no, voterId]), tone, build: () => ballot(round, voterId) };
    }

    openedFor = null;
    return { key: JSON.stringify(["curtain", round.no, voterId, pending]), tone, build: () => curtainFor(round, voterId, pending) };
}

const layout = (body, dock) => h("main", { class: "screen" }, h("div", { class: "screen-body" }, body), h("div", { class: "dock" }, dock));
const icon = name => h("span", { class: `icon icon-${name}` });
const button = (label, onclick, props = {}) => h("button", { class: "button", type: "button", onclick, ...props }, label);
const linkButton = (label, onclick, props = {}) => h("button", { class: "link", type: "button", onclick, ...props }, label);
const countdown = () => deadline !== null && h("div", { class: "countdown" },
    h("div", { class: "countdown-line" }),
    h("p", { class: "countdown-seconds", role: "timer", dir: "ltr" }));

const progress = round => `سؤال ${round.no} من ${state.roundCount}`;

const roundBar = round => h("div", { class: "bar" },
    h("p", { class: "progress" }, progress(round)),
    linkButton("القايمة", openMenu));

/** The question on its card, under a patch that names its type. */
const card = (round, text, note) => h("div", { class: "card asking", "data-type": round.type },
    h("p", { class: "type-tag" }, h("span", { class: "motif" }), TYPES[round.type].name),
    note && h("p", { class: "prompt" }, note),
    text);

/** A star with the first letter of the name, coloured by the order people came in. */
const avatar = p => h("span", { class: "avatar", "data-seat": String(state.players.indexOf(p) % 5), "aria-hidden": "true" },
    String.fromCodePoint(p.name.codePointAt(0)));

/* Lobby */

const startButton = missing => [
    missing > 0 && h("p", { class: "hint" }, `لازم ${state.minPlayers} على الأقل عشان تبدأوا.`),
    button("ابدأوا اللعب", () => run("/start"), { disabled: missing > 0 }),
];

function sharedLobby() {
    const count = activePlayers().length;
    return layout([
        h("h1", { class: "title", tabindex: "-1" }, "مين بيلعب؟"),
        playerList(),
        count < state.maxPlayers && addPlayerForm("room-nickname", "ضيف لاعب"),
        ownQuestions(),
    ], startButton(state.minPlayers - count));
}

function lobby() {
    const count = activePlayers().length;
    const status = h("p", { class: "hint", role: "status" });
    const screen = layout([
        h("h1", { class: "title", tabindex: "-1" }, "ادخلوا من موبايلاتكم"),
        h("div", { class: "card invite" },
            h("img", { src: `/r/${code}/qr.svg`, alt: "كود QR للأوضة", width: 240, height: 240 }),
            h("p", { class: "room-code", dir: "ltr" }, code),
            h("div", { class: "invite-actions" },
                button([icon("copy"), "انسخ الكود"], () => copyCode(status), { class: "button button-quiet" }),
                canShare && button([icon("send"), "ابعت الرابط"], () => share(status), { class: "button button-quiet" })),
            status),
        h("section", { class: "field" }, h("h2", {}, `اللاعيبة (${count} من ${state.maxPlayers})`), playerList()),
        count < state.maxPlayers && h("details", {},
            h("summary", {}, "فيه حد هيلعب معاك على نفس الموبايل؟"),
            addPlayerForm("room-nickname", "اسمه إيه؟")),
        ownQuestions(),
    ], amHost()
        ? startButton(state.minPlayers - count)
        : h("p", { class: "hint", role: "status" }, `اللعبة هتبدأ من عند ${host().name}.`));
    screen.classList.add("screen-wide");
    screen.firstChild.classList.add("lobby");
    return screen;
}

const ownQuestions = () => h("div", {},
    linkButton("ضيف سؤال من عندك", openQuestionForm),
    h("p", { class: "hint", role: "status" }, state.addedQuestionCount > 0
        ? `أسئلة ضفتوها: ${state.addedQuestionCount}. هتظهر وسط اللعب.`
        : "محدش هيشوفه غير لما ييجي دوره."));

// Both only exist on secure origins. The code itself always works.
const canShare = Boolean(navigator.share || navigator.clipboard);

async function copyCode(status) {
    status.textContent = await copy(code) ? "الكود اتنسخ." : "الكود ماتنسخش. دوس عليه مطوّل وانسخه.";
}

/** The clipboard needs HTTPS. On a local network the older command still works. */
async function copy(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        const selection = getSelection();
        selection.selectAllChildren(root.querySelector(".room-code"));
        const isCopied = document.execCommand("copy");
        selection.removeAllRanges();
        return isCopied;
    }
}

async function share(status) {
    try {
        if (navigator.share) await navigator.share({ title: "اكسر الملل", text: "ادخل العب معانا", url: link() });
        else {
            await navigator.clipboard.writeText(link());
            status.textContent = "الرابط اتنسخ.";
        }
    } catch (error) {
        if (error.name !== "AbortError") status.textContent = "الرابط ماتبعتش. ابعتلهم الكود.";
    }
}

function canRemove(p) {
    if (onePhone) return activePlayers().length > (state.phase === "lobby" ? 1 : 2);
    return mine.includes(p.id) ? mine.length > 1 : amHost();
}

function playerList() {
    const arrived = known ? activePlayers().filter(p => !known.has(p.id)) : [];
    known = new Set(activePlayers().map(p => p.id));
    return h("ul", { class: "players" }, activePlayers().map(p => h("li", { class: arrived.includes(p) && "arrived" },
        h("div", {},
            avatar(p),
            h("bdi", {}, p.name),
            !onePhone && p.isHost && h("span", { class: "tag tag-host" }, "صاحب الأوضة"),
            !p.isConnected && h("span", { class: "tag" }, "مش متصل")),
        canRemove(p) && linkButton("شيل", () => run(`/players/${encodeURIComponent(p.id)}/remove`), { "aria-label": `شيل ${p.name}` }))));
}

function addPlayerForm(id, label) {
    const input = h("input", { class: "input", id, maxlength: 20, required: true, autocomplete: "off", enterkeyhint: "done" });
    return h("form", {
        class: "inline-form",
        onsubmit: async event => {
            event.preventDefault();
            const added = await run("/players", { nickname: input.value });
            const current = document.getElementById(id);
            if (!current) return;
            current.closest("details")?.setAttribute("open", "");
            if (added) current.value = "";
            current.focus();
        },
    }, h("label", { for: id }, label), input, h("button", { class: "button" }, "ضيف"));
}

/* Voting */

function curtainFor(round, voterId, pending) {
    const votedHere = mine.some(id => round.candidateIds.includes(id) && !pending.includes(id));
    return createCurtain({
        name: nameOf(voterId),
        status: votedHere ? "الصوت اتسجل." : progress(round),
        onOpen: () => {
            openedFor = voterId;
            render();
        },
        onSkip: pending.length > 1 && (() => {
            skipped = [...skipped.filter(id => id !== voterId), voterId];
            if (pending.every(id => skipped.includes(id))) skipped = [voterId];
            render();
        }),
        onMenu: openMenu,
    });
}

function ballot(round, voterId) {
    const isPerson = round.type === "whoAmongYou";
    const choices = isPerson
        ? round.candidateIds.map(id => ({ value: id, label: nameOf(id), avatar: avatar(player(id)) }))
        : optionsOf(round).map((label, i) => ({ value: String(i), label }));

    const shape = round.type === "yesNo" ? "choices-pair" : isPerson && choices.length > 4 ? "choices-many" : "";
    const submit = h("button", { class: "button", disabled: true }, "سجّل صوتي");
    const form = h("form", {
        class: "screen-form",
        onchange: () => { submit.disabled = false; },
        onsubmit: event => {
            event.preventDefault();
            const value = new FormData(form).get("choice");
            if (value === null) return;
            run("/votes", {
                roundNo: round.no,
                playerId: voterId,
                targetId: isPerson ? value : null,
                option: isPerson ? null : Number(value),
            });
        },
    },
        h("div", { class: "screen-body" },
            !onePhone && roundBar(round),
            countdown(),
            card(round, h("h1", { class: "question", tabindex: "-1", id: "question" }, round.text), prompt(round, voterId)),
            privacyNote(round),
            h("div", { class: `choices ${shape}`, role: "radiogroup", "aria-labelledby": "question" },
                choices.map(c => h("label", { class: "choice" },
                    h("input", { type: "radio", name: "choice", value: c.value }),
                    h("span", {}, c.avatar, h("bdi", { class: "choice-text" }, c.label)))))),
        h("div", { class: "dock" }, submit));
    return h("main", { class: "screen" }, form);
}

function prompt(round, voterId) {
    if (round.type !== "whoKnowsBest") return null;
    return round.subjectId === voterId ? "السؤال ده عنك. اختار إجابتك الحقيقية." : "خمّن الإجابة.";
}

/** Said before the choices, because it may change what someone picks. */
function privacyNote(round) {
    const note = (name, text, props = { class: "privacy" }) => h("p", props, icon(name), h("span", {}, text));
    switch (round.visibility) {
        case "named": return note("eye", "الأسماء هتظهر مع النتيجة.");
        case "anonymousSmallGroup":
            return note("eye", "هتظهر الأرقام بس، لكن عددكم قليل وممكن يتعرف مين اختار إيه.", { class: "privacy privacy-warning" });
        default: return note("lock", "صوتك سري. هتظهر الأرقام بس.");
    }
}

const reveal = round => run("/reveal", { roundNo: round.no });

function everyoneVoted(round) {
    return layout([
        roundBar(round),
        h("div", { class: "sealed" }),
        h("h1", { class: "winner", tabindex: "-1" }, "كله صوّت"),
        h("p", { class: "lead" }, "حطوا الموبايل في النص واكشفوا سوا."),
    ], button("اكشف النتيجة", () => reveal(round)));
}

function waiting(round) {
    const isPlaying = mine.some(id => round.candidateIds.includes(id));
    return layout([
        roundBar(round),
        countdown(),
        h("h1", { class: "winner winner-long", tabindex: "-1" }, isPlaying ? "صوتك اتسجل" : "دورك من السؤال الجاي"),
        card(round, h("p", { class: "waiting-question" }, round.text)),
        h("section", { class: "field" },
            h("h2", {}, "مستنيين"),
            h("ul", { class: "players" }, round.pendingVoterIds.map(id => h("li", {}, h("div", {},
                avatar(player(id)),
                h("bdi", {}, nameOf(id)),
                !player(id)?.isConnected && h("span", { class: "tag" }, "مش متصل")))))),
    ], amHost() && round.voteCount > 0 && button("اكشف من غير الباقي", () => reveal(round), { class: "button button-quiet" }));
}

/* Reveal */

function result(round) {
    return layout([
        roundBar(round),
        card(round, h("h1", { tabindex: "-1" }, round.text)),
        ...outcome(round),
    ], nextStep(round));
}

function outcome(round) {
    const { isWithheld, tallies, correctOption, correctGuesserIds } = round.result;
    if (isWithheld) return [h("p", { class: "lead" }, "اللي صوّتوا قليلين، فخبّينا الأرقام عشان محدش يتكشف.")];
    if (tallies.length === 0) return [h("p", { class: "lead" }, "محدش صوّت في الجولة دي.")];

    const label = t => t.targetId ? nameOf(t.targetId) : optionsOf(round)[t.option];
    const total = round.voteCount;

    let headline;
    if (round.type === "whoKnowsBest") {
        headline = correctOption === null
            ? h("p", { class: "lead" }, `مفيش إجابة من ${nameOf(round.subjectId)}، فمفيش نقط.`)
            : h("div", { class: "result-winner" },
                h("p", { class: "winner winner-long" }, round.options[correctOption]),
                h("p", {}, correctGuesserIds.length ? `خمّنوها صح: ${names(correctGuesserIds)}` : "ولا حد خمّنها!"));
    } else {
        const isTie = tallies[1]?.count === tallies[0].count;
        const isLong = round.type === "scenario" && !isTie;
        headline = h("p", { class: `winner result-winner${isLong ? " winner-long" : ""}` }, h("bdi", {}, isTie ? "تعادل!" : label(tallies[0])));
    }

    const isTop = t => round.type === "whoKnowsBest" ? t.option === correctOption : t.count === tallies[0].count;
    return [headline, h("ul", { class: "tallies" }, tallies.map(t => h("li", { class: `tally${isTop(t) ? " tally-top" : ""}`, "--share": t.count / total },
        h("bdi", {}, label(t)),
        h("span", {}, countVotes(t.count)),
        t.voterIds.length > 0 && h("p", { class: "tally-voters" }, names(t.voterIds)))))];
}

function icebreaker(round) {
    return layout([
        roundBar(round),
        card(round, h("h1", { class: "question", tabindex: "-1" }, round.text)),
    ], nextStep(round));
}

function nextStep(round) {
    const isLast = round.no === state.roundCount;
    if (amHost()) return button(isLast ? "شوفوا الألقاب" : "السؤال اللي بعده", () => run("/next", { roundNo: round.no }));
    return h("p", { class: "hint", role: "status" }, `${isLast ? "الألقاب" : "السؤال اللي بعده"} من عند ${host().name}.`);
}

/* Menu */

function openMenu() {
    menuPage = drawMenu;
    drawMenu();
    menu.showModal();
}

function drawMenu() {
    const round = state.round;
    const canReveal = round && !round.isRevealed && round.voteCount > 0 && round.pendingVoterIds.length > 0;
    const quiet = { class: "button button-quiet" };

    redraw(menu, h("div", { class: "menu-body" },
        h("div", { class: "bar" }, h("h2", {}, "اللاعيبة"), linkButton("اقفل", () => menu.close())),
        playerList(),
        onePhone && activePlayers().length < state.maxPlayers && round?.no < state.roundCount && addPlayerForm("menu-nickname", "ضيف لاعب"),
        button("ضيف سؤال", openQuestionForm, quiet),
        amHost() && h("label", { class: "switch" },
            h("input", {
                type: "checkbox", checked: state.revealScenarioVoters,
                onchange: event => run("/settings", { revealScenarioVoters: event.target.checked }),
            }),
            h("span", {}, "اعرضوا مين اختار إيه في «مواقف واختيارات»", h("small", {}, "من السؤال الجاي."))),
        amHost() && canReveal && button("اكشف من غير الباقي", async () => { if (await reveal(round)) menu.close(); }, quiet),
        amHost() && button("إنهاء اللعبة", () => ask(confirmEnd), quiet),
        !onePhone && button("اخرج من اللعبة", () => ask(confirmLeave), quiet)));
}

/** Drawn once and then left alone, because updates from the room must not wipe a half-written question. */
function openQuestionForm() {
    menuPage = () => { };
    const done = h("p", { class: "hint", role: "status" });
    const form = h("form", {
        class: "menu-body",
        autocomplete: "off",
        onsubmit: async event => {
            event.preventDefault();
            done.textContent = "";
            document.querySelector(".notice-error")?.remove();
            if (!await run("/questions", readQuestion(form))) return;
            done.textContent = "السؤال اتضاف، واتحفظ كمان في «أسئلتي».";
            for (const box of form.querySelectorAll("textarea, [name=Options]")) box.value = "";
        },
    },
        h("div", { class: "bar" }, h("h2", { tabindex: "-1" }, "سؤال من عندك"), linkButton("اقفل", () => menu.close())),
        document.getElementById("question-fields").content.cloneNode(true),
        h("button", { class: "button" }, "ضيف السؤال"),
        done);
    menu.replaceChildren(form);
    setUpQuestionForm(form);
    if (!menu.open) menu.showModal();
}

function ask(page) {
    menuPage = page;
    page();
}

const confirmation = (title, text, action, onConfirm) => redraw(menu, h("div", { class: "menu-body" },
    h("h2", {}, title),
    h("p", {}, text),
    button(action, onConfirm),
    button("كمّل لعب", () => ask(drawMenu), { class: "button button-quiet" })));

const confirmEnd = () => confirmation("تنهوا اللعبة دلوقتي؟", "هتشوفوا ألقاب الجولات اللي اتكشفت بس.", "إنهاء اللعبة", () => run("/end"));

const confirmLeave = () => confirmation("تخرج من اللعبة؟",
    amHost() ? "اللعبة هتكمّل، وحد تاني هيديرها. تقدر ترجع بنفس الرابط." : "تقدر ترجع لمكانك بنفس الرابط.",
    "اخرج من اللعبة", async () => {
        leaving = true;
        for (const id of mine) await run(`/players/${encodeURIComponent(id)}/remove`);
        leaving = false;
    });

/* Time and connection */

function tick() {
    for (const element of document.querySelectorAll(".countdown")) {
        const left = deadline === null ? 0 : Math.max(0, deadline - performance.now());
        const seconds = Math.ceil(left / 1000);
        element.style.setProperty("--left", Math.min(1, left / voteMilliseconds));
        element.lastChild.textContent = seconds;
        element.lastChild.setAttribute("aria-label", `فاضل ${seconds} ثانية`);
        element.classList.toggle("countdown-ending", seconds <= 5);
    }
}

document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") {
        keepAwake();
        reload();
        live?.wake();
    } else if (openedFor) {
        // The phone was put down or changed hands in the middle of a vote.
        openedFor = null;
        render();
    }
});

// Browsers can restore an old copy of the page after going back.
window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });

const keepAwake = () => navigator.wakeLock?.request("screen").catch(() => { });

keepAwake();
setDeadline();
render();
if (!onePhone) {
    setInterval(tick, 250);
    live = connectLive(code, {
        onState: next => accept(next),
        onRemoved: () => { if (!leaving) location.reload(); },
        banner: document.getElementById("connection"),
    });
}
