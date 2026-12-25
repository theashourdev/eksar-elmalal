/** Makes the button that puts the name placeholder where the cursor is work. */
export function setUpQuestionForm(form) {
    const text = form.elements.Text;
    form.querySelector("[data-insert]").addEventListener("click", event => {
        text.setRangeText(event.currentTarget.dataset.insert, text.selectionStart, text.selectionEnd, "end");
        text.focus();
    });
}

/** What the API expects. Boxes the chosen type does not use are ignored, and so are empty ones. */
export function readQuestion(form) {
    const data = new FormData(form);
    const type = data.get("Type");
    const hasOptions = type === "scenario" || type === "whoKnowsBest";
    return {
        type,
        text: data.get("Text"),
        options: hasOptions ? data.getAll("Options").filter(option => option.trim()) : [],
    };
}
