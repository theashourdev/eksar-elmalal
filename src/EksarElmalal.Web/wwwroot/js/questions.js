import { setUpQuestionForm } from "./question-form.js";

const MAX_FILE_BYTES = 2 * 1024 * 1024;

const questionForm = document.getElementById("question-form");
if (questionForm) setUpQuestionForm(questionForm);

// Going back to this page can restore it as it was left, in the middle of an upload.
window.addEventListener("pageshow", () => document.getElementById("import-form")?.removeAttribute("aria-busy"));

// Choosing a file uploads it. The server checks the size as well; here it only saves a pointless upload.
document.querySelector("#import-form [name=file]")?.addEventListener("change", ({ target }) => {
    const file = target.files[0];
    if (!file) return;
    const isTooLarge = file.size > MAX_FILE_BYTES;
    document.getElementById("file-problem").hidden = !isTooLarge;
    if (isTooLarge) target.value = "";
    else {
        target.form.setAttribute("aria-busy", "true");
        target.form.submit();
    }
});
