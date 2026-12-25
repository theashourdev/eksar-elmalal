import { createApi } from "./api.js";
import { createCurtain } from "./curtain.js";
import { h } from "./dom.js";

const root = document.getElementById("room");
const menu = document.getElementById("menu");
const api = createApi(root.dataset.code, root.dataset.csrf);

const TONES = { whoAmongYou: "blue", whoKnowsBest: "red", scenario: "green", yesNo: "saffron", icebreaker: "cotton" };
const VOTES = { one: "صوت واحد", two: "صوتين", few: "أصوات", many: "صوت", other: "صوت", zero: "صوت" };
const plural = new Intl.PluralRules("ar-EG");

let state = JSON.parse(document.getElementById("initial-state").textContent);
let busy = false;

// Which voter has opened the curtain. Only kept in memory: after a refresh the curtain is always closed.
let openedFor = null;
let skipped = [];

const player = id => state.players.find(p => p.id === id);
const nameOf = id => player(id)?.name ?? "";
const activePlayers = () => state.players.filter(p => p.isActive);
const names = ids => ids.map(nameOf).join("، ");
const optionsOf = round => round.type === "yesNo" ? ["أه", "لأ"] : round.options;

function countVotes(count) {
    const form = plural.select(count);
    return form === "one" || form === "two" ? VOTES[form] : `${count} ${VOTES[form]}`;
}

/** Sends one command at a time and draws the state that comes back. */
async function run(path, body) {
    if (busy) return false;
    busy = true;
    try {
        accept(await api.send(path, body));
        return true;
    } catch (error) {
        // If the game moved on without us, show where it is now along with the reason.
        const latest = error.code === "offline" ? null : await api.load().catch(() => null);
        if (latest) accept(latest, error.message);
        else showProblem(error.message);
        return false;
    } finally {
        busy = false;
    }
}

function accept(next, message) {
    if (next.round?.no !== state.round?.no) skipped = [];
    state = next;
    if (state.phase === "finished") location.replace(`/results/${encodeURIComponent(state.resultsId)}`);
    else if (state.phase === "abandoned") location.replace("/");
    else render(message);
}

function render(message) {
    const [tone, ...content] = screen(message);
    document.body.dataset.tone = tone;
    root.replaceChildren(...content);
    if (menu.open) drawMenu(message);
    else (root.querySelector(".curtain h1") ?? root.querySelector("h1"))?.focus({ preventScroll: true });
}

/** Adds a message without redrawing, so whatever the player picked or typed is still there to send again. */
function showProblem(message) {
    if (menu.open) return drawMenu(message);
    root.querySelector(".notice-error")?.remove();
    const notice = errorNotice(message);
    root.querySelector(".screen-body")?.prepend(notice);
    notice.scrollIntoView({ block: "nearest" });
}

function screen(message) {
    if (state.phase === "lobby") return ["cotton", lobby(message)];

    const round = state.round;
    if (round.type === "icebreaker") return ["cotton", h("div", { class: "trim" }), icebreaker(round, message)];
    if (round.isRevealed) return [TONES[round.type], result(round, message)];

    const voterId = nextVoter(round);
    if (!voterId) return [TONES[round.type], everyoneVoted(round, message)];
    if (openedFor === voterId) return [TONES[round.type], ballot(round, voterId, message)];

    openedFor = null;
    return [TONES[round.type], curtainFor(round, voterId, message)];
}

const nextVoter = round => round.pendingVoterIds.find(id => !skipped.includes(id)) ?? round.pendingVoterIds[0];

const layout = (body, dock) => h("main", { class: "screen" }, h("div", { class: "screen-body" }, body), h("div", { class: "dock" }, dock));
const errorNotice = message => message && h("p", { class: "notice notice-error", role: "alert" }, message);
const button = (label, onclick, props = {}) => h("button", { class: "button", type: "button", onclick, ...props }, label);

const roundBar = round => h("div", { class: "bar" },
    h("p", {}, `سؤال ${round.no} من ${state.roundCount}`),
    h("button", { class: "link", type: "button", onclick: openMenu }, "القايمة"));

/* Lobby */

function lobby(message) {
    const count = activePlayers().length;
    const missing = state.minPlayers - count;
    return layout([
        h("h1", { tabindex: "-1" }, "مين بيلعب؟"),
        errorNotice(message),
        playerList(count > 1),
        count < state.maxPlayers && addPlayerForm("room-nickname"),
    ], [
        missing > 0 && h("p", { class: "hint" }, `لازم ${state.minPlayers} على الأقل عشان تبدأوا.`),
        button("ابدأوا اللعب", () => run("/start"), { disabled: missing > 0 }),
    ]);
}

function playerList(canRemove) {
    return h("ul", { class: "players" }, activePlayers().map(p => h("li", {},
        h("bdi", {}, p.name),
        canRemove && h("button", {
            class: "link", type: "button", "aria-label": `شيل ${p.name}`,
            onclick: () => run(`/players/${encodeURIComponent(p.id)}/remove`),
        }, "شيل"))));
}

function addPlayerForm(id) {
    const input = h("input", { class: "input", id, maxlength: 20, required: true, autocomplete: "off", enterkeyhint: "done" });
    return h("form", {
        class: "add-player",
        onsubmit: async event => {
            event.preventDefault();
            const nickname = input.value;
            const added = await run("/players", { nickname });
            const fresh = document.getElementById(id);
            if (!fresh) return;
            if (!added) fresh.value = nickname;
            fresh.focus();
        },
    }, h("label", { for: id }, "ضيف لاعب"), input, h("button", { class: "button" }, "ضيف"));
}

