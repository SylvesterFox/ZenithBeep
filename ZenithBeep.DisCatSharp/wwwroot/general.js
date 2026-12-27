const picker = document.getElementById("color-picker");
const hex = document.getElementById("hex-color");
const preview = document.getElementById("embed-preview");
const presets = document.querySelectorAll("[data-color]");

function showColor(value) {
    if (!/^#[a-f0-9]{6}$/i.test(value)) return;
    picker.value = value.toLowerCase();
    hex.value = value.toUpperCase();
    preview.style.borderLeftColor = value;
    for (const button of presets) {
        if (button.closest(".swatches"))
            button.setAttribute("aria-pressed", String(button.dataset.color === hex.value));
    }
}

for (const button of presets)
    button.addEventListener("click", () => showColor(button.dataset.color));
picker.addEventListener("input", () => showColor(picker.value));
hex.addEventListener("input", () => showColor(hex.value));
showColor(hex.value);
