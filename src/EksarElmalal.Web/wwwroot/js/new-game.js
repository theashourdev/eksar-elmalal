// The server enforces this rule as well. Here it only saves people a refused form.
const form = document.getElementById("new-game");
const veryBold = form.querySelector('[name="Boldness"][value="VeryBold"]');
const bold = form.querySelector('[name="Boldness"][value="Bold"]');
const hint = document.getElementById("family-hint");

function update() {
    const preset = form.elements.Preset.value;
    const customFamily = form.querySelector('[name="CustomVibes"][value="Family"]').checked;
    const withFamily = preset === "Family" || (preset === "Custom" && customFamily);
    if (withFamily && veryBold.checked) bold.checked = true;
    veryBold.disabled = withFamily;
    hint.hidden = !withFamily;
}

form.addEventListener("change", update);
update();
