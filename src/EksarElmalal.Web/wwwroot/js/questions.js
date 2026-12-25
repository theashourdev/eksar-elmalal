import { setUpQuestionForm } from "./question-form.js";

const MAX_FILE_BYTES = 2 * 1024 * 1024;

const questionForm = document.getElementById("question-form");
if (questionForm) setUpQuestionForm(questionForm);

// Choosing a file uploads it. The server checks the size as well; here it only saves a pointless upload.
document.querySelector("#import-form [name=file]")?.addEventListener("change", ({ target }) => {
    const file = target.files[0];
    if (!file) return;
    const isTooLarge = file.size > MAX_FILE_BYTES;
    document.getElementById("file-problem").hidden = !isTooLarge;
    if (isTooLarge) target.value = "";
    else target.form.submit();
});
