const editor = document.getElementById("question-editor");
const questions = editor.querySelector("#questions");
const addQuestion = editor.querySelector("#add-question");
const limit = Number(editor.dataset.limit);

function updateChoices(row) {
    const type = row.querySelector("select").value;
    const choices = row.querySelector("textarea");
    const options = choices.value.split("\n").map(line => line.trim()).filter(Boolean);
    choices.closest("label").hidden = type === "text";
    choices.required = type !== "text";
    let error = "";
    if (type !== "text") {
        if (options.length < 2 || options.length > 25) error = "Добавьте от 2 до 25 вариантов.";
        else if (options.some(value => value.length > 100)) error = "Вариант длиннее 100 символов.";
        else if (new Set(options.map(value => value.toLowerCase())).size !== options.length)
            error = "Варианты ответа не должны повторяться.";
        else if (type === "multiple" && options.join("\n").length > 1024)
            error = "Сократите варианты до 1024 символов вместе с переносами строк.";
    }
    choices.setCustomValidity(error);
}

function refreshEditor() {
    const rows = [...questions.children];
    rows.forEach((row, i) => {
        row.querySelector(".question-name").textContent = "Вопрос " + (i + 1);
        row.querySelector('[data-move="-1"]').disabled = i === 0;
        row.querySelector('[data-move="1"]').disabled = i === rows.length - 1;
        row.querySelector("[data-remove]").disabled = rows.length === 1;
        updateChoices(row);
    });
    addQuestion.disabled = rows.length >= limit;
    editor.querySelector("#question-count").textContent = rows.length + " из " + limit;
}

addQuestion.addEventListener("click", () => {
    if (questions.childElementCount >= limit) return;
    questions.append(editor.querySelector("#new-question").content.cloneNode(true));
    refreshEditor();
    questions.lastElementChild.querySelector("input").focus();
});
questions.addEventListener("click", event => {
    const button = event.target.closest("button");
    if (!button || button.disabled) return;
    const row = button.closest("fieldset");
    if (button.hasAttribute("data-remove")) row.remove();
    else if (button.dataset.move === "-1") row.previousElementSibling.before(row);
    else row.nextElementSibling.after(row);
    refreshEditor();
});
questions.addEventListener("input", event => updateChoices(event.target.closest("fieldset")));
questions.addEventListener("change", event => updateChoices(event.target.closest("fieldset")));
refreshEditor();
