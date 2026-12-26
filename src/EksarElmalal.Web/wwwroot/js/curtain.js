import { h } from "./dom.js";

const HOLD_MS = 650;
const CLOSE_MS = 220;

/**
 * Covers the screen between two players. Holding the button fills its ring and gathers the cloth to the sides;
 * letting go early closes it again, so an accidental tap while passing the phone shows nothing.
 */
export function createCurtain({ name, status, onOpen, onSkip, onMenu }) {
    let open = 0;
    let holding = false;
    let frame = 0;
    let last = 0;

    const hold = h("button", { class: "hold", type: "button" }, "دوس مطوّل وافتح");
    const element = h("div", { class: "curtain" },
        h("div", { class: "cloth" }),
        h("div", { class: "cloth" }),
        h("div", { class: "plate" },
            status && h("p", { role: "status" }, status),
            h("p", {}, "إدّي الموبايل لـ"),
            h("h1", { tabindex: "-1" }, h("bdi", {}, name))),
        h("div", { class: "curtain-actions" },
            hold,
            h("div", { class: "curtain-links" },
                onSkip ? h("button", { class: "link", type: "button", onclick: onSkip }, "عدّي لغيره دلوقتي") : h("span"),
                h("button", { class: "link", type: "button", onclick: onMenu }, "القايمة"))));

    function step(now) {
        const elapsed = now - last;
        last = now;
        open = Math.min(1, Math.max(0, open + (holding ? elapsed / HOLD_MS : -elapsed / CLOSE_MS)));
        element.style.setProperty("--open", open);
        if (open === 1) finish();
        else if (holding || open > 0) frame = requestAnimationFrame(step);
        else frame = 0;
    }

    function setHolding(value) {
        holding = value;
        if (frame || !value) return;
        last = performance.now();
        frame = requestAnimationFrame(step);
    }

    function finish() {
        cancelAnimationFrame(frame);
        element.remove();
        navigator.vibrate?.(25);
        onOpen();
    }

    hold.addEventListener("pointerdown", event => {
        hold.setPointerCapture(event.pointerId);
        setHolding(true);
    });
    for (const type of ["pointerup", "pointercancel", "blur"]) hold.addEventListener(type, () => setHolding(false));
    hold.addEventListener("contextmenu", event => event.preventDefault());

    const isKey = event => event.key === " " || event.key === "Enter";
    hold.addEventListener("keydown", event => {
        if (!isKey(event)) return;
        event.preventDefault();
        if (!event.repeat) setHolding(true);
    });
    hold.addEventListener("keyup", event => {
        if (!isKey(event)) return;
        event.preventDefault();
        setHolding(false);
    });

    // Screen readers send a click without a pointer or key press, and cannot hold.
    hold.addEventListener("click", event => {
        if (event.detail === 0 && event.pointerType !== "touch" && event.pointerType !== "mouse") finish();
    });

    return element;
}