/* Voting */

function curtainFor(round, voterId, message) {
    const others = round.pendingVoterIds.length > 1;
    return createCurtain({
        name: nameOf(voterId),
        status: message ?? (round.voteCount > 0 ? "الصوت اتسجل." : `سؤال ${round.no} من ${state.roundCount}`),
        onOpen: () => {
            openedFor = voterId;
            render();
        },
        onSkip: others && (() => {
            skipped = [...skipped.filter(id => id !== voterId), voterId];
            if (round.pendingVoterIds.every(id => skipped.includes(id))) skipped = [voterId];
            render();
        }),
        onMenu: openMenu,
    });
}

function ballot(round, voterId, message) {
    const isPerson = round.type === "whoAmongYou";
    const choices = isPerson
        ? round.candidateIds.map(id => ({ value: id, label: nameOf(id) }))
        : optionsOf(round).map((label, i) => ({ value: String(i), label }));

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
            errorNotice(message),
            h("div", { class: "asking" },
                prompt(round, voterId),
                h("h1", { class: "question", tabindex: "-1", id: "question" }, round.text)),
            h("div", { class: `choices${round.type === "yesNo" ? " choices-pair" : ""}`, role: "radiogroup", "aria-labelledby": "question" },
                choices.map(c => h("label", { class: "choice" },
                    h("input", { type: "radio", name: "choice", value: c.value }), h("span", { dir: "auto" }, c.label)))),
            h("p", { class: "hint" }, privacyNote(round))),
        h("div", { class: "dock" }, submit));
    return h("main", { class: "screen" }, form);
}

function prompt(round, voterId) {
    if (round.type !== "whoKnowsBest") return null;
    return h("p", {}, round.subjectId === voterId ? "السؤال ده عنك. اختار إجابتك الحقيقية." : "خمّن الإجابة.");
}

function privacyNote(round) {
    switch (round.visibility) {
        case "named": return "الأسماء هتظهر مع النتيجة.";
        case "anonymousSmallGroup": return "هتظهر الأرقام بس، لكن عددكم قليل وممكن يتعرف مين اختار إيه.";
        default: return "صوتك سري. هتظهر الأرقام بس.";
    }
}

function everyoneVoted(round, message) {
    return layout([
        roundBar(round),
        errorNotice(message),
        h("h1", { class: "winner", tabindex: "-1" }, "كله صوّت"),
        h("p", { class: "lead" }, "حطوا الموبايل في النص واكشفوا سوا."),
    ], button("اكشف النتيجة", () => run("/reveal", { roundNo: round.no })));
}

/* Reveal */

function result(round, message) {
    return layout([
        roundBar(round),
        errorNotice(message),
        h("h1", { tabindex: "-1" }, round.text),
        ...outcome(round),
    ], nextButton(round));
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
            : h("div", {},
                h("p", { class: "winner winner-long" }, round.options[correctOption]),
                h("p", {}, correctGuesserIds.length ? `خمّنوها صح: ${names(correctGuesserIds)}` : "ولا حد خمّنها!"));
    } else {
        const isTie = tallies[1]?.count === tallies[0].count;
        const isLong = round.type === "scenario" && !isTie;
        headline = h("p", { class: `winner${isLong ? " winner-long" : ""}` }, h("bdi", {}, isTie ? "تعادل!" : label(tallies[0])));
    }

    return [headline, h("ul", { class: "tallies" }, tallies.map(t => h("li", { class: "tally", "--share": t.count / total },
        h("bdi", {}, label(t)),
        h("span", {}, countVotes(t.count)),
        t.voterIds.length > 0 && h("p", { class: "tally-voters" }, names(t.voterIds)))))];
}

function icebreaker(round, message) {
    return layout([
        roundBar(round),
        errorNotice(message),
        h("h1", { class: "question", tabindex: "-1" }, round.text),
    ], nextButton(round));
}

const nextButton = round => button(
    round.no === state.roundCount ? "شوفوا الألقاب" : "السؤال اللي بعده",
    () => run("/next", { roundNo: round.no }));

/* Menu */

function openMenu() {
    drawMenu();
    menu.showModal();
}

function drawMenu(message) {
    const round = state.round;
    const count = activePlayers().length;
    const close = () => menu.close();
    const closeAfter = async command => { if (await command) close(); };
    const canReveal = round && !round.isRevealed && round.voteCount > 0 && round.pendingVoterIds.length > 0;

    menu.replaceChildren(h("div", { class: "menu-body" },
        h("div", { class: "bar" }, h("h2", {}, "اللاعيبة"), h("button", { class: "link", type: "button", onclick: close }, "اقفل")),
        errorNotice(message),
        playerList(count > 2),
        count < state.maxPlayers && round?.no < state.roundCount && addPlayerForm("menu-nickname"),
        canReveal && button("اكشف من غير الباقي", () => closeAfter(run("/reveal", { roundNo: round.no })), { class: "button button-quiet" }),
        button("إنهاء اللعبة", confirmEnd, { class: "button button-quiet" })));
}

function confirmEnd() {
    menu.replaceChildren(h("div", { class: "menu-body" },
        h("h2", {}, "تنهوا اللعبة دلوقتي؟"),
        h("p", {}, "هتشوفوا ألقاب الجولات اللي اتكشفت بس."),
        button("إنهاء اللعبة", () => run("/end")),
        button("كمّلوا لعب", () => drawMenu(), { class: "button button-quiet" })));
}

/* Privacy and staying awake */

menu.addEventListener("close", () => render());

document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") {
        keepAwake();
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
render();
